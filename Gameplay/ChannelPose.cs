using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Channeling poses shown while a player holds a concentration spell, in place of the standing idle.
    /// Two-handed concentration spells (the wizard storms and Grim Possesion) use both arms raised forward and outward, weaving slowly.
    /// Single-target concentration spells (the wizard beams and Blood Tether) raise only the right arm forward.
    /// The arms are posed on their bones after the animator runs, so walking, sprinting, and jumping keep their leg animation.
    /// The pose yields while the player attacks, dodges, blocks, plays an emote, sits, sleeps, swims, rides, or lies in Feign Death.
    /// The caster writes the pose to its ZDO, so every client shows it on that player.
    /// </summary>
    public static class ChannelPose
    {
        /// <summary>No concentration pose.</summary>
        public const int None = 0;

        /// <summary>One-handed channeling pose, for single-target concentration spells.</summary>
        public const int OneHand = 1;

        /// <summary>Two-handed channeling pose, for two-handed concentration spells.</summary>
        public const int TwoHands = 2;

        private const string PoseKey = "vc_channelpose";
        private const float BlendSpeed = 5f;

        private static readonly string[] TwoHandStatuses = { "vc_avalanche", "vc_blizzard", "vc_lightningstorm", "vc_meteor", "vc_grim" };
        private static readonly string[] OneHandStatuses = { "vc_earthgrasp", "vc_frostray", "vc_witchbolt", "vc_immolation", "vc_tether" };

        private sealed class Blend
        {
            public int Pose;
            public float Weight;
        }

        private static readonly Dictionary<int, Blend> blends = new Dictionary<int, Blend>();
        private static int written = -1;
        private static long writtenPlayer;

        /// <summary>
        /// Publishes the local player's concentration pose and poses every player whose synced pose is set.
        /// Call once a frame from LateUpdate, after the animator has posed the bones.
        /// </summary>
        public static void Tick()
        {
            Player local = Player.m_localPlayer;
            if (local != null)
            {
                Publish(local);
            }

            List<Player> players = GameRefs.Players;
            float dt = Time.deltaTime;
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player == null)
                {
                    continue;
                }

                Apply(player, Read(player), dt);
            }
        }

        /// <summary>
        /// The concentration pose a player should hold from the concentration spells recorded on this client.
        /// A two-handed concentration spell wins when both kinds are held.
        /// </summary>
        /// <param name="player">The player whose recorded concentration spells are checked.</param>
        /// <returns>TwoHands, OneHand, or None.</returns>
        public static int PoseFor(Player player)
        {
            if (player == null || player.IsDead())
            {
                return None;
            }

            for (int i = 0; i < TwoHandStatuses.Length; i++)
            {
                if (Concentration.Holding(player, TwoHandStatuses[i]))
                {
                    return TwoHands;
                }
            }

            for (int i = 0; i < OneHandStatuses.Length; i++)
            {
                if (Concentration.Holding(player, OneHandStatuses[i]))
                {
                    return OneHand;
                }
            }

            return None;
        }

        private static void Publish(Player player)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            if (zdo == null)
            {
                return;
            }

            int pose = PoseFor(player);
            long id = player.GetPlayerID();
            if (pose == written && id == writtenPlayer && zdo.GetInt(PoseKey, 0) == pose)
            {
                return;
            }

            written = pose;
            writtenPlayer = id;
            if (zdo.GetInt(PoseKey, 0) != pose)
            {
                zdo.Set(PoseKey, pose);
            }
        }

        private static int Read(Player player)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return None;
            }

            ZDO zdo = view.GetZDO();
            if (zdo == null)
            {
                return None;
            }

            int pose = zdo.GetInt(PoseKey, 0);
            return pose == OneHand || pose == TwoHands ? pose : None;
        }

        private static void Apply(Player player, int pose, float dt)
        {
            int key = player.GetInstanceID();
            Blend blend;
            if (!blends.TryGetValue(key, out blend))
            {
                if (pose == None)
                {
                    return;
                }

                blend = new Blend();
                blends[key] = blend;
            }

            bool show = pose != None && !Yields(player);
            if (show)
            {
                blend.Pose = pose;
            }

            float goal = show ? 1f : 0f;
            blend.Weight = Mathf.MoveTowards(blend.Weight, goal, BlendSpeed * Mathf.Max(0f, dt));
            if (blend.Weight <= 0f)
            {
                blend.Pose = None;
                if (pose == None)
                {
                    blends.Remove(key);
                }

                return;
            }

            Animator animator = GameRefs.AnimatorOf(player);
            if (animator == null || !animator.isHuman)
            {
                return;
            }

            float weight = Mathf.SmoothStep(0f, 1f, blend.Weight);
            if (blend.Pose == TwoHands)
            {
                PoseTwoHands(player, animator, weight);
            }
            else if (blend.Pose == OneHand)
            {
                PoseOneHand(player, animator, weight);
            }
        }

        private static bool Yields(Player player)
        {
            return player.IsDead()
                || player.InAttack()
                || player.InDodge()
                || player.IsBlocking()
                || player.InEmote()
                || player.IsSitting()
                || player.IsSleeping()
                || player.IsSwimming()
                || player.IsAttached()
                || player.IsRiding()
                || player.IsTeleporting()
                || FeignBody.Lying(player);
        }

        private static void PoseTwoHands(Player player, Animator animator, float weight)
        {
            Transform basis = player.transform;
            Vector3 forward = basis.forward;
            Vector3 right = basis.right;
            Vector3 up = basis.up;
            float time = Time.time;
            float weave = Mathf.Sin(time * 2.3f);
            float pulse = Mathf.Sin(time * 3.7f);
            float breath = Mathf.Sin(time * 1.6f) * 0.04f;

            Vector3 rightUpper = (forward * 0.72f) + (right * (0.58f + (weave * 0.08f))) + (up * (0.22f + breath + (pulse * 0.05f)));
            Vector3 leftUpper = (forward * 0.72f) - (right * (0.58f - (weave * 0.08f))) + (up * (0.22f + breath - (pulse * 0.05f)));
            Vector3 rightLower = (forward * (0.62f + (pulse * 0.06f))) - (right * (0.28f + (weave * 0.1f))) + (up * (0.62f + (weave * 0.08f)));
            Vector3 leftLower = (forward * (0.62f - (pulse * 0.06f))) + (right * (0.28f + (weave * 0.1f))) + (up * (0.62f - (weave * 0.08f)));

            Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, rightUpper, weight);
            Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, leftUpper, weight);
            Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, rightLower, weight);
            Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, leftLower, weight);
        }

        private static void PoseOneHand(Player player, Animator animator, float weight)
        {
            Transform basis = player.transform;
            float time = Time.time;
            float pulse = Mathf.Sin(time * 3.2f);
            float sway = Mathf.Sin(time * 2.1f);

            Vector3 upper = (basis.forward * 0.78f) + (basis.right * (0.16f + (sway * 0.04f))) + (basis.up * (0.2f + (pulse * 0.04f)));
            Vector3 lower = (basis.forward * 0.92f) + (basis.right * (sway * 0.05f)) + (basis.up * (0.32f + (pulse * 0.07f)));

            Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, upper, weight);
            Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, lower, weight);
        }

        private static void Aim(Animator animator, HumanBodyBones bone, HumanBodyBones child, Vector3 direction, float weight)
        {
            Transform from = animator.GetBoneTransform(bone);
            Transform to = animator.GetBoneTransform(child);
            if (from == null || to == null || direction.sqrMagnitude < 0.0001f)
            {
                return;
            }

            Vector3 current = to.position - from.position;
            if (current.sqrMagnitude < 0.000001f)
            {
                return;
            }

            Quaternion turn = Quaternion.FromToRotation(current, direction.normalized);
            from.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * from.rotation;
        }
    }
}
