using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vanilla Fists skill (Unarmed) to the Monk's hand-to-hand abilities, on top of their class level.
    /// Every multiplier is 1 + k * Fists / 100, so Fists 0 keeps the level-only value.
    /// </summary>
    internal static partial class MonkFists
    {
        internal const string CelestialButton = "celestialfists";
        internal const string CelestialStatus = "vc_mnk_celestial";
        private const string LevelKey = "vc_mnk_fists";
        private const float StrikeK = 0.20f;
        private const float PassiveK = 0.30f;
        private const float SpeedK = 0.15f;
        private const float StunK = 0.15f;
        private const float RiseTimeK = 0.20f;
        private const float CelestialK = 0.20f;
        private const float CelestialDurationK = 0.25f;

        private static float Level(Player player)
        {
            if (player == null || ClassSave.GetClassId(player) != "monk")
            {
                return 0f;
            }

            if (player == Player.m_localPlayer)
            {
                return player.GetSkills() != null ? Mathf.Clamp(player.GetSkillLevel(Skills.SkillType.Unarmed), 0f, 100f) : 0f;
            }

            // Skills only exist on their owner's client, so the host reads the value that client published.
            ZNetView view = GameRefs.View(player);
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo == null ? 0f : Mathf.Clamp(zdo.GetFloat(LevelKey, 0f), 0f, 100f);
        }

        private static float Factor(Player player, float k)
        {
            return 1f + (k * Level(player) / 100f);
        }

        // Jab, Tiger Claw, Double Attack, Round Kick, Dragon Punch, Kick, and Flying Kick.
        /// <summary>
        /// The player's vanilla Unarmed (Fists) skill, from 0 to 100.
        /// </summary>
        /// <param name="player">The monk whose Fists skill is read. Null reads as 0.</param>
        /// <returns>The Fists skill level.</returns>
        internal static float Unarmed(Player player)
        {
            return Level(player);
        }

        internal static float Strike(Player player, SkillDef skill)
        {
            if (player == null || skill == null || skill.ClassId != "monk")
            {
                return 1f;
            }

            bool strike = skill.Op == "monkstrike"
                || (skill.Button == "jab" && skill.Op == "bolt")
                || (skill.Button == "palm" && skill.Op == "burst")
                || ((skill.Button == "kick" || skill.Button == "flykick") && skill.Op == "stun");
            return strike ? Factor(player, StrikeK) : 1f;
        }

        internal static float Stun(Player player, SkillDef skill)
        {
            if (player == null || skill == null || skill.ClassId != "monk" || skill.Op != "stun"
                || (skill.Button != "kick" && skill.Button != "flykick"))
            {
                return 1f;
            }

            return Factor(player, StunK);
        }

        internal static bool IsCelestial(SkillDef skill)
        {
            return skill != null && skill.ClassId == "monk" && skill.Button == CelestialButton;
        }

        internal static bool IsFlurry(SkillDef skill)
        {
            return skill != null && skill.ClassId == "monk" && skill.Button == "flurry";
        }

        internal static float Speed(Player player, SkillDef skill)
        {
            return player != null && (IsFlurry(skill) || IsCelestial(skill))
                ? Factor(player, SpeedK)
                : 1f;
        }

        internal static float Duration(Player player, SkillDef skill)
        {
            return player != null && IsCelestial(skill)
                ? Factor(player, CelestialDurationK)
                : 1f;
        }

        internal static float Passive(Player player, SkillDef skill, string key)
        {
            if (player == null || skill == null || skill.ClassId != "monk")
            {
                return 1f;
            }

            if (skill.Button == "discipline" && key == "unarmed")
            {
                return Factor(player, PassiveK);
            }

            if (skill.Button == "flow" && key == "mnkFlow")
            {
                return Factor(player, PassiveK);
            }

            if (skill.Button == "rise" && key == "mnkRiseHit")
            {
                return Factor(player, PassiveK);
            }

            if (skill.Button == "rise" && key == "mnkRise")
            {
                return Factor(player, RiseTimeK);
            }

            return 1f;
        }

        internal static float Celestial(Player player)
        {
            return Factor(player, CelestialK);
        }

        // Writes the local Monk's Fists level where the host can read it.
        internal static void Publish(Player player)
        {
            if (player == null || player != Player.m_localPlayer || player.GetSkills() == null || ClassSave.GetClassId(player) != "monk")
            {
                return;
            }

            ZNetView view = GameRefs.View(player);
            ZDO zdo = view != null && view.IsValid() && view.IsOwner() ? view.GetZDO() : null;
            if (zdo == null)
            {
                return;
            }

            float level = Level(player);
            if (Mathf.Abs(zdo.GetFloat(LevelKey, -1f) - level) > 0.01f)
            {
                zdo.Set(LevelKey, level);
            }
        }
    }
}
