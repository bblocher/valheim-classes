using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Inscribe skill in the vanilla Skills panel. It is saved with the character's other skills.
    /// Inscribe Rune of Revive and Inscribe Scroll of Revive both train it once per second while they run,
    /// and each level takes two seconds off either inscription.
    /// </summary>
    public static class InscribeSkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.inscribe";

        /// <summary>Seconds taken off an inscription for each Inscribe level.</summary>
        public const float SecondsPerLevel = 2f;

        /// <summary>
        /// Experience for one second of inscribing, where 1 is what a weapon hit gives its own skill.
        /// At the normal gain rate the first five minute inscription reaches about level 13,
        /// ten reach about 32, and level 100 takes roughly eleven hours of inscribing.
        /// </summary>
        public const float ExperiencePerSecond = 0.5f;

        private static Skills.SkillType type = Skills.SkillType.None;
        private static bool registered;

        /// <summary>The vanilla skill type Jotunn assigned to this custom skill, or None before it is registered.</summary>
        internal static Skills.SkillType SkillType
        {
            get { return type; }
        }

        /// <summary>
        /// Adds the Inscribe skill once. Call it when the plugin starts.
        /// </summary>
        public static void Register()
        {
            if (registered)
            {
                return;
            }

            registered = true;
            SkillConfig config = new SkillConfig();
            config.Identifier = Identifier;
            config.Name = "Inscribe";
            config.Description = "Writing runes and scrolls.";
            config.IncreaseStep = 1f;
            SkillDef row = ScrollRow();
            Sprite icon = row != null ? SkillIcons.SpriteFor(row) : null;
            if (icon != null)
            {
                config.Icon = icon;
            }

            type = SkillManager.Instance.AddSkill(config);
        }

        private static SkillDef ScrollRow()
        {
            foreach (SkillDef skill in SkillCatalog.ForClass("enchanter"))
            {
                if (skill.Op == ScrollOfRevival.Op)
                {
                    return skill;
                }
            }

            return null;
        }

        /// <summary>
        /// The player's Inscribe skill level.
        /// </summary>
        /// <param name="player">The player whose skill is read. Null reads as 0.</param>
        /// <returns>The whole level, from 0 to 100.</returns>
        public static float Level(Player player)
        {
            if (player == null || type == Skills.SkillType.None || player.GetSkills() == null)
            {
                return 0f;
            }

            return Mathf.Clamp(player.GetSkills().GetSkillLevel(type), 0f, 100f);
        }

        /// <summary>
        /// How long an inscription takes this player: the base time less two seconds per Inscribe level, rounded down.
        /// </summary>
        /// <param name="player">The player inscribing. Null uses the base time.</param>
        /// <param name="baseSeconds">The inscription time at Inscribe level 0, in seconds.</param>
        /// <returns>The time in whole seconds, never under 1.</returns>
        public static float Seconds(Player player, float baseSeconds)
        {
            return Mathf.Max(1f, Mathf.Floor(baseSeconds - (SecondsPerLevel * Level(player))));
        }

        /// <summary>
        /// Gives Inscribe experience for one second spent inscribing.
        /// </summary>
        /// <param name="player">The player inscribing. Null does nothing.</param>
        public static void GrantSecond(Player player)
        {
            if (player == null || type == Skills.SkillType.None || player.IsDead())
            {
                return;
            }

            player.RaiseSkill(type, ExperiencePerSecond);
        }
    }
}
