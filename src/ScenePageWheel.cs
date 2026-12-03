using System.Collections;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.UI;

namespace StudioQoL
{
    /// <summary>
    /// Changes the scene load list's page with the mouse wheel while the mouse is over the thumbnails. Scrolling on past
    /// the last page moves on to the next folder in the BrowserFolders tree, and past the first page to the previous one.
    /// </summary>
    internal static class ScenePageWheel
    {
        private const string SceneFoldersType = "BrowserFolders.Studio.SceneFolders";
        // Frames after a folder switch during which the page is put back if another plugin moves it
        private const int HoldFrames = 3;

        private static SceneLoadScene _scene;
        // Smallest wheel delta seen, taken as one notch, since how much one notch reports depends on the mouse
        private static float _notch;

        // Tree nodes that were only opened because the wheel moved into a folder inside them, closed again when the wheel
        // moves on. Once the user picks another folder themselves they are left open, the tree is theirs again
        private static readonly List<string> _autoExpanded = new List<string>();
        private static string _autoExpandedFor;

        private static SceneLoadScene _holdScene;
        private static int _holdPage;
        private static int _holdUntilFrame;

        /// <summary>Called after every SetPage, which also runs when the window opens.</summary>
        public static void Attach(SceneLoadScene scene)
        {
            _scene = scene;
        }

        /// <summary>Called every frame.</summary>
        public static void Update()
        {
            ForgetWhenLeft();

            var wheel = Input.mouseScrollDelta.y;
            if (wheel == 0f) return;

            var scene = _scene;
            if (scene == null) return;

            var traverse = Traverse.Create(scene);
            // The Load / Import / Delete panel is open, leave the page alone until it closes
            if (traverse.Field("canvasWork").GetValue<Canvas>()?.enabled ?? false) return;

            var thumbnails = traverse.Field("buttonThumbnail").GetValue<ThumbnailNode[]>();
            if (thumbnails == null || !IsMouseOver(thumbnails)) return;

            // A fast spin can report several notches in one frame, each of them is a page
            var amount = Mathf.Abs(wheel);
            if (_notch <= 0f || amount < _notch) _notch = amount;
            var notches = Mathf.Max(1, Mathf.RoundToInt(amount / _notch));

            var step = wheel < 0f ? 1 : -1;
            var pageNum = traverse.Field("pageNum").GetValue<int>();
            var page = SceneLoadScene.page + step * notches;
            if (page >= 0 && page < pageNum)
            {
                SetPage(traverse, page, false);
                return;
            }

            // Notches left over past the end of the folder only reach the end of it, the next notch changes folder
            var last = step > 0 ? pageNum - 1 : 0;
            if (pageNum > 0 && SceneLoadScene.page != last)
            {
                SetPage(traverse, last, false);
                return;
            }

            var watch = System.Diagnostics.Stopwatch.StartNew();
            SwitchFolder(scene, step);
            StudioQoLPlugin.Logger.LogDebug($"Wheel folder switch: {watch.Elapsed.TotalMilliseconds:0.0} ms");
        }

        /// <summary>
        /// Runs in LateUpdate: Studio Scene Navigation moves a rebuilt list to the page of the last loaded scene, and
        /// scrolls the page numbers to it, a frame after the folder switch. Its coroutine runs before LateUpdate, so
        /// putting the page back here means the wrong page is never drawn.
        /// </summary>
        public static void LateUpdate()
        {
            if (_holdScene == null) return;
            if (Time.frameCount > _holdUntilFrame)
            {
                _holdScene = null;
                return;
            }

            var traverse = Traverse.Create(_holdScene);
            if (SceneLoadScene.page != _holdPage) SetPage(traverse, _holdPage, true);
            else ShowPageButton(traverse, _holdPage, true);
        }

        /// <summary>
        /// Called before SetPage: right after a folder switch Studio Scene Navigation moves the list to the page of the
        /// last loaded scene, which LateUpdate then undoes. Showing the held page straight away saves loading the
        /// thumbnails of a page that is never seen.
        /// </summary>
        public static void KeepHeldPage(SceneLoadScene scene, ref int page)
        {
            if (_holdScene != null && _holdScene == scene && Time.frameCount <= _holdUntilFrame) page = _holdPage;
        }

        private static void SetPage(Traverse traverse, int page, bool center)
        {
            traverse.Method("SetPage", new[] { typeof(int) }, new object[] { page }).GetValue();
            ShowPageButton(traverse, page, center);
        }

