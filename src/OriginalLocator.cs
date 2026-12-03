using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.UI;

namespace StudioQoL
{
    /// <summary>
    /// "Original" button next to the game's own buttons (scene panel: Load / Import / Cancel, character list: Load /
    /// Change) while a card in Favorite / History / Most Used is selected: switches the BrowserFolders tree to the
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

        /// <summary>Scene panel opened for a card: shows the button for copies, usable when the original exists.</summary>
        internal static void UpdateScene(SceneLoadScene scene)
        {
            var traverse = Traverse.Create(scene);
            var button = GetButton(traverse.Field("buttonCancel").GetValue<Button>(),
                new[] { "buttonLoad", "buttonImport", "buttonCancel" }.Select(x => traverse.Field(x).GetValue<Button>()),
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
            var button = GetButton(traverse.Field("buttonChange").GetValue<Button>(),
                new[] { "buttonLoad", "buttonChange" }.Select(x => traverse.Field(x).GetValue<Button>()),
                () => Locate(_charaBrowser, false, CharaPicker.GetSelectedPath(list)));
            if (button == null) return;

            var file = sort?.selectPath;
            if (string.IsNullOrEmpty(file))
            {
                // Nothing selected yet: still shown while the list is one of the copy folders, just not usable
                button.gameObject.SetActive(sort?.cfiList != null && sort.cfiList.Count > 0 && IsCopy(sort.cfiList[0].file));
                button.interactable = false;
                return;
            }
            Show(button, file);
        }

        private static void Show(Button button, string file)
        {
            if (button == null) return;
            var copy = IsCopy(file);
            button.gameObject.SetActive(copy);
            button.interactable = copy && CardLinks.GetOriginal(file) != null;
        }

        /// <summary>
        /// The button, made once per list as a copy of <paramref name="template"/> placed after the given row of buttons.
        /// </summary>
        private static Button GetButton(Button template, IEnumerable<Button> row, System.Action onClick)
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

            SetLabel(go);
            Place((RectTransform)go.transform, row.Where(x => x != null && x.transform.parent == parent).Select(x => (RectTransform)x.transform).ToList());
            LogLayout(parent);
            return button;
        }

        private static void SetLabel(GameObject go)
        {
            var texts = go.GetComponentsInChildren<Text>(true);
            if (texts.Length > 0)
            {
                foreach (var text in texts) text.text = Label;
                return;
            }

            // TextMeshPro labels, set through reflection so the plugin needs no reference to it
            var set = false;
            foreach (var component in go.GetComponentsInChildren<Component>(true))
            {
                if (component == null || !component.GetType().Name.StartsWith("TextMeshPro")) continue;
                var property = component.GetType().GetProperty("text");
                if (property == null) continue;
                property.SetValue(component, Label, null);
                set = true;
            }
            if (set) return;

            // The label is part of the button's image: put a text on top of it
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
            added.color = Color.black;
            added.raycastTarget = false;
            added.text = Label;
        }

        /// <summary>
        /// A layout group places it on its own. Otherwise it goes one step further along the row, the step being the
        /// distance between the last two buttons, so it lines up whether the row is horizontal or vertical.
        /// </summary>
        private static void Place(RectTransform rect, List<RectTransform> row)
        {
            rect.SetAsLastSibling();
            if (rect.parent.GetComponent<LayoutGroup>() != null || row.Count == 0) return;

            var last = row[row.Count - 1];
            var step = row.Count >= 2 ? last.anchoredPosition - row[row.Count - 2].anchoredPosition : new Vector2(0f, -last.rect.height - 4f);
            rect.anchorMin = last.anchorMin;
            rect.anchorMax = last.anchorMax;
            rect.pivot = last.pivot;
            rect.sizeDelta = last.sizeDelta;
            rect.anchoredPosition = last.anchoredPosition + step;
        }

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
