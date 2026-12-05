using HarmonyLib;
using Studio;
using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// While the hair collider block is off, asks whether to switch it on after a character is changed in a scene that has
    /// such a collider. Asked only once per scene, whatever the answer, and not at all once the hotkey was used in the scene.
    /// While the block is on, a change just keeps it on.
    /// </summary>
    internal static class ColliderPrompt
    {
        private static readonly SidePrompt Prompt = new SidePrompt(
            "Hair collider (j694) found in the scene.\nBlock it from the hair? The hotkey\nswitches the block off again.",
            "Block", HairColliders.Block);

        private static bool _ask;
        // The question was shown, or made pointless by the hotkey, in the current scene
        private static bool _asked;
        private static float _nextCheck;

        [HarmonyPostfix]
        [HarmonyPatch(typeof(OCIChar), "ChangeChara")]
        internal static void ChangeCharaPostfix()
        {
            if (HairColliders.Blocking) HairColliders.OnCharacterChanged();
            else if (!_asked && StudioQoLPlugin.ColliderPromptEnabled.Value) _ask = true;
        }

        // Loading a scene and resetting it both start here, importing into the current scene doesn't
        [HarmonyPrefix]
        [HarmonyPatch(typeof(Studio.Studio), "InitScene")]
        internal static void InitScenePrefix()
        {
            _ask = false;
            _asked = false;
            HairColliders.Reset();
            Prompt.Hide();
        }

        public static void Update()
        {
            if (_ask)
            {
                _ask = false;
                if (!HairColliders.Blocking && HairColliders.SceneHasColliders())
                {
                    _asked = true;
                    _nextCheck = Time.unscaledTime + 1f;
                    Prompt.Show();
                }
            }

            // The collider may be gone meanwhile, deleted by hand for example
            if (!Prompt.IsOpen || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            if (!HairColliders.SceneHasColliders()) Prompt.Hide();
        }

        /// <summary>Don't ask in the current scene any more, and close the question if it is open.</summary>
        public static void Skip()
        {
            _asked = true;
            _ask = false;
            Prompt.Hide();
        }
    }
}
