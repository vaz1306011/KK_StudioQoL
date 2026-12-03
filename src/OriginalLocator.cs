using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.UI;

namespace StudioQoL
{
    /// <summary>
    /// "Original" button next to the game's own buttons (scene panel: Load / Import / [Original] / Cancel, character list:
    /// under Load / Change and the buttons other plugins add below them) while a card in Favorite / History / Most Used is selected: switches the BrowserFolders tree to the
    /// folder of the card the copy came from and selects it there.
    /// </summary>
    internal static class OriginalLocator
    {
        private const string ButtonName = "StudioQoL_Original";
        private const string Label = "Original";

        private static readonly string[] CopyFolders = { "Favorite", History.FolderName, MostUsed.FolderName };

        // Last BrowserFolders windows drawn, their tree is switched to the original's folder
        private static object _sceneBrowser;
        private static object _charaBrowser;

        /// <summary>Called whenever BrowserFolders draws its buttons, remembers the window for the list type.</summary>
        internal static void SetBrowser(object browser, bool scene)
        {
            if (scene) _sceneBrowser = browser;
            else _charaBrowser = browser;
        }

        /// <summary>Whether the file is in UserData/(Favorite|History|MostUsed)/&lt;kind&gt;.</summary>
        private static bool IsCopy(string file)
        {
            if (string.IsNullOrEmpty(file)) return false;

            var folder = Path.GetDirectoryName(file);
            var parent = string.IsNullOrEmpty(folder) ? null : Path.GetDirectoryName(SubfolderPicker.Normalize(folder));
            if (string.IsNullOrEmpty(parent)) return false;
            parent = SubfolderPicker.Normalize(parent);

            var userData = Path.Combine(Paths.GameRootPath, "UserData");
            return CopyFolders.Any(name => parent == SubfolderPicker.Normalize(Path.Combine(userData, name)));
        }

        /// <summary>A button setting changed: lays out the lists on screen again.</summary>
        internal static void Refresh()
        {
            try
            {
                var scene = Object.FindObjectOfType<SceneLoadScene>();
                if (scene != null) UpdateScene(scene);
                foreach (var list in Object.FindObjectsOfType<CharaList>())
                    if (list.isInit) UpdateChara(list);
            }
            catch (System.Exception ex)
            {
                StudioQoLPlugin.Logger.LogError(ex);
            }
        }

        /// <summary>Scene panel opened for a card: shows the button for copies, usable when the original exists.</summary>
        internal static void UpdateScene(SceneLoadScene scene)
        {
            var traverse = Traverse.Create(scene);
            var settings = new Dictionary<Transform, ConfigEntry<bool>>();
            foreach (var pair in new[]
            {
                new KeyValuePair<string, ConfigEntry<bool>>("buttonLoad", StudioQoLPlugin.ShowSceneLoad),
                new KeyValuePair<string, ConfigEntry<bool>>("buttonImport", StudioQoLPlugin.ShowSceneImport),
                new KeyValuePair<string, ConfigEntry<bool>>("buttonCancel", StudioQoLPlugin.ShowSceneCancel),
                new KeyValuePair<string, ConfigEntry<bool>>("buttonDelete", StudioQoLPlugin.ShowSceneDelete),
            })
            {
                var game = traverse.Field(pair.Key).GetValue<Button>();
                if (game != null) settings[game.transform] = pair.Value;
            }

            var button = GetButton(traverse.Field("buttonCancel").GetValue<Button>(), traverse.Field("buttonCancel").GetValue<Button>(),
                traverse.Field("buttonDelete").GetValue<Button>(), settings,
                () => Locate(_sceneBrowser, true, ScenePicker.GetSelectedPath(traverse)));
            Show(button, ScenePicker.GetSelectedPath(traverse));
        }

        /// <summary>The scene panel's button once made, part of the panel for clicks outside it.</summary>
        internal static Graphic GetSceneButtonGraphic(Traverse scene)
        {
            var cancel = scene.Field("buttonCancel").GetValue<Button>();
            var button = cancel == null ? null : cancel.transform.parent.Find(ButtonName);
            return button == null ? null : button.GetComponent<Button>().targetGraphic;
        }

