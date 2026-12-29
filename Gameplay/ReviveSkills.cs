using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Applies the part of the vanilla death skill penalty that a revive spell does not give back.
    /// Going down never runs Player.OnDeath, so a revived player has lost nothing yet. A revive that
    /// returns restore% of lost skill experience therefore leaves the player with (1 - restore%) of the
    /// penalty they would have taken had they died: each skill loses that share of its death level loss,
    /// and keeps restore% of the progress toward its next level, which death would have cleared.
    /// </summary>
    public static class ReviveSkills
    {
        /// <summary>Share of lost skill experience Paladin and Cleric Resurrection gives back.</summary>
        public const float ResurrectionRestore = 0.90f;

        /// <summary>Share of lost skill experience Paladin and Cleric Revive gives back.</summary>
        public const float ReviveRestore = 0.35f;

        private static readonly FieldInfo SkillDataField = AccessTools.Field(typeof(Skills), "m_skillData");
        private static readonly FieldInfo TimeSinceDeathField = AccessTools.Field(typeof(Player), "m_timeSinceDeath");

        // Penalty terms fixed when the local player went down, in force only while that downed state is being settled.
        private static bool pinned;
        private static bool pinnedReset;
        private static float pinnedRate;

        internal static float TimeSinceDeath(Player player)
        {
            if (player == null || TimeSinceDeathField == null)
            {
                return 999999f;
            }

            object raw = TimeSinceDeathField.GetValue(player);
            return raw is float ? (float)raw : 999999f;
        }

        internal static void SetTimeSinceDeath(Player player, float seconds)
        {
            if (player != null && TimeSinceDeathField != null)
            {
                TimeSinceDeathField.SetValue(player, seconds);
            }
        }

        internal static bool WorldResetsSkills()
        {
            return ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(GlobalKeys.DeathSkillsReset);
        }

        // Fixes the terms of the pending death penalty while a downed state is settled by a revive or a real death.
        internal static void Pin(Player player, float timeSinceDeath, bool reset, float rate)
        {
            SetTimeSinceDeath(player, timeSinceDeath);
            pinned = true;
            pinnedReset = reset;
            pinnedRate = rate;
        }

        internal static void Unpin()
        {
            pinned = false;
        }

        /// <summary>
        /// Returns the share of lost skill experience a raise spell gives back.
        /// </summary>
        /// <param name="skill">The raise spell being cast. Null means no restore.</param>
        /// <returns>0.35 for Revive, 0.90 for Resurrection, and 0 when the spell is not a raise.</returns>
        public static float RestoreFor(ValheimClasses.Catalog.SkillDef skill)
        {
            if (skill == null || skill.Op != "raise")
            {
                return 0f;
            }

            return skill.Button == "revive" ? ReviveRestore : ResurrectionRestore;
        }

        /// <summary>
        /// Leaves the revived local player with the unrestored part of the death skill penalty and tells them what came back.
        /// </summary>
        /// <param name="player">The revived local player.</param>
        /// <param name="restore">Share of lost skill experience the revive gives back, from 0 to 1. Zero changes nothing.</param>
        public static void ApplyOnRevive(Player player, float restore)
        {
            restore = Mathf.Clamp01(restore);
            if (player == null || player != Player.m_localPlayer || restore <= 0f)
            {
                return;
            }

            Skills skills = player.GetSkills();
            if (skills == null || SkillDataField == null)
            {
                return;
            }

            // A soft death (dying again within the hard death cooldown) or the DeathSkillsReset world key
            // changes what death does; mirror Player.OnDeath so a revive never costs more than dying would.
            bool reset = pinned ? pinnedReset : WorldResetsSkills();
            if (!reset && !HardDeath(player))
            {
                return;
            }

            Dictionary<Skills.SkillType, Skills.Skill> data = SkillDataField.GetValue(skills) as Dictionary<Skills.SkillType, Skills.Skill>;
            if (data == null)
            {
                return;
            }

            float factor = skills.m_DeathLowerFactor * (pinned ? pinnedRate : Game.m_skillReductionRate);
            float keep = SkillMath.Aura(player, "skillKeep");
            if (keep > 0f)
            {
                factor *= 1f - Mathf.Clamp(keep, 0f, 0.75f);
            }

            float kept = 1f - restore;
            if (reset)
            {
                // Death would wipe every skill, so keep only the restored share of each.
                foreach (KeyValuePair<Skills.SkillType, Skills.Skill> entry in data)
                {
                    if (entry.Value != null)
                    {
                        entry.Value.m_level *= restore;
                        entry.Value.m_accumulator *= restore;
                    }
                }

                EffectVisuals.Say(player, "Restored " + Mathf.RoundToInt(restore * 100f) + "% of lost skill experience.");
                return;
            }

            foreach (KeyValuePair<Skills.SkillType, Skills.Skill> entry in data)
            {
                Skills.Skill skill = entry.Value;
                if (skill == null)
                {
                    continue;
                }

                skill.m_level = Mathf.Max(0f, skill.m_level - (skill.m_level * factor * kept));
                skill.m_accumulator *= restore;
            }

            EffectVisuals.Say(player, "Restored " + Mathf.RoundToInt(restore * 100f) + "% of lost skill experience.");
        }

        private static bool HardDeath(Player player)
        {
            if (TimeSinceDeathField == null)
            {
                return true;
            }

            object raw = TimeSinceDeathField.GetValue(player);
            float since = raw is float ? (float)raw : 999999f;
            return since > player.m_hardDeathCooldown;
        }
    }
}
