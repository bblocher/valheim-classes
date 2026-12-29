using System.Globalization;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Extra damage to undead while Paladin Channel Divinity is active.
    /// </summary>
    internal static class ChannelDivinityUndead
    {
        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "paladin" && skill.Button == "strength";
        }

        // 10% at level 0, rising evenly to 75% at level 80 and staying there.
        internal static float Percent(Player player)
        {
            int level = player != null ? Mathf.Clamp(Progress.GetLevel(player), 0, 80) : 0;
            return 10f + (65f * level / 80f);
        }

        internal static string Describe(SkillDef skill, Player player)
        {
            if (!Is(skill))
            {
                return skill.Text;
            }

            string percent = Percent(player).ToString("0.#", CultureInfo.InvariantCulture);
            return skill.Text + " Undead take +" + percent + "% damage.";
        }

        /// <summary>Divinity/100 x Paladin level/80.</summary>
        /// <param name="player">The paladin. Null reads as 0.</param>
        /// <returns>The factor, from 0 to 1.</returns>
        internal static float Factor(Player player)
        {
            if (player == null)
            {
                return 0f;
            }

            return (DivinitySkill.Level(player) / 100f) * (Mathf.Clamp(Progress.GetLevel(player), 0, 80) / 80f);
        }

        private static float Span(Player player, SkillDef skill)
        {
            int unlock = skill != null ? skill.Level : 61;
            int level = player != null ? Progress.GetLevel(player) : unlock;
            if (unlock >= 80)
            {
                return 1f;
            }

            return Mathf.Clamp01((level - unlock) / (float)(80 - unlock));
        }

        /// <summary>Channel Divinity cooldown: 600 s at unlock, falling evenly to 120 s at level 80.</summary>
        /// <param name="player">The paladin.</param>
        /// <param name="skill">The Channel Divinity row.</param>
        /// <returns>Seconds.</returns>
        internal static float Cooldown(Player player, SkillDef skill)
        {
            return Mathf.Lerp(600f, 120f, Span(player, skill));
        }

        /// <summary>
        /// Heals the paladin for 100% x Divinity/100 x Paladin level/80 of missing health when Channel Divinity is cast.
        /// </summary>
        /// <param name="player">The paladin.</param>
        internal static void HealMissing(Player player)
        {
            if (player == null)
            {
                return;
            }

            float missing = Mathf.Max(0f, player.GetMaxHealth() - player.GetHealth());
            float heal = missing * Factor(player);
            if (heal <= 0f)
            {
                return;
            }

            float before = player.GetHealth();
            player.Heal(heal, true);
            DivinitySkill.NoteFormulaHeal(player, Mathf.Max(0f, player.GetHealth() - before));
        }

        internal static bool Active(Player player)
        {
            ClassStatus buff = player != null ? Statuses.Find(player, "vc_buff") : null;
            return buff != null && buff.Token == "spirit" && (buff.SpiritShare > 0f || buff.ArmorPercent > 0f || buff.DamagePercent > 0f);
        }

        internal static void Apply(Player attacker, Character victim, HitData hit)
        {
            if (ClassSave.GetClassId(attacker) != "paladin" || !SkillCast.IsUndead(victim))
            {
                return;
            }

            ClassStatus buff = Statuses.Find(attacker, "vc_buff");
            if (Active(attacker))
            {
                hit.ApplyModifier(1f + (Percent(attacker) / 100f));
            }
        }
    }
}
