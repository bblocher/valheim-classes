using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Pick Pocket skill in the vanilla Skills panel. It is saved with the character's other skills.
    /// Pick Pocket's success chance scales with this skill instead of the class level.
    /// </summary>
    public static class PickPocketSkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.pickpocket";
        private static Skills.SkillType type = Skills.SkillType.None;
        /// <summary>The vanilla skill type Jotunn assigned to this custom skill, or None before it is registered.</summary>
        internal static Skills.SkillType SkillType
        {
            get { return type; }
        }

        private static bool registered;

        /// <summary>
        /// Adds the Pick Pocket skill once. Call it when the plugin starts.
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
                if (skill.Button == "pickpocket")
                {
                    row = skill;
                    break;
                }
            }

            SkillConfig config = new SkillConfig();
            config.Identifier = Identifier;
            config.Name = "Pick Pocket";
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
        /// The player's Pick Pocket skill level.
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
        /// Gives Pick Pocket experience for one attempt that rolled the chance.
        /// </summary>
        /// <param name="player">The rogue who tried to pick a pocket.</param>
        public static void Raise(Player player)
        {
            if (player == null || type == Skills.SkillType.None)
            {
                return;
            }

            player.RaiseSkill(type, 1f);
        }
    }
}
