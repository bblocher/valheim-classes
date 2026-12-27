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

            VampiricThrust.Play(caster, foe.GetCenterPoint());
            BloodSiphon.Launch(foe, caster, true);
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

    // Drives the right arm straight at the foe for a moment, on top of whatever the body is doing, so it never
    // stops the caster moving. Each client runs its own copy.
    internal sealed class VampiricThrust : MonoBehaviour
    {
        private const float Out = 0.1f;
        private const float Hold = 0.7f;
        private const float Done = 0.95f;

        private Transform upper;
        private Transform lower;
        private Transform hand;
        private Vector3 point;
        private float age;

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

            thrust.upper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            thrust.lower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            thrust.hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            thrust.point = at;
            thrust.age = 0f;
        }

        // After the animator has posed the frame.
        private void LateUpdate()
        {
            age += Time.deltaTime;
            if (age >= Done || upper == null || lower == null || hand == null)
            {
                Destroy(this);
                return;
            }

            float weight = age < Out ? Mathf.SmoothStep(0f, 1f, age / Out) : 1f - Mathf.SmoothStep(0f, 1f, (age - Hold) / (Done - Hold));
            Quaternion straight = Quaternion.FromToRotation(hand.position - lower.position, lower.position - upper.position);
            lower.rotation = Quaternion.Slerp(Quaternion.identity, straight, weight) * lower.rotation;
            Quaternion aim = Quaternion.FromToRotation(hand.position - upper.position, point - upper.position);
            upper.rotation = Quaternion.Slerp(Quaternion.identity, aim, weight) * upper.rotation;
        }
    }
}
