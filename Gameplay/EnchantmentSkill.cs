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
    /// The Enchanter's Enchantment skill in the vanilla Skills panel. It is saved with the character's other skills.
    /// Casting Enchanter mind magic, buffs, and illusions trains it, and Enchanter spells scale with it alongside class level.
    /// </summary>
    public static class EnchantmentSkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.enchantment";
        private const string LevelKey = "vc_enchantment";
        private const float ExperiencePerSecond = 1.5f;
        private const float ExperienceBurst = 3f;

        private static Skills.SkillType type = Skills.SkillType.None;

        /// <summary>The vanilla skill type Jotunn assigned to this custom skill, or None before it is registered.</summary>
        internal static Skills.SkillType SkillType
        {
            get { return type; }
        }

        private static bool registered;
        private static float budget = ExperienceBurst;
        private static float budgetTime;

        /// <summary>
        /// Registers the Enchantment skill once at plugin startup.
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
            config.Name = "Enchantment";
            config.Description = "Grows as an Enchanter casts mind magic and illusions. Strengthens Enchanter spells.";
            config.IncreaseStep = 1f;

            foreach (SkillDef row in SkillCatalog.ForClass("enchanter"))
            {
                if (row.Button == "entrance")
                {
                    Sprite icon = SkillIcons.SpriteFor(row);
                    if (icon != null)
                    {
                        config.Icon = icon;
                    }

                    break;
                }
            }

            type = SkillManager.Instance.AddSkill(config);
        }

        /// <summary>
        /// True when the player is an Enchanter.
        /// </summary>
        /// <param name="player">The player to check. Null returns false.</param>
        /// <returns>True for an Enchanter.</returns>
        public static bool IsEnchanter(Player player)
        {
            return player != null && ClassSave.GetClassId(player) == "enchanter";
        }

        /// <summary>
        /// The player's Enchantment skill level, from 0 to 100.
        /// </summary>
        /// <param name="player">The player whose skill is read. Null reads as 0.</param>
        /// <returns>Skill level clamped between 0 and 100.</returns>
        public static float Level(Player player)
        {
            if (player == null)
            {
                return 0f;
            }

            if (player == Player.m_localPlayer && type != Skills.SkillType.None && player.GetSkills() != null)
            {
                return Mathf.Clamp(player.GetSkills().GetSkillLevel(type), 0f, 100f);
            }

            ZNetView view = GameRefs.View(player);
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo == null ? 0f : Mathf.Clamp(zdo.GetFloat(LevelKey, 0f), 0f, 100f);
        }

        /// <summary>
        /// The Enchantment skill multiplier: 1.0 at skill 0 and 2.0 at skill 100, one percent per skill point.
        /// </summary>
        /// <param name="player">The caster. Null or non-Enchanter returns 1.</returns>
        /// <returns>A multiplier from 1.0 to 2.0.</returns>
        public static float Factor(Player player)
        {
            return IsEnchanter(player) ? 1f + (Level(player) / 100f) : 1f;
        }

        /// <summary>
        /// Grants Enchantment skill experience to the local Enchanter, rate-limited against spam.
        /// </summary>
        /// <param name="player">The Enchanter who cast a spell.</param>
        /// <param name="amount">Experience units to add (typically 0.5 to 1.5 per cast).</param>
        public static void Train(Player player, float amount)
        {
            if (amount <= 0f || player == null || player != Player.m_localPlayer || !IsEnchanter(player))
            {
                return;
            }

            if (type == Skills.SkillType.None || player.GetSkills() == null)
            {
                return;
            }

            float now = Time.time;
            if (budgetTime <= 0f || now < budgetTime)
            {
                budgetTime = now;
                budget = ExperienceBurst;
            }
            else
            {
                budget = Mathf.Min(ExperienceBurst, budget + ((now - budgetTime) * ExperiencePerSecond));
                budgetTime = now;
            }

            float grant = Mathf.Min(amount, budget);
            if (grant <= 0.01f)
            {
                return;
            }

            budget -= grant;
            player.RaiseSkill(type, grant);
            Sync(player);
        }

        /// <summary>
        /// Writes the local player's Enchantment level into their ZDO so other clients can read it.
        /// </summary>
        /// <param name="player">The local player.</param>
        public static void Sync(Player player)
        {
            if (player == null || player != Player.m_localPlayer || type == Skills.SkillType.None || player.GetSkills() == null)
            {
                return;
            }

            ZNetView view = GameRefs.View(player);
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            float level = Mathf.Clamp(player.GetSkills().GetSkillLevel(type), 0f, 100f);
            ZDO zdo = view.GetZDO();
            if (Mathf.Abs(zdo.GetFloat(LevelKey, -1f) - level) > 0.25f)
            {
                zdo.Set(LevelKey, level);
            }
        }

        [HarmonyPatch(typeof(Player), "OnSpawned")]
        private static class SpawnSync
        {
            private static void Postfix(Player __instance)
            {
                Sync(__instance);
            }
        }
    }
}
