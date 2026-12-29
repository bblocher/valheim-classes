using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Tracking skill in the vanilla Skills panel. It is saved with the character's other skills.
    /// It is not tied to one class: any class that later gets a Track active can train and use it.
    /// Right now only the Ranger's Track active trains it, once per second while Track is running.
    /// Both character level and Tracking skill level increase how far creatures show on the map while Track is running.
    /// </summary>
    public static class TrackingSkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.tracking";

        /// <summary>Base map range in meters while Track runs at character level 0 and Tracking level 0.</summary>
        public const float BaseRange = 30f;

        /// <summary>Additional map range in meters contributed by character level at level 80.</summary>
        public const float CharacterLevelRange = 50f;

        /// <summary>Additional map range in meters contributed by Tracking skill level at level 100.</summary>
        public const float TrackingLevelRange = 80f;

        /// <summary>Maximum map range in meters at character level 80 and Tracking level 100.</summary>
        public const float MaxRange = BaseRange + CharacterLevelRange + TrackingLevelRange;

        /// <summary>Seconds of active Track between Tracking experience grants.</summary>
        public const float ExperienceInterval = 1f;

        // Experience for one second of active Track, the same amount one weapon hit gives its own skill.
        private const float TickExperience = 1f;

        private static Skills.SkillType type = Skills.SkillType.None;
        /// <summary>The vanilla skill type Jotunn assigned to this custom skill, or None before it is registered.</summary>
        internal static Skills.SkillType SkillType
        {
            get { return type; }
        }

        private static bool registered;

        /// <summary>
        /// Adds the Tracking skill once. Call it when the plugin starts.
        /// </summary>
        public static void Register()
        {
            if (registered)
            {
                return;
            }

            registered = true;
            SkillDef row = TrackRow();
            SkillConfig config = new SkillConfig();
            config.Identifier = Identifier;
            config.Name = "Tracking";
            config.Description = "Grows while Track is active. A higher level shows creatures on the map from farther away.";
            config.IncreaseStep = 1f;
            Sprite icon = row != null ? SkillIcons.SpriteFor(row) : null;
            if (icon != null)
            {
                config.Icon = icon;
            }

            type = SkillManager.Instance.AddSkill(config);
        }

        private static SkillDef TrackRow()
        {
            foreach (SkillDef skill in SkillCatalog.ForClass("ranger"))
            {
                if (skill.Button == "track")
                {
                    return skill;
                }
            }

            return null;
        }

        /// <summary>
        /// The player's Tracking skill level.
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
        /// How far from the player creatures show on the map while Track is active:
        /// 30 m base, plus up to 50 m from character class level (0-80), plus up to 80 m from Tracking skill (0-100),
        /// reaching 160 m at character level 80 and Tracking 100.
        /// </summary>
        /// <param name="player">The player who is tracking.</param>
        /// <returns>The range in meters.</returns>
        public static float Range(Player player)
        {
            float classShare = player != null ? Mathf.Clamp(Progress.GetLevel(player), 0, 80) / 80f : 0f;
            float trackingShare = Level(player) / 100f;
            return BaseRange + (CharacterLevelRange * classShare) + (TrackingLevelRange * trackingShare);
        }

        /// <summary>
        /// Gives Tracking experience for one second of active Track.
        /// </summary>
        /// <param name="player">The player whose Track is active. Null does nothing.</param>
        public static void GrantTick(Player player)
        {
            if (player == null || type == Skills.SkillType.None || player.IsDead())
            {
                return;
            }

            player.RaiseSkill(type, TickExperience);
        }
    }
}
