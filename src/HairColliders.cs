using System.Collections.Generic;
using System.Linq;
using Studio;
using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// A switch, off by default: while on, the scene items' Dynamic Bone Colliders whose name matches the configured keywords
    /// (j694 by default) are kept from affecting the hair of every character, both the hair itself and hair made from accessories.
    /// Switching it off puts back the colliders it removed. Only the DynamicBone collider lists are changed, and loading or
    /// resetting the scene switches it off.
    /// </summary>
    internal static class HairColliders
    {
        // While on, the hair is checked this often: new characters and anything that puts the colliders back are caught
        private const float Interval = 0.5f;
        // KKPE puts the colliders back on a changed character's hair right away and again one and two frames later,
        // so the first frames after a change are all checked
        private const int FramesAfterChange = 10;

        // What was removed from each hair bone, put back when switched off
        private static readonly Dictionary<DynamicBone, HashSet<DynamicBoneCollider>> Removed = new Dictionary<DynamicBone, HashSet<DynamicBoneCollider>>();

        private static float _nextCheck;
        private static int _changeFrame = -1;
        private static int _removedSinceChange;

        public static bool Blocking { get; private set; }

        /// <summary>The hotkey.</summary>
        public static void Toggle()
        {
            if (StudioQoLPlugin.IsTyping()) return;
            // The user has found the switch, no need to ask about it in this scene any more
            ColliderPrompt.Skip();
            if (Blocking) Unblock();
            else Block();
        }

        public static void Block()
        {
            var studio = Singleton<Studio.Studio>.Instance;
            if (studio == null) return;

            Blocking = true;
            int bones;
            var removed = Enforce(studio, out bones);
            StudioQoLPlugin.Logger.LogMessage("Hair collider block ON: removed \"" + StudioQoLPlugin.HairColliderKeywords.Value + "\" from " + bones + " hair bone(s) (" + removed + " links)");
        }

        private static void Unblock()
        {
            var restored = 0;
            foreach (var pair in Removed)
            {
                // Bones of replaced characters and deleted colliders are gone, nothing to put back there
                if (pair.Key == null || pair.Key.m_Colliders == null) continue;

                foreach (var c in pair.Value)
                {
                    if (c == null || pair.Key.m_Colliders.Contains(c)) continue;
                    pair.Key.m_Colliders.Add(c);
                    restored++;
                }
            }

            Reset();
            StudioQoLPlugin.Logger.LogMessage("Hair collider block OFF: restored " + restored + " links");
        }

        /// <summary>Switches off without putting anything back, for when the scene is thrown away.</summary>
        public static void Reset()
        {
            Blocking = false;
            Removed.Clear();
            _changeFrame = -1;
        }

        /// <summary>A character was changed: its new hair is freed as soon as the colliders show up on it.</summary>
        public static void OnCharacterChanged()
        {
            if (!Blocking) return;
            _changeFrame = Time.frameCount;
            _removedSinceChange = 0;
        }

        public static void Update()
        {
            if (!Blocking) return;

            var changing = _changeFrame >= 0;
            if (!changing && Time.unscaledTime < _nextCheck) return;

            var studio = Singleton<Studio.Studio>.Instance;
            if (studio == null) return;

            int bones;
            var removed = Enforce(studio, out bones);
            if (!changing) return;

            _removedSinceChange += removed;
            if (Time.frameCount - _changeFrame < FramesAfterChange) return;
            _changeFrame = -1;
            if (_removedSinceChange > 0)
                StudioQoLPlugin.Logger.LogMessage("Hair collider block still ON: removed " + _removedSinceChange + " links from the changed character");
        }

        /// <summary>Whether the scene has a collider that blocking would remove from the hair.</summary>
        public static bool SceneHasColliders()
        {
            var studio = Singleton<Studio.Studio>.Instance;
            return studio != null && FindColliders(studio, GetKeywords()).Count > 0;
        }

        /// <summary>Removes the matching colliders from the hair of every character. Returns the links removed.</summary>
        private static int Enforce(Studio.Studio studio, out int bones)
        {
            _nextCheck = Time.unscaledTime + Interval;
            bones = 0;

            var colliders = FindColliders(studio, GetKeywords());
            if (colliders.Count == 0) return 0;

            var removed = 0;
            foreach (var chara in studio.dicInfo.Values.OfType<OCIChar>())
            {
                if (chara.charInfo == null) continue;

                foreach (var bone in GetHairBones(chara.charInfo))
                {
                    if (bone.m_Colliders == null) continue;

                    var found = bone.m_Colliders.Where(c => c != null && colliders.Contains(c)).ToList();
                    if (found.Count == 0) continue;

                    HashSet<DynamicBoneCollider> record;
                    if (!Removed.TryGetValue(bone, out record))
                        Removed[bone] = record = new HashSet<DynamicBoneCollider>();
                    record.UnionWith(found);

                    removed += bone.m_Colliders.RemoveAll(c => c != null && colliders.Contains(c));
                    bones++;
                }
            }

            return removed;
        }

        private static string[] GetKeywords()
        {
            return StudioQoLPlugin.HairColliderKeywords.Value.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        }

        /// <summary>Debug: writes the selected characters' own colliders and the settings of their hair bones to the BepInEx log.</summary>
        public static void Dump()
        {
            if (StudioQoLPlugin.IsTyping()) return;

            var studio = Singleton<Studio.Studio>.Instance;
            if (studio == null) return;

            var log = StudioQoLPlugin.Logger;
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

            StudioQoLPlugin.Logger.LogMessage("Dumped " + targets.Count + " character(s) to the log");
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
