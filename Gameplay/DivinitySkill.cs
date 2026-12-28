using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Divinity skill in the vanilla Skills panel, described as "Holy damage and healing".
    /// It is saved with the character's other skills and is not tied to one class.
    /// It grows from holy damage dealt and holy healing done by class abilities: Paladin and Cleric spirit and holy fire damage,
    /// and Paladin and Cleric heals, heals over time, and resurrection.
    /// Sacred Flame's damage uses this skill level.
    /// </summary>
    public static class DivinitySkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.divinity";

        /// <summary>Holy damage or healing that gives 1 Divinity experience.</summary>
        public const float AmountPerExperience = 20f;

        private static Skills.SkillType type = Skills.SkillType.None;
        private static bool registered;

        /// <summary>
        /// Adds the Divinity skill once. Call it when the plugin starts.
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
            config.Name = "Divinity";
            config.Description = "Holy damage and healing";
            config.IncreaseStep = 1f;
            SkillDef row = PaladinLightRow();
            Sprite icon = row != null ? SkillIcons.SpriteFor(row) : null;
            if (icon != null)
            {
                config.Icon = icon;
            }

            type = SkillManager.Instance.AddSkill(config);
        }

        // The Paladin Sacred Light row lends its golden light icon.
        private static SkillDef PaladinLightRow()
        {
            foreach (SkillDef skill in SkillCatalog.ForClass("paladin"))
            {
                if (skill.Button == "light")
                {
                    return skill;
                }
            }

            return null;
        }

        /// <summary>
        /// The player's Divinity skill level.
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
        /// True when the player is a Paladin or a Cleric, the classes whose abilities are holy.
        /// </summary>
        /// <param name="player">The player to check. Null is not holy.</param>
        /// <returns>True for a Paladin or Cleric.</returns>
        public static bool IsHolyClass(Player player)
        {
            if (player == null)
            {
                return false;
            }

            string id = ClassSave.GetClassId(player);
            return id == "paladin" || id == "cleric";
        }

        /// <summary>
        /// Trains Divinity from holy damage a Paladin or Cleric dealt with a class ability.
        /// Experience is the damage divided by 20.
        /// </summary>
        /// <param name="attacker">The character who dealt the damage. Only a Paladin or Cleric player trains.</param>
        /// <param name="amount">Holy damage dealt before resists.</param>
        public static void NoteDamage(Character attacker, float amount)
        {
            Player player = attacker as Player;
            if (player == null || !IsHolyClass(player))
            {
                return;
            }

            Grant(player, amount);
        }

        /// <summary>
        /// Called for every class spell hit. Spirit hits, and Sacred Flame's fire half, from a Paladin or Cleric train Divinity.
        /// </summary>
        /// <param name="attacker">The character who dealt the hit.</param>
        /// <param name="element">The hit's element name, such as spirit or fire.</param>
        /// <param name="amount">Hit amount before resists.</param>
        /// <param name="sacredFlame">True when the hit is part of Paladin Sacred Flame.</param>
        public static void NoteHit(Character attacker, string element, float amount, bool sacredFlame)
        {
            if (element == "spirit" || (sacredFlame && element == "fire"))
            {
                NoteDamage(attacker, amount);
            }
        }

        /// <summary>
        /// Trains Divinity from holy healing a Paladin or Cleric did with a class ability.
        /// Experience is the healing divided by 20.
        /// </summary>
        /// <param name="caster">The player who healed. Only a Paladin or Cleric trains.</param>
        /// <param name="amount">Healing done.</param>
        public static void NoteHeal(Player caster, float amount)
        {
            if (caster == null || !IsHolyClass(caster))
            {
                return;
            }

            Grant(caster, amount);
        }

        private static void Grant(Player player, float amount)
        {
            if (type == Skills.SkillType.None || amount <= 0f || player != Player.m_localPlayer || player.IsDead())
            {
                return;
            }

            player.RaiseSkill(type, amount / AmountPerExperience);
        }
    }
}
