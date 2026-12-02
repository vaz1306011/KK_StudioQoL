using System.Collections.Generic;
using System.Linq;
using Studio;
using UnityEngine;

namespace RandomCardPicker
{
    /// <summary>
    /// Stops the scene items' Dynamic Bone Colliders whose name matches the configured keywords (j694 by default) from affecting the hair of the selected characters (all characters when none is selected),
    /// both the hair itself and hair made from accessories. The hair no longer sticks to the colliders, nothing else is touched.
    /// Only the DynamicBone collider lists are changed, loading the scene again or changing the hair brings the colliders back.
    /// </summary>
    internal static class HairColliders
    {
        public static void Apply()
        {
            if (RandomCardPickerPlugin.IsTyping()) return;

            var studio = Singleton<Studio.Studio>.Instance;
            if (studio == null) return;

            var keyword = RandomCardPickerPlugin.HairColliderKeywords.Value;
            var keywords = keyword.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            if (keywords.Length == 0) return;

            var colliders = FindColliders(studio, keywords);
            if (colliders.Count == 0)
            {
                RandomCardPickerPlugin.Logger.LogMessage("No \"" + keyword + "\" collider found in the scene");
                return;
            }

            var charas = studio.dicInfo.Values.OfType<OCIChar>().ToList();
            var selected = new HashSet<TreeNodeObject>(studio.treeNodeCtrl.selectNodes);
            var targets = charas.Where(x => selected.Contains(x.treeNodeObject)).ToList();
            if (targets.Count == 0) targets = charas;

            var bones = 0;
            var removed = 0;
            foreach (var chara in targets)
            {
                foreach (var bone in GetHairBones(chara.charInfo))
                {
                    if (bone.m_Colliders == null) continue;

                    // Destroyed colliders are dropped too, but only the scene's colliders count as removed
                    var count = bone.m_Colliders.RemoveAll(c => c != null && colliders.Contains(c));
                    bone.m_Colliders.RemoveAll(c => c == null);
                    if (count == 0) continue;
                    bones++;
                    removed += count;
                }
            }

            RandomCardPickerPlugin.Logger.LogMessage(targets.Count + " character(s): removed \"" + keyword + "\" from " + bones + " hair bone(s) (" + removed + " links)");
        }

        /// <summary>Debug: writes the selected characters' own colliders and the settings of their hair bones to the BepInEx log.</summary>
        public static void Dump()
        {
            if (RandomCardPickerPlugin.IsTyping()) return;

            var studio = Singleton<Studio.Studio>.Instance;
            if (studio == null) return;

            var log = RandomCardPickerPlugin.Logger;
            var selected = new HashSet<TreeNodeObject>(studio.treeNodeCtrl.selectNodes);
            var targets = studio.dicInfo.Values.OfType<OCIChar>().Where(x => selected.Contains(x.treeNodeObject)).ToList();
            if (targets.Count == 0)
            {
                log.LogMessage("Select a character first");
                return;
            }

            foreach (var chara in targets)
            {
                var cha = chara.charInfo;
                log.LogInfo("=== Hair collider dump: " + cha.chaFile.parameter.fullname + " ===");

                log.LogInfo("-- Colliders under the character");
                foreach (var c in cha.GetComponentsInChildren<DynamicBoneCollider>(true))
                    log.LogInfo("  " + GetPath(c.transform, cha.transform) + " | center=" + c.m_Center + " radius=" + c.m_Radius + " height=" + c.m_Height
                                + " dir=" + c.m_Direction + " bound=" + c.m_Bound + " active=" + c.gameObject.activeInHierarchy + " enabled=" + c.enabled);

                log.LogInfo("-- Hair bones");
                foreach (var bone in GetHairBones(cha))
                {
                    var list = bone.m_Colliders == null ? "null" : string.Join(", ", bone.m_Colliders.Select(c => c == null ? "(null)" : c.name).ToArray());
                    log.LogInfo("  " + GetPath(bone.transform, cha.transform) + " | root=" + (bone.m_Root != null ? bone.m_Root.name : "null")
                                + " radius=" + bone.m_Radius + " stiffness=" + bone.m_Stiffness + " elasticity=" + bone.m_Elasticity + " damping=" + bone.m_Damping
                                + " inert=" + bone.m_Inert + " colliders(" + (bone.m_Colliders == null ? 0 : bone.m_Colliders.Count) + ")=[" + list + "]");
                }
            }

            RandomCardPickerPlugin.Logger.LogMessage("Dumped " + targets.Count + " character(s) to the log");
        }

        private static string GetPath(Transform t, Transform stop)
        {
            var parts = new List<string>();
            for (; t != null && t != stop; t = t.parent)
                parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        private static HashSet<DynamicBoneCollider> FindColliders(Studio.Studio studio, string[] keywords)
        {
            var result = new HashSet<DynamicBoneCollider>();

            // Only colliders on scene items, the characters' own colliders are never touched
            foreach (var item in studio.dicInfo.Values.OfType<OCIItem>())
            {
                if (item.objectItem == null) continue;

                var itemMatches = Matches(item.treeNodeObject != null ? item.treeNodeObject.textName : null, keywords);
                foreach (var c in item.objectItem.GetComponentsInChildren<DynamicBoneCollider>(true))
                {
                    if (itemMatches || Matches(c.name, keywords))
                        result.Add(c);
                }
            }

            return result;
        }

        private static IEnumerable<DynamicBone> GetHairBones(ChaControl chara)
        {
            var roots = new List<GameObject>();
            if (chara.objHair != null)
                roots.AddRange(chara.objHair.Where(x => x != null));

            // Hair made from accessories: an accessory that carries hair renderers or the hair component
            if (chara.objAccessory != null)
            {
                for (var i = 0; i < chara.objAccessory.Length; i++)
                {
                    var obj = chara.objAccessory[i];
                    if (obj == null) continue;

                    var acs = obj.GetComponent<ChaAccessoryComponent>();
                    if (obj.GetComponent<ChaCustomHairComponent>() != null || (acs != null && acs.rendHair != null && acs.rendHair.Length > 0))
                        roots.Add(obj);
                }
            }

            return roots.SelectMany(r => r.GetComponentsInChildren<DynamicBone>(true)).Distinct();
        }

        private static bool Matches(string text, string[] keywords)
        {
            return !string.IsNullOrEmpty(text) && keywords.Any(k => text.IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
