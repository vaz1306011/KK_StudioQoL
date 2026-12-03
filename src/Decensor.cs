using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.UI;

namespace StudioQoL
{
    /// <summary>
    /// Removes the mosaic from the scene items: materials using the Custom/Pixelate shader, or named CensorEffectMat* / blur_*.
    /// Only the mosaic itself is hidden: a renderer made only of mosaic materials is turned off, a renderer that mixes them with
    /// other materials keeps those and only the mosaic materials are dropped or made invisible. The items stay visible, so an item whose
    /// child carries the mosaic, or that comes with its own mosaic mesh, is no longer hidden as a whole.
    /// Nothing is saved to the scene, loading it again brings the mosaic back.
    /// </summary>
    internal static class Decensor
    {
        private const string PixelateShader = "Custom/Pixelate";
        private const string AlphaShader = "Shader Forge/main_item_studio_alpha";

        public static void Apply()
        {
            if (StudioQoLPlugin.IsTyping()) return;

            var studio = Singleton<Studio.Studio>.Instance;
            if (studio == null) return;

            // A child item's renderers are also under its parent's objectItem, each renderer is checked once
            var renderers = new HashSet<Renderer>();
            foreach (var item in studio.dicInfo.Values.OfType<OCIItem>())
            {
                if (item.objectItem == null) continue;
                foreach (var r in item.objectItem.GetComponentsInChildren<Renderer>(true))
                    renderers.Add(r);
            }

            var hidden = 0;
            var cleared = 0;
            foreach (var renderer in renderers)
            {
                var materials = renderer.sharedMaterials;
                var censored = materials.Select(IsCensor).ToArray();
                if (!censored.Contains(true)) continue;

                if (!materials.Where((m, i) => m != null && !censored[i]).Any())
                {
                    if (renderer.enabled)
                    {
                        renderer.enabled = false;
                        hidden++;
                    }
                    continue;
                }

                // Mixed with the item's own materials: turning the renderer off would hide the item too
                cleared += ClearMixed(renderer, materials, censored);
            }

            if (StudioQoLPlugin.RemoveFrame.Value) HideFrame();

            var objects = HideNamedObjects(studio);

            // Log only: an on-screen message would show up in the screenshot or video being taken
            StudioQoLPlugin.Logger.LogInfo("Removed mosaic: " + hidden + " renderer(s) hidden, " + cleared + " material(s) cleared, "
                                           + objects + " named object(s) hidden");
        }

        private static FrameCtrl _frame;

        /// <summary>
        /// Turns off the frame image and the UI camera drawing it. FrameCtrl.Load("") isn't used: its Release runs Resources.UnloadUnusedAssets,
        /// which stalls the game for a moment, and it clears sceneInfo.frame so saving the scene afterwards would lose the frame.
        /// </summary>
        private static void HideFrame()
        {
            if (_frame == null) _frame = Object.FindObjectOfType<FrameCtrl>();
            if (_frame == null) return;

            var traverse = Traverse.Create(_frame);
            var image = traverse.Field("imageFrame").GetValue<RawImage>();
            var camera = traverse.Field("cameraUI").GetValue<Camera>();
            if (image != null) image.enabled = false;
            if (camera != null) camera.enabled = false;
        }

        /// <summary>
        /// Hides the folders and items whose workspace name contains one of the Hidden object names, such as a watermark folder holding
        /// an image plate. Only the GameObject is turned off, the workspace visibility isn't changed so it isn't saved to the scene.
        /// </summary>
        private static int HideNamedObjects(Studio.Studio studio)
        {
            var keywords = StudioQoLPlugin.HiddenNames.Value.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            if (keywords.Length == 0) return 0;

            var count = 0;
            foreach (var info in studio.dicInfo.Values)
            {
                var name = info.treeNodeObject != null ? info.treeNodeObject.textName : null;
                if (string.IsNullOrEmpty(name)) continue;
                if (!keywords.Any(k => name.IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0)) continue;

                var target = info is OCIFolder folder ? folder.objectItem
                    : info is OCIItem item ? item.objectItem
                    : null;
                if (target == null || !target.activeSelf) continue;

                target.SetActive(false);
                count++;
            }
            return count;
        }

        /// <summary>
        /// Materials past the mesh's sub mesh count all draw the last sub mesh again, that's how MaterialEditor lays a mosaic copy
        /// over an item. Mosaic materials there are dropped as long as another material still draws that sub mesh; a mosaic material
        /// that is the only one drawing its sub mesh is made invisible instead, as removing it would shift the others onto the wrong sub mesh.
        /// </summary>
        private static int ClearMixed(Renderer renderer, Material[] materials, bool[] censored)
        {
            var mesh = GetMesh(renderer);
            var last = Mathf.Clamp((mesh != null ? mesh.subMeshCount : materials.Length) - 1, 0, materials.Length - 1);
            var tailKept = Enumerable.Range(last, materials.Length - last).Any(i => materials[i] != null && !censored[i]);

            var result = new List<Material>();
            var cleared = 0;
            for (var i = 0; i < materials.Length; i++)
            {
                if (!censored[i])
                {
                    result.Add(materials[i]);
                }
                else if (i >= last && tailKept)
                {
                    cleared++;
                }
                else
                {
                    var copy = new Material(materials[i]) { name = materials[i].name };
                    if (MakeInvisible(copy)) cleared++;
                    result.Add(copy);
                }
            }

            if (cleared > 0) renderer.sharedMaterials = result.ToArray();
            return cleared;
        }