        /// <summary>Selection of the character list changed: shows the button for copies, usable when the original exists.</summary>
        internal static void UpdateChara(CharaList list)
        {
            var traverse = Traverse.Create(list);
            var sort = traverse.Field("charaFileSort").GetValue<CharaFileSort>();
            var change = traverse.Field("buttonChange").GetValue<Button>();
            var button = GetButton(change, null, null, null,
                () => Locate(_charaBrowser, false, CharaPicker.GetSelectedPath(list)), false);
            if (button == null) return;
            PlaceBelow(button, change);

            var file = sort?.selectPath;
            if (string.IsNullOrEmpty(file))
            {
                // Nothing selected yet: still shown while the list is one of the copy folders, just not usable
                SetVisible(button, StudioQoLPlugin.ShowOriginal.Value && sort?.cfiList != null && sort.cfiList.Count > 0 && IsCopy(sort.cfiList[0].file));
                button.interactable = false;
                return;
            }
            Show(button, file);
        }

        private static void Show(Button button, string file)
        {
            if (button == null) return;
            var copy = IsCopy(file);
            SetVisible(button, copy && StudioQoLPlugin.ShowOriginal.Value);
            button.interactable = copy && CardLinks.GetOriginal(file) != null;
        }

        private class Row
        {
            // The game's buttons in the row with their own position and size, in order from left to right
            public List<RectTransform> Buttons;
            public List<Vector2> Positions;
            public List<Vector2> Sizes;
            // Setting that hides the game's button, null for buttons that are always shown
            public List<ConfigEntry<bool>> Settings;
            public int InsertAt;
            // The button kept at the right edge, the others are lined up from the left; -1 for none
            public int RightAt;
        }

        private static readonly Dictionary<Button, Row> _rows = new Dictionary<Button, Row>();

        /// <summary>
        /// The button, made once per list as a copy of <paramref name="template"/> in the same row of buttons, placed
        /// before <paramref name="insertBefore"/> or at the end. <paramref name="alignRight"/> is kept at the right edge.
        /// </summary>
        private static Button GetButton(Button template, Button insertBefore, Button alignRight, Dictionary<Transform, ConfigEntry<bool>> settings, System.Action onClick, bool inRow = true)
        {
            if (template == null) return null;

            var parent = template.transform.parent;
            var existing = parent.Find(ButtonName);
            if (existing != null) return existing.GetComponent<Button>();

            var go = Object.Instantiate(template.gameObject, parent, false);
            go.name = ButtonName;
            var button = go.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() =>
            {
                try
                {
                    onClick();
                }
                catch (System.Exception ex)
                {
                    StudioQoLPlugin.Logger.LogError(ex);
                }
            });

            // Character list: its buttons are much wider, a wide image so the label isn't stretched
            SetLabel(button, inRow ? SceneImage : WideImage);
            if (!inRow)
            {
                LogLayout(parent);
                return button;
            }

            // The buttons on the same line as the template
            var y = ((RectTransform)template.transform).anchoredPosition.y;
            var buttons = parent.GetComponentsInChildren<Button>(true)
                .Where(x => x != button && x.transform.parent == parent && Mathf.Abs(((RectTransform)x.transform).anchoredPosition.y - y) < 1f)
                .Select(x => (RectTransform)x.transform)
                .OrderBy(x => x.anchoredPosition.x)
                .ToList();
            var insertAt = insertBefore == null ? -1 : buttons.IndexOf((RectTransform)insertBefore.transform);
            _rows[button] = new Row
            {
                Buttons = buttons,
                Positions = buttons.Select(x => x.anchoredPosition).ToList(),
                Sizes = buttons.Select(x => x.sizeDelta).ToList(),
                Settings = buttons.Select(x => settings != null && settings.TryGetValue(x, out var setting) ? setting : null).ToList(),
                InsertAt = insertAt < 0 ? buttons.Count : insertAt,
                RightAt = alignRight == null ? -1 : buttons.IndexOf((RectTransform)alignRight.transform),
            };

            LogLayout(parent);
            return button;
        }

        private const string SceneImage = "StudioQoL.OriginalButton.png";
        private const string WideImage = "StudioQoL.OriginalButtonWide.png";

        // Loaded images by resource name, null when one couldn't be loaded
        private static readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();

        /// <summary>
        /// The game's buttons have their label drawn in the image, so the copy gets its own image drawn the same way
        /// (Resources/OriginalButton.png, OriginalButtonWide.png), or a plain text label if that can't be loaded.
        /// </summary>
        private static void SetLabel(Button button, string resource)
        {
            var go = button.gameObject;
            foreach (var text in go.GetComponentsInChildren<Text>(true)) Object.Destroy(text.gameObject == go ? text : (Object)text.gameObject);

            // Sprite swap would bring the image with the old label back on hover / press
            button.transition = Selectable.Transition.ColorTint;
            button.colors = ColorBlock.defaultColorBlock;

            var image = button.targetGraphic as Image;
            var sprite = LoadSprite(resource);
            if (image != null && sprite != null)
            {
                image.sprite = sprite;
                image.type = Image.Type.Simple;
                return;
            }

            var label = new GameObject("Label", typeof(RectTransform));
            label.transform.SetParent(go.transform, false);
            var rect = (RectTransform)label.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var added = label.AddComponent<Text>();
            added.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            added.fontSize = 16;
            added.alignment = TextAnchor.MiddleCenter;
            added.color = Color.white;
            added.raycastTarget = false;
            added.text = Label;
        }

