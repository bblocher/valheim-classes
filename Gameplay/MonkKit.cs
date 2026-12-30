using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Monk fists. Martial Discipline feeds later blunt skills, standing up from Feign Death starts a short fast-fist burst,
    /// and Celestial Fists makes those unarmed swings ignore part of the foe's armor and hit one foe beside them.
    /// The stand-up burst is vc_mnk_rise, not vc_buff, so Stone Stance, Inner Focus, and Evade stay up.
    /// Its speed multiplies the animator value already chosen for this swing and never writes a flat 1.
    /// </summary>
    public static class MonkKit
    {
        private const string RiseStatus = "vc_mnk_rise";
        private const float ArmorShare = 0.5f;
        private const float SplashShare = 0.5f;
        private const float SecondReach = 3.2f;
        private const float RiseBaseSeconds = 5f;
        private const float BareHaste = 0.22f;

        private static readonly Dictionary<long, float> stoodAt = new Dictionary<long, float>();
        private static readonly Dictionary<long, float> riseUntil = new Dictionary<long, float>();
        private static bool splashing;

        /// <summary>
        /// After Feign Death ends, a monk's fists are already swinging. A non-monk is ignored.
        /// </summary>
        /// <param name="player">The player who just stood up. Null does nothing.</param>
        public static void OnStand(Player player)
        {
            if (player == null || player.IsDead() || GameRefs.IsDummy(player) || ClassSave.GetClassId(player) != "monk")
            {
                return;
            }

            long id = player.GetPlayerID();
            float now = Time.time;
            float last;
            if (stoodAt.TryGetValue(id, out last) && now - last < 0.5f)
            {
                return;
            }

            stoodAt[id] = now;
            float heavier = SkillMath.Stat(player, "mnkRiseHit");
            if (heavier > 0.5f)
            {
                riseUntil[id] = now + 8f;
            }

            // Standing up still uses Celestial Fists when the Monk knows it, otherwise Flurry.
            SkillDef flurry = SkillMath.Best(player, MonkFists.CelestialButton) ?? SkillMath.Best(player, "flurry");
            float applied = HastePower(player, flurry);
            float seconds = RiseBaseSeconds + SkillMath.Stat(player, "mnkRise");
            SkillDef shown = flurry != null ? flurry : SkillMath.Best(player, "feign");
            Statuses.FromSkill(player, RiseStatus, "haste", seconds, applied, shown, true, delegate (ClassStatus status)
            {
                status.Token = "haste";
                status.Power = applied;
            });
            EffectVisuals.Flash(player.transform.position, "blunt", 3f);
            EffectVisuals.Say(player, "You rise swinging.");
        }

        /// <summary>
        /// True when this monk's unarmed swings are the level 80 fast fists.
        /// </summary>
        /// <param name="player">The attacker. Null is not fast fists.</param>
        /// <returns>True when Celestial Fists is unlocked and the fast-fist buff is up.</returns>
        public static bool FastFists(Player player)
        {
            if (player == null || ClassSave.GetClassId(player) != "monk")
            {
                return false;
            }

            SkillDef celestial = SkillMath.Best(player, MonkFists.CelestialButton);
            if (celestial == null)
            {
                return false;
            }

            ClassStatus buff = Statuses.Find(player, MonkFists.CelestialStatus);
            if (buff != null && buff.Token == "haste")
            {
                return true;
            }

            ClassStatus rise = Statuses.Find(player, RiseStatus);
            return rise != null && rise.Power > 0.001f;
        }

        private static float RiseBonus(Player player)
        {
            ClassStatus rise = Statuses.Find(player, RiseStatus);
            if (rise == null || rise.Power <= 0.001f)
            {
                return 0f;
            }

            return rise.Power;
        }

        private static float HastePower(Player player, SkillDef flurry)
        {
            float amount = flurry != null && flurry.A > 0.05f ? flurry.A : BareHaste;
            return amount * SkillMath.GrowthMild(player) * MonkFists.Speed(player, flurry);
        }

        private static void ApplyRiseHit(Player player, HitData hit)
        {
            long id = player.GetPlayerID();
            float until;
            if (!riseUntil.TryGetValue(id, out until))
            {
                return;
            }

            if (Time.time > until)
            {
                riseUntil.Remove(id);
                return;
            }

            riseUntil.Remove(id);
            float bonus = SkillMath.Stat(player, "mnkRiseHit");
            if (bonus > 0.5f)
            {
                hit.m_damage.m_blunt += bonus;
            }
        }

        private static bool HoldingClub(Player player)
        {
            ItemDrop.ItemData weapon = player.GetCurrentWeapon();
            if (weapon == null || weapon.m_shared == null)
            {
                return false;
            }

            if (player.m_unarmedWeapon != null && weapon == player.m_unarmedWeapon.m_itemData)
            {
                return false;
            }

            return weapon.m_shared.m_skillType.ToString() == "Clubs";
        }

        private static bool ClassBlunt(HitData hit)
        {
            if (hit == null || hit.m_damage.m_blunt <= 0f)
            {
                return false;
            }

            return hit.m_toolTier == 99 || EffectVisuals.IsClassHit(hit.m_statusEffectHash);
        }

        private static bool UnarmedSwing(HitData hit)
        {
            if (hit == null || hit.m_toolTier == 99 || EffectVisuals.IsClassHit(hit.m_statusEffectHash))
            {
                return false;
            }

            return hit.m_skill.ToString() == "Unarmed";
        }

        private static void ReachSecond(Player attacker, Character victim, float amount)
        {
            if (amount < 1f || splashing)
            {
                return;
            }

            Character second = SecondFoe(attacker, victim);
            if (second == null)
            {
                return;
            }

            splashing = true;
            try
            {
                EffectVisuals.Hit(second, attacker, "blunt", amount * SplashShare * MonkFists.Celestial(attacker), false);
                EffectVisuals.Flash(second.transform.position + Vector3.up, "blunt", 2.5f);
            }
            finally
            {
                splashing = false;
            }
        }

        private static Character SecondFoe(Player attacker, Character victim)
        {
            if (victim == null)
            {
                return null;
            }

            List<Character> all = Character.GetAllCharacters();
            if (all == null)
            {
                return null;
            }

            Character best = null;
            float bestDist = SecondReach + 0.01f;
            Vector3 at = victim.transform.position;
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == victim || foe == null || foe == attacker || foe.IsDead() || SkillCast.FriendlyTo(attacker, foe))
                {
                    continue;
                }

                Vector3 delta = foe.transform.position - at;
                if (Mathf.Abs(delta.y) > 2.5f)
                {
                    continue;
                }

                delta.y = 0f;
                float dist = delta.magnitude;
                if (dist <= SecondReach && dist < bestDist)
                {
                    bestDist = dist;
                    best = foe;
                }
            }

            return best;
        }

        /// <summary>
        /// Monk blunt skills use Martial Discipline. Level 80 fast fists ignore part of the armor and reach one neighbor.
        /// Runs after the shared damage prefix so a dodge that already zeroed the hit is left alone.
        /// </summary>
        [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
        public static class FastFistPatch
        {
            /// <summary>
            /// Applies monk fist bonuses to this hit. Other classes are unchanged.
            /// </summary>
            /// <param name="__instance">The character taking the hit.</param>
            /// <param name="hit">The hit about to land. Null does nothing.</param>
            [HarmonyPriority(Priority.Last)]
            public static void Prefix(Character __instance, HitData hit)
            {
                if (splashing || hit == null || __instance == null || ZNet.instance == null || !ZNet.instance.IsServer())
                {
                    return;
                }

                if (hit.GetTotalDamage() <= 0.5f)
                {
                    return;
                }

                Player attacker = hit.GetAttacker() as Player;
                if (attacker == null || attacker.IsDead() || ClassSave.GetClassId(attacker) != "monk")
                {
                    return;
                }

                bool bluntSkill = ClassBlunt(hit);
                bool fists = UnarmedSwing(hit);
                if (bluntSkill)
                {
                    float extra = SkillMath.Stat(attacker, "unarmed") + SkillMath.Stat(attacker, "mnkFlow");
                    if (extra > 0f)
                    {
                        hit.m_damage.m_blunt *= 1f + extra;
                    }
                }

                float splashFrom = 0f;
                bool fast = fists && FastFists(attacker);
                if (fast)
                {
                    float armor = __instance.GetBodyArmor();
                    if (armor > 0f)
                    {
                        hit.m_damage.m_blunt += armor * ArmorShare * MonkFists.Celestial(attacker);
                    }

                    splashFrom = hit.m_damage.m_blunt;
                }

                if (bluntSkill || fists)
                {
                    ApplyRiseHit(attacker, hit);
                }

                if (fast && splashFrom >= 1f)
                {
                    ReachSecond(attacker, __instance, splashFrom);
                }
            }
        }

        /// <summary>
        /// Multiplies the swing speed already on the animator while vc_mnk_rise is up.
        /// Runs after the shared attack-speed postfix. A prefix puts that speed back first so the shared postfix does not treat this write as a new clip speed.
        /// Never writes a flat 1. When the attack ends, the speed returns to the value read before this bonus.
        /// </summary>
        [HarmonyPatch(typeof(Player), nameof(Player.Update))]
        public static class RiseSpeedPatch
        {
            private static bool scaled;

            private static float foundSpeed = 1f;

            private static float writtenSpeed = 1f;

            /// <summary>
            /// Puts the animator back to the pre-bonus speed before the shared attack-speed postfix reads it.
            /// </summary>
            /// <param name="__instance">The player whose update is about to run.</param>
            public static void Prefix(Player __instance)
            {
                if (!scaled || __instance == null || __instance != Player.m_localPlayer)
                {
                    return;
                }

                Animator animator = GameRefs.AnimatorOf(__instance);
                if (animator == null)
                {
                    return;
                }

                if (Mathf.Abs(animator.speed - writtenSpeed) <= 0.02f)
                {
                    animator.speed = foundSpeed;
                }
            }

            /// <summary>
            /// Speeds the current swing by the stand-up bonus, then gives that speed back when the swing ends.
            /// </summary>
            /// <param name="__instance">The local player. Other players and other classes are ignored.</param>
            [HarmonyPriority(Priority.Last)]
            public static void Postfix(Player __instance)
            {
                if (__instance == null || __instance != Player.m_localPlayer || ClassSave.GetClassId(__instance) != "monk")
                {
                    return;
                }

                Animator animator = GameRefs.AnimatorOf(__instance);
                if (animator == null)
                {
                    return;
                }

                float bonus = RiseBonus(__instance);
                if (!__instance.InAttack() || bonus <= 0.001f)
                {
                    Restore(animator);
                    return;
                }

                float current = animator.speed;
                if (current < 0.05f)
                {
                    return;
                }

                if (!scaled || Mathf.Abs(current - writtenSpeed) > 0.02f)
                {
                    foundSpeed = current;
                }

                float next = foundSpeed * (1f + bonus);
                if (Mathf.Abs(current - next) > 0.02f)
                {
                    animator.speed = next;
                }

                writtenSpeed = next;
                scaled = true;
            }

            internal static void Strip(Player player, bool clipEvent)
            {
                if (!scaled)
                {
                    return;
                }
                Animator animator = GameRefs.AnimatorOf(player);
                if (!clipEvent && animator != null && Mathf.Abs(animator.speed - writtenSpeed) <= 0.02f)
                {
                    animator.speed = foundSpeed;
                }
                scaled = false;
            }

            private static void Restore(Animator animator)
            {
                if (!scaled)
                {
                    return;
                }

                if (animator != null && Mathf.Abs(animator.speed - writtenSpeed) <= 0.02f)
                {
                    animator.speed = foundSpeed;
                }

                scaled = false;
            }
        }

        /// <summary>
        /// Standing up from Feign Death starts the monk's fast fists. Other classes are ignored.
        /// </summary>
        [HarmonyPatch(typeof(FeignBody), nameof(FeignBody.Finish))]
        public static class RisePatch
        {
            /// <summary>
            /// Starts the stand-up burst after Feign Death finishes.
            /// </summary>
            /// <param name="player">The player Feign Death just stood up.</param>
            public static void Postfix(Player player)
            {
                OnStand(player);
            }
        }
    }
}
