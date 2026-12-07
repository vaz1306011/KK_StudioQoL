using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// One scale for the UI of the plugins. IMGUI (the windows of BrowserFolders, ConfigurationManager and most other plugins)
    /// is drawn in screen pixels, so it looks smaller the higher the resolution while the game's own UI keeps its size.
    /// Every IMGUI style is given a font size scaled with the screen height (times the UI scale setting); GUILayout sizes the
    /// windows' rows and buttons from the text. Fixed sizes that plugins set themselves don't follow, except the
    /// ConfigurationManager window width.
    /// </summary>
    internal static class UiScale
    {
        private const float ReferenceHeight = 1080f;
        private const float RescanInterval = 0.5f;
        private const string ConfigManagerGuid = "com.bepis.bepinex.configurationmanager";

        /// <summary>Scale of the plugins' UI: screen height relative to 1080p, times the UI scale setting.</summary>
        internal static float Factor
        {
            get { return StudioQoLPlugin.UiScalePercent.Value / 100f * Screen.height / ReferenceHeight; }
        }

        private class Original
        {
            public int FontSize;
            public int PaddingTop;
            public float OffsetY;
        }

        private class ReferenceComparer : IEqualityComparer<GUIStyle>
        {
            public bool Equals(GUIStyle x, GUIStyle y) => ReferenceEquals(x, y);
            public int GetHashCode(GUIStyle obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private static readonly Dictionary<GUIStyle, Original> _originals = new Dictionary<GUIStyle, Original>(new ReferenceComparer());
        // Original sizes of the default skin by style name, to recognise skins copied from it after it was scaled
        private static readonly Dictionary<string, Original> _defaultOriginals = new Dictionary<string, Original>();
        private static readonly Dictionary<Font, int> _baseSizes = new Dictionary<Font, int>();
        private static int _defaultFontBase;
        private static float _applied = 1f;
        private static float _nextScan;
        // Folder windows whose row heights were measured with the current scale
        private static readonly HashSet<object> _measured = new HashSet<object>();

        /// <summary>Called first in the plugin's OnGUI, where GUI.skin is the default skin.</summary>
        internal static void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var factor = Factor;
            var changed = !Mathf.Approximately(factor, _applied);
            if (!changed && Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + RescanInterval;

            var defaultSkin = GUI.skin;
            if (_defaultOriginals.Count == 0)
                foreach (GUIStyle style in defaultSkin)
                    _defaultOriginals[style.name] = Track(style, null);

            var previous = _applied;
            _applied = factor;
            foreach (var skin in Resources.FindObjectsOfTypeAll<GUISkin>())
                foreach (GUIStyle style in skin)
                    Apply(style, skin == defaultSkin ? null : previous as float?);
            foreach (var style in ExtraStyles())
                Apply(style, null);

            if (changed)
            {
                _measured.Clear();
                RefreshConfigManagerWindow();
            }
        }

        /// <summary>
        /// Remembers the original sizes of a style seen for the first time. A style copied from the default skin after it was
        /// scaled (same name, font size as scaled at <paramref name="copiedAt"/>) gets the default skin's original sizes.
        /// </summary>
        private static Original Track(GUIStyle style, float? copiedAt)
        {
            if (_originals.TryGetValue(style, out var original)) return original;

            if (copiedAt.HasValue && _defaultOriginals.TryGetValue(style.name ?? "", out var source) &&
                style.fontSize == ScaledFontSize(style, source.FontSize, copiedAt.Value))
                original = new Original { FontSize = source.FontSize, PaddingTop = source.PaddingTop, OffsetY = source.OffsetY };
            else
                original = new Original { FontSize = style.fontSize, PaddingTop = style.padding.top, OffsetY = style.contentOffset.y };
            _originals[style] = original;
            return original;
        }

        private static void Apply(GUIStyle style, float? copiedAt)
        {
            if (style == null) return;
            var original = Track(style, copiedAt);
            var fontSize = ScaledFontSize(style, original.FontSize, _applied);
            if (style.fontSize != fontSize) style.fontSize = fontSize;

            // Window title: drawn in the space above the content, which is made taller with it
            if (style.name != "window") return;
            var paddingTop = Mathf.RoundToInt(original.PaddingTop * _applied);
            if (style.padding.top != paddingTop) style.padding.top = paddingTop;
            var offset = style.contentOffset;
            var offsetY = original.OffsetY * _applied;
            if (!Mathf.Approximately(offset.y, offsetY)) style.contentOffset = new Vector2(offset.x, offsetY);
        }

        private static int ScaledFontSize(GUIStyle style, int original, float factor)
        {
            if (Mathf.Approximately(factor, 1f)) return original;
            // 0 draws at the font's own size, which has to be known to scale it
            var size = original > 0 ? original : BaseSize(style.font);
            return Mathf.Max(1, Mathf.RoundToInt(size * factor));
        }

        /// <summary>Font size used for font size 0, found from the line height at a known size.</summary>
        private static int BaseSize(Font font)
        {
            if (font == null ? _defaultFontBase > 0 : _baseSizes.ContainsKey(font))
                return font == null ? _defaultFontBase : _baseSizes[font];

            var probe = new GUIStyle { font = font, fontSize = 0 };
            var natural = probe.lineHeight;
            probe.fontSize = 40;
            var known = probe.lineHeight;
            var size = natural > 0f && known > 0f ? Mathf.Max(1, Mathf.RoundToInt(40f * natural / known)) : 13;

            if (font == null) _defaultFontBase = size;
            else _baseSizes[font] = size;
            return size;
        }

        /// <summary>Styles outside any skin with sizes of their own: ConfigurationManager's plugin and category headers.</summary>
        private static IEnumerable<GUIStyle> ExtraStyles()
        {
            var drawer = AccessTools.TypeByName("ConfigurationManager.SettingFieldDrawer");
            if (drawer == null) yield break;
            yield return Traverse.Create(drawer).Field("_categoryHeaderSkin").GetValue<GUIStyle>();
            yield return Traverse.Create(drawer).Field("_pluginHeaderSkin").GetValue<GUIStyle>();
        }

        /// <summary>
        /// Postfix on ConfigurationManager.CalculateWindowRect: the window is 650 pixels wide with columns made to fit,
        /// widened by the scale so the larger text fits.
        /// </summary>
        internal static void ConfigWindowRectPostfix(object __instance)
        {
            var factor = Factor;
            if (Mathf.Approximately(factor, 1f)) return;

            var traverse = Traverse.Create(__instance);
            var rect = traverse.Property("SettingWindowRect").GetValue<Rect>();
            var width = Mathf.Min(Screen.width, Mathf.RoundToInt(650f * factor));
            rect = new Rect(Mathf.RoundToInt((Screen.width - width) / 2f), rect.y, width, rect.height);
            traverse.Property("SettingWindowRect").SetValue(rect);
            var left = Mathf.RoundToInt(width / 2.5f);
            traverse.Property("LeftColumnWidth").SetValue(left);
            traverse.Property("RightColumnWidth").SetValue(width - left - Mathf.RoundToInt(115f * factor));
        }

        private static void RefreshConfigManagerWindow()
        {
            if (!Chainloader.PluginInfos.TryGetValue(ConfigManagerGuid, out var info) || info.Instance == null) return;
            var traverse = Traverse.Create(info.Instance);
            if (traverse.Property("DisplayingWindow").GetValue<bool>())
                traverse.Method("CalculateWindowRect").GetValue();
        }

        /// <summary>
        /// Prefix on BaseFolderBrowser.DrawFolderWindow. FolderTreeView keeps the height of every row to skip the ones scrolled
        /// out of view, measured once; after the scale changes they are dropped so it measures them again.
        /// </summary>
        internal static void DrawFolderWindowPrefix(object instance)
        {
            if (instance == null || !_measured.Add(instance)) return;
            var tree = Traverse.Create(instance).Property("TreeView").GetValue();
            if (tree != null) Traverse.Create(tree).Field("_itemHeightMap").GetValue<IDictionary>()?.Clear();
        }
    }
}
