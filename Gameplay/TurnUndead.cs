using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cleric level 35 spell: Turn Undead (op cleturnundead).
    /// Targeted single-target fear that affects undead only (Character.Faction.Undead plus
    /// skeleton/draugr/wraith/ghost/bonemass name fallback via SkillCast.IsUndead), sending the
    /// target fleeing via MonsterAI / MonkFear. Cooldown scales from 30 s down to 10 s as
    /// Divinity scales from 0 to 100. Fires even without a target and grants Divinity XP.
    /// </summary>
    internal static class TurnUndead
    {
        internal const string Status = "vc_turn_undead";
        internal const float BaseDuration = 8f;
        internal const float MaxDuration = 12f;
        internal const float DefaultRange = 24f;
        internal const float MaxCooldown = 30f;
        internal const float MinCooldown = 10f;

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "cleric" && skill.Op == "cleturnundead";
        }

        internal static float Cooldown(Player player)
        {
            float div = player != null ? DivinitySkill.Level(player) : 0f;
            return Mathf.Lerp(MaxCooldown, MinCooldown, Mathf.Clamp01(div / 100f));
        }

        internal static float Duration(Player player, SkillDef skill)
        {
            float baseDur = skill != null && skill.A > 0.5f ? skill.A : BaseDuration;
            float div = player != null ? DivinitySkill.Level(player) : 0f;
            return Mathf.Clamp(Mathf.Lerp(baseDur, MaxDuration, Mathf.Clamp01(div / 100f)), 2f, MaxDuration);
        }

        internal static float Range(SkillDef skill)
        {
            return skill != null && skill.B > 1f ? skill.B : DefaultRange;
        }

        internal static void Cast(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            float range = Range(skill);
            float duration = Duration(player, skill);
            Vector3 origin = player.GetEyePoint();
            Vector3 look = player.GetLookDir();
            if (look.sqrMagnitude < 0.001f)
            {
                look = player.transform.forward;
            }

            look.Normalize();

            // Always show the holy turn-ward flash on cast (spell fires even without a target)
            EffectVisuals.Flash(player.GetCenterPoint() + look * 1.4f, "gold", 3.0f);

            Character undeadTarget = FindBestTarget(player, origin, look, range, true);
            if (undeadTarget != null)
            {
                MonkFear.Send(player, undeadTarget, duration);
                Statuses.FromSkill(undeadTarget, Status, "gold", duration, duration, skill, false);
                EffectVisuals.Flash(undeadTarget.GetCenterPoint(), "spirit", 3.6f);
                TurnUndeadVfx.Broadcast(undeadTarget, duration);
                return;
            }

            Character livingTarget = FindBestTarget(player, origin, look, range, false);
            if (livingTarget != null && !(IsBoss(livingTarget) && SkillCast.IsUndead(livingTarget)))
            {
                EffectVisuals.Say(player, "Turn Undead only affects the undead.");
            }
        }

        private static bool IsBoss(Character c)
        {
            return c.IsBoss() || c.GetFaction() == Character.Faction.Boss;
        }

        private static Character FindBestTarget(Player player, Vector3 origin, Vector3 look, float range, bool undeadOnly)
        {
            List<Character> near = new List<Character>();
            Character.GetCharactersInRange(player.transform.position, range, near);
            Character best = null;
            float bestScore = -1f;

            for (int i = 0; i < near.Count; i++)
            {
                Character c = near[i];
                if (c == null || c == player || c.IsDead() || c.IsPlayer() || c.IsTamed())
                {
                    continue;
                }

                if (c.GetComponent<PetMark>() != null || PetService.Owner(c) != null)
                {
                    continue;
                }

                if (undeadOnly && (!SkillCast.IsUndead(c) || IsBoss(c)))
                {
                    continue;
                }

                Vector3 to = c.GetCenterPoint() - origin;
                float dist = to.magnitude;
                if (dist > range || dist < 0.1f)
                {
                    continue;
                }

                float dot = Vector3.Dot(look, to / dist);
                if (dot < 0.72f)
                {
                    continue;
                }

                float score = dot - (dist / range) * 0.18f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            return best;
        }
    }
}
