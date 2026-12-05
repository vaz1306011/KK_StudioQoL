using System.Collections.Generic;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.UI;

namespace StudioQoL
{
    /// <summary>
    /// While the hair collider block is off, asks next to the workspace panel whether to switch it on after a character
    /// is changed in a scene that has such a collider. Asked only once per scene, whatever the answer, and not at all once
    /// the hotkey was used in the scene. While the block is on, a change just keeps it on.
    /// </summary>
    internal static class ColliderPrompt
    {
        private const float Width = 330f;
        private const float Height = 104f;
        private const float Gap = 8f;
        // Distance from the top of the screen, clears the studio's camera save slots and the camera list under them
        private const float Top = 80f;

        private static bool _ask;
        // The question was shown, or made pointless by the hotkey, in the current scene
        private static bool _asked;
        private static float _nextCheck;
        private static GameObject _root;
        private static Canvas _canvas;
        private static RectTransform _panel;
        private static readonly Vector3[] Corners = new Vector3[4];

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
            Hide();
        }

        public static void Update()
        {
            if (_ask)
            {
                _ask = false;
                if (!HairColliders.Blocking && HairColliders.SceneHasColliders()) Show();
            }

            if (_root == null || !_root.activeSelf) return;

            // The collider may be gone meanwhile, deleted by hand for example
            if (Time.unscaledTime >= _nextCheck)
            {
                _nextCheck = Time.unscaledTime + 1f;
                if (!HairColliders.SceneHasColliders())
                {
                    Hide();
                    return;
                }
            }

            Place();
        }

        /// <summary>Don't ask in the current scene any more, and close the question if it is open.</summary>
        public static void Skip()
        {
            _asked = true;
            _ask = false;
            Hide();
        }

        private static void Confirm()
        {
            Hide();
            HairColliders.Block();
        }

        private static void Show()
        {
            _asked = true;
            if (_root == null) Create();
            _root.SetActive(true);
            _nextCheck = Time.unscaledTime + 1f;
            Place();
        }

        private static void Hide()
        {
            if (_root != null) _root.SetActive(false);
        }

        private static void Create()
        {
            _root = new GameObject("StudioQoL Collider prompt", typeof(Canvas), typeof(GraphicRaycaster));
            _canvas = _root.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 1000;
            // Scaled by hand: a CanvasScaler only takes effect a frame later, the prompt would appear small and then jump
            _canvas.scaleFactor = Screen.height / 1080f;

            _panel = AddRect("Panel", _root.transform, Vector2.zero, new Vector2(Width, Height));
            _panel.pivot = Vector2.one;
            _panel.gameObject.AddComponent<Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.92f);

            AddText(_panel, new Vector2(10f, 46f), new Vector2(Width - 20f, 52f),
                "Hair collider (j694) found in the scene.\nBlock it from the hair? The hotkey\nswitches the block off again.", 14);
            AddButton(_panel, new Vector2(10f, 8f), new Vector2(150f, 32f), "Block", new Color(0.2f, 0.45f, 0.8f), Confirm);
            AddButton(_panel, new Vector2(170f, 8f), new Vector2(150f, 32f), "Ignore", new Color(0.35f, 0.35f, 0.35f), Hide);
        }

        /// <summary>A rect placed from its parent's bottom left corner.</summary>
        private static RectTransform AddRect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static void AddText(Transform parent, Vector2 position, Vector2 size, string value, int fontSize)
        {
            var text = AddRect("Text", parent, position, size).gameObject.AddComponent<Text>();
            text.font = (Font)Resources.GetBuiltinResource(typeof(Font), "Arial.ttf");
            text.fontSize = fontSize;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.text = value;
        }

        private static void AddButton(Transform parent, Vector2 position, Vector2 size, string label, Color color, System.Action onClick)
        {
            var rect = AddRect(label, parent, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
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
            AddText(rect, Vector2.zero, size, label, 15);
        }

        /// <summary>Below the top row of the studio, just left of the workspace panel, or at the right edge while that is hidden.</summary>
        private static void Place()
        {
            var scale = Screen.height / 1080f;
            var right = Screen.width - Gap * scale;
            var workspace = Singleton<WorkspaceCtrl>.Instance;
            if (workspace != null)
            {
                var traverse = Traverse.Create(workspace);
                var parts = new List<Component>
                {
                    Traverse.Create(Singleton<TreeNodeCtrl>.Instance).Field("scrollRect").GetValue<ScrollRect>(),
                    traverse.Field("buttonClose").GetValue<Button>(),
                    traverse.Field("buttonDelete").GetValue<Button>(),
                    traverse.Field("buttonFolder").GetValue<Button>(),
                    traverse.Field("textBar").GetValue<Text>(),
                };
                foreach (var part in parts)
                {
                    if (part == null || !part.gameObject.activeInHierarchy) continue;
                    var canvas = part.GetComponentInParent<Canvas>();
                    if (canvas == null || !canvas.enabled) continue;

                    var root = canvas.rootCanvas;
                    var camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
                    ((RectTransform)part.transform).GetWorldCorners(Corners);
                    var left = RectTransformUtility.WorldToScreenPoint(camera, Corners[0]).x;
                    right = Mathf.Min(right, left - Gap * scale);
                }
            }

            right = Mathf.Max(right, Width * scale);
            if (!Mathf.Approximately(_canvas.scaleFactor, scale)) _canvas.scaleFactor = scale;
            // In canvas units from the bottom left: right even before the canvas has sized itself, unlike a world position
            _panel.anchoredPosition = new Vector2(right / scale, Screen.height / scale - Top);
        }
    }
}