        private static Mesh GetMesh(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned) return skinned.sharedMesh;
            var filter = renderer.GetComponent<MeshFilter>();
            return filter != null ? filter.sharedMesh : null;
        }

        private static readonly string[] TextureProperties = { "_MainTex", "_AlphaMask", "_DetailMask", "_LineMask", "_NormalMap", "_ColorMask" };

        /// <summary>Debug: writes the renderers, materials, shaders and textures of the selected items (all items when none is selected) to the BepInEx log.</summary>
        public static void Dump()
        {
            if (StudioQoLPlugin.IsTyping()) return;

            var studio = Singleton<Studio.Studio>.Instance;
            if (studio == null) return;

            var items = studio.dicInfo.Values.OfType<OCIItem>().Where(x => x.objectItem != null).ToList();
            var selected = new HashSet<TreeNodeObject>(studio.treeNodeCtrl.selectNodes);
            var targets = items.Where(x => selected.Contains(x.treeNodeObject)).ToList();
            if (targets.Count == 0) targets = items;

            // Renderers under a child item are listed with that child, not with its parent
            var owners = items.ToDictionary(x => x.objectItem.transform, x => x);

            var log = StudioQoLPlugin.Logger;
            foreach (var item in targets)
            {
                var root = item.objectItem.transform;
                log.LogInfo("=== Item: " + (item.treeNodeObject != null ? item.treeNodeObject.textName : "?") + " (group " + item.itemInfo.group
                            + ", category " + item.itemInfo.category + ", no " + item.itemInfo.no + ")");

                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (GetOwner(renderer.transform, owners) != item) continue;

                    log.LogInfo("  " + GetPath(renderer.transform, root) + " [" + renderer.GetType().Name + "] enabled=" + renderer.enabled
                                + " active=" + renderer.gameObject.activeInHierarchy);
                    foreach (var m in renderer.sharedMaterials)
                    {
                        if (m == null)
                        {
                            log.LogInfo("    (null material)");
                            continue;
                        }

                        var textures = TextureProperties.Where(p => m.HasProperty(p) && m.GetTexture(p) != null)
                                                        .Select(p => p + "=" + m.GetTexture(p).name).ToArray();
                        log.LogInfo("    " + (IsCensor(m) ? "[MOSAIC] " : "") + m.name + " | shader=" + (m.shader != null ? m.shader.name : "null")
                                    + " | queue=" + m.renderQueue + (textures.Length > 0 ? " | " + string.Join(", ", textures) : ""));
                    }
                }
            }

            log.LogMessage("Dumped " + targets.Count + " item(s) to the log");
        }

        private static OCIItem GetOwner(Transform t, Dictionary<Transform, OCIItem> owners)
        {
            for (; t != null; t = t.parent)
            {
                if (owners.TryGetValue(t, out var item)) return item;
            }
            return null;
        }

        private static string GetPath(Transform t, Transform stop)
        {
            var parts = new List<string>();
            for (; t != null && t != stop; t = t.parent)
                parts.Add(t.name);
            parts.Reverse();
            return parts.Count == 0 ? "(root)" : string.Join("/", parts.ToArray());
        }

        private static bool IsCensor(Material material)
        {
            if (material == null) return false;
            if (material.shader != null && material.shader.name == PixelateShader) return true;

            var name = material.name;
            return name.StartsWith("CensorEffectMat") || name.StartsWith("blur_");
        }

        // MaterialEditor shows property names without the leading underscore, the shaders' real names have it
        private const string AlphaProperty = "_alpha";
        private const string PixelSizeProperty = "_PixelSize";

        private static Shader _alphaShader;

        // Item shaders come from asset bundles, Shader.Find only sees them once one is loaded. Searching every loaded shader is slow,
        // so the result is kept for the following materials and presses
        private static Shader FindAlphaShader()
        {
            if (_alphaShader == null)
                _alphaShader = Shader.Find(AlphaShader) ?? Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(s => s.name == AlphaShader);
            return _alphaShader;
        }

        private static bool MakeInvisible(Material material)
        {
            if (material.shader != null && material.shader.name == AlphaShader && material.GetFloat(AlphaProperty) == 0f) return false;

            var alpha = FindAlphaShader();
            if (alpha != null)
            {
                material.shader = alpha;
                material.SetFloat(AlphaProperty, 0f);
                return true;
            }

            // Pixel size 1 copies the screen back unchanged
            if (material.shader != null && material.shader.name == PixelateShader && material.HasProperty(PixelSizeProperty))
            {
                if (material.GetFloat(PixelSizeProperty) == 1f) return false;
                material.SetFloat(PixelSizeProperty, 1f);
                return true;
            }

            StudioQoLPlugin.Logger.LogWarning("Shader " + AlphaShader + " not found, mosaic material " + material.name + " is left as is");
            return false;
        }
    }
}
