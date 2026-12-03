using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;

namespace StudioQoL
{
    /// <summary>
    /// Remembers which original card each copy in Favorite / History / Most Used came from, so the copies act as
    /// pointers: whenever the original is changed the copy is overwritten with it before the game lists or loads it.
    /// The copy keeps its own write time, History and Most Used use it for their order.
    /// </summary>
    internal static class CardLinks
    {
        private class Link
        {
            public string Copy;
            public string Original;
            public long Length;
            public long WriteTicks;
        }

        // Normalized copy path -> link
        private static readonly Dictionary<string, Link> _links = new Dictionary<string, Link>();
        private static bool _loaded;

        private static string CacheFile
        {
            get { return Path.Combine(Paths.CachePath, "KK_StudioQoL.links.tsv"); }
        }

        /// <summary>
        /// Clears the read-only flag, which File.Copy carries over from the original card and which makes deleting or
        /// overwriting the copy fail.
        /// </summary>
        internal static void MakeWritable(string file)
        {
            if (!File.Exists(file)) return;
            var attributes = File.GetAttributes(file);
            if ((attributes & FileAttributes.ReadOnly) != 0) File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
        }

        /// <summary>The original card when <paramref name="file"/> is a linked copy, otherwise the file itself.</summary>
        internal static string Resolve(string file)
        {
            if (string.IsNullOrEmpty(file)) return file;

            Load();
            return _links.TryGetValue(SubfolderPicker.Normalize(file), out var link) && File.Exists(link.Original) ? link.Original : file;
        }

        /// <summary>The original card of a linked copy, null when there is no link or the original is gone.</summary>
        internal static string GetOriginal(string copy)
        {
            if (string.IsNullOrEmpty(copy)) return null;

            Load();
            return _links.TryGetValue(SubfolderPicker.Normalize(copy), out var link) && File.Exists(link.Original) ? link.Original : null;
        }

        /// <summary>Records that <paramref name="copy"/> was just copied from <paramref name="original"/>.</summary>
        internal static void Set(string copy, string original)
        {
            Load();
            var info = new FileInfo(original);
            _links[SubfolderPicker.Normalize(copy)] = new Link { Copy = copy, Original = original, Length = info.Length, WriteTicks = info.LastWriteTimeUtc.Ticks };
            Save();
        }

        internal static void Remove(string copy)
        {
            Remove(new[] { copy });
        }

        /// <summary>Forgets several copies at once, saving the table only once.</summary>
        internal static void Remove(IEnumerable<string> copies)
        {
            Load();
            var removed = false;
            foreach (var copy in copies)
                removed |= _links.Remove(SubfolderPicker.Normalize(copy));
            if (removed) Save();
        }

        /// <summary>Updates every copy whose original changed since it was copied.</summary>
        internal static void SyncAll()
        {
            Load();
            var changed = false;
            foreach (var link in _links.Values.ToList())
                changed |= Sync(link);
            if (changed)
            {
                Save();
                SubfolderPicker.InvalidateCache();
                SceneScan.Cancel();
            }
        }

        /// <summary>Updates one copy if its original changed, e.g. right before the game loads it.</summary>
        internal static void Sync(string copy)
        {
            if (string.IsNullOrEmpty(copy)) return;

            Load();
            if (_links.TryGetValue(SubfolderPicker.Normalize(copy), out var link) && Sync(link)) Save();
        }

        private static bool Sync(Link link)
        {
            try
            {
                // A deleted or moved original leaves the copy as it was; a missing copy may still be restored (Favorite star)
                if (!File.Exists(link.Copy) || !File.Exists(link.Original)) return false;

                var info = new FileInfo(link.Original);
                if (info.Length == link.Length && info.LastWriteTimeUtc.Ticks == link.WriteTicks) return false;

                var time = File.GetLastWriteTime(link.Copy);
                MakeWritable(link.Copy);
                File.Copy(link.Original, link.Copy, true);
                MakeWritable(link.Copy);
                File.SetLastWriteTime(link.Copy, time);
                SceneDurations.Forget(link.Copy);

                link.Length = info.Length;
                link.WriteTicks = info.LastWriteTimeUtc.Ticks;
                return true;
            }
            catch (Exception ex)
            {
                StudioQoLPlugin.Logger.LogWarning($"Failed to update {link.Copy} from {link.Original}: {ex.Message}");
                return false;
            }
        }

        private static void Load()
        {
            if (_loaded) return;
            _loaded = true;

            if (!File.Exists(CacheFile)) return;
            var pruned = false;
            foreach (var line in File.ReadAllLines(CacheFile))
            {
                var parts = line.Split('\t');
                if (parts.Length != 4 || !long.TryParse(parts[2], out var length) || !long.TryParse(parts[3], out var ticks)) continue;

                // Copies deleted outside the plugin, e.g. with the scene list's Delete button
                if (!File.Exists(parts[0]))
                {
                    pruned = true;
                    continue;
                }
                _links[SubfolderPicker.Normalize(parts[0])] = new Link { Copy = parts[0], Original = parts[1], Length = length, WriteTicks = ticks };
            }
            if (pruned) Save();
        }

        private static void Save()
        {
            try
            {
                var lines = _links.Values.Select(x => x.Copy + "\t" + x.Original + "\t" + x.Length + "\t" + x.WriteTicks);
                Directory.CreateDirectory(Path.GetDirectoryName(CacheFile));
                File.WriteAllLines(CacheFile, lines.ToArray());
            }
            catch (Exception ex)
            {
                StudioQoLPlugin.Logger.LogError(ex);
            }
        }
    }
}
