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
    /// stalls a frame for a long time once a scene is loaded. Here thumbnails are kept in a small cache, freed when
    /// they drop out of it, the pages next to the current one are read in the background and decoded a few per frame,
    /// and the unload / collect calls are left out.
    /// </summary>
    internal static class SceneThumbnails
    {
        private const int ThumbnailsPerPage = 12;
        // Current page, the ones before and after it and a few pages of history
        private const int Capacity = ThumbnailsPerPage * 8;
        // Prefetched thumbnails decoded per frame, each is a small PNG
        private const int DecodesPerFrame = 3;

        private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        private class Entry
        {
            public string Key;
            public Texture2D Texture;
        }

        // Most recently used first
        private static readonly LinkedList<Entry> _lru = new LinkedList<Entry>();
        private static readonly Dictionary<string, LinkedListNode<Entry>> _cache = new Dictionary<string, LinkedListNode<Entry>>();

        // Files to read in the background, and what was read: key -> PNG bytes (null when the file is not a PNG)
        private static readonly object _lock = new object();
        private static readonly Queue<KeyValuePair<string, string>> _toRead = new Queue<KeyValuePair<string, string>>();
        private static readonly Dictionary<string, byte[]> _read = new Dictionary<string, byte[]>();
        private static readonly HashSet<string> _queued = new HashSet<string>();
        private static bool _reading;

        // Cache key: the same path holds another card once the file is overwritten
        private static string KeyOf(string path)
        {
            var info = new FileInfo(path);
            return SubfolderPicker.Normalize(path) + "|" + (info.Exists ? info.Length + "|" + info.LastWriteTimeUtc.Ticks : "-");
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

            byte[] bytes;
            lock (_lock)
            {
                if (_read.TryGetValue(key, out bytes)) _read.Remove(key);
            }
            return Add(key, bytes ?? ReadPng(path));
        }

        private static Texture2D Add(string key, byte[] bytes)
        {
            if (bytes == null) return null;

            var width = 0;
            var height = 0;
            var texture = PngAssist.ChangeTextureFromPngByte(bytes, ref width, ref height);
            if (texture == null) return null;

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
        /// Called after SetPage: frees thumbnails that dropped out of the cache, and starts reading the pages before
        /// and after this one so the next page change only has to show them.
        /// </summary>
        public static void AfterSetPage(SceneLoadScene scene, List<string> paths)
        {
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

        private static void AddPage(List<string> paths, int page, List<string> wanted)
        {
            if (page < 0) return;
            for (var i = page * ThumbnailsPerPage; i < (page + 1) * ThumbnailsPerPage && i < paths.Count; i++)
                wanted.Add(paths[i]);
        }

        /// <summary>
        /// Reads the cards' thumbnails in the background, they are decoded a few per frame afterwards. Replaces what
        /// was waiting to be read: only the latest pages matter.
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
                if (!_cache.ContainsKey(key)) items.Add(new KeyValuePair<string, string>(key, path));
            }

            lock (_lock)
            {
                if (!append)
                {
                    _toRead.Clear();
                    _queued.Clear();
                    // Read but not decoded yet and no longer wanted
                    var keep = new HashSet<string>();
                    foreach (var item in items) keep.Add(item.Key);
                    var stale = new List<string>();
                    foreach (var key in _read.Keys)
                        if (!keep.Contains(key)) stale.Add(key);
                    foreach (var key in stale) _read.Remove(key);
                }

                foreach (var item in items)
                {
                    if (_read.ContainsKey(item.Key) || !_queued.Add(item.Key)) continue;
                    _toRead.Enqueue(item);
                }

                if (_reading || _toRead.Count == 0) return;
                _reading = true;
            }
            ThreadPool.QueueUserWorkItem(_ => ReadQueued());
        }

        private static void ReadQueued()
        {
            while (true)
            {
                KeyValuePair<string, string> item;
                lock (_lock)
                {
                    if (_toRead.Count == 0)
                    {
                        _reading = false;
                        return;
                    }
                    item = _toRead.Dequeue();
                }

                byte[] bytes = null;
                try
                {
                    bytes = ReadPng(item.Value);
                }
                catch (Exception)
                {
                    // Decoded normally if the page is shown, which logs the problem
                }

                lock (_lock)
                {
                    if (_queued.Remove(item.Key) && bytes != null) _read[item.Key] = bytes;
                }
            }
        }

        // First (or last) page of a neighbouring folder, listed in the background
        // Both neighbours are listed when a folder has a single page, so keep every result until it is taken
        private static readonly List<List<string>> _folderPages = new List<List<string>>();

        /// <summary>
        /// Finds the first of <paramref name="folders"/> that has cards, in the background, lists it the way the game
        /// sorts it (newest first) and prefetches its first page, or its last one when <paramref name="lastPage"/> is
        /// set, for the wheel moving into it.
        /// </summary>
        public static void PrefetchFolder(List<string> folders, bool lastPage)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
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
                        if (cards.Length == 0) continue;

                        var files = new List<KeyValuePair<DateTime, string>>();
                        foreach (var file in cards)
                            files.Add(new KeyValuePair<DateTime, string>(File.GetLastWriteTime(file), file));
                        files.Sort((a, b) => b.Key.CompareTo(a.Key));

                        var start = lastPage ? (files.Count - 1) / ThumbnailsPerPage * ThumbnailsPerPage : 0;
                        var page = new List<string>();
                        for (var i = start; i < files.Count && i < start + ThumbnailsPerPage; i++) page.Add(files[i].Value);
                        lock (_lock) _folderPages.Add(page);
                        return;
                    }
                }
                catch (Exception)
                {
                    // Only a prefetch
                }
            });
        }

        /// <summary>Called every frame: decodes a few thumbnails read in the background.</summary>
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

            for (var i = 0; i < DecodesPerFrame; i++)
            {
                string key;
                byte[] bytes;
                lock (_lock)
                {
                    if (_read.Count == 0) return;
                    var e = _read.GetEnumerator();
                    e.MoveNext();
                    key = e.Current.Key;
                    bytes = e.Current.Value;
                    _read.Remove(key);
                }
                if (!_cache.ContainsKey(key)) Add(key, bytes);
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
