using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    public static partial class SkillCast
    {
        // Display only: damage before the target's own resistances and weaknesses.
        private static void AddPaladinDamageLines(List<string> lines, Player player, SkillDef skill)
        {
            if (skill.ClassId != "paladin")
            {
                return;
            }

            float passive = player != null ? Mathf.Max(0f, SkillMath.Stat(player, "undead")) : 0f;
            float undead = 1f + passive;
            float channel = 1f + (ChannelDivinityUndead.Percent(player) / 100f);
            bool active = false;
            bool preview = false;
            if (player != null && ClassSave.GetClassId(player) == "paladin")
            {
                ClassStatus buff = Statuses.Find(player, "vc_buff");
                active = ChannelDivinityUndead.Active(player);
                if (!active)
                {
                    foreach (SkillDef row in SkillCatalog.ForClass("paladin"))
                    {
                        if (ChannelDivinityUndead.Is(row) && SkillMath.Unlocked(player, row))
                        {
                            preview = true;
                        }
                    }
                }
            }

            // The undead line always uses the current Channel Divinity bonus while that buff is up.
            float current = undead * (active ? channel : 1f);

            if (SacredFlame.Is(skill))
            {
                float burst = SacredFlame.Damage(player);
                float enemyBurst = burst * SacredFlame.UndeadMultiplier;
                AddPaladinPair(lines, "Damage", "", burst, enemyBurst, current, active, preview, channel);
                AddPaladinPair(lines, "Burn damage", "", Mathf.Max(burst * SacredFlame.BurnShare, 1.5f),
                    Mathf.Max(enemyBurst * SacredFlame.BurnShare, 1.5f), current, active, preview, channel);
            }
            else if (DivineSmite(skill))
            {
                float damage = NowHit(player, skill, skill.A);
                AddPaladinPair(lines, "Damage", "", damage, damage * 1.45f, current, active, preview, channel);
            }
            else if (skill.Button == "bash" && MeleeStun(skill))
            {
                float damage = player != null ? PhysicalAmount(player, StunHit) : StunHit;
                AddPaladinPair(lines, "Damage", "", damage, damage, current, active, preview, channel);
            }
            else if (skill.Button == "root" && skill.Op == "root")
            {
                float damage = NowHit(player, skill, 8f);
                AddPaladinPair(lines, "Damage", "", 0f, damage, current, active, preview, channel);
            }
            else if (skill.Button == "aegis")
            {
                AddPaladinPair(lines, "Shock damage", "", 60f, 60f, current, active, preview, channel);
            }
            else if (PaladinCleave.Is(skill))
            {
                float damage = PaladinCleave.WeaponDamage(player);
                AddPaladinPair(lines, "Damage", "", damage, damage, current, active, preview, channel);
            }
        }

        private static void AddPaladinPair(List<string> lines, string label, string suffix, float regular, float enemy,
            float current, bool active, bool preview, float channel)
        {
            string tail = string.Empty;
            if (active)
            {
                tail = " (Channel Divinity active)";
            }
            else if (preview)
            {
                tail = " (" + PaladinDamageNumber(enemy * current * channel) + suffix + " with Channel Divinity)";
            }

            lines.Add(label + " to regular targets: " + PaladinDamageNumber(regular) + suffix);
            lines.Add(label + " to undead: " + PaladinDamageNumber(enemy * current) + suffix + tail);
        }

        private static string PaladinDamageNumber(float value)
        {
            return value.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
