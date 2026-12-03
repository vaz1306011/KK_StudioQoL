using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using HarmonyLib;
using Studio;
using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// Makes changing pages in the scene load list smooth. The game's SetPage reads and decodes the 12 thumbnails from
    /// disk every time, never frees the old ones, and then runs Resources.UnloadUnusedAssets and GC.Collect, which
    /// stalls a frame for a long time once a scene is loaded. Here thumbnails are decoded on worker threads (in
    /// parallel when a page is shown that was not ready, ahead of time for the pages next to it), shrunk when they are
    /// large, kept in a small cache and freed when they drop out of it, and the unload / collect calls are left out.
    /// </summary>
    internal static class SceneThumbnails
    {
        private const int ThumbnailsPerPage = 12;
        // Current page, the ones before and after it and a few pages of history
        private const int Capacity = ThumbnailsPerPage * 8;
        // Some cards carry a 1600x900 screenshot as thumbnail; this is still sharp in the load panel's preview
        private const int MaxWidth = 640;
        // Time spent per frame turning decoded thumbnails into textures
        private const double UploadBudgetMs = 3.0;

        private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        private class Entry
        {
            public string Key;
            public Texture2D Texture;
        }

        /// <summary>A thumbnail decoded on a worker thread, or only read when the decoder does not handle its format.</summary>
        private class Decoded
        {
            public byte[] Png;
            public int Width;
            public int Height;
            public Color32[] Pixels;
        }

        // Most recently used first
        private static readonly LinkedList<Entry> _lru = new LinkedList<Entry>();
        private static readonly Dictionary<string, LinkedListNode<Entry>> _cache = new Dictionary<string, LinkedListNode<Entry>>();

        // Prefetch: keys still wanted, and what the workers decoded, waiting to become textures
        private static readonly object _lock = new object();
        private static readonly HashSet<string> _queued = new HashSet<string>();
        private static readonly Dictionary<string, Decoded> _decoded = new Dictionary<string, Decoded>();

        // Cache key: the same path holds another card once the file is overwritten
        private static string KeyOf(string path)
        {
            var info = new FileInfo(path);
            return SubfolderPicker.Normalize(path) + "|" + (info.Exists ? info.Length + "|" + info.LastWriteTimeUtc.Ticks : "-");
        }

        /// <summary>Reads and decodes a thumbnail, safe on any thread.</summary>
        private static Decoded Decode(string path)
        {
            var png = ReadPng(path);
            if (png == null) return null;

            var decoded = new Decoded { Png = png };
            try
            {
                if (PngDecoder.TryDecode(png, MaxWidth, out decoded.Width, out decoded.Height, out decoded.Pixels)) decoded.Png = null;
                else decoded.Pixels = null;
            }
            catch (Exception)
            {
                // Left to Texture2D.LoadImage
                decoded.Pixels = null;
            }
            return decoded;
        }

        private static Texture2D CreateTexture(Decoded decoded)
        {
            if (decoded == null) return null;
            if (decoded.Pixels == null)
            {
                var width = 0;
                var height = 0;
                return PngAssist.ChangeTextureFromPngByte(decoded.Png, ref width, ref height);
            }

            var texture = new Texture2D(decoded.Width, decoded.Height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(decoded.Pixels);
            texture.Apply(false);
            return texture;
        }

        private static bool IsCached(string key)
        {
            return _cache.TryGetValue(key, out var node) && node.Value.Texture != null;
        }

        /// <summary>Replaces PngAssist.LoadTexture in SceneLoadScene.SetPage.</summary>
        public static Texture2D Load(string path)
        {
            var key = KeyOf(path);
            if (_cache.TryGetValue(key, out var node))
            {
                // Destroyed by something else, e.g. a plugin clearing the list
                if (node.Value.Texture != null)
                {
                    _lru.Remove(node);
                    _lru.AddFirst(node);
                    return node.Value.Texture;
                }
                Forget(node);
            }

            Decoded decoded;
            lock (_lock)
            {
                if (_decoded.TryGetValue(key, out decoded)) _decoded.Remove(key);
            }
            return Add(key, decoded ?? Decode(path));
        }

        private static Texture2D Add(string key, Decoded decoded)
        {
            var texture = CreateTexture(decoded);
            if (texture == null) return null;

            // An entry whose texture was destroyed elsewhere
            if (_cache.TryGetValue(key, out var old)) Forget(old);
            var node = _lru.AddFirst(new Entry { Key = key, Texture = texture });
            _cache[key] = node;
            return texture;
        }

        private static void Forget(LinkedListNode<Entry> node)
        {
            _lru.Remove(node);
            _cache.Remove(node.Value.Key);
        }

        /// <summary>Frees the least recently used thumbnails past the cache size, except those still on screen.</summary>
        private static void Trim(HashSet<Texture> inUse)
        {
            var node = _lru.Last;
            while (_cache.Count > Capacity && node != null)
            {
                var previous = node.Previous;
                if (!inUse.Contains(node.Value.Texture))
                {
                    Forget(node);
                    if (node.Value.Texture != null) UnityEngine.Object.Destroy(node.Value.Texture);
                }
                node = previous;
            }
        }

        /// <summary>
        /// Called before SetPage: decodes the thumbnails of the page that are not ready yet, all at once on the worker
        /// threads, so SetPage only has to show them.
        /// </summary>
        public static void BeforeSetPage(SceneLoadScene scene, int page)
        {
            var traverse = Traverse.Create(scene);
            var paths = traverse.Field("listPath").GetValue<List<string>>();
            var pageNum = traverse.Field("pageNum").GetValue<int>();
            if (paths == null || pageNum <= 0) return;
            page = Mathf.Clamp(page, 0, pageNum - 1);

            var missing = new List<KeyValuePair<string, string>>();
            lock (_lock)
            {
                for (var i = page * ThumbnailsPerPage; i < (page + 1) * ThumbnailsPerPage && i < paths.Count; i++)
                {
                    string key;
                    try
                    {
                        key = KeyOf(paths[i]);
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    if (IsCached(key) || _decoded.ContainsKey(key)) continue;
                    missing.Add(new KeyValuePair<string, string>(key, paths[i]));
                }
            }
            if (missing.Count == 0) return;

            var results = new Decoded[missing.Count];
            var remaining = missing.Count;
            using (var done = new ManualResetEvent(false))
            {
                for (var i = 0; i < missing.Count; i++)
                {
                    var index = i;
                    Workers.Run(true, () =>
                    {
                        try
                        {
                            results[index] = Decode(missing[index].Value);
                        }
                        catch (Exception)
                        {
                            // Load reads it again on the main thread and the game sees the error as before
                        }
                        if (Interlocked.Decrement(ref remaining) == 0) done.Set();
                    });
                }
                // Whatever is not done by then is loaded the usual way
                done.WaitOne(3000);
            }

            lock (_lock)
            {
                for (var i = 0; i < missing.Count; i++)
                    if (results[i] != null) _decoded[missing[i].Key] = results[i];
            }
        }

        /// <summary>
        /// Called after SetPage: frees thumbnails that dropped out of the cache, and starts decoding the pages around
        /// this one so the next page change only has to show them.
        /// </summary>
        public static void AfterSetPage(SceneLoadScene scene, List<string> paths)
        {
            SkipFade(scene);

            var traverse = Traverse.Create(scene);
            var inUse = new HashSet<Texture>();
            var buttons = traverse.Field("buttonThumbnail").GetValue<ThumbnailNode[]>();
            if (buttons != null)
                foreach (var button in buttons)
                    if (button != null && button.texture != null) inUse.Add(button.texture);
            var preview = traverse.Field("imageThumbnail").GetValue<UnityEngine.UI.RawImage>();
            if (preview != null && preview.texture != null) inUse.Add(preview.texture);
            Trim(inUse);

            if (paths == null) return;
            var page = SceneLoadScene.page;
            var direction = page < _lastPage ? -1 : 1;
            _lastPage = page;
            var wanted = new List<string>();
            // Two pages on in the direction the list is moving, a fast wheel spin goes past one, then one back
            AddPage(paths, page + direction, wanted);
            AddPage(paths, page + direction * 2, wanted);
            AddPage(paths, page - direction, wanted);
            Prefetch(wanted);
        }

        private static int _lastPage;

        /// <summary>
        /// A slot that becomes clickable fades its thumbnail in from the button's half transparent disabled color, which
        /// shows the NoData picture underneath for a moment. Puts every slot in its final color right away instead.
        /// </summary>
        private static void SkipFade(SceneLoadScene scene)
        {
            var thumbnails = Traverse.Create(scene).Field("buttonThumbnail").GetValue<ThumbnailNode[]>();
            if (thumbnails == null) return;

            foreach (var thumbnail in thumbnails)
            {
                var button = thumbnail != null ? thumbnail.button : null;
                if (button == null || !button.isActiveAndEnabled) continue;

                var traverse = Traverse.Create(button);
                var state = traverse.Property("currentSelectionState").GetValue();
                if (state == null) continue;
                traverse.Method("DoStateTransition", new[] { state.GetType(), typeof(bool) }, new[] { state, true }).GetValue();
            }
        }

        private static void AddPage(List<string> paths, int page, List<string> wanted)
        {
            if (page < 0) return;
            for (var i = page * ThumbnailsPerPage; i < (page + 1) * ThumbnailsPerPage && i < paths.Count; i++)
                wanted.Add(paths[i]);
        }

        /// <summary>
        /// Decodes the cards' thumbnails on the worker threads, they become textures a few per frame afterwards.
        /// Unless appending, drops what was waiting: only the latest pages matter.
        /// </summary>
        public static void Prefetch(List<string> paths, bool append = false)
        {
            var items = new List<KeyValuePair<string, string>>();
            foreach (var path in paths)
            {
                string key;
                try
                {
                    key = KeyOf(path);
                }
                catch (Exception)
                {
                    continue;
                }
                if (!IsCached(key)) items.Add(new KeyValuePair<string, string>(key, path));
            }

            lock (_lock)
            {
                if (!append)
                {
                    _queued.Clear();
                    // Decoded but not made into a texture yet and no longer wanted
                    var keep = new HashSet<string>();
                    foreach (var item in items) keep.Add(item.Key);
                    var stale = new List<string>();
                    foreach (var key in _decoded.Keys)
                        if (!keep.Contains(key)) stale.Add(key);
                    foreach (var key in stale) _decoded.Remove(key);
                }

                foreach (var item in items)
                {
                    if (_decoded.ContainsKey(item.Key) || !_queued.Add(item.Key)) continue;
                    var key = item.Key;
                    var path = item.Value;
                    Workers.Run(false, () =>
                    {
                        // Dropped by a newer prefetch while waiting
                        lock (_lock)
                            if (!_queued.Contains(key)) return;

                        Decoded decoded = null;
                        try
                        {
                            decoded = Decode(path);
                        }
                        catch (Exception)
                        {
                            // Decoded normally if the page is shown, which logs the problem
                        }

                        lock (_lock)
                            if (_queued.Remove(key) && decoded != null) _decoded[key] = decoded;
                    });
                }
            }
        }

        // First (or last) page of a neighbouring folder, listed in the background
        // Both neighbours are listed when a folder has a single page, so keep every result until it is taken
        private static readonly List<List<string>> _folderPages = new List<List<string>>();

        /// <summary>
        /// Finds the first of <paramref name="folders"/> that has cards, in the background, lists it the way the game
        /// does (newest first, without cards shorter than the list minimum) and prefetches its first page, or its last
        /// one when <paramref name="lastPage"/> is set, for the wheel moving into it.
        /// </summary>
        public static void PrefetchFolder(List<string> folders, bool lastPage)
        {
            var minDuration = StudioQoLPlugin.ListMinDuration.Value;
            Workers.Run(false, () =>
            {
                foreach (var folder in folders)
                {
                    string[] cards;
                    try
                    {
                        cards = Directory.GetFiles(folder, "*.png");
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    var files = new List<KeyValuePair<DateTime, string>>();
                    foreach (var file in cards)
                    {
                        if (minDuration > 0f)
                        {
                            var duration = SceneDurations.Get(file, true, out _);
                            if (duration == null || duration.Value < minDuration) continue;
                        }
                        files.Add(new KeyValuePair<DateTime, string>(File.GetLastWriteTime(file), file));
                    }
                    // The wheel skips folders with nothing left in the list too
                    if (files.Count == 0) continue;
                    files.Sort((a, b) => b.Key.CompareTo(a.Key));

                    var start = lastPage ? (files.Count - 1) / ThumbnailsPerPage * ThumbnailsPerPage : 0;
                    var page = new List<string>();
                    for (var i = start; i < files.Count && i < start + ThumbnailsPerPage; i++) page.Add(files[i].Value);
                    lock (_lock) _folderPages.Add(page);
                    return;
                }
            });
        }

        /// <summary>Called every frame: turns thumbnails decoded in the background into textures, within a small time budget.</summary>
        public static void Update()
        {
            List<List<string>> folderPages = null;
            lock (_lock)
            {
                if (_folderPages.Count > 0)
                {
                    folderPages = new List<List<string>>(_folderPages);
                    _folderPages.Clear();
                }
            }
            if (folderPages != null)
                foreach (var folderPage in folderPages) Prefetch(folderPage, true);

            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.Elapsed.TotalMilliseconds < UploadBudgetMs)
            {
                string key;
                Decoded decoded;
                lock (_lock)
                {
                    if (_decoded.Count == 0) return;
                    var e = _decoded.GetEnumerator();
                    e.MoveNext();
                    key = e.Current.Key;
                    decoded = e.Current.Value;
                    _decoded.Remove(key);
                }
                if (!IsCached(key)) Add(key, decoded);
            }
        }

        /// <summary>The PNG image at the start of the card, without the scene data after it.</summary>
        private static byte[] ReadPng(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var size = GetPngSize(stream);
                if (size <= 0) return null;

                stream.Position = 0;
                var bytes = new byte[size];
                var total = 0;
                int read;
                while (total < size && (read = stream.Read(bytes, total, (int)size - total)) > 0) total += read;
                return total == size ? bytes : null;
            }
        }

        private static long GetPngSize(Stream stream)
        {
            var header = new byte[8];
            if (stream.Read(header, 0, 8) != 8) return 0;
            for (var i = 0; i < 8; i++)
                if (header[i] != PngSignature[i]) return 0;

            var chunk = new byte[8];
            while (stream.Read(chunk, 0, 8) == 8)
            {
                var length = (chunk[0] << 24) | (chunk[1] << 16) | (chunk[2] << 8) | chunk[3];
                // Data and CRC
                stream.Position += (uint)length + 4L;
                if (chunk[4] == 'I' && chunk[5] == 'E' && chunk[6] == 'N' && chunk[7] == 'D')
                    return stream.Position <= stream.Length ? stream.Position : 0;
            }
            return 0;
        }

        private static AsyncOperation SkipUnload()
        {
            return null;
        }

        private static void SkipCollect()
        {
        }

        [HarmonyTranspiler]
        [HarmonyPatch(typeof(SceneLoadScene), "SetPage")]
        internal static IEnumerable<CodeInstruction> SetPageTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var load = AccessTools.Method(typeof(PngAssist), nameof(PngAssist.LoadTexture), new[] { typeof(string) });
            var unload = AccessTools.Method(typeof(Resources), nameof(Resources.UnloadUnusedAssets));
            var collect = AccessTools.Method(typeof(GC), nameof(GC.Collect), Type.EmptyTypes);

            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call && instruction.operand is MethodInfo method)
                {
                    if (method == load) instruction.operand = AccessTools.Method(typeof(SceneThumbnails), nameof(Load));
                    else if (method == unload) instruction.operand = AccessTools.Method(typeof(SceneThumbnails), nameof(SkipUnload));
                    else if (method == collect) instruction.operand = AccessTools.Method(typeof(SceneThumbnails), nameof(SkipCollect));
                }
                yield return instruction;
            }
        }
    }
}