        private static Sprite LoadSprite(string resource)
        {
            if (_sprites.TryGetValue(resource, out var loaded)) return loaded;
            _sprites[resource] = null;

            try
            {
                using (var stream = typeof(OriginalLocator).Assembly.GetManifestResourceStream(resource))
                {
                    if (stream == null) return null;
                    var data = new byte[stream.Length];
                    var read = 0;
                    while (read < data.Length) read += stream.Read(data, read, data.Length - read);

                    var texture = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                    if (!texture.LoadImage(data)) return null;
                    texture.wrapMode = TextureWrapMode.Clamp;
                    _sprites[resource] = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                }
            }
            catch (System.Exception ex)
            {
                StudioQoLPlugin.Logger.LogWarning("Could not load the Original button image: " + ex.Message);
            }
            return _sprites[resource];
        }

        /// <summary>
        /// Width of the button next to the game's: the game draws its 64 px wide images at the button size, the
        /// Original image is wider, so its button is wider by the same ratio to keep the letters the same size.
        /// </summary>
        private static float WidthRatio(RectTransform rect)
        {
            const float gameImageWidth = 64f;
            var image = rect.GetComponent<Image>();
            var sprite = LoadSprite(SceneImage);
            return rect.name == ButtonName && image != null && image.sprite == sprite && sprite != null
                ? sprite.rect.width / gameImageWidth
                : 1f;
        }

        /// <summary>
        /// Shows or hides the button, and the game's buttons per their settings. With every game button shown and this
        /// one hidden the row is left as the game made it; otherwise the buttons that are shown share the width the
        /// game's row took, evenly spaced.
        /// </summary>
        private static void SetVisible(Button button, bool visible)
        {
            button.gameObject.SetActive(visible);
            if (!_rows.TryGetValue(button, out var row) || row.Buttons.Count == 0) return;

            var order = new List<RectTransform>();
            for (var i = 0; i < row.Buttons.Count; i++)
            {
                if (row.Buttons[i] == null) continue;
                var shown = row.Settings[i] == null || row.Settings[i].Value;
                row.Buttons[i].gameObject.SetActive(shown);
                if (shown) order.Add(row.Buttons[i]);
            }

            if (!visible && order.Count == row.Buttons.Count)
            {
                for (var i = 0; i < row.Buttons.Count; i++)
                {
                    if (row.Buttons[i] == null) continue;
                    row.Buttons[i].anchoredPosition = row.Positions[i];
                    row.Buttons[i].sizeDelta = row.Sizes[i];
                }
                return;
            }

            if (visible)
            {
                // Before the game button it was meant to go in front of, or at the end when that one is hidden
                var before = row.InsertAt < row.Buttons.Count ? order.IndexOf(row.Buttons[row.InsertAt]) : -1;
                order.Insert(before < 0 ? order.Count : before, (RectTransform)button.transform);
            }
            if (order.Count == 0) return;

            // Edges and smallest gap of the game's row, positions are of the centre (pivot and anchors are the game's)
            var left = float.MaxValue;
            var right = float.MinValue;
            var gap = float.MaxValue;
            for (var i = 0; i < row.Buttons.Count; i++)
            {
                left = Mathf.Min(left, row.Positions[i].x - row.Sizes[i].x / 2f);
                right = Mathf.Max(right, row.Positions[i].x + row.Sizes[i].x / 2f);
                if (i > 0)
                    gap = Mathf.Min(gap, row.Positions[i].x - row.Sizes[i].x / 2f - (row.Positions[i - 1].x + row.Sizes[i - 1].x / 2f));
            }
            if (gap == float.MaxValue || gap < 0f) gap = 4f;

            // Widths in proportion to the images, not wider than the game's buttons, narrower only when they don't fit
            var ratios = order.Select(WidthRatio).ToList();
            var unit = Mathf.Min((right - left - gap * (order.Count - 1)) / ratios.Sum(), row.Sizes.Max(x => x.x));

            // Like the game's row: the button set apart at the end (Delete) stays at the right edge, the rest line up
            // from the left
            var last = order[order.Count - 1];
            var alignRight = order.Count > 1 && row.RightAt >= 0 && last == row.Buttons[row.RightAt];

            var x0 = left;
            var reference = row.Buttons[0];
            for (var i = 0; i < order.Count; i++)
            {
                var rect = order[i];
                var width = unit * ratios[i];
                if (alignRight && rect == last) x0 = right - width;
                rect.anchorMin = reference.anchorMin;
                rect.anchorMax = reference.anchorMax;
                rect.pivot = new Vector2(0.5f, reference.pivot.y);
                rect.sizeDelta = new Vector2(width, row.Sizes[0].y);
                rect.anchoredPosition = new Vector2(x0 + width / 2f, row.Positions[0].y);
                x0 += width + gap;
            }
        }

