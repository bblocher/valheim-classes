using UnityEngine;
using ValheimClasses.Catalog;

namespace ValheimClasses.Gameplay
{
    public static partial class SkillCast
    {
        // A point ahead of the player where a missed attack's visual ends.
        private static Vector3 MissPoint(Player player, SkillDef skill)
        {
            float distance = Mathf.Clamp(Reach(player, skill), 2f, 28f);
            return player.transform.position + (Vector3.up * 1.2f) + (player.GetLookDir().normalized * distance);
        }

        // An offensive ability with no enemy in position still plays and spends its cost, but affects nobody.
        // Finish plays the normal swing of physical attacks.
        private static void MissAttack(Player player, SkillDef skill)
        {
            Accept();
            MissVisual(player, skill);
        }

        internal static bool MissClassAttack(Player player, SkillDef skill, string element = null)
        {
            MissVisual(player, skill, element);
            return true;
        }

        private static void MissVisual(Player player, SkillDef skill, string element = null)
        {
            if (player == null || skill == null)
            {
                return;
            }

            if (element == null)
            {
                element = "spirit";
                string arg = skill.Arg ?? string.Empty;
                foreach (string part in arg.Split(':'))
                {
                    if (IsElement(part))
                    {
                        element = part;
                        break;
                    }
                }

                if (skill.ClassId == "druid" && skill.Button == "ember")
                {
                    element = "fire";
                }
            }

            Vector3 from = player.transform.position + (Vector3.up * 1.2f);
            Vector3 to = MissPoint(player, skill);
            if (PhysicalAttack(skill))
            {
                return;
            }

            if (skill.ClassId == "enchanter" && skill.Op == "encecho")
            {
                EchoVisual.Launch(from, to, null);
            }
            else if (UsesEitr(skill))
            {
                string shot = element;
                if (element == "pierce")
                {
                    shot = "ancientbarkspear_projectile";
                }
                else if (element == "blunt")
                {
                    shot = skill.Button == "earthbolt" ? "Stone" : "staff_clusterbombstaff_splinter_projectile";
                }
                else if (element != "fire" && element != "frost" && element != "lightning" && element != "poison" && element != "spirit")
                {
                    shot = "spirit";
                }

                if (skill.Op == "root")
                {
                    shot = "staff_greenroots_projectile";
                }

                EffectVisuals.ShowShot(from, to, shot, shot == "Stone");
            }
            else
            {
                // Non-spell abilities that have no automatic swing still play a strike.
                ZSyncAnimation anim = player.GetZAnim();
                Attack attack = SwingAttack(player, skill);
                if (anim != null)
                {
                    player.transform.rotation = player.GetLookYaw();
                    string trigger = skill.ClassId == "monk"
                        ? "unarmed_attack0"
                        : (attack != null && !string.IsNullOrEmpty(attack.m_attackAnimation) ? SwingTrigger(attack) : "unarmed_attack0");
                    anim.SetTrigger(trigger);
                }
            }
        }
    }
}
