using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// Expand all / Collapse all buttons for the folder tree of the Studio character and scene lists.
    /// BrowserFolders keeps the open tree nodes in FolderTreeView._openedObjects, these buttons fill or clear it.
    /// </summary>
    internal static class FolderTreeButtons
    {
        /// <summary>
        /// Prefix on DrawBaseControlButtons, patched with a lower priority than the Random button so the row is drawn
        /// right below Random. Parameter name must match the original method's parameter.
        /// </summary>
        internal static void DrawButtonsPrefix(object instance)
        {
            switch (instance?.GetType().FullName)
            {
                case "BrowserFolders.Studio.StudioCharaFolders":
                case "BrowserFolders.Studio.SceneFolders":
                    break;
                default:
                    return;
            }

            GUILayout.BeginHorizontal();
            var expand = GUILayout.Button("Expand all");
            var collapse = GUILayout.Button("Collapse all");
            GUILayout.EndHorizontal();
            GUILayout.Space(1);
            if (!expand && !collapse) return;

            try
            {
                var tree = Traverse.Create(instance).Property("TreeView").GetValue();
                var opened = tree == null ? null : Traverse.Create(tree).Field("_openedObjects").GetValue<HashSet<string>>();
                if (opened == null) return;

                if (expand)
                    ExpandAll(Traverse.Create(tree).Property("DefaultPathTree").GetValue(), opened);
                else
                    // BrowserFolders opens the path to the current folder again on the next draw, the rest stays closed
                    opened.Clear();
            }
            catch (System.Exception ex)
            {
                StudioQoLPlugin.Logger.LogError(ex);
            }
        }

        /// <summary>Opens every node that has subfolders, the same nodes the user could open with their toggles.</summary>
        private static void ExpandAll(object root, HashSet<string> opened)
        {
            var stack = new Stack<object>();
            if (root != null) stack.Push(root);
            while (stack.Count > 0)
            {
                var node = Traverse.Create(stack.Pop());
                var subDirs = node.Property("SubDirs").GetValue<IList>();
                if (subDirs == null || subDirs.Count == 0) continue;

                opened.Add(node.Property("FullName").GetValue<string>());
                foreach (var sub in subDirs) stack.Push(sub);
            }
        }
    }
}
