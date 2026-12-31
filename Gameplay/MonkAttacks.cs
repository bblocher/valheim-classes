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
        /// Casts one of the Monk's unarmed strike skills (Tiger Claw, Rapid Punch, Round Kick, or Dragon Punch).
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
                CastRapidPunch(player, skill);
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
            PaladinSwing.Begin(player, "dual_knives0", "dual knives slash 1", 1.35f, 0.28f, 0.42f, delegate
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
            }, null).AsMonk();

            SkillCast.AcceptMonk();
        }

        private static void CastRapidPunch(Player player, SkillDef skill)
        {
            Character target;
            if (!AcquireFoe(player, skill, FistReach, out target))
            {
                return;
            }
            int count = MonkFists.RapidCount(MonkFists.Unarmed(player));
            float damage = SkillCast.MonkHitDamage(player, skill) * MonkFists.RapidDamageFactor(count);
            FaceTarget(player, target);
            Character aimed = target;

            void Punch(int index)
            {
                if (player == null || player.IsDead())
                {
                    return;
                }
                bool second = index % 2 == 1;
                PaladinSwing.Begin(player,
                    second ? "unarmed_attack1" : "unarmed_attack0",
                    second ? "Unarmed punch 2" : "Unarmed punch 1",
                    MonkFists.RapidSpeed,
                    second ? 0.45f : 0.42f,
                    second ? 0.75f : 0.72f,
                    delegate
                    {
                        if (player == null || player.IsDead())
                        {
                            return;
                        }
                        Character foe = LiveInRange(player, aimed, FistReach + (second ? 1.2f : 1.0f));
                        if (foe != null)
                        {
                            if (aimed == null || aimed.IsDead())
                            {
                                aimed = foe;
                            }
                            EffectVisuals.Hit(foe, player, "blunt", damage, false);
                            EffectVisuals.Flash(foe.GetCenterPoint(), "blunt", index == count - 1 ? 2.3f : 2.0f);
                        }
                        if (index + 1 < count)
                        {
                            Punch(index + 1);
                        }
                    }, null).AsMonk(true);
            }

            Punch(0);
            SkillCast.AcceptMonk();
        }

        private static void CastRoundKick(Player player, SkillDef skill)
        {
            float damage = SkillCast.MonkHitDamage(player, skill);
            float radius = skill.B > 1f ? skill.B : 3.8f;

            // Play the vanilla unarmed kick clip and spin only the visual model 360 degrees while sweeping hits at each foe's bearing.
            PaladinSwing.Begin(player, "unarmed_kick", "Unarmed kick", 1.15f, 0.35f, 0.5f, null, null).AsMonk();
            float roundSpeed = PaladinSwing.MonkMultiplier(player);
            MonkSpinSweep.Begin(player, radius, MonkSpinSweep.Seconds / roundSpeed, delegate (Character foe)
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
            PaladinSwing.Begin(player, "swing_longsword2", "swing_sword 2", 0.72f, 0.48f, 0.48f, delegate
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
            }, null).AsMonk();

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

            // Play the strike anyway. It lands only if an enemy is in reach at contact.
            target = null;
            return true;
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
    /// Spins the Monk's visual model 360 degrees for Round Kick and delivers each enemy's hit at the moment the kick sweeps past them.
    /// Only the Visual child turns, so the player root, look direction, and camera stay put. The torso leans back while the kicking leg extends. Other clients play the same visual spin and lean from an RPC.
    /// </summary>
    internal sealed class MonkSpinSweep : MonoBehaviour
    {
        /// <summary>Total seconds of the spin, from the first turn to the settled stance.</summary>
        internal const float Seconds = 0.72f;

        private const float WindupEnd = 0.30f;
        private const float StrikeEnd = 0.74f;
        private const float WindupAngle = 75f;
        private const float StrikeAngle = 315f;
        private const float LeanStart = 0.20f;
        private const float LeanFull = 0.42f;
        private const float LeanDegrees = 20f;
        private const string Rpc = "VC_MonkRoundSpin";
        private const string FastRpc = "VC_MonkRoundSpinFast";
        private static ZRoutedRpc listening;

        private Player player;
        private float radius;
        private float duration;
        private float elapsed;
        private Vector3 startForward;
        private Action<Character> onHit;
        private bool dealsHits;
        private Transform visual;
        private Quaternion visualBase;
        private bool holding;
        private Transform spine;
        private Quaternion spineBase;
        private Quaternion spineWritten;
        private bool leaning;
        private readonly HashSet<Character> struck = new HashSet<Character>();

        /// <summary>
        /// Registers the RPC that plays the Round Kick spin on other clients.
        /// </summary>
        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID>(Rpc, OnRemote);
            listening.Register<ZDOID, float>(FastRpc, OnRemoteFast);
        }

        private static void OnRemote(long sender, ZDOID id)
        {
            OnRemoteFast(sender, id, Seconds);
        }

        private static void OnRemoteFast(long sender, ZDOID id, float duration)
        {
            if (ZNet.instance != null && (sender == ZNet.GetUID() || ZNet.instance.IsDedicated()))
            {
                return;
            }

            if (ZNetScene.instance == null)
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Player remote = go != null ? go.GetComponent<Player>() : null;
            if (remote != null && remote != Player.m_localPlayer)
            {
                Start(remote, 0f, Mathf.Clamp(duration, 0.15f, Seconds), null, false);
            }
        }

        internal static void Begin(Player player, float radius, float duration, Action<Character> onHit)
        {
            if (player == null)
            {
                return;
            }

            Start(player, radius, duration, onHit, true);
            Register();
            ZNetView view = State.GameRefs.View(player);
            if (ZRoutedRpc.instance != null && view != null && view.IsValid())
            {
                if (duration < Seconds - 0.001f)
                {
                    ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, FastRpc, player.GetZDOID(), duration);
                }
                else
                {
                    ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, player.GetZDOID());
                }
            }
        }

        private static void Start(Player player, float radius, float duration, Action<Character> onHit, bool dealsHits)
        {
            MonkSpinSweep sweep = player.GetComponent<MonkSpinSweep>();
            if (sweep == null)
            {
                sweep = player.gameObject.AddComponent<MonkSpinSweep>();
            }

            sweep.Restore();
            sweep.player = player;
            sweep.radius = radius;
            sweep.duration = Mathf.Max(0.15f, duration);
            sweep.elapsed = 0f;
            Vector3 fwd = player.transform.forward;
            fwd.y = 0f;
            sweep.startForward = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
            sweep.onHit = onHit;
            sweep.dealsHits = dealsHits;
            sweep.struck.Clear();
            GameObject vis = player.GetVisual();
            sweep.visual = vis != null ? vis.transform : null;
            sweep.spine = null;
            if (sweep.visual != null)
            {
                Animator animator = sweep.visual.GetComponentInChildren<Animator>();
                if (animator == null)
                {
                    animator = State.GameRefs.AnimatorOf(player);
                }

                if (animator != null && animator.isHuman)
                {
                    sweep.spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                    if (sweep.spine == null)
                    {
                        sweep.spine = animator.GetBoneTransform(HumanBodyBones.Chest);
                    }
                }

                sweep.visualBase = sweep.visual.localRotation;
                sweep.holding = true;
            }

            sweep.enabled = true;
        }

        /// <summary>
        /// Body yaw at a point through the spin: a slow windup turn to 75 degrees, a fast strike rotation to 315 degrees,
        /// and a settle from 315 to 360 degrees back to the original facing.
        /// </summary>
        /// <param name="t">Progress through the spin, from 0 to 1.</param>
        /// <returns>Yaw offset in degrees, from 0 to 360.</returns>
        internal static float SpinAngle(float t)
        {
            t = Mathf.Clamp01(t);
            if (t <= WindupEnd)
            {
                float u = t / WindupEnd;
                return WindupAngle * u * u;
            }

            if (t <= StrikeEnd)
            {
                float u = (t - WindupEnd) / (StrikeEnd - WindupEnd);
                return WindupAngle + ((StrikeAngle - WindupAngle) * u);
            }

            float v = (t - StrikeEnd) / (1f - StrikeEnd);
            float eased = 1f - ((1f - v) * (1f - v));
            return StrikeAngle + ((360f - StrikeAngle) * eased);
        }

        // Upright during the windup, leaning through the extended strike, and upright again when the spin settles.
        private static float LeanWeight(float t)
        {
            if (t <= LeanStart || t >= 1f)
            {
                return 0f;
            }

            if (t < LeanFull)
            {
                return Mathf.SmoothStep(0f, 1f, (t - LeanStart) / (LeanFull - LeanStart));
            }

            if (t <= StrikeEnd)
            {
                return 1f;
            }

            return 1f - Mathf.SmoothStep(0f, 1f, (t - StrikeEnd) / (1f - StrikeEnd));
        }

        private void LateUpdate()
        {
            RestoreLean();
            if (player == null || player.IsDead() || visual == null)
            {
                Restore();
                Destroy(this);
                return;
            }

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float swept = SpinAngle(t);
            visual.localRotation = Quaternion.Euler(0f, swept, 0f) * visualBase;
            if (t < 1f)
            {
                ApplyLean(t, swept);
            }

            Vector3 origin = player.transform.position;
            if (dealsHits)
            {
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

                    // Foes inside the windup arc are passed before the leg extends, so they are hit as the body comes back around.
                    float pass = bearing < WindupAngle ? bearing + 360f : bearing;
                    if ((swept >= WindupAngle && swept + 8f >= pass) || t >= 0.99f)
                    {
                        struck.Add(foe);
                        if (onHit != null)
                        {
                            onHit(foe);
                        }
                    }
                });
            }

            if (t >= 1f)
            {
                Restore();
                if (dealsHits)
                {
                    EffectVisuals.Flash(origin + (Vector3.up * 0.6f), "blunt", radius);
                }

                Destroy(this);
            }
        }

        private void ApplyLean(float t, float swept)
        {
            float weight = LeanWeight(t);
            if (spine == null || weight <= 0f)
            {
                return;
            }

            Transform parent = visual.parent;
            Vector3 localForward = Quaternion.Euler(0f, swept, 0f) * Vector3.forward;
            Vector3 up = parent != null ? parent.up : Vector3.up;
            Vector3 forward = parent != null ? parent.TransformDirection(localForward) : localForward;
            forward = Vector3.ProjectOnPlane(forward, up).normalized;
            if (forward.sqrMagnitude < 0.001f)
            {
                return;
            }

            // Lean the upper body backward relative to the spinning visual model, leaving the hips and legs alone.
            float angle = LeanDegrees * weight * Mathf.Deg2Rad;
            Vector3 tilted = (up * Mathf.Cos(angle)) - (forward * Mathf.Sin(angle));
            spineBase = spine.localRotation;
            spine.rotation = Quaternion.FromToRotation(up, tilted) * spine.rotation;
            spineWritten = spine.localRotation;
            leaning = true;
        }

        private void RestoreLean()
        {
            if (leaning && spine != null && SameRotation(spine.localRotation, spineWritten))
            {
                spine.localRotation = spineBase;
            }

            leaning = false;
        }

        private static bool SameRotation(Quaternion a, Quaternion b)
        {
            // Compare components directly or with the opposite sign, since both describe the same rotation.
            float same = Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) + Mathf.Abs(a.z - b.z) + Mathf.Abs(a.w - b.w);
            float opposite = Mathf.Abs(a.x + b.x) + Mathf.Abs(a.y + b.y) + Mathf.Abs(a.z + b.z) + Mathf.Abs(a.w + b.w);
            return Mathf.Min(same, opposite) < 0.00001f;
        }

        private void Restore()
        {
            RestoreLean();
            if (holding && visual != null)
            {
                visual.localRotation = visualBase;
            }

            holding = false;
        }

        private void OnDisable()
        {
            Restore();
        }

        private void OnDestroy()
        {
            Restore();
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

        /// <summary>Number of live fear markers, so monster AI can skip the lookup when nobody is feared.</summary>
        internal static int Live;

        private void OnEnable()
        {
            Live++;
        }

        private void OnDisable()
        {
            Live--;
        }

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
            if (ai == null || FleeMethod == null || MonkFear.Live == 0)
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
