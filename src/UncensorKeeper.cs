using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Studio;
using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// When a replaced character comes with another Uncensor Selector choice (body, penis, balls) than the character
    /// originally in its place in the scene, asks whether to use the original's. Asked only once per scene, whatever the
    /// answer. Once confirmed, later replacements get the original choice without asking, until another scene is loaded.
    /// </summary>
    internal static class UncensorKeeper
    {
        // KKAPI and Uncensor Selector read the new card's choice a frame or so after the change
        private const int FramesAfterChange = 10;

        private class Choice
        {
            // What is actually used: a card without a choice gets a default or random one from Uncensor Selector
            public string Body;
            public string Penis;
            public string Balls;
            public bool DisplayPenis;
            public bool DisplayBalls;
        }

        // Of each replaced character as the scene had it, before its first replacement
        private static readonly Dictionary<OCIChar, Choice> Originals = new Dictionary<OCIChar, Choice>();
        // Changed characters waiting to be compared, with the frame to do it in
        private static readonly Dictionary<OCIChar, int> Changed = new Dictionary<OCIChar, int>();
        // Characters the open question is about
        private static readonly HashSet<OCIChar> Asking = new HashSet<OCIChar>();

        private static readonly SidePrompt Prompt = new SidePrompt(
            "Uncensor differs from the original\ncharacter's. Use the original's? Later\nchanges follow until the next scene.",
            "Use original", Confirm, () => Asking.Clear());

        private static bool _confirmed;
        private static bool _asked;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(OCIChar), "ChangeChara")]
        internal static void ChangeCharaPrefix(OCIChar __instance)
        {
            // An exception thrown from a prefix would stop the game's own change
            try
            {
                if (Originals.ContainsKey(__instance)) return;
                var controller = GetController(__instance);
                if (controller != null) Originals[__instance] = Read(controller);
            }
            catch (System.Exception ex)
            {
                StudioQoLPlugin.Logger.LogError(ex);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(OCIChar), "ChangeChara")]
        internal static void ChangeCharaPostfix(OCIChar __instance)
        {
            if (Originals.ContainsKey(__instance))
                Changed[__instance] = Time.frameCount + FramesAfterChange;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Studio.Studio), "InitScene")]
        internal static void InitScenePrefix()
        {
            Originals.Clear();
            Changed.Clear();
            Asking.Clear();
            _confirmed = false;
            _asked = false;
            Prompt.Hide();
        }

        public static void Update()
        {
            if (Changed.Count == 0) return;

            foreach (var chara in Changed.Where(x => Time.frameCount >= x.Value).Select(x => x.Key).ToList())
            {
                Changed.Remove(chara);
                if (chara.charInfo != null) Compare(chara);
            }
        }

        private static void Compare(OCIChar chara)
        {
            var controller = GetController(chara);
            if (controller == null || !Differs(chara, Originals[chara], Read(controller))) return;

            if (_confirmed)
            {
                Restore(chara);
            }
            else if (Prompt.IsOpen)
            {
                Asking.Add(chara);
            }
            else if (!_asked && StudioQoLPlugin.UncensorPromptEnabled.Value)
            {
                _asked = true;
                Asking.Add(chara);
                Prompt.Show();
            }
        }

        private static void Confirm()
        {
            _confirmed = true;
            foreach (var chara in Asking)
                if (chara.charInfo != null) Restore(chara);
            Asking.Clear();
        }

        private static bool Differs(OCIChar chara, Choice original, Choice current)
        {
            if (original.Body != current.Body) return true;

            // A woman's penis and balls only matter while shown, otherwise the random default of each card would differ
            if (chara.oiCharInfo.sex != 0 && !chara.oiCharInfo.visibleSon) return false;
            return original.Penis != current.Penis
                   || (original.DisplayBalls ? original.Balls : null) != (current.DisplayBalls ? current.Balls : null);
        }

        private static void Restore(OCIChar chara)
        {
            var controller = GetController(chara);
            if (controller == null) return;

            var original = Originals[chara];
            var traverse = Traverse.Create(controller);
            traverse.Property("BodyGUID").SetValue(original.Body);
            traverse.Property("PenisGUID").SetValue(original.Penis);
            traverse.Property("BallsGUID").SetValue(original.Balls);
            traverse.Property("DisplayPenis").SetValue(original.DisplayPenis);
            traverse.Property("DisplayBalls").SetValue(original.DisplayBalls);
            traverse.Method("UpdateUncensor").GetValue();
            StudioQoLPlugin.Logger.LogMessage("Gave " + chara.charInfo.chaFile.parameter.fullname + " the original uncensor");
        }

        // Uncensor Selector is optional, found by name so nothing has to reference it
        private static Component GetController(OCIChar chara)
        {
            return chara.charInfo.GetComponents<MonoBehaviour>().FirstOrDefault(x => x != null && x.GetType().Name == "UncensorSelectorController");
        }

        private static Choice Read(Component controller)
        {
            var traverse = Traverse.Create(controller);
            return new Choice
            {
                Body = GetGuid(traverse, "BodyData", "BodyGUID"),
                Penis = GetGuid(traverse, "PenisData", "PenisGUID"),
                Balls = GetGuid(traverse, "BallsData", "BallsGUID"),
                DisplayPenis = traverse.Property("DisplayPenis").GetValue<bool>(),
                DisplayBalls = traverse.Property("DisplayBalls").GetValue<bool>(),
            };
        }

        private static string GetGuid(Traverse controller, string data, string guid)
        {
            var value = controller.Property(data).GetValue();
            return value == null ? null : Traverse.Create(value).Field(guid).GetValue<string>();
        }
    }
}
