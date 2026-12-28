using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Safe Fall skill in the vanilla Skills panel. It is saved with the character's other skills.
    /// It is not tied to one class: any class that later learns a Safe Fall passive can train and use it.
    /// Right now only the Rogue's Safe Fall passive knows it.
    /// A landing that would deal fall damage trains it, once the passive is known.
    /// </summary>
    public static class SafeFallSkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.safefall";

        // Vanilla fall damage starts once the drop is more than 4 meters.
        private const float MinFallHeight = 4f;
        private const float FallHeightSpan = 16f;
        private const float MaxFallDamage = 100f;

        // Experience for one damaging landing, the same amount one jump gives Jump.
        private const float FallExperience = 1f;

        private static readonly AccessTools.FieldRef<Character, float> AltitudeRef = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");
        private static readonly AccessTools.FieldRef<Character, bool> GroundContactRef = AccessTools.FieldRefAccess<Character, bool>("m_groundContact");

        private static Skills.SkillType type = Skills.SkillType.None;
        private static bool registered;

        /// <summary>
        /// Adds the Safe Fall skill once. Call it when the plugin starts.
        /// </summary>
        public static void Register()
        {
            if (registered)
            {
                return;
            }

            registered = true;
            SkillDef row = null;
            foreach (SkillDef skill in SkillCatalog.ForClass("rogue"))
            {
                if (skill.Button == "safefall")
                {
                    row = skill;
                    break;
                }
            }

            SkillConfig config = new SkillConfig();
            config.Identifier = Identifier;
            config.Name = "Safe Fall";
            config.Description = row != null ? row.Text : string.Empty;
            config.IncreaseStep = 1f;
            Sprite icon = row != null ? SkillIcons.SpriteFor(row) : null;
            if (icon != null)
            {
                config.Icon = icon;
            }

            type = SkillManager.Instance.AddSkill(config);
        }

        /// <summary>
        /// The player's Safe Fall skill level.
        /// </summary>
        /// <param name="player">The player whose skill is read. Null reads as 0.</param>
        /// <returns>The level, from 0 to 100.</returns>
        public static float Level(Player player)
        {
            if (player == null || type == Skills.SkillType.None || player.GetSkills() == null)
            {
                return 0f;
            }

            return Mathf.Clamp(player.GetSkills().GetSkillLevel(type), 0f, 100f);
        }

        /// <summary>
        /// Whether this player knows a Safe Fall passive, and so can train the Safe Fall skill.
        /// Only the Rogue's Safe Fall passive counts today. Add another class here when it gets one.
        /// </summary>
        /// <param name="player">The player to check. Null does not know it.</param>
        /// <returns>True when the player currently knows a Safe Fall passive.</returns>
        public static bool KnowsSafeFall(Player player)
        {
            if (player == null)
            {
                return false;
            }

            return ClassSave.GetClassId(player) == "rogue" && SkillMath.Best(player, "safefall") != null;
        }

        /// <summary>
        /// The share of fall damage a Safe Fall passive removes: 10% at skill 0, rising in a straight line to 100% at skill 100.
        /// </summary>
        /// <param name="player">The player who fell.</param>
        /// <returns>A reduction from 0.10 to 1.</returns>
        public static float Reduction(Player player)
        {
            float skill = Level(player);
            return Mathf.Clamp01(0.10f + (0.90f * (skill / 100f)));
        }

        /// <summary>
        /// Called just before the game measures a landing. Trains Safe Fall when this landing is a drop
        /// that would deal fall damage before any reduction, and the player knows a Safe Fall passive.
        /// </summary>
        /// <param name="character">The character checking for ground.</param>
        public static void NoteLanding(Character character)
        {
            Player player = character as Player;
            if (player == null || player != Player.m_localPlayer || type == Skills.SkillType.None)
            {
                return;
            }

            if (!GroundContactRef(character) || player.IsDead() || player.IsTeleporting())
            {
                return;
            }

            float fallen = Mathf.Max(0f, AltitudeRef(character) - player.transform.position.y);
            if (fallen <= MinFallHeight)
            {
                return;
            }

            float raw = Mathf.Clamp01((fallen - MinFallHeight) / FallHeightSpan) * MaxFallDamage;
            if (raw <= 0f || !KnowsSafeFall(player))
            {
                return;
            }

            player.RaiseSkill(type, FallExperience);
        }
    }

    /// <summary>
    /// Watches landings after Blink and Crashing Leap have cleared a fall they suppress,
    /// and before the game resets the fall height.
    /// </summary>
    [HarmonyPatch(typeof(Character), "UpdateGroundContact")]
    public static class SafeFallXpPatch
    {
        /// <summary>
        /// Trains Safe Fall for a landing from a height that would deal fall damage.
        /// </summary>
        /// <param name="__instance">The character checking for ground.</param>
        [HarmonyPriority(Priority.Last)]
        public static void Prefix(Character __instance)
        {
            SafeFallSkill.NoteLanding(__instance);
        }
    }
}
