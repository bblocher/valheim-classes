using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Necromancer Vampiric Touch: an instant melee touch that heals for part of the damage it really does.
    /// </summary>
    internal static class VampiricTouch
    {
        private const string VfxRpc = "vc_vampiric_touch";
        private const string HealRpc = "vc_vampiric_heal";
        private const float DamageAtFull = 350f;
        private const float CooldownAtFull = 60f;
        private const float HealAtFull = 0.5f;

        /// <summary>Melee touch reach, from the caster's body to the target's surface.</summary>
        internal const float Reach = 3f;

        /// <summary>Marks a touch hit, so the client that owns the creature can report the health it took.</summary>
        internal static readonly int HitMark = "vc_vampiric_hit".GetStableHashCode();

        private static ZRoutedRpc listening;

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "necromancer" && skill.Button == "harm";
        }

        // Level / 80 times Blood Magic / 100. Every number on the spell scales with this.
        private static float Scale(Player player)
        {
            if (player == null || player.GetSkills() == null)
            {
                return 0f;
            }

            float blood = Mathf.Clamp(player.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic), 0f, 100f) / 100f;
            return (Mathf.Max(1, Progress.GetLevel(player)) / 80f) * blood;
        }

        internal static float Damage(Player player)
        {
            return DamageAtFull * Scale(player);
        }

        internal static float Cooldown(Player player)
        {
            return Mathf.Max(0f, CooldownAtFull * Scale(player));
        }

        internal static float HealShare(Player player)
        {
            return HealAtFull * Scale(player);
        }

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, ZDOID>(VfxRpc, OnVfx);
            listening.Register<long, float>(HealRpc, OnHeal);
        }

        internal static void Cast(Player player, Character target)
        {
            Register();
            Vector3 flat = target.GetCenterPoint() - player.transform.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.01f && !player.IsAttached() && !player.IsRiding())
            {
                player.transform.rotation = Quaternion.LookRotation(flat.normalized);
            }

            // The picture goes out before the hit, so every client still has the creature when a touch kills it.
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, VfxRpc, player.GetZDOID(), target.GetZDOID());
            }

            EffectVisuals.HitHalfSpirit(target, player, Damage(player), HitMark);
        }

        // A thrust forward that touches nobody: no damage, healing, or blood siphon.
        internal static void CastMiss(Player player)
        {
            Register();
            if (!player.IsAttached() && !player.IsRiding())
            {
                player.transform.rotation = player.GetLookYaw();
            }

            if (ZNetScene.instance != null && ZNetScene.instance.FindInstance(player.GetZDOID()) != null)
            {
                if (ZRoutedRpc.instance != null)
                {
                    ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, VfxRpc, player.GetZDOID(), player.GetZDOID());
                    return;
                }
            }

            VampiricThrust.Play(player, player.GetEyePoint() + (player.transform.forward * 1.5f) - (Vector3.up * 0.3f));
        }

        private static void OnVfx(long sender, ZDOID casterId, ZDOID targetId)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject from = ZNetScene.instance.FindInstance(casterId);
            GameObject to = ZNetScene.instance.FindInstance(targetId);
            Player caster = from != null ? from.GetComponent<Player>() : null;
            Character foe = to != null ? to.GetComponent<Character>() : null;
            if (caster == null || foe == null)
            {
                return;
            }

            if (casterId == targetId)
            {
                VampiricThrust.Play(caster, caster.GetEyePoint() + (caster.transform.forward * 1.5f) - (Vector3.up * 0.3f));
                NecromancerSounds.PlayLocal(NecromancerSounds.KindVampiricCast, caster.GetEyePoint(), 0.80f, 30f, ClassAudio.IsLocalSender(sender));
                return;
            }

            VampiricThrust.Play(caster, foe.GetCenterPoint());
            BloodSiphon.Launch(foe, caster, true);
            bool isLocal = ClassAudio.IsLocalSender(sender);
            NecromancerSounds.PlayLocal(NecromancerSounds.KindVampiricCast, caster.GetEyePoint(), 0.80f, 30f, isLocal);
            NecromancerSounds.PlayLocal(NecromancerSounds.KindVampiricHit, foe.GetCenterPoint(), 0.88f, 34f, isLocal);
        }

        // Runs on the caster's client, which owns their health and Blood Magic.
        private static void OnHeal(long sender, long casterId, float dealt)
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.IsDead() || player.GetPlayerID() != casterId || dealt <= 0f)
            {
                return;
            }

            DarkArts.BeginOwn();
            try
            {
                player.Heal(dealt * HealShare(player), true);
            }
            finally
            {
                DarkArts.EndOwn();
            }
        }

        // Damage is applied by whoever owns the creature, so the health actually lost is measured there.
        [HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
        private static class Measure
        {
            private static void Prefix(Character __instance, HitData hit, out float __state)
            {
                __state = __instance != null && hit != null && hit.m_statusEffectHash == HitMark ? __instance.GetHealth() : 0f;
            }

            private static void Postfix(Character __instance, HitData hit, float __state)
            {
                if (__state <= 0f || __instance == null || ZRoutedRpc.instance == null)
                {
                    return;
                }

                float dealt = __state - Mathf.Max(0f, __instance.GetHealth());
                Player attacker = hit.GetAttacker() as Player;
                ZNetView view = attacker != null ? GameRefs.View(attacker) : null;
                if (dealt <= 0f || view == null || !view.IsValid())
                {
                    return;
                }

                Register();
                ZRoutedRpc.instance.InvokeRoutedRPC(view.GetZDO().GetOwner(), HealRpc, attacker.GetPlayerID(), dealt);
            }
        }
    }

    // Poses the right arm through a palm strike toward the foe: the elbow cocks back, unbends into the reach, holds while
    // the blood comes in, and eases back. It is layered over whatever the body is doing, so it never stops the caster
    // moving. Each client runs its own copy.
    internal sealed class VampiricThrust : MonoBehaviour
    {
        private const float Wind = 0.14f;
        private const float Strike = 0.32f;
        private const float Hold = 0.9f;
        private const float Done = 1.35f;

        // Body space: x right, y up, z forward.
        private static readonly Vector3 CockedUpper = new Vector3(0.35f, -0.87f, -0.35f).normalized;
        private static readonly Vector3 CockedFore = new Vector3(-0.12f, 0.25f, 0.9f).normalized;

        private static readonly HumanBodyBones[][] Fingers =
        {
            new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal }
        };

        private static readonly string[][] FingerNames =
        {
            new[] { "index" },
            new[] { "middle" },
            new[] { "ring" },
            new[] { "little", "pinky" }
        };

        private sealed class Posed
        {
            internal Transform Bone;
            internal Quaternion Base;
            internal Quaternion Written;
            internal bool Wrote;
        }

        private readonly List<Posed> posed = new List<Posed>();
        private Animator animator;
        private Transform chest;
        private Transform shoulder;
        private Transform upper;
        private Transform lower;
        private Transform hand;
        private Vector3 point;
        private float age;
        private float weight;
        private float fromWeight;
        private Vector3 fromUpper;
        private Vector3 fromFore;
        private Vector3 lastUpper;
        private Vector3 lastFore;
        private Vector3 handAt;
        private bool hasHandAt;

        internal static void Play(Player player, Vector3 at)
        {
            Animator animator = GameRefs.AnimatorOf(player);
            if (animator == null || !animator.isHuman || player.IsDead())
            {
                return;
            }

            VampiricThrust thrust = player.GetComponent<VampiricThrust>();
            if (thrust == null)
            {
                thrust = player.gameObject.AddComponent<VampiricThrust>();
            }

            thrust.Begin(animator, at);
        }

        // Where the posed hand was last frame, carried along with the body.
        internal bool TryHandPoint(out Vector3 at)
        {
            at = hasHandAt ? transform.TransformPoint(handAt) : Vector3.zero;
            return hasHandAt;
        }

        private void Begin(Animator source, Vector3 at)
        {
            Restore();
            animator = source;
            chest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            if (chest == null)
            {
                chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            }

            shoulder = animator.GetBoneTransform(HumanBodyBones.RightShoulder);
            upper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            lower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            hand = animator.GetBoneTransform(HumanBodyBones.RightHand);

            posed.Clear();
            Track(chest);
            Track(shoulder);
            Track(upper);
            Track(lower);
            Track(hand);
            for (int f = 0; f < Fingers.Length; f++)
            {
                Track(Finger(f, 0));
                Track(Finger(f, 1));
            }

            // A touch cast again mid-swing carries on from where the arm is instead of snapping.
            fromWeight = weight;
            fromUpper = weight > 0.01f ? lastUpper : CockedUpper;
            fromFore = weight > 0.01f ? lastFore : CockedFore;
            point = at;
            age = 0f;
        }

        private void Track(Transform bone)
        {
            if (bone != null)
            {
                posed.Add(new Posed { Bone = bone });
            }
        }

        // If a bone still holds what was written last frame, the animator has not refreshed it, so put its own pose
        // back first. Otherwise the turns would pile up and the arm would jitter.
        private void Restore()
        {
            for (int i = 0; i < posed.Count; i++)
            {
                Posed p = posed[i];
                if (p.Wrote && p.Bone != null && Quaternion.Angle(p.Bone.localRotation, p.Written) < 0.05f)
                {
                    p.Bone.localRotation = p.Base;
                }

                p.Wrote = false;
            }
        }

        private void OnDestroy()
        {
            Restore();
        }

        // After the animator has posed the frame.
        private void LateUpdate()
        {
            age += Time.deltaTime;
            Restore();
            if (age >= Done || upper == null || lower == null || hand == null)
            {
                Destroy(this);
                return;
            }

            for (int i = 0; i < posed.Count; i++)
            {
                if (posed[i].Bone != null)
                {
                    posed[i].Base = posed[i].Bone.localRotation;
                }
            }

            Pose();

            for (int i = 0; i < posed.Count; i++)
            {
                if (posed[i].Bone != null)
                {
                    posed[i].Written = posed[i].Bone.localRotation;
                    posed[i].Wrote = true;
                }
            }

            handAt = transform.InverseTransformPoint(hand.position);
            hasHandAt = true;
        }

        private static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - (2f * t));
        }

        // Cubic ease in and out: builds speed, then settles into the reach.
        private static float Drive(float t)
        {
            t = Mathf.Clamp01(t);
            float back = 2f - (2f * t);
            return t < 0.5f ? 4f * t * t * t : 1f - (back * back * back * 0.5f);
        }

        // The direction of the foe in body space, kept inside what a right arm can comfortably reach.
        private Vector3 Aim()
        {
            Vector3 local = transform.InverseTransformDirection(point - upper.position).normalized;
            float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -45f, 60f);
            float pitch = Mathf.Clamp(local.y, -0.5f, 0.5f);
            Vector3 flat = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            return (flat * Mathf.Sqrt(1f - (pitch * pitch))) + (Vector3.up * pitch);
        }

        private void Pose()
        {
            Vector3 aim = Aim();
            float cock = Ease(age / Wind);
            float drive = Drive((age - Wind) / (Strike - Wind));
            float follow = Mathf.Sin(Mathf.PI * Mathf.Clamp01((age - Strike) / 0.24f));
            weight = age < Wind ? Mathf.Lerp(fromWeight, 1f, cock) : 1f - Ease((age - Hold) / (Done - Hold));

            // The elbow always bends toward the front and top of the arm, never backward.
            Vector3 reachUpper = (aim + new Vector3(0.07f, -0.08f, 0f)).normalized;
            Vector3 reachFore = (aim + new Vector3(0f, 0.02f + (0.07f * follow), 0f)).normalized;
            Vector3 upperDir = age < Wind ? Vector3.Slerp(fromUpper, CockedUpper, cock) : Vector3.Slerp(CockedUpper, reachUpper, drive);
            Vector3 foreDir = age < Wind ? Vector3.Slerp(fromFore, CockedFore, cock) : Vector3.Slerp(CockedFore, reachFore, drive);
            lastUpper = upperDir;
            lastFore = foreDir;

            // The chest and shoulder draw back with the elbow, then turn into the strike.
            float twist = age < Wind ? 1f : 1f - (2.2f * drive);
            Turn(chest, 4f * twist * weight);
            Turn(shoulder, 8f * twist * weight);

            Point(upper, lower, transform.TransformDirection(upperDir), weight);
            Point(lower, hand, transform.TransformDirection(foreDir), weight);
            OpenPalm(aim, drive, follow);
        }

        private void Turn(Transform bone, float degrees)
        {
            if (bone != null)
            {
                bone.rotation = Quaternion.AngleAxis(degrees, transform.up) * bone.rotation;
            }
        }

        private static void Point(Transform bone, Transform child, Vector3 direction, float amount)
        {
            Vector3 current = child.position - bone.position;
            if (current.sqrMagnitude < 0.000001f)
            {
                return;
            }

            Quaternion turn = Quaternion.FromToRotation(current, direction);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, amount) * bone.rotation;
        }

        private Transform Finger(int finger, int joint)
        {
            Transform bone = animator.GetBoneTransform(Fingers[finger][joint]);
            if (bone != null)
            {
                return bone;
            }

            // A rig that leaves its fingers out of the humanoid map still names them under the hand.
            Transform[] under = hand.GetComponentsInChildren<Transform>();
            for (int i = 0; i < under.Length; i++)
            {
                string name = under[i].name.ToLowerInvariant();
                for (int k = 0; k < FingerNames[finger].Length; k++)
                {
                    if (name.Contains(FingerNames[finger][k] + (joint + 1)))
                    {
                        return under[i];
                    }
                }
            }

            return null;
        }

        // Rolls the palm to face the foe with the fingers raised. The forearm takes most of the roll so the wrist does
        // not pinch.
        private void OpenPalm(Vector3 aim, float drive, float follow)
        {
            Transform index = Finger(0, 0);
            Transform middle = Finger(1, 0);
            Transform little = Finger(3, 0);
            if (index == null || middle == null || little == null)
            {
                return;
            }

            Vector3 raised = new Vector3(-0.1f, 0.85f, 0f) + (aim * (0.4f + (0.35f * follow)));
            Vector3 fingers = transform.TransformDirection(Vector3.Slerp(CockedFore, raised.normalized, drive));
            Vector3 palm = transform.TransformDirection(Vector3.Slerp(new Vector3(-0.8f, -0.6f, 0f).normalized, aim, drive));
            Vector3.OrthoNormalize(ref fingers, ref palm);
            Quaternion wanted = Quaternion.LookRotation(fingers, palm);

            Vector3 axis = (hand.position - lower.position).normalized;
            Quaternion full = wanted * Quaternion.Inverse(HandFrame(index, middle, little));
            float sign = full.w < 0f ? -1f : 1f;
            Vector3 along = axis * (Vector3.Dot(new Vector3(full.x, full.y, full.z), axis) * sign);
            float size = Mathf.Sqrt(along.sqrMagnitude + (full.w * full.w));
            if (size > 0.0001f)
            {
                Quaternion roll = new Quaternion(along.x / size, along.y / size, along.z / size, full.w * sign / size);
                lower.rotation = Quaternion.Slerp(Quaternion.identity, roll, weight * 0.65f) * lower.rotation;
            }

            Quaternion rest = wanted * Quaternion.Inverse(HandFrame(index, middle, little));
            hand.rotation = Quaternion.Slerp(Quaternion.identity, rest, weight) * hand.rotation;

            // Uncurl the fingers into an open hand.
            Vector3 open = middle.position - hand.position;
            for (int f = 0; f < Fingers.Length; f++)
            {
                Transform first = Finger(f, 0);
                Transform second = Finger(f, 1);
                Transform third = Finger(f, 2);
                if (first != null && second != null)
                {
                    Point(first, second, open, weight * drive * 0.75f);
                    if (third != null)
                    {
                        Point(second, third, open, weight * drive * 0.75f);
                    }
                }
            }
        }

        // Forward along the fingers, up out of the palm.
        private Quaternion HandFrame(Transform index, Transform middle, Transform little)
        {
            Vector3 fingers = middle.position - hand.position;
            Vector3 palm = Vector3.Cross(fingers, index.position - little.position);
            Vector3.OrthoNormalize(ref fingers, ref palm);
            return Quaternion.LookRotation(fingers, palm);
        }
    }
}
