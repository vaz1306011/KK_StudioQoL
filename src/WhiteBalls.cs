using System.Collections.Generic;
using HarmonyLib;
using Studio;
using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// The studio shows a scene item it has no data for (its mod isn't installed) as a white ball. After a scene with such
    /// items loads, asks whether to hide them. Only the balls themselves are hidden, not what is parented under them,
    /// and nothing is saved: loading the scene again shows them.
    /// </summary>
    internal static class WhiteBalls
    {
        // Scene loading adds the items over several frames, the question waits until no more come
        private const int FramesAfterLast = 10;

        private static readonly List<OCIItem> Found = new List<OCIItem>();
        private static int _askFrame = -1;

        private static readonly SidePrompt Prompt = new SidePrompt(
            "Items from mods that aren't installed\nare shown as white balls. Hide them?",
            "Hide", Hide, () => Found.Clear());

        [HarmonyPostfix]
        [HarmonyPatch(typeof(AddObjectItem), nameof(AddObjectItem.Load), typeof(OIItemInfo), typeof(ObjectCtrlInfo), typeof(TreeNodeObject), typeof(bool), typeof(int))]
        internal static void LoadPostfix(OIItemInfo _info, OCIItem __result)
        {
            try
            {
                if (__result == null || Exists(_info)) return;
                Found.Add(__result);
                _askFrame = Time.frameCount + FramesAfterLast;
            }
            catch (System.Exception ex)
            {
                StudioQoLPlugin.Logger.LogError(ex);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Studio.Studio), "InitScene")]
        internal static void InitScenePrefix()
        {
            Found.Clear();
            _askFrame = -1;
            Prompt.Hide();
        }

        public static void Update()
        {
            if (_askFrame < 0 || Time.frameCount < _askFrame) return;
            _askFrame = -1;

            if (!StudioQoLPlugin.WhiteBallPromptEnabled.Value)
            {
                Found.Clear();
                return;
            }

            StudioQoLPlugin.Logger.LogInfo(Found.Count + " scene item(s) without their mod are shown as white balls");
            if (!Prompt.IsOpen) Prompt.Show();
        }

        private static bool Exists(OIItemInfo info)
        {
            return Singleton<Info>.Instance.dicItemLoadInfo.TryGetValue(info.group, out var categories)
                   && categories.TryGetValue(info.category, out var items)
                   && items.ContainsKey(info.no);
        }

        private static void Hide()
        {
            var count = 0;
            foreach (var item in Found)
            {
                // Deleted since, its ball went with it
                if (item.objectItem == null) continue;
                foreach (var renderer in item.arrayRender)
                    if (renderer != null) renderer.enabled = false;
                // The item's visibility switch turns on what is listed here, the ball stays hidden
                item.arrayRender = new Renderer[0];
                count++;
            }

            Found.Clear();
            StudioQoLPlugin.Logger.LogMessage("Hid " + count + " white ball(s)");
        }
    }
}
