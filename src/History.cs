using System;
using System.IO;
using System.Linq;
using BepInEx;

namespace StudioQoL
{
    /// <summary>
    /// A "History" entry next to Favorite in the BrowserFolders tree. It is a real folder under UserData/History that
    /// holds copies of the cards that were loaded / imported / changed, stamped with the time of use so the newest
    /// is first when the list is sorted by date. Only the most recent cards are kept.
    /// </summary>
    internal static class History
    {
        internal const string FolderName = "History";

        internal static string GetFolder(string kind)
        {
            return Path.Combine(Path.Combine(Path.Combine(Paths.GameRootPath, "UserData"), FolderName), kind);
        }

        /// <summary>Copies the card to the History folder (or moves it to the top if it is already there).</summary>
        internal static void Record(string kind, string file)
        {
            try
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;

                // Used from a Favorite / History / Most Used copy: bring it up to date before the game loads it,
                // and record the card it came from
                CardLinks.Sync(file);
                file = CardLinks.Resolve(file);

                var folder = GetFolder(kind);
                Directory.CreateDirectory(folder);

                var target = Path.Combine(folder, Path.GetFileName(file));
                if (SubfolderPicker.Normalize(target) != SubfolderPicker.Normalize(file))
                {
                    CardLinks.MakeWritable(target);
                    File.Copy(file, target, true);
                    CardLinks.MakeWritable(target);
                    CardLinks.Set(target, file);
                }
                File.SetLastWriteTime(target, DateTime.Now);

                Trim(folder);
                SubfolderPicker.InvalidateCache();
                SceneScan.Cancel();
            }
            catch (Exception ex)
            {
                StudioQoLPlugin.Logger.LogError(ex);
            }

            MostUsed.Record(kind, CardLinks.Resolve(file));
        }

        private static void Trim(string folder)
        {
            var max = StudioQoLPlugin.HistoryLimit.Value;
            if (max <= 0) return;

            var old = new DirectoryInfo(folder).GetFiles("*.png")
                .OrderByDescending(x => x.LastWriteTime)
                .Skip(max)
                .ToList();
            foreach (var file in old)
            {
                CardLinks.MakeWritable(file.FullName);
                file.Delete();
            }
            CardLinks.Remove(old.Select(x => x.FullName));
        }
    }
}
