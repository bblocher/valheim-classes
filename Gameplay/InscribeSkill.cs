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
    /// At the normal skill-gain rate the first level takes 34 seconds and each level takes 1% longer than the one before.
    /// Level 100 arrives during the 35th inscription.
    /// </summary>
    public static class InscribeSkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.inscribe";

        /// <summary>Seconds taken off an inscription for each Inscribe level.</summary>
        public const float SecondsPerLevel = 2f;

        /// <summary>Seconds of writing for level 0 at the normal skill-gain rate. Each level multiplies this by <see cref="LevelGrowth"/>.</summary>
        private const float BaseLevelSeconds = 34f;

        /// <summary>Each Inscribe level takes this much longer to write than the level before it.</summary>
        private const float LevelGrowth = 1.01f;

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
        /// The game's next-level cost is spread over 34 seconds at level 0, and that time grows by 1% each level.
        /// </summary>
        /// <param name="player">The player inscribing. Null does nothing.</param>
        public static void GrantSecond(Player player)
        {
            if (player == null || type == Skills.SkillType.None || player.IsDead())
            {
                return;
            }

            float level = Level(player);
            if (level >= 100f)
            {
                return;
            }

            float step = Mathf.Floor(level + 1f);
            float requirement = (Mathf.Pow(step, 1.5f) * 0.5f) + 0.5f;
            float seconds = BaseLevelSeconds * Mathf.Pow(LevelGrowth, level);
            player.RaiseSkill(type, requirement / seconds);
        }
    }
}
