using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Monk unarmed attacks and Intimidation with distinct vanilla humanoid animations, contact-moment hits,
    /// and routed enemy flee behavior.
    /// </summary>
    public static class MonkAttacks
    {
        private const float FistReach = 2.8f;
        private const float DragonReach = 3.0f;
        private const float FearRadius = 10f;

        /// <summary>
        /// True when the player is fighting unarmed (empty right hand, default unarmed weapon, or an Unarmed fist weapon).
        /// </summary>
        /// <param name="player">The player to check. Null is false.</param>
        /// <returns>True when the player has fists ready.</returns>
        public static bool IsUnarmed(Player player)
        {
            if (player == null)
            {
                return false;
            }

            ItemDrop.ItemData weapon = player.RightItem;
            if (weapon == null || weapon.m_shared == null)
            {
                return true;
            }

            if (player.m_unarmedWeapon != null && weapon == player.m_unarmedWeapon.m_itemData)
            {
                return true;
            }

            return weapon.m_shared.m_skillType == Skills.SkillType.Unarmed;
        }

        /// <summary>
        /// Casts one of the Monk's unarmed strike skills (Tiger Claw, Double Attack, Round Kick, or Dragon Punch).
        /// </summary>
        /// <param name="player">The monk casting the skill.</param>
        /// <param name="skill">The skill row being cast.</param>
        public static void CastStrike(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            if (!IsUnarmed(player))
            {
                SkillAudit.Fail(player, skill, "need fists free");
                EffectVisuals.Say(player, "You need your fists free.");
                return;
            }

            string arg = skill.Arg ?? string.Empty;
            if (arg.IndexOf("roundkick", StringComparison.Ordinal) >= 0)
            {
                CastRoundKick(player, skill);
                return;
            }

            if (arg.IndexOf("doubleattack", StringComparison.Ordinal) >= 0)
            {
                CastDoubleAttack(player, skill);
                return;
            }

            if (arg.IndexOf("dragonpunch", StringComparison.Ordinal) >= 0)
            {
                CastDragonPunch(player, skill);
                return;
            }

            CastTigerClaw(player, skill);
        }

        /// <summary>
        /// Casts Intimidation: roars to make nearby non-boss foes flee briefly and slows bosses.
        /// </summary>
        /// <param name="player">The monk using Intimidation.</param>
        /// <param name="skill">The Intimidation skill row.</param>
        public static void CastFear(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            ZSyncAnimation anim = player.GetZAnim();
            if (anim != null)
            {
                anim.SetTrigger("emote_roar");
            }

            float slowFactor = skill.A > 0.05f ? skill.A : 0.55f;
            float seconds = skill.B > 0.5f ? skill.B : 5f;
            long playerId = player.GetPlayerID();
            Vector3 origin = player.transform.position;

            SkillCast.MonkEachEnemy(origin, FearRadius, player, delegate (Character foe)
            {
                if (SkillCast.MonkIsBoss(foe))
                {
                    SkillCast.ApplySlow(foe, slowFactor, seconds, 0f, skill);
                    return;
                }

                SkillCast.MonkRelease(foe, playerId);
                MonkFear.Send(player, foe, seconds);
            });

            EffectVisuals.Flash(origin + Vector3.up, "slow", FearRadius);
            SkillCast.AcceptMonk();
        }

        private static void CastTigerClaw(Player player, SkillDef skill)
        {
            Character target;
            if (!AcquireFoe(player, skill, FistReach, out target))
            {
                return;
            }

            float damage = SkillCast.MonkHitDamage(player, skill);
            FaceTarget(player, target);
            PaladinSwing.Begin(player, "dual_knives0", "dual_knives0", 1.35f, 0.28f, 0.42f, delegate
            {
                if (player == null || player.IsDead())
                {
                    return;
                }

                Character foe = LiveInRange(player, target, FistReach + 1.0f);
                if (foe == null)
                {
                    return;
                }

                ClawTrail.Show(player, foe);
                EffectVisuals.Hit(foe, player, "blunt", damage, false);
                EffectVisuals.Flash(foe.GetCenterPoint(), "blunt", 2.2f);
            }, null);

            SkillCast.AcceptMonk();
        }

        private static void CastDoubleAttack(Player player, SkillDef skill)
        {
            Character target;
            if (!AcquireFoe(player, skill, FistReach, out target))
            {
                return;
            }

            float damage = SkillCast.MonkHitDamage(player, skill);
            FaceTarget(player, target);
            PaladinSwing.Begin(player, "unarmed_attack0", "unarmed_attack0", 1.35f, 0.26f, 0.44f, delegate
            {
                if (player == null || player.IsDead())
                {
                    return;
                }

                Character first = LiveInRange(player, target, FistReach + 1.0f);
                if (first != null)
                {
                    EffectVisuals.Hit(first, player, "blunt", damage, false);
                    EffectVisuals.Flash(first.GetCenterPoint(), "blunt", 2.0f);
                }

                // Follow immediately with the opposite fist for the second contact-moment punch.
                PaladinSwing.Begin(player, "unarmed_attack1", "unarmed_attack1", 1.45f, 0.24f, 0.44f, delegate
                {
                    if (player == null || player.IsDead())
                    {
                        return;
                    }

                    Character second = LiveInRange(player, target, FistReach + 1.2f);
                    if (second != null)
                    {
                        EffectVisuals.Hit(second, player, "blunt", damage, false);
                        EffectVisuals.Flash(second.GetCenterPoint(), "blunt", 2.3f);
                    }
                }, null);
            }, null);

            SkillCast.AcceptMonk();
        }

        private static void CastRoundKick(Player player, SkillDef skill)
        {
            float damage = SkillCast.MonkHitDamage(player, skill);
            float radius = skill.B > 1f ? skill.B : 3.8f;

            // Play the vanilla unarmed kick clip and spin the model 360 degrees while sweeping hits at each foe's bearing.
            PaladinSwing.Begin(player, "unarmed_kick", "unarmed_kick", 1.15f, 0.35f, 0.5f, null, null);
            MonkSpinSweep.Begin(player, radius, 0.42f, delegate (Character foe)
            {
                if (player == null || player.IsDead() || foe == null || foe.IsDead())
                {
                    return;
                }

                EffectVisuals.Hit(foe, player, "blunt", damage, false);
                EffectVisuals.Flash(foe.GetCenterPoint(), "blunt", 2.2f);
            });

            SkillCast.AcceptMonk();
        }

        private static void CastDragonPunch(Player player, SkillDef skill)
        {
            Character target;
            if (!AcquireFoe(player, skill, DragonReach, out target))
            {
                return;
            }

            float damage = SkillCast.MonkHitDamage(player, skill);
            float knockback = skill.B > 0.5f ? skill.B : 3.5f;
            FaceTarget(player, target);
            PaladinSwing.Begin(player, "swing_longsword2", "swing_longsword2", 0.72f, 0.48f, 0.48f, delegate
            {
                if (player == null || player.IsDead())
                {
                    return;
                }

                Character foe = LiveInRange(player, target, DragonReach + 1.2f);
                if (foe == null)
                {
                    return;
                }

                EffectVisuals.Hit(foe, player, "blunt", damage, false);
                EffectVisuals.Flash(foe.GetCenterPoint(), "fire", 3.5f);
                if (!SkillCast.MonkIsBoss(foe))
                {
                    Vector3 push = foe.transform.position - player.transform.position;
                    push.y = 0f;
                    foe.Stagger(push.sqrMagnitude > 0.01f ? push.normalized : player.transform.forward);
                }

                ShieldBashKnockback.Send(player, foe, knockback);
            }, null);

            SkillCast.AcceptMonk();
        }

        private static bool AcquireFoe(Player player, SkillDef skill, float reach, out Character target)
        {
            bool tooFar;
            target = SkillCast.MonkAim(player, reach, out tooFar);
            if (target != null && !tooFar)
            {
                return true;
            }

            SkillAudit.Fail(player, skill, tooFar ? "target too far" : "no target");
            EffectVisuals.Say(player, tooFar ? "Target too far." : "No target.");
            return false;
        }

        private static Character LiveInRange(Player player, Character preferred, float maxRange)
        {
            if (preferred != null && !preferred.IsDead())
            {
                Vector3 delta = preferred.transform.position - player.transform.position;
                delta.y = 0f;
                if (delta.magnitude <= maxRange + preferred.GetRadius())
                {
                    return preferred;
                }
            }

            bool tooFar;
            Character fallback = SkillCast.MonkAim(player, maxRange, out tooFar);
            return tooFar ? null : fallback;
        }

        private static void FaceTarget(Player player, Character target)
        {
            if (player == null || target == null)
            {
                return;
            }

            Vector3 dir = target.transform.position - player.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f)
            {
                player.transform.rotation = Quaternion.LookRotation(dir.normalized);
            }
        }
    }

    /// <summary>
    /// Spins the Monk 360 degrees for Round Kick and delivers each enemy's hit at the moment the kick sweeps past them.
    /// </summary>
    internal sealed class MonkSpinSweep : MonoBehaviour
    {
        private Player player;
        private float radius;
        private float duration;
        private float elapsed;
        private Quaternion startRot;
        private Vector3 startForward;
        private Action<Character> onHit;
        private readonly HashSet<Character> struck = new HashSet<Character>();

        internal static void Begin(Player player, float radius, float duration, Action<Character> onHit)
        {
            if (player == null)
            {
                return;
            }

            MonkSpinSweep sweep = player.GetComponent<MonkSpinSweep>();
            if (sweep == null)
            {
                sweep = player.gameObject.AddComponent<MonkSpinSweep>();
            }

            sweep.player = player;
            sweep.radius = radius;
            sweep.duration = Mathf.Max(0.15f, duration);
            sweep.elapsed = 0f;
            sweep.startRot = player.transform.rotation;
            Vector3 fwd = player.transform.forward;
            fwd.y = 0f;
            sweep.startForward = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
            sweep.onHit = onHit;
            sweep.struck.Clear();
        }

        private void LateUpdate()
        {
            if (player == null || player.IsDead())
            {
                Destroy(this);
                return;
            }

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float swept = t * 360f;
            player.transform.rotation = startRot * Quaternion.Euler(0f, swept, 0f);

            Vector3 origin = player.transform.position;
            SkillCast.MonkEachEnemy(origin, radius, player, delegate (Character foe)
            {
                if (struck.Contains(foe))
                {
                    return;
                }

                Vector3 to = foe.transform.position - origin;
                to.y = 0f;
                float bearing = to.sqrMagnitude > 0.01f ? Vector3.SignedAngle(startForward, to, Vector3.up) : 0f;
                if (bearing < 0f)
                {
                    bearing += 360f;
                }

                if (bearing <= swept + 20f || t >= 0.99f)
                {
                    struck.Add(foe);
                    if (onHit != null)
                    {
                        onHit(foe);
                    }
                }
            });

            if (t >= 1f)
            {
                player.transform.rotation = startRot;
                EffectVisuals.Flash(origin + (Vector3.up * 0.6f), "blunt", radius);
                Destroy(this);
            }
        }
    }

    /// <summary>
    /// Forces a non-boss enemy to flee from the Monk who used Intimidation, running on the client that owns the enemy.
    /// </summary>
    internal sealed class MonkFear : MonoBehaviour
    {
        private const string Rpc = "VC_MonkFear";
        private static readonly MethodInfo FleeMethod = AccessTools.Method(typeof(BaseAI), "Flee", new[] { typeof(float), typeof(Vector3) });
        private static ZRoutedRpc listening;

        internal Vector3 From;
        internal float Until;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, Vector3, float>(Rpc, OnFear);
        }

        internal static void Send(Player player, Character foe, float seconds)
        {
            if (player == null || foe == null || foe.IsDead() || State.GameRefs.IsTrainingDummy(foe))
            {
                return;
            }

            Vector3 from = player.transform.position;
            ZNetView view = State.GameRefs.View(foe);
            if (view == null || !view.IsValid())
            {
                return;
            }

            if (view.IsOwner())
            {
                Apply(foe, from, seconds);
                return;
            }

            Register();
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(view.GetZDO().GetOwner(), Rpc, foe.GetZDOID(), from, seconds);
            }
        }

        private static void OnFear(long sender, ZDOID id, Vector3 from, float seconds)
        {
            if (ZNetScene.instance == null)
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Character foe = go != null ? go.GetComponent<Character>() : null;
            if (foe != null)
            {
                Apply(foe, from, seconds);
            }
        }

        private static void Apply(Character foe, Vector3 from, float seconds)
        {
            if (foe == null || foe.IsDead())
            {
                return;
            }

            MonkFear fear = foe.GetComponent<MonkFear>();
            if (fear == null)
            {
                fear = foe.gameObject.AddComponent<MonkFear>();
            }

            fear.From = from;
            fear.Until = Time.time + Mathf.Clamp(seconds, 1f, 12f);
        }

        internal static bool Drive(BaseAI ai, float dt)
        {
            if (ai == null || FleeMethod == null)
            {
                return false;
            }

            MonkFear fear = ai.GetComponent<MonkFear>();
            if (fear == null)
            {
                return false;
            }

            Character foe = ai.GetComponent<Character>();
            if (foe == null || foe.IsDead() || Time.time >= fear.Until)
            {
                Destroy(fear);
                return false;
            }

            FleeMethod.Invoke(ai, new object[] { dt, fear.From });
            return true;
        }
    }

    /// <summary>
    /// Runs BaseAI.Flee while a creature is under Monk Intimidation.
    /// </summary>
    [HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI))]
    public static class MonkFearPatch
    {
        /// <summary>
        /// Drives flee movement while Intimidation is active on this creature.
        /// </summary>
        /// <param name="__instance">The monster AI ticking.</param>
        /// <param name="dt">Elapsed seconds since the last tick.</param>
        /// <param name="__result">Set to true when fear took over this tick.</param>
        /// <returns>False to skip normal attack AI while fleeing.</returns>
        public static bool Prefix(MonsterAI __instance, float dt, ref bool __result)
        {
            if (!MonkFear.Drive(__instance, dt))
            {
                return true;
            }

            __result = true;
            return false;
        }
    }
}
