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

        internal static void Apply(Player attacker, Character victim, HitData hit)
        {
            if (ClassSave.GetClassId(attacker) != "paladin" || !SkillCast.IsUndead(victim))
            {
                return;
            }

            ClassStatus buff = Statuses.Find(attacker, "vc_buff");
            if (buff != null && buff.Token == "spirit" && buff.SpiritShare > 0f)
            {
                hit.ApplyModifier(1f + (Percent(attacker) / 100f));
            }
        }
    }
}
