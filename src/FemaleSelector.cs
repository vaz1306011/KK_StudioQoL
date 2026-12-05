using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.UI;

namespace StudioQoL
{
    /// <summary>
    /// Selects the female characters in the scene, grouped by name: every character sharing a name is selected together,
    /// and pressing the hotkey again moves on to the next name.
    /// </summary>
    internal static class FemaleSelector
    {
        private const int ScrollDelayFrames = 2;

        private static TreeNodeObject scrollTarget;
        private static int scrollDelay;
        private static int waitedFrames;
        private static int stableFrames;
        private static Vector3 lastLayoutKey;
        private const int MaxWaitFrames = 30;

        public static void SelectNext()
        {
            if (StudioQoLPlugin.IsTyping()) return;

            var studio = Singleton<Studio.Studio>.Instance;
            if (studio == null) return;

            var tree = studio.treeNodeCtrl;
            var roots = Traverse.Create(tree).Field("m_TreeNodeObject").GetValue<List<TreeNodeObject>>();

            // In workspace order, so the groups and the characters in each group go from top to bottom
            var groups = InDisplayOrder(roots)
                .Select(x => studio.dicInfo.TryGetValue(x, out var info) ? info as OCIChar : null)
                .Where(x => x != null && x.sex == 1)
                .GroupBy(x => GetName(x))
                .Select(g => g.ToList())
                .ToList();
            if (groups.Count == 0) return;

            var current = new HashSet<TreeNodeObject>(tree.selectNodes);

            // Continue after the group that is currently selected, otherwise start from the topmost
            var index = groups.FindIndex(g => g.Count == current.Count && g.All(x => current.Contains(x.treeNodeObject)));
            var next = groups[(index + 1) % groups.Count];

            // _deselect: false, or selecting the only selected node again would deselect it
            tree.SelectSingle(next[0].treeNodeObject, false);
            var add = Traverse.Create(tree).Method("AddSelectNode", new[] { typeof(TreeNodeObject), typeof(bool) });
            foreach (var chara in next.Skip(1))
                add.GetValue(chara.treeNodeObject, true);
            SelectionFlash.Show(next);

            // A character inside a folder or another object is hidden while its parent is collapsed
            var node = next[0].treeNodeObject;
            for (var p = node.parent; p != null; p = p.parent)
                p.treeState = TreeNodeObject.TreeState.Open;

            // The list needs a moment to lay out the newly opened nodes before their position is known
            scrollTarget = node;
            scrollDelay = ScrollDelayFrames;
            waitedFrames = 0;
            stableFrames = 0;
            lastLayoutKey = Vector3.zero;
        }

        /// <summary>Called every frame, scrolls the workspace to the selected character once the layout has settled.</summary>
        public static void Update()
        {
            if (scrollTarget == null) return;

            var node = scrollTarget;
            var scrollRect = node != null
                ? Traverse.Create(Singleton<Studio.Studio>.Instance.treeNodeCtrl).Field("scrollRect").GetValue<ScrollRect>()
                : null;
            if (node == null || scrollRect == null || scrollRect.content == null)
            {
                scrollTarget = null;
                return;
            }

            // Opening many nodes can take several frames to lay out, wait until the node's position and the content size stop changing
            var content = scrollRect.content;
            var layoutKey = new Vector3(node.rectNode.anchoredPosition.y, content.rect.height, node.gameObject.activeInHierarchy ? 1f : 0f);
            if (scrollDelay > 0) scrollDelay--;
            if (layoutKey != lastLayoutKey && ++waitedFrames < MaxWaitFrames)
            {
                lastLayoutKey = layoutKey;
                stableFrames = 0;
                return;
            }
            lastLayoutKey = layoutKey;
            if (scrollDelay > 0 || (++stableFrames < 2 && waitedFrames < MaxWaitFrames)) return;

            scrollTarget = null;
            if (!node.gameObject.activeInHierarchy) return;

            var viewport = scrollRect.viewport ?? scrollRect.GetComponent<RectTransform>();
            Canvas.ForceUpdateCanvases();

            var scrollable = content.rect.height - viewport.rect.height;
            if (scrollable <= 0f) return;

            // Where the node's center sits in the content, as the normalized position that puts it in the middle of the viewport
            var nodeY = RectTransformUtility.CalculateRelativeRectTransformBounds(content, node.rectNode).center.y;
            scrollRect.verticalNormalizedPosition = Mathf.Clamp01((nodeY - content.rect.yMin - viewport.rect.height / 2f) / scrollable);
        }

        // Depth first, the same order TreeNodeCtrl lays the nodes out in, including those inside collapsed parents
        private static IEnumerable<TreeNodeObject> InDisplayOrder(IEnumerable<TreeNodeObject> nodes)
        {
            foreach (var node in nodes)
            {
                yield return node;
                foreach (var child in InDisplayOrder(node.child))
                    yield return child;
            }
        }

        // Characters without a name each count as their own group
        private static string GetName(OCIChar chara)
        {
            var name = chara.charInfo.chaFile.parameter.fullname.Trim();
            return name.Length > 0 ? name : "\0" + chara.oiCharInfo.dicKey;
        }
    }
}