        /// <summary>
        /// Selects the next (or previous) folder in the tree that has scenes in the list, on its first (or last) page.
        /// Folders are taken in the order the fully expanded tree shows them. Does nothing at the end of the tree or
        /// while a folder outside the tree (Favorite / History / Most Used) is selected.
        /// </summary>
        private static bool SwitchFolder(SceneLoadScene scene, int step)
        {
            var tree = GetTree();
            if (tree == null) return false;

            var treeView = Traverse.Create(tree);
            var folder = treeView.Property("CurrentFolder");
            var start = folder.GetValue<string>();

            var folders = new List<string>();
            CollectFolders(treeView.Property("DefaultPathTree").GetValue(), folders);
            var index = folders.FindIndex(x => SubfolderPicker.Normalize(x) == SubfolderPicker.Normalize(start ?? string.Empty));
            if (index < 0) return false;

            var traverse = Traverse.Create(scene);
            for (var i = index + step; i >= 0 && i < folders.Count; i += step)
            {
                // Skip folders with no cards without making the list load them
                if (!HasCards(folders[i])) continue;

                // BrowserFolders rebuilds the list right away when the folder changes, and shows the page that was
                // current; set it first so it does not load the thumbnails of a page that is left right after
                SceneLoadScene.page = step > 0 ? 0 : int.MaxValue;
                folder.SetValue(folders[i]);
                var pageNum = traverse.Field("pageNum").GetValue<int>();
                // Every card may be shorter than the list minimum
                if (pageNum <= 0) continue;

                Collapse(tree);
                ExpandTo(tree, folders[i]);

                var page = step > 0 ? 0 : pageNum - 1;
                SetPage(traverse, page, true);
                _holdScene = scene;
                _holdPage = page;
                _holdUntilFrame = Time.frameCount + HoldFrames;
                return true;
            }

            // Nothing further along, stay where the user was
            if (SubfolderPicker.Normalize(folder.GetValue<string>()) != SubfolderPicker.Normalize(start)) folder.SetValue(start);
            return false;
        }

        private static System.Type _sceneFolders;
        private static bool _sceneFoldersLooked;

        private static string _prefetchedFor;

        /// <summary>
        /// Called after every SetPage: on the first or last page of a folder, reads the page the wheel would move to in
        /// the folder before or after it, so moving into it does not wait for the disk.
        /// </summary>
        public static void PrefetchNeighbour(SceneLoadScene scene)
        {
            var pageNum = Traverse.Create(scene).Field("pageNum").GetValue<int>();
            var page = SceneLoadScene.page;
            var steps = new List<int>();
            if (page >= pageNum - 1) steps.Add(1);
            if (page <= 0) steps.Add(-1);
            if (steps.Count == 0)
            {
                _prefetchedFor = null;
                return;
            }

            var tree = GetTree();
            if (tree == null) return;
            var treeView = Traverse.Create(tree);
            var current = SubfolderPicker.Normalize(treeView.Property("CurrentFolder").GetValue<string>() ?? string.Empty);

            foreach (var step in steps)
            {
                var request = current + "|" + step;
                if (request == _prefetchedFor) continue;

                var folders = new List<string>();
                CollectFolders(treeView.Property("DefaultPathTree").GetValue(), folders);
                var index = folders.FindIndex(x => SubfolderPicker.Normalize(x) == current);
                if (index < 0) return;

                var candidates = new List<string>();
                for (var i = index + step; i >= 0 && i < folders.Count; i += step) candidates.Add(folders[i]);
                if (candidates.Count == 0) continue;

                _prefetchedFor = request;
                SceneThumbnails.PrefetchFolder(candidates, step < 0);
            }
        }

        private static object GetTree()
        {
            // Looked up once: TypeByName scans every type of every loaded assembly when the name has no assembly, and
            // this runs every frame while the wheel has folders opened
            if (!_sceneFoldersLooked)
            {
                _sceneFolders = AccessTools.TypeByName(SceneFoldersType);
                _sceneFoldersLooked = true;
            }
            return _sceneFolders == null ? null : Traverse.Create(_sceneFolders).Field("_folderTreeView").GetValue();
        }

        private static HashSet<string> GetOpenedNodes(object tree)
        {
            return Traverse.Create(tree).Field("_openedObjects").GetValue<HashSet<string>>();
        }

        /// <summary>The user selected another folder themselves: keeps the nodes the wheel opened as they are.</summary>
        private static void ForgetWhenLeft()
        {
            if (_autoExpandedFor == null) return;

            var tree = GetTree();
            if (tree == null) return;

            var current = Traverse.Create(tree).Property("CurrentFolder").GetValue<string>();
            if (SubfolderPicker.Normalize(current ?? string.Empty) == _autoExpandedFor) return;
            _autoExpanded.Clear();
            _autoExpandedFor = null;
        }

