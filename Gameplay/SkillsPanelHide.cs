using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Hides skills the player has never trained from the vanilla Skills panel.
    /// Reading a skill level with GetSkillLevel adds a level 0 row to the player's skill data, and the mod reads
    /// Elemental Magic, Blood Magic, and its own custom skills that way, so those rows showed at 0 before any use.
    /// Only the panel rows are hidden. No skill data is removed or reset.
    /// </summary>
    [HarmonyPatch(typeof(SkillsDialog), nameof(SkillsDialog.Setup))]
    internal static class SkillsPanelHide
    {
        private static bool IsWatched(Skills.SkillType skill)
        {
            if (skill == Skills.SkillType.ElementalMagic || skill == Skills.SkillType.BloodMagic)
            {
                return true;
            }

            return (NatureSkill.SkillType != Skills.SkillType.None && skill == NatureSkill.SkillType)
                || (DivinitySkill.SkillType != Skills.SkillType.None && skill == DivinitySkill.SkillType)
                || (TrackingSkill.SkillType != Skills.SkillType.None && skill == TrackingSkill.SkillType)
                || (PickPocketSkill.SkillType != Skills.SkillType.None && skill == PickPocketSkill.SkillType)
                || (InstrumentsSkill.SkillType != Skills.SkillType.None && skill == InstrumentsSkill.SkillType)
                || (InscribeSkill.SkillType != Skills.SkillType.None && skill == InscribeSkill.SkillType)
                || (BindWoundsSkill.SkillType != Skills.SkillType.None && skill == BindWoundsSkill.SkillType)
                || (SafeFallSkill.SkillType != Skills.SkillType.None && skill == SafeFallSkill.SkillType)
                || (EnchantmentSkill.SkillType != Skills.SkillType.None && skill == EnchantmentSkill.SkillType);
        }

        /// <summary>
        /// Hides untrained watched skills and closes the gaps in the list.
        /// </summary>
        /// <param name="__instance">The skills dialog that just rebuilt its rows.</param>
        /// <param name="player">The player whose skills are on screen.</param>
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(SkillsDialog __instance, Player player)
        {
            if (__instance == null || player == null || player.GetSkills() == null)
            {
                return;
            }

            List<GameObject> rows = Traverse.Create(__instance).Field("m_elements").GetValue<List<GameObject>>();
            if (rows == null)
            {
                return;
            }

            float spacing = __instance.m_spacing;
            List<Skills.Skill> list = player.GetSkills().GetSkillList();
            int shown = 0;
            int count = list.Count < rows.Count ? list.Count : rows.Count;
            for (int i = 0; i < count; i++)
            {
                GameObject row = rows[i];
                Skills.Skill skill = list[i];
                if (row == null)
                {
                    continue;
                }

                bool hide = skill != null && skill.m_info != null && IsWatched(skill.m_info.m_skill) && skill.m_level <= 0f && skill.m_accumulator <= 0f;
                if (hide)
                {
                    row.SetActive(false);
                    continue;
                }

                RectTransform rect = row.transform as RectTransform;
                if (rect != null)
                {
                    rect.anchoredPosition = new Vector2(0f, -shown * spacing);
                }

                shown++;
            }

            RectTransform root = __instance.m_listRoot;
            if (root != null && shown < list.Count)
            {
                // Keep the panel from scrolling through empty space left by hidden rows, but never shrink below the visible area.
                RectTransform view = __instance.m_listRoot.parent as RectTransform;
                float minSize = view != null ? view.rect.height : 0f;
                root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(shown * spacing, minSize));
            }
        }
    }
}
