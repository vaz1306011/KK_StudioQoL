using System.Collections.Generic;
using System.Linq;
using Studio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RandomCardPicker
{
    /// <summary>
    /// Stops the scene's j694 Dynamic Bone Colliders from affecting the hair of the selected characters (all characters when none is selected),
    /// both the hair itself and hair made from accessories. The hair no longer sticks to the colliders, nothing else is touched.
    /// Only the DynamicBone collider lists are changed, loading the scene again or changing the hair brings the colliders back.
    /// </summary>
    internal static class HairColliders
    {
        public static void Apply()
        {
            if (IsTyping()) return;

            var studio = Singleton<Studio.Studio>.Instance;
            if (studio == null) return;

            var keyword = RandomCardPickerPlugin.HairColliderKeyword.Value.Trim();
            if (keyword.Length == 0) return;

            var colliders = FindColliders(studio, keyword);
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

                    var count = bone.m_Colliders.RemoveAll(c => c == null || colliders.Contains(c));
                    if (count == 0) continue;
                    bones++;
                    removed += count;
                }
            }

            RandomCardPickerPlugin.Logger.LogMessage(targets.Count + " character(s): removed \"" + keyword + "\" from " + bones + " hair bone(s) (" + removed + " links)");
        }

        // Colliders belonging to a studio item whose name matches, plus any collider whose own object names match in case the item was renamed
        private static HashSet<DynamicBoneCollider> FindColliders(Studio.Studio studio, string keyword)
        {
            var result = new HashSet<DynamicBoneCollider>();

            foreach (var item in studio.dicInfo.Values.OfType<OCIItem>())
            {
                if (item.objectItem == null) continue;
                if (!Matches(item.treeNodeObject != null ? item.treeNodeObject.textName : null, keyword)) continue;
                foreach (var c in item.objectItem.GetComponentsInChildren<DynamicBoneCollider>(true))
                    result.Add(c);
            }

            foreach (var c in Object.FindObjectsOfType<DynamicBoneCollider>())
            {
                if (result.Contains(c)) continue;
                for (var t = c.transform; t != null; t = t.parent)
                {
                    if (!Matches(t.name, keyword)) continue;
                    result.Add(c);
                    break;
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

        private static bool Matches(string text, string keyword)
        {
            return !string.IsNullOrEmpty(text) && text.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsTyping()
        {
            var selected = EventSystem.current?.currentSelectedGameObject;
            return selected != null && selected.GetComponent<InputField>() != null;
        }
    }
}
