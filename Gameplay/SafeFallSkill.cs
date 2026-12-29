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
    /// The Rogue, Monk, and Ranger Safe Fall passives know it.
    /// It removes a flat 1 fall damage per skill level, up to 100 at skill 100.
    /// A landing trains it only when the fall still deals damage after that reduction and any fall aura,
    /// and the experience is the damage taken divided by 10.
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
        /// <summary>The vanilla skill type Jotunn assigned to this custom skill, or None before it is registered.</summary>
        internal static Skills.SkillType SkillType
        {
            get { return type; }
        }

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
        /// The Rogue, Monk, and Ranger Safe Fall passives count.
        /// </summary>
        /// <param name="player">The player to check. Null does not know it.</param>
        /// <returns>True when the player currently knows a Safe Fall passive.</returns>
        public static bool KnowsSafeFall(Player player)
        {
            return SkillMath.HasSafeFall(player);
        }

        /// <summary>
        /// The flat fall damage Safe Fall removes: 1 per Safe Fall skill level, so 0 at skill 0 and 100 at skill 100.
        /// </summary>
        /// <param name="player">The player who fell.</param>
        /// <returns>Fall damage removed, from 0 to 100.</returns>
        public static float FlatReduction(Player player)
        {
            return Mathf.Clamp(Level(player), 0f, 100f);
        }

        /// <summary>
        /// Called just before the game measures a landing. Trains Safe Fall when this landing still deals fall damage
        /// after the flat Safe Fall reduction and any fall aura, and the player knows a Safe Fall passive.
        /// Experience is the fall damage taken divided by 10. A fall that deals no damage gives none.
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

            float taken = raw;
            if (player.GetSEMan() != null)
            {
                player.GetSEMan().ModifyFallDamage(raw, ref taken);
            }
            else
            {
                taken = Mathf.Max(0f, raw - FlatReduction(player));
            }

            if (taken <= 0.01f)
            {
                return;
            }

            player.RaiseSkill(type, taken / 10f);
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
        /// Trains Safe Fall for a landing that still deals fall damage after Safe Fall.
        /// </summary>
        /// <param name="__instance">The character checking for ground.</param>
        [HarmonyPriority(Priority.Last)]
        public static void Prefix(Character __instance)
        {
            SafeFallSkill.NoteLanding(__instance);
        }
    }
}