        /// <summary>
        /// Closes the nodes the wheel opened. BrowserFolders opens the nodes above the selected folder again when it
        /// draws, so the folder the wheel moves to next stays visible.
        /// </summary>
        private static void Collapse(object tree)
        {
            var opened = GetOpenedNodes(tree);
            if (opened != null)
                foreach (var node in _autoExpanded) opened.Remove(node);
            _autoExpanded.Clear();
            _autoExpandedFor = null;
        }

        /// <summary>Opens the tree down to <paramref name="folder"/> the way BrowserFolders does, remembering which nodes were closed.</summary>
        private static void ExpandTo(object tree, string folder)
        {
            var opened = GetOpenedNodes(tree);
            var root = Traverse.Create(tree).Property("DefaultPath").GetValue<string>();
            if (opened == null || string.IsNullOrEmpty(root)) return;

            _autoExpandedFor = SubfolderPicker.Normalize(folder);
            root = SubfolderPicker.TreeNodePath(root);
            var node = SubfolderPicker.TreeNodePath(folder);
            while (node.Length > root.Length && node.StartsWith(root))
            {
                if (opened.Add(node)) _autoExpanded.Add(node);
                node = SubfolderPicker.TreeNodePath(Path.GetDirectoryName(node.TrimEnd('/')));
            }
        }

        private static void CollectFolders(object node, List<string> folders)
        {
            if (node == null) return;
            var traverse = Traverse.Create(node);
            folders.Add(traverse.Property("FullName").GetValue<string>());
            var subDirs = traverse.Property("SubDirs").GetValue<IEnumerable>();
            if (subDirs == null) return;
            foreach (var sub in subDirs) CollectFolders(sub, folders);
        }

        private static bool HasCards(string folder)
        {
            try
            {
                return Directory.GetFiles(folder, "*.png").Length > 0;
            }
            catch (System.Exception)
            {
                return false;
            }
        }


        /// <summary>True when the mouse is inside the area covered by the thumbnails, gaps between them included.</summary>
        private static bool IsMouseOver(ThumbnailNode[] thumbnails)
        {
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            Camera camera = null;
            foreach (var thumbnail in thumbnails)
            {
                if (thumbnail == null) continue;

                var canvas = thumbnail.GetComponentInParent<Canvas>();
                camera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

                ((RectTransform)thumbnail.transform).GetWorldCorners(Corners);
                foreach (var corner in Corners)
                {
                    var point = RectTransformUtility.WorldToScreenPoint(camera, corner);
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
            }

            return Rect.MinMaxRect(min.x, min.y, max.x, max.y).Contains(Input.mousePosition);
        }

        /// <summary>
        /// Scrolls the page number list so the current page is visible. Normally it is only moved when the page is out of
        /// view, <paramref name="center"/> always centers it, undoing where another plugin scrolled the list to.
        /// </summary>
        private static void ShowPageButton(Traverse traverse, int page, bool center)
        {
            var pages = traverse.Field("dicPage").GetValue<Dictionary<int, StudioNode>>();
            if (pages == null || !pages.TryGetValue(page, out var node) || node == null) return;

            var scroll = node.GetComponentInParent<ScrollRect>();
            if (scroll == null || scroll.content == null) return;

            Canvas.ForceUpdateCanvases();
            var viewport = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
            var content = scroll.content;

            var view = LocalRect(content, viewport);
            var rect = LocalRect(content, (RectTransform)node.transform);
            if (!center && view.Contains(new Vector2(rect.center.x, rect.yMin)) && view.Contains(new Vector2(rect.center.x, rect.yMax))) return;

            if (scroll.vertical)
            {
                var scrollable = content.rect.height - viewport.rect.height;
                if (scrollable > 0f)
                    scroll.verticalNormalizedPosition = Mathf.Clamp01((rect.center.y - content.rect.yMin - viewport.rect.height / 2f) / scrollable);
            }
            else if (scroll.horizontal)
            {
                var scrollable = content.rect.width - viewport.rect.width;
                if (scrollable > 0f)
                    scroll.horizontalNormalizedPosition = Mathf.Clamp01((rect.center.x - content.rect.xMin - viewport.rect.width / 2f) / scrollable);
            }
        }

        private static readonly Vector3[] Corners = new Vector3[4];

        private static Rect LocalRect(RectTransform space, RectTransform target)
        {
            target.GetWorldCorners(Corners);
            var a = (Vector2)space.InverseTransformPoint(Corners[0]);
            var b = (Vector2)space.InverseTransformPoint(Corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }
    }
}