        /// <summary>
        /// Character list: the button goes under the lowest button of the column <paramref name="template"/> is in
        /// (Load / Change, and buttons other plugins add below them like the body swap one), as wide as them.
        /// Done on every update since other plugins may add their buttons later.
        /// </summary>
        private static void PlaceBelow(Button button, Button template)
        {
            var rect = (RectTransform)button.transform;
            var reference = (RectTransform)template.transform;
            var parent = reference.parent;

            var column = parent.GetComponentsInChildren<Button>(true)
                .Where(x => x != button && x.transform.parent == parent && x.gameObject.activeSelf)
                .Select(x => (RectTransform)x.transform)
                .Where(x => x.anchorMin == reference.anchorMin && x.anchorMax == reference.anchorMax && Mathf.Abs(Left(x) - Left(reference)) < 1f)
                .OrderByDescending(x => x.anchoredPosition.y)
                .ToList();
            if (column.Count == 0) return;

            // Same gap as between the column's buttons
            var gap = 10f;
            for (var i = 1; i < column.Count; i++)
                gap = Mathf.Min(gap, Bottom(column[i - 1]) - Top(column[i]));
            if (gap < 0f) gap = 4f;

            var lowest = column[column.Count - 1];
            var width = reference.sizeDelta.x;
            var height = reference.sizeDelta.y;
            rect.anchorMin = reference.anchorMin;
            rect.anchorMax = reference.anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(Left(reference) + reference.sizeDelta.x / 2f, Bottom(lowest) - gap - height / 2f);
        }

        private static float Left(RectTransform rect) => rect.anchoredPosition.x - rect.pivot.x * rect.sizeDelta.x;
        private static float Top(RectTransform rect) => rect.anchoredPosition.y + (1f - rect.pivot.y) * rect.sizeDelta.y;
        private static float Bottom(RectTransform rect) => rect.anchoredPosition.y - rect.pivot.y * rect.sizeDelta.y;

        /// <summary>For adjusting the position: where the game's buttons are.</summary>
        private static void LogLayout(Transform parent)
        {
            var lines = new List<string> { "Original button parent: " + parent.name + (parent.GetComponent<LayoutGroup>() != null ? " (layout group)" : string.Empty) };
            foreach (Transform child in parent)
            {
                var rect = child as RectTransform;
                if (rect == null) continue;
                lines.Add("  " + child.name + " pos " + rect.anchoredPosition + " size " + rect.rect.size + " anchors " + rect.anchorMin + "-" + rect.anchorMax);
            }
            StudioQoLPlugin.Logger.LogInfo(string.Join("\n", lines.ToArray()));
        }

        private static void Locate(object browser, bool scene, string copy)
        {
            if (browser == null || string.IsNullOrEmpty(copy)) return;

            var original = CardLinks.GetOriginal(copy);
            if (original == null)
            {
                StudioQoLPlugin.Logger.LogMessage("The original card of " + Path.GetFileName(copy) + " was not found");
                return;
            }

            var tree = Traverse.Create(browser).Property("TreeView").GetValue();
            if (tree == null) return;
            var folder = Traverse.Create(tree).Property("CurrentFolder");

            var startFolder = folder.GetValue<string>();
            folder.SetValue(SubfolderPicker.Normalize(Path.GetDirectoryName(original)));
            // Not every png is a valid card, and the scene list may filter it out by duration
            if (scene ? ScenePicker.Show(original) : CharaPicker.Show(original))
            {
                Traverse.Create(tree).Method("ScrollListToSelected").GetValue();
                return;
            }

            folder.SetValue(startFolder);
            StudioQoLPlugin.Logger.LogMessage(Path.GetFileName(original) + " is not in the list of its folder");
        }
    }
}
