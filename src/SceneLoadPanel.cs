using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StudioQoL
{
    /// <summary>Closes the Load / Import / Delete panel when clicking outside it or pressing Esc, like its Cancel button.</summary>
    internal static class SceneLoadPanel
    {
        private static SceneLoadScene _watching;
        private static readonly List<RaycastResult> Hits = new List<RaycastResult>();
        private static readonly Vector3[] Corners = new Vector3[4];

        private static SceneLoadScene _closing;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        private const int VkEscape = 0x1B;
        private static bool _physicalWasDown;
        private static int _physicalPressFrame = -1;
        private static int _lastUnityPressFrame = -10;

        /// <summary>
        /// Esc was pressed this frame. With the mouse over the folder tree of Browser Folders, KKAPI's EatInputInRect
        /// resets Unity's input and the key never shows up there, so a press of the physical key that Unity still
        /// hasn't reported a couple of frames later counts too.
        /// </summary>
        private static bool _escPressed;

        private static void ReadEsc()
        {
            _escPressed = false;

            bool physical;
            try
            {
                physical = Application.isFocused && (GetAsyncKeyState(VkEscape) & 0x8000) != 0;
            }
            catch (System.Exception)
            {
                physical = false;
            }
            var physicalEdge = physical && !_physicalWasDown;
            _physicalWasDown = physical;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                _escPressed = true;
                _lastUnityPressFrame = Time.frameCount;
                _physicalPressFrame = -1;
                return;
            }

            // Unity saw this press already, or is still seeing it
            if (Input.GetKey(KeyCode.Escape)) _physicalPressFrame = -1;
            else if (physicalEdge && Time.frameCount - _lastUnityPressFrame > 3) _physicalPressFrame = Time.frameCount;

            if (_physicalPressFrame >= 0 && Time.frameCount - _physicalPressFrame >= 2)
            {
                _physicalPressFrame = -1;
                _escPressed = true;
            }
        }

        /// <summary>Esc with no panel open closes the whole load window, like its Close button.</summary>
        public static void Update()
        {
            _closing = null;
            ReadEsc();
            if (!_escPressed) return;

            var scene = Object.FindObjectOfType<SceneLoadScene>();
            if (scene == null) return;

            // The open panel takes this Esc itself, its watcher runs after this in the same frame
            var traverse = Traverse.Create(scene);
            var canvas = traverse.Field("canvasWork").GetValue<Canvas>();
            if (canvas != null && canvas.enabled) return;

            // Left alone under the delete confirmation or a notification
            var manager = Manager.Scene.Instance;
            if (manager != null && (manager.IsNowLoading || manager.AddSceneName != scene.gameObject.scene.name)) return;

            _closing = scene;
        }

        /// <summary>
        /// Closed only after every Update, or the studio's own shortcuts would see no window open in the same frame
        /// and take the Esc as asking to quit the game.
        /// </summary>
        public static void LateUpdate()
        {
            var scene = _closing;
            _closing = null;
            if (scene != null) Traverse.Create(scene).Method("OnClickClose").GetValue();
        }

        /// <summary>Called whenever the panel opens, watches clicks until it closes.</summary>
        public static void Watch(SceneLoadScene scene)
        {
            if (_watching == scene) return;
            _watching = scene;
            StudioQoLPlugin.Instance.StartCoroutine(WatchClicks(scene));
        }

        private static IEnumerator WatchClicks(SceneLoadScene scene)
        {
            var traverse = Traverse.Create(scene);
            var canvas = traverse.Field("canvasWork").GetValue<Canvas>();
            var group = traverse.Field("canvasGroupWork").GetValue<CanvasGroup>();
            var parts = new[]
            {
                traverse.Field("imageThumbnail").GetValue<RawImage>() as Graphic,
                traverse.Field("buttonLoad").GetValue<Button>()?.targetGraphic,
                traverse.Field("buttonImport").GetValue<Button>()?.targetGraphic,
                traverse.Field("buttonCancel").GetValue<Button>()?.targetGraphic,
                traverse.Field("buttonDelete").GetValue<Button>()?.targetGraphic,
                OriginalLocator.GetSceneButtonGraphic(traverse),
            };

            try
            {
                // Wait a frame so the click that opened the panel isn't read as a click outside it
                yield return null;
                while (scene != null && canvas != null && canvas.enabled)
                {
                    try
                    {
                        // Not interactable while a scene is loading, and left alone under the delete confirmation
                        if ((group == null || group.interactable) && IsOnTop(scene))
                        {
                            if (_escPressed)
                            {
                                traverse.Method("OnClickCancel").GetValue();
                            }
                            else if (Input.GetMouseButtonDown(0) && IsOutside(scene, canvas, parts))
                            {
                                // The backdrop covers the thumbnails, a click on one of them selects it instead
                                var thumbnail = ThumbnailUnderMouse(traverse);
                                if (thumbnail >= 0) scene.OnClickThumbnail(thumbnail);
                                else traverse.Method("OnClickCancel").GetValue();
                            }
                        }
                    }
                    catch (System.Exception ex)
                    {
                        StudioQoLPlugin.Logger.LogError(ex);
                        yield break;
                    }
                    yield return null;
                }
            }
            finally
            {
                if (_watching == scene) _watching = null;
            }
        }

        /// <summary>The slot of the clickable thumbnail under the mouse, or -1.</summary>
        private static int ThumbnailUnderMouse(Traverse traverse)
        {
            var thumbnails = traverse.Field("buttonThumbnail").GetValue<ThumbnailNode[]>();
            if (thumbnails == null) return -1;

            for (var i = 0; i < thumbnails.Length; i++)
            {
                var thumbnail = thumbnails[i];
                if (thumbnail == null || !thumbnail.interactable || !thumbnail.gameObject.activeInHierarchy) continue;

                var canvas = thumbnail.GetComponentInParent<Canvas>();
                var camera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)thumbnail.transform, Input.mousePosition, camera))
                    return i;
            }
            return -1;
        }

        /// <summary>Whether the load window isn't covered by the delete confirmation.</summary>
        private static bool IsOnTop(SceneLoadScene scene)
        {
            var manager = Manager.Scene.Instance;
            return manager == null || manager.AddSceneName != "StudioCheck";
        }

        private static bool IsOutside(SceneLoadScene scene, Canvas canvas, Graphic[] parts)
        {
            var mouse = (Vector2)Input.mousePosition;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (InPanel(mouse, camera, parts)) return false;

            var events = EventSystem.current;
            if (events == null) return true;

            Hits.Clear();
            events.RaycastAll(new PointerEventData(events) { position = mouse }, Hits);
            if (Hits.Count == 0) return true;

            var hit = Hits[0].gameObject;
            // Something on top of the load window, like the delete confirmation, handles its own clicks
            if (hit.scene != scene.gameObject.scene) return false;
            // The panel's own backdrop
            if (hit.transform.IsChildOf(canvas.transform)) return true;
            // A button of the load window behind the panel, such as another thumbnail, does its own thing
            return ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit) == null
                && ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit) == null;
        }

        /// <summary>Whether the mouse is on the preview image, its buttons, or the frame around them.</summary>
        private static bool InPanel(Vector2 mouse, Camera camera, Graphic[] parts)
        {
            var frame = CommonParent(parts);
            // A frame stretched over the whole screen is a backdrop, not the panel
            if (frame != null && frame.GetComponent<Canvas>() == null)
            {
                var area = ScreenRect(frame, camera);
                if (area.width < Screen.width * 0.9f && area.height < Screen.height * 0.9f)
                    return area.Contains(mouse);
            }

            // Without a frame of their own, the area spanned by the preview and the buttons
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (var part in parts)
            {
                if (part == null) continue;
                var rect = ScreenRect(part.rectTransform, camera);
                min = Vector2.Min(min, rect.min);
                max = Vector2.Max(max, rect.max);
            }
            return min.x <= max.x && Rect.MinMaxRect(min.x, min.y, max.x, max.y).Contains(mouse);
        }

        private static Rect ScreenRect(RectTransform rect, Camera camera)
        {
            rect.GetWorldCorners(Corners);
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (var corner in Corners)
            {
                var screen = RectTransformUtility.WorldToScreenPoint(camera, corner);
                min = Vector2.Min(min, screen);
                max = Vector2.Max(max, screen);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static RectTransform CommonParent(Graphic[] parts)
        {
            Transform first = null;
            foreach (var part in parts)
            {
                if (part == null) continue;
                first = part.transform.parent;
                break;
            }

            for (var parent = first; parent != null; parent = parent.parent)
            {
                var all = true;
                foreach (var part in parts)
                {
                    if (part != null && !part.transform.IsChildOf(parent))
                    {
                        all = false;
                        break;
                    }
                }
                if (all) return parent as RectTransform;
            }
            return null;
        }
    }
}
