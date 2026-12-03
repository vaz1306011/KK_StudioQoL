using System.Collections.Generic;
using System.Linq;
using Studio;
using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// Removes the mosaic from the scene items: materials using the Custom/Pixelate shader, or named CensorEffectMat* / blur_*.
    /// Only the mosaic itself is hidden: a renderer made only of mosaic materials is turned off, a renderer that mixes them with
    /// other materials keeps those and only the mosaic materials are made invisible. The items stay visible, so an item whose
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
                var instances = renderer.materials;
                for (var i = 0; i < instances.Length; i++)
                {
                    if (censored[i] && MakeInvisible(instances[i]))
                        cleared++;
                }
            }

            if (StudioQoLPlugin.RemoveFrame.Value)
            {
                var frame = Object.FindObjectOfType<FrameCtrl>();
                if (frame != null) frame.Load("");
            }

            StudioQoLPlugin.Logger.LogMessage(hidden + cleared == 0
                ? "No mosaic found in the scene"
                : "Removed mosaic: " + hidden + " renderer(s) hidden, " + cleared + " material(s) cleared");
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

        private static bool MakeInvisible(Material material)
        {
            if (material.shader != null && material.shader.name == PixelateShader)
            {
                if (material.GetFloat("PixelSize") == 1f) return false;
                material.SetFloat("PixelSize", 1f);
                return true;
            }

            if (material.shader != null && material.shader.name == AlphaShader && material.GetFloat("alpha") == 0f) return false;

            // Item shaders come from asset bundles, Shader.Find only sees them once one is loaded
            var alpha = Shader.Find(AlphaShader) ?? Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(s => s.name == AlphaShader);
            if (alpha == null)
            {
                StudioQoLPlugin.Logger.LogWarning("Shader " + AlphaShader + " not found, mosaic material " + material.name + " is left as is");
                return false;
            }

            material.shader = alpha;
            material.SetFloat("alpha", 0f);
            return true;
        }
    }
}
