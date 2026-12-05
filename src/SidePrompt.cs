using System.Collections.Generic;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.UI;

namespace StudioQoL
{
    /// <summary>
    /// A question next to the workspace panel with a confirm and an Ignore button, below the studio's top row.
    /// Questions open at the same time stack downwards.
    /// </summary>
    internal class SidePrompt
    {
        private const float Width = 330f;
        private const float Height = 104f;
        private const float Gap = 8f;
        // Distance from the top of the screen, clears the studio's camera save slots and the camera list under them
        private const float Top = 80f;

        private static readonly List<SidePrompt> Open = new List<SidePrompt>();
        private static readonly Vector3[] Corners = new Vector3[4];
        private static Canvas _canvas;

        private readonly string _message;
        private readonly string _confirmLabel;
        private readonly System.Action _confirm;
        private readonly System.Action _ignore;
        private RectTransform _panel;

        public SidePrompt(string message, string confirmLabel, System.Action confirm, System.Action ignore = null)
        {
            _message = message;
            _confirmLabel = confirmLabel;
            _confirm = confirm;
            _ignore = ignore;
        }

        public bool IsOpen => Open.Contains(this);

        public void Show()
        {
            if (_canvas == null) CreateCanvas();
            if (_panel == null) Create();
            _panel.gameObject.SetActive(true);
            if (!IsOpen) Open.Add(this);
            Layout();
        }

        public void Hide()
        {
            Open.Remove(this);
            if (_panel != null) _panel.gameObject.SetActive(false);
        }

        public static void Update()
        {
            if (Open.Count > 0 && _canvas != null) Layout();
        }

        private static void CreateCanvas()
        {
            var root = new GameObject("StudioQoL Prompts", typeof(Canvas), typeof(GraphicRaycaster));
            _canvas = root.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 1000;
            // Scaled by hand: a CanvasScaler only takes effect a frame later, the prompt would appear small and then jump
            _canvas.scaleFactor = Screen.height / 1080f;
        }

        private void Create()
        {
            _panel = AddRect("Panel", _canvas.transform, Vector2.zero, new Vector2(Width, Height));
            _panel.pivot = Vector2.one;
            _panel.gameObject.AddComponent<Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.92f);

            AddText(_panel, new Vector2(10f, 46f), new Vector2(Width - 20f, 52f), _message, 14);
            AddButton(_panel, new Vector2(10f, 8f), new Vector2(150f, 32f), _confirmLabel, new Color(0.2f, 0.45f, 0.8f), () =>
            {
                Hide();
                _confirm();
            });
            AddButton(_panel, new Vector2(170f, 8f), new Vector2(150f, 32f), "Ignore", new Color(0.35f, 0.35f, 0.35f), () =>
            {
                Hide();
                if (_ignore != null) _ignore();
            });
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
        private static void Layout()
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
            var top = Screen.height / scale - Top;
            foreach (var prompt in Open)
            {
                prompt._panel.anchoredPosition = new Vector2(right / scale, top);
                top -= Height + Gap;
            }
        }
    }
}
