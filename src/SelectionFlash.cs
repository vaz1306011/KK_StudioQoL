using System.Collections.Generic;
using System.Linq;
using Studio;
using UnityEngine;
using UnityEngine.Rendering;

namespace StudioQoL
{
    /// <summary>
    /// Tints the characters that were just selected green for a moment, then fades out.
    /// Their meshes are drawn once more into a cleared depth buffer and a single green quad fills the pixels they cover,
    /// so the characters' materials are left alone and overlapping parts don't get darker.
    /// </summary>
    internal static class SelectionFlash
    {
        private const float Duration = 0.2f;
        private const float FadeStart = 0.1f;
        private const float MaxStep = 1f / 30f;
        private const float Alpha = 0.35f;
        private const CameraEvent When = CameraEvent.AfterForwardAlpha;

        private static readonly Color TintColor = new Color(0.1f, 1f, 0.25f);

        private static readonly List<Renderer> renderers = new List<Renderer>();
        private static CommandBuffer buffer;
        private static Camera camera;
        private static Material depthMaterial;
        private static Material tintMaterial;
        private static Mesh quad;
        private static float elapsed;

        public static void Show(IEnumerable<OCIChar> characters)
        {
            Stop();

            var main = Camera.main;
            if (main == null || !CreateResources()) return;

            // Studio objects attached to a character sit inside its hierarchy, only the character itself is tinted
            var others = new HashSet<Transform>();
            foreach (var info in Singleton<Studio.Studio>.Instance.dicInfo.Values)
            {
                if (info is OCIItem item && item.objectItem != null) others.Add(item.objectItem.transform);
                if (info is OCIChar chara) others.Add(chara.charInfo.transform);
            }

            foreach (var chara in characters)
            {
                var root = chara.charInfo.transform;
                renderers.AddRange(chara.charInfo.GetComponentsInChildren<Renderer>()
                    .Where(x => IsVisibleMesh(x) && !IsInside(x.transform, root, others)));
            }
            if (renderers.Count == 0) return;

            buffer = new CommandBuffer { name = "StudioQoL selection flash" };
            buffer.ClearRenderTarget(true, false, Color.clear);
            foreach (var renderer in renderers)
            {
                var subMeshes = GetMesh(renderer).subMeshCount;
                for (var i = 0; i < subMeshes; i++)
                    buffer.DrawRenderer(renderer, depthMaterial, i);
            }
            buffer.DrawMesh(quad, Matrix4x4.identity, tintMaterial);

            camera = main;
            elapsed = 0f;
            UpdateEffect();
            camera.AddCommandBuffer(When, buffer);
        }

        /// <summary>Called every frame after the camera has moved, fades the tint out.</summary>
        public static void LateUpdate()
        {
            if (buffer == null) return;

            // Selecting can stall a frame for longer than the whole flash, a single frame only counts up to MaxStep
            elapsed += Mathf.Min(Time.unscaledDeltaTime, MaxStep);
            // A destroyed renderer means the character was removed or replaced
            if (elapsed >= Duration || camera == null || renderers.Any(x => x == null))
                Stop();
            else
                UpdateEffect();
        }

        private static void Stop()
        {
            if (buffer != null)
            {
                if (camera != null) camera.RemoveCommandBuffer(When, buffer);
                buffer.Dispose();
                buffer = null;
            }
            camera = null;
            renderers.Clear();
        }

        private static void UpdateEffect()
        {
            var color = TintColor;
            color.a = Alpha * (1f - Mathf.Clamp01((elapsed - FadeStart) / (Duration - FadeStart)));
            tintMaterial.SetColor("_Color", color);

            // A quad far behind the scene, larger than the view so camera movement within the frame doesn't uncover the edges
            var distance = camera.farClipPlane * 0.5f;
            quad.vertices = new[]
            {
                camera.ViewportToWorldPoint(new Vector3(-1f, -1f, distance)),
                camera.ViewportToWorldPoint(new Vector3(-1f, 2f, distance)),
                camera.ViewportToWorldPoint(new Vector3(2f, 2f, distance)),
                camera.ViewportToWorldPoint(new Vector3(2f, -1f, distance)),
            };
            quad.RecalculateBounds();
        }

        private static bool CreateResources()
        {
            if (depthMaterial != null && tintMaterial != null && quad != null) return true;

            // Always part of a Unity build, its blending and depth test are set through properties
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) return false;

            // Writes depth only
            depthMaterial = CreateMaterial(shader, BlendMode.Zero, BlendMode.One, true, CompareFunction.LessEqual);
            // Passes only where something is in front of the quad, which after the clear means the characters
            tintMaterial = CreateMaterial(shader, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, false, CompareFunction.Greater);

            quad = new Mesh
            {
                hideFlags = HideFlags.HideAndDontSave,
                vertices = new Vector3[4],
                colors = new[] { Color.white, Color.white, Color.white, Color.white },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            return true;
        }

        private static Material CreateMaterial(Shader shader, BlendMode source, BlendMode destination, bool writeDepth, CompareFunction test)
        {
            var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetColor("_Color", Color.white);
            material.SetInt("_SrcBlend", (int)source);
            material.SetInt("_DstBlend", (int)destination);
            material.SetInt("_ZWrite", writeDepth ? 1 : 0);
            material.SetInt("_ZTest", (int)test);
            material.SetInt("_Cull", (int)CullMode.Off);
            return material;
        }

        private static bool IsVisibleMesh(Renderer renderer) =>
            renderer.enabled && renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly && GetMesh(renderer) != null;

        private static Mesh GetMesh(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned) return skinned.sharedMesh;
            if (!(renderer is MeshRenderer)) return null;
            var filter = renderer.GetComponent<MeshFilter>();
            return filter != null ? filter.sharedMesh : null;
        }

        private static bool IsInside(Transform transform, Transform root, HashSet<Transform> others)
        {
            for (var t = transform; t != null && t != root; t = t.parent)
                if (others.Contains(t)) return true;
            return false;
        }
    }
}
