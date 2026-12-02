using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// Picks a random card from the selected BrowserFolders folder and all of its subfolders.
    /// The game lists only show one folder at a time, so when the pick is in another folder the
    /// BrowserFolders selection is switched to it, same as the user clicking that folder.
    /// </summary>
    internal static class SubfolderPicker
    {
        private const int MaxTries = 30;
        private const int MaxHistory = 100;

        // Files picked by Random per list, the last one is the card Random put on screen
        private static readonly Dictionary<string, List<string>> _history = new Dictionary<string, List<string>>();

        /// <summary>Random state of one BrowserFolders tree, the character and scene lists each have their own.</summary>
        private class TreeState
        {
            public string ScopeRoot;
            public string LastPickedFolder;
            // Tree nodes that were only expanded because Random jumped to a folder inside them
            public readonly List<string> AutoExpanded = new List<string>();
        }

        private static readonly Dictionary<object, TreeState> _states = new Dictionary<object, TreeState>();

        // Scan results per scope root, dropped whenever BrowserFolders refreshes so both stay in sync
        private static readonly Dictionary<string, List<string>> _fileCache = new Dictionary<string, List<string>>();

        internal static void InvalidateCache()
        {
            lock (_fileCache) _fileCache.Clear();
        }

        private static List<string> GetFiles(string root)
        {
            lock (_fileCache)
            {
                if (!_fileCache.TryGetValue(root, out var files))
                    _fileCache[root] = files = Directory.GetFiles(root, "*.png", SearchOption.AllDirectories).ToList();
                return files;
            }
        }

        /// <summary>
        /// Folder the next Random press picks from: the folder selected in BrowserFolders, or while the user keeps
        /// pressing Random the one they originally selected.
        /// </summary>
        public static string GetScopeRoot(object browser)
        {
            return GetState(browser)?.ScopeRoot;
        }

        /// <summary>
        /// State of the browser's tree. While the user keeps pressing Random the current folder is the last pick and the
        /// state carries on; once the user selects a folder themselves a new run starts from that folder, and the nodes
        /// the previous run opened are left as they are.
        /// </summary>
        private static TreeState GetState(object browser)
        {
            var tree = Traverse.Create(browser).Property("TreeView").GetValue();
            if (tree == null) return null;

            TreeState state;
            if (!_states.TryGetValue(tree, out state)) _states[tree] = state = new TreeState();

            var current = Normalize(Traverse.Create(tree).Property("CurrentFolder").GetValue<string>());
            if (current != state.LastPickedFolder)
            {
                state.ScopeRoot = current;
                state.LastPickedFolder = null;
                state.AutoExpanded.Clear();
            }
            else if (!Directory.Exists(state.ScopeRoot))
            {
                state.ScopeRoot = current;
            }
            return state;
        }

        /// <param name="browser">The BrowserFolders browser instance that owns the pressed button.</param>
        /// <param name="historyKey">Which list the pick belongs to, <see cref="Back"/> only goes through picks with the same key.</param>
        /// <param name="selectedFile">Card currently selected in the game list, never picked again.</param>
        /// <param name="tryShow">Selects the file in the (refreshed) game list, returns false if it is not in it.</param>
        /// <param name="accept">Optional filter, files it rejects are skipped without counting as a try.</param>
        public static void Pick(object browser, string historyKey, string selectedFile, Func<string, bool> tryShow, Func<string, bool> accept = null)
        {
            var state = GetState(browser);
            if (state == null) return;

            var folder = GetFolderProperty(browser);
            var startFolder = folder.GetValue<string>();

            var selected = string.IsNullOrEmpty(selectedFile) ? null : Normalize(selectedFile);
            // Copy so tried files can be dropped without touching the cache
            var candidates = GetFiles(state.ScopeRoot).ToList();

            var tries = 0;
            while (tries < MaxTries && candidates.Count > 0)
            {
                var i = UnityEngine.Random.Range(0, candidates.Count);
                var file = candidates[i];
                candidates.RemoveAt(i);

                if (selected != null && Normalize(file) == selected) continue;
                if (accept != null && !accept(file)) continue;
                tries++;

                var dir = Normalize(Path.GetDirectoryName(file));
                if (dir != Normalize(folder.GetValue<string>())) folder.SetValue(dir);

                // Not every png in a folder is a valid card, so the list may not contain it
                if (tryShow(file))
                {
                    Remember(historyKey, file);
                    Shown(browser, state, dir);
                    return;
                }
            }

            RestoreFolder(folder, startFolder);
        }

        /// <summary>Shows the pick before the current one again, dropping the current one from the history.</summary>
        public static void Back(object browser, string historyKey, Func<string, bool> tryShow)
        {
            List<string> picks;
            if (!_history.TryGetValue(historyKey, out picks)) return;

            var state = GetState(browser);
            if (state == null) return;

            var folder = GetFolderProperty(browser);
            var startFolder = folder.GetValue<string>();
            // The last entry is the card on screen, the first one has nothing before it
            while (picks.Count > 1)
            {
                picks.RemoveAt(picks.Count - 1);
                var file = picks[picks.Count - 1];
                if (!File.Exists(file)) continue;

                var dir = Normalize(Path.GetDirectoryName(file));
                if (dir != Normalize(folder.GetValue<string>())) folder.SetValue(dir);

                if (tryShow(file))
                {
                    Shown(browser, state, dir);
                    return;
                }
            }

            RestoreFolder(folder, startFolder);
        }

        /// <summary>
        /// Nothing could be shown: go back to the folder the press started in, so a failed try neither leaves another
        /// folder selected nor looks like a folder change by the user to the next press.
        /// </summary>
        private static void RestoreFolder(Traverse folder, string startFolder)
        {
            if (string.IsNullOrEmpty(startFolder)) return;
            if (Normalize(folder.GetValue<string>()) != Normalize(startFolder)) folder.SetValue(startFolder);
        }

        /// <summary>A card in <paramref name="dir"/> is on screen: moves the tree from the previous pick to it.</summary>
        private static void Shown(object browser, TreeState state, string dir)
        {
            state.LastPickedFolder = dir;
            CollapseAutoExpanded(browser, state);
            ExpandToFolder(browser, state, dir);
            ScrollTreeToFolder(browser);
        }

        private static void Remember(string historyKey, string file)
        {
            List<string> picks;
            if (!_history.TryGetValue(historyKey, out picks)) _history[historyKey] = picks = new List<string>();

            picks.Add(file);
            if (picks.Count > MaxHistory) picks.RemoveAt(0);
        }

        private static HashSet<string> GetOpenedNodes(object tree)
        {
            return tree == null ? null : Traverse.Create(tree).Field("_openedObjects").GetValue<HashSet<string>>();
        }

        /// <summary>
        /// Closes the nodes the previous pick of this run opened, so the tree goes back to how the user left it.
        /// The state's list is cleared when a new run starts, so nodes from an earlier run are never touched.
        /// </summary>
        private static void CollapseAutoExpanded(object browser, TreeState state)
        {
            var opened = GetOpenedNodes(Traverse.Create(browser).Property("TreeView").GetValue());
            if (opened != null)
                foreach (var node in state.AutoExpanded) opened.Remove(node);
            state.AutoExpanded.Clear();
        }

        /// <summary>
        /// Opens the tree down to the picked folder the same way BrowserFolders does when it draws,
        /// remembering which nodes were closed before so the next Random press can close them again.
        /// </summary>
        private static void ExpandToFolder(object browser, TreeState state, string dir)
        {
            var treeView = Traverse.Create(browser).Property("TreeView");
            var opened = GetOpenedNodes(treeView.GetValue());
            var root = treeView.Property("DefaultPath").GetValue<string>();
            if (opened == null || string.IsNullOrEmpty(root)) return;

            var node = TreeNodePath(dir);
            root = TreeNodePath(root);
            // Favorite / History / Most Used are outside the tree
            while (node.Length > root.Length && node.StartsWith(root) && opened.Add(node))
            {
                state.AutoExpanded.Add(node);
                node = TreeNodePath(Path.GetDirectoryName(node.TrimEnd('/')));
            }
        }

        /// <summary>Same format as BrowserFolders' FolderTreeView.NormalizePath, used as the tree node keys.</summary>
        internal static string TreeNodePath(string path)
        {
            return Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/').ToLower() + "/";
        }

        /// <summary>The tree expands to the current folder on its own, this also scrolls it into view.</summary>
        private static void ScrollTreeToFolder(object browser)
        {
            var treeView = Traverse.Create(browser).Property("TreeView");
            var tree = treeView.GetValue();
            var current = treeView.Property("CurrentFolder").GetValue<string>();
            var root = treeView.Property("DefaultPath").GetValue<string>();
            // Favorite / History / Most Used are drawn as separate rows, there is no tree node to scroll to
            if (tree == null || string.IsNullOrEmpty(current) || string.IsNullOrEmpty(root) || !Normalize(current).StartsWith(Normalize(root))) return;

            Traverse.Create(tree).Method("ScrollListToSelected").GetValue();
        }

        private static Traverse GetFolderProperty(object browser)
        {
            return Traverse.Create(Traverse.Create(browser).Property("TreeView").GetValue()).Property("CurrentFolder");
        }

        internal static string Normalize(string path)
        {
            return Path.GetFullPath(path).Replace('/', '\\').TrimEnd('\\').ToLowerInvariant();
        }
    }
}
