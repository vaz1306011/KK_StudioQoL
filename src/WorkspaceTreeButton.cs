using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StudioQoL
{
    /// <summary>
    /// Expand all / Collapse all button above the Studio workspace tree, opens or closes every node of the object list at once.
    /// Made from a copy of the workspace's own tree node, so it looks like a row of the list: clicking the name or the arrow
    /// switches between the two.
    /// </summary>
    internal static class WorkspaceTreeButton
    {
        private const string ExpandText = "Expand all";
        private const string CollapseText = "Collapse all";

        internal static void Init()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // Build index 1 is the Studio scene, loaded once after the title
            if (mode != LoadSceneMode.Single || scene.buildIndex != 1) return;

            try
            {
                Create();
            }
            catch (System.Exception ex)
            {
                StudioQoLPlugin.Logger.LogError(ex);
            }
        }

        private static void Create()
        {
            var treeCtrl = Singleton<TreeNodeCtrl>.Instance;
            var workspace = Singleton<WorkspaceCtrl>.Instance;
            if (treeCtrl == null || workspace == null) return;

            var template = Traverse.Create(treeCtrl).Field("m_ObjectNode").GetValue<GameObject>();
            var folderButton = Traverse.Create(workspace).Field("buttonFolder").GetValue<Button>();
            if (template == null || folderButton == null) return;

            var go = Object.Instantiate(template);
            go.name = "StudioQoL Expand all";
            go.SetActive(true);
            // Next to the workspace's folder / delete buttons, above the list
            go.transform.SetParent(folderButton.transform.parent, false);
            go.transform.localPosition = new Vector3(-350f, -30f, 0f);

            var node = go.GetComponent<TreeNodeObject>();
            if (node == null)
            {
                Object.Destroy(go);
                return;
            }

            node.textName = ExpandText;
            // Closed: the arrow points right, the next click expands
            node.treeState = TreeNodeObject.TreeState.Close;
            node.enableVisible = false;
            node.visible = true;
            node.baseColor = new Color(0f, 0f, 0f, 0f);
            node.colorSelect = node.baseColor;
            node.imageState.color = new Color(0.2f, 0.2f, 0.2f, 1f);
            // The arrow only shows for nodes with children, the copy has none
            StudioQoLPlugin.Instance.StartCoroutine(ShowStateNextFrame(node));

            node.buttonSelect.gameObject.SetActive(true);
            node.buttonSelect.onClick.RemoveAllListeners();
            node.buttonSelect.onClick.AddListener(() =>
            {
                node.treeState = node.treeState == TreeNodeObject.TreeState.Open
                    ? TreeNodeObject.TreeState.Close
                    : TreeNodeObject.TreeState.Open;
                Apply(node);
            });
            // The node's own listener has already switched treeState
            node.buttonState.onClick.AddListener(() => Apply(node));
        }

        private static IEnumerator ShowStateNextFrame(TreeNodeObject node)
        {
            yield return null;
            if (node != null) node.buttonState.gameObject.SetActive(true);
        }

        private static void Apply(TreeNodeObject button)
        {
            try
            {
                // Setting the node's state may hide it, it has no parent to keep it shown
                button.gameObject.SetActive(true);
                var state = button.treeState;
                button.textName = state == TreeNodeObject.TreeState.Open ? CollapseText : ExpandText;

                var roots = Traverse.Create(Singleton<TreeNodeCtrl>.Instance).Field("m_TreeNodeObject").GetValue<List<TreeNodeObject>>();
                if (roots == null) return;
                foreach (var root in roots)
                    SetStateRecursive(root, state);
            }
            catch (System.Exception ex)
            {
                StudioQoLPlugin.Logger.LogError(ex);
            }
        }

        private static void SetStateRecursive(TreeNodeObject node, TreeNodeObject.TreeState state)
        {
            node.SetTreeState(state);
            foreach (var child in node.child)
                SetStateRecursive(child, state);
        }
    }
}
