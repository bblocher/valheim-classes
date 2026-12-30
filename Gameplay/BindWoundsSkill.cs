using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Bind Wounds skill in the vanilla Skills panel, trained by using the Bind Wounds ability.
    /// The ability heals the caster over 15 seconds for 10% of max health at skill 0, rising to 50% at skill 100.
    /// </summary>
    public static class BindWoundsSkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.bindwounds";
        private const float Seconds = 15f;
        private const float ShareAtZero = 0.10f;
        private const float ShareAtMax = 0.50f;
        // One use grants the experience needed to leave level 10, so levels 0 through 10 each take about one use.
        // Later levels need more experience on the vanilla curve, so each use covers less of a level.
        private const float UseExperience = 18.741436f;

        private static Skills.SkillType type = Skills.SkillType.None;
        private static bool registered;

        /// <summary>The vanilla skill type Jotunn assigned to Bind Wounds, or None before it is registered.</summary>
        internal static Skills.SkillType SkillType
        {
            get { return type; }
        }

        /// <summary>
        /// Adds the Bind Wounds skill once. Call it when the plugin starts.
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
            config.Name = "Bind Wounds";
            config.Description = "Binding wounds with bandages.";
            config.IncreaseStep = 1f;
            Sprite icon = SkillIcons.SpriteFor(Row());
            if (icon != null)
            {
                config.Icon = icon;
            }

            type = SkillManager.Instance.AddSkill(config);
        }

        /// <summary>
        /// True for the stamina Bind Wounds ability on Monk, Beastlord, and Ranger.
        /// </summary>
        /// <param name="skill">The skill being checked. Null is not Bind Wounds.</param>
        /// <returns>True when this is one of the three Bind Wounds abilities.</returns>
        public static bool Is(SkillDef skill)
        {
            return skill != null && skill.Button == "mend" && skill.Op == "heal"
                && (skill.ClassId == "monk" || skill.ClassId == "beastlord" || skill.ClassId == "ranger");
        }

        /// <summary>
        /// The player's Bind Wounds skill level.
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
        /// Share of max health restored over the 15 seconds: 10% at skill 0, up to 50% at skill 100.
        /// </summary>
        /// <param name="player">The caster. Null uses skill 0.</param>
        /// <returns>The share, from 0.10 to 0.50.</returns>
        public static float Share(Player player)
        {
            return Mathf.Lerp(ShareAtZero, ShareAtMax, Level(player) / 100f);
        }

        /// <summary>
        /// Starts the self-only heal over time and trains Bind Wounds once.
        /// </summary>
        /// <param name="player">The caster. Null does nothing.</param>
        /// <param name="skill">The Bind Wounds ability being used.</param>
        public static void Apply(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            float total = player.GetMaxHealth() * Share(player);
            float perSecond = total / Seconds;
            Statuses.FromSkill(player, "vc_bindwounds", "heal", Seconds, total, skill, true, delegate (ClassStatus status)
            {
                status.HotPerSecond = perSecond;
            });
            EffectVisuals.Flash(player.transform.position, "heal", 3f);
            GrantUse(player);
        }

        /// <summary>
        /// Gives Bind Wounds experience for one use.
        /// One use is about one level while the skill is 0 to 10. After that the vanilla curve makes each level take more uses.
        /// </summary>
        /// <param name="player">The player who used Bind Wounds. Null does nothing.</param>
        public static void GrantUse(Player player)
        {
            if (player == null || type == Skills.SkillType.None || player.IsDead() || player != Player.m_localPlayer)
            {
                return;
            }

            float level = Level(player);
            if (level >= 100f)
            {
                return;
            }

            player.RaiseSkill(type, UseExperience);
        }

        private static SkillDef Row()
        {
            foreach (SkillDef skill in SkillCatalog.ForClass("monk"))
            {
                if (Is(skill))
                {
                    return skill;
                }
            }

            return null;
        }
    }
}
