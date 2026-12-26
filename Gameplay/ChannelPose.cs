using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Arm poses for wizard concentration spells and magician elemental summons.
    /// Two-handed concentration spells (Avalanche, Blizzard, Lightning Storm, and Meteor Storm) keep the right hand raised high and steady, as if calling a storm down from the sky, while the left hand weaves.
    /// Single-target concentration spells (Earthen Grasp, Ray of Frost, Witch Bolt, and Immolation) circle and push the left hand outward toward the target while the right arm stays relaxed.
    /// A magician elemental summon reaches both arms out in front, angled down toward the ground, and draws them upward with gentle pulling pulses, then holds a short raised flourish when the summon finishes.
    /// Concentration poses play only while the player stands idle, and drop quickly as soon as the player moves or plays any other animation.
    /// The arms are posed on their bones after the animator runs.
    /// The owner writes the pose, and the summon progress, to its ZDO, so every client shows it on that player.
    /// </summary>
    public static class ChannelPose
    {
        /// <summary>No arm pose.</summary>
        public const int None = 0;

        /// <summary>One-handed channeling pose, for single-target concentration spells.</summary>
        public const int OneHand = 1;

        /// <summary>Two-handed channeling pose, for two-handed concentration spells.</summary>
        public const int TwoHands = 2;

        /// <summary>Summoning pose, while a magician casts an elemental summon.</summary>
        public const int Summon = 3;

        private const string PoseKey = "vc_channelpose";
        private const string SummonKey = "vc_summonpose";
        private const float RiseSpeed = 5f;
        private const float DropSpeed = 16f;
        private const float FlourishSeconds = 0.9f;
        private const float MoveSpeed = 0.2f;
        private const float TurnSpeed = 0.45f;
        private const float StanceSettleSeconds = 1.4f;

        private static readonly string[] TwoHandStatuses = { "vc_avalanche", "vc_blizzard", "vc_lightningstorm", "vc_meteor" };
        private static readonly string[] OneHandStatuses = { "vc_earthgrasp", "vc_frostray", "vc_witchbolt", "vc_immolation" };

        private sealed class Blend
        {
            public int Pose;
            public float Weight;
            public float SummonAge;
            public float SummonShown;
            public bool SummonShownSet;
            public int[] UpperIdle;
            public float UpperChanged;
        }

        private sealed class BonePose
        {
            public Transform Bone;
            public Quaternion BaseLocal;
            public Quaternion WrittenLocal;
            public bool Written;
        }

        private sealed class FloatParams
        {
            public bool Forward;
            public bool Sideway;
            public bool Turn;
        }

        private static readonly HumanBodyBones[] PosedBones =
        {
            HumanBodyBones.RightShoulder,
            HumanBodyBones.LeftShoulder,
            HumanBodyBones.RightUpperArm,
            HumanBodyBones.LeftUpperArm,
            HumanBodyBones.RightLowerArm,
            HumanBodyBones.LeftLowerArm,
            HumanBodyBones.RightHand,
            HumanBodyBones.LeftHand
        };

        private static readonly Dictionary<int, Blend> blends = new Dictionary<int, Blend>();
        private static readonly Dictionary<int, BonePose[]> bonePoses = new Dictionary<int, BonePose[]>();
        private static readonly Dictionary<int, FloatParams> floatParams = new Dictionary<int, FloatParams>();
        private static int written = -1;
        private static int writtenProgress = -1;
        private static long writtenPlayer;
        private static bool wasSummoning;
        private static float lastSummonLeft;
        private static float flourishUntil;
        private static float localSummonProgress;
        private static bool localSummonPose;

        /// <summary>
        /// Publishes the local player's arm pose and poses every player whose synced pose is set.
        /// Call once a frame from LateUpdate, after the animator has posed the bones.
        /// </summary>
        public static void Tick()
        {
            Player local = Player.m_localPlayer;
            if (local != null)
            {
                BlendOf(local, true);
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

                BlendOf(player, true);
                Apply(player, Read(player), dt);
            }
        }

        /// <summary>
        /// The concentration pose a player should hold from the wizard concentration spells recorded on this client.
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

            int pose;
            float progress = 0f;
            float fraction;
            bool summoning = SkillCast.SummoningElemental(player, out fraction);
            if (summoning)
            {
                wasSummoning = true;
                lastSummonLeft = SummonLeft(player);
                flourishUntil = 0f;
                pose = Summon;
                progress = fraction;
            }
            else
            {
                if (wasSummoning)
                {
                    wasSummoning = false;
                    if (lastSummonLeft <= 0.25f && !player.IsDead())
                    {
                        flourishUntil = Time.time + FlourishSeconds;
                    }
                }

                if (Time.time < flourishUntil)
                {
                    pose = Summon;
                    progress = 1f;
                }
                else
                {
                    flourishUntil = 0f;
                    pose = PoseFor(player);
                }
            }

            Blend blend = BlendOf(player, true);
            if (pose != None && !StandingIdle(player, blend))
            {
                if (pose == Summon && Time.time < flourishUntil && !summoning)
                {
                    flourishUntil = 0f;
                }

                pose = None;
                progress = 0f;
            }

            localSummonPose = pose == Summon;
            localSummonProgress = pose == Summon ? Mathf.Clamp01(progress) : 0f;
            int packed = pose == Summon ? Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f) : 0;
            long id = player.GetPlayerID();
            if (pose == written && packed == writtenProgress && id == writtenPlayer && zdo.GetInt(PoseKey, 0) == pose && zdo.GetInt(SummonKey, 0) == packed)
            {
                return;
            }

            written = pose;
            writtenProgress = packed;
            writtenPlayer = id;
            if (zdo.GetInt(PoseKey, 0) != pose)
            {
                zdo.Set(PoseKey, pose);
            }

            if (zdo.GetInt(SummonKey, 0) != packed)
            {
                zdo.Set(SummonKey, packed);
            }
        }

        private static float SummonLeft(Player player)
        {
            string name;
            float fraction;
            float left;
            if (!SkillCast.Casting(player, out name, out fraction, out left))
            {
                return 0f;
            }

            return left;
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
            return pose == OneHand || pose == TwoHands || pose == Summon ? pose : None;
        }

        private static float ReadProgress(Player player)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return 0f;
            }

            ZDO zdo = view.GetZDO();
            if (zdo == null)
            {
                return 0f;
            }

            return Mathf.Clamp01(zdo.GetInt(SummonKey, 0) / 100f);
        }

        private static Blend BlendOf(Player player, bool create)
        {
            int key = player.GetInstanceID();
            Blend blend;
            if (!blends.TryGetValue(key, out blend) && create)
            {
                blend = new Blend();
                blends[key] = blend;
            }

            return blend;
        }

        private static void Apply(Player player, int pose, float dt)
        {
            Blend blend = BlendOf(player, pose != None);
            if (blend == null)
            {
                return;
            }

            bool show = pose != None && StandingIdle(player, blend);
            if (show)
            {
                blend.Pose = pose;
            }

            if (blend.Pose == Summon && show)
            {
                blend.SummonAge += Mathf.Max(0f, dt);
            }
            else if (!show && blend.Weight <= 0f)
            {
                blend.SummonAge = 0f;
                blend.SummonShownSet = false;
            }

            float goal = show ? 1f : 0f;
            float speed = show ? RiseSpeed : DropSpeed;
            blend.Weight = Mathf.MoveTowards(blend.Weight, goal, speed * Mathf.Max(0f, dt));
            Animator animator = GameRefs.AnimatorOf(player);
            if (animator == null || !animator.isHuman)
            {
                return;
            }

            // Put the arms back on the animator's own pose before writing this frame's pose.
            // LateUpdate can run more than once between animator steps, and a bone the animator did not rewrite would otherwise keep last frame's rotation and have the pose multiplied onto it again.
            RestoreBasePose(player, animator);

            if (blend.Weight <= 0f)
            {
                blend.Pose = None;
                blend.SummonAge = 0f;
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
            else if (blend.Pose == Summon)
            {
                float progress = ShownSummonProgress(player, blend, dt);
                PoseSummon(player, animator, weight, progress, blend.SummonAge);
            }

            RememberWrittenPose(player, animator);
        }

        // Standing idle means no movement input or speed, feet on the ground, no action state, and no animator motion or transition.
        // A summon cast already requires standing still, so it keeps its pose through the cast unless the player moves or enters an action.
        private static bool StandingIdle(Player player, Blend blend)
        {
            if (player == null || Busy(player))
            {
                return false;
            }

            if (!player.IsOnGround() || player.IsRunning() || player.IsCrouching())
            {
                return false;
            }

            Vector3 move = player.GetMoveDir();
            move.y = 0f;
            if (move.sqrMagnitude > 0.01f)
            {
                return false;
            }

            Vector3 velocity = player.GetVelocity();
            if (Mathf.Abs(velocity.y) > 1.2f)
            {
                return false;
            }

            velocity.y = 0f;
            if (!player.IsAttachedToShip() && velocity.magnitude > MoveSpeed)
            {
                return false;
            }

            Animator animator = GameRefs.AnimatorOf(player);
            if (animator == null || !animator.isHuman)
            {
                return false;
            }

            FloatParams known = FloatsOf(animator);
            if (known.Forward && Mathf.Abs(animator.GetFloat("forward_speed")) > MoveSpeed)
            {
                return false;
            }

            if (known.Sideway && Mathf.Abs(animator.GetFloat("sideway_speed")) > MoveSpeed)
            {
                return false;
            }

            if (known.Turn && Mathf.Abs(animator.GetFloat("turn_speed")) > TurnSpeed)
            {
                return false;
            }

            int layers = animator.layerCount;
            for (int layer = 0; layer < layers; layer++)
            {
                if (animator.IsInTransition(layer))
                {
                    return false;
                }
            }

            if (blend != null && !UpperBodyIdle(animator, blend, Time.deltaTime))
            {
                return false;
            }

            return true;
        }

        private static bool Busy(Player player)
        {
            return player.IsDead()
                || player.InAttack()
                || player.InMinorAction()
                || player.InDodge()
                || player.IsBlocking()
                || player.InEmote()
                || player.IsSitting()
                || player.IsSleeping()
                || player.IsSwimming()
                || player.IsAttached()
                || player.IsRiding()
                || player.IsTeleporting()
                || player.IsStaggering()
                || player.IsKnockedBack()
                || player.InPlaceMode()
                || player.IsDrawingBow()
                || player.InBed()
                || FeignBody.Active(player);
        }

        private static FloatParams FloatsOf(Animator animator)
        {
            int key = animator.GetInstanceID();
            FloatParams known;
            if (floatParams.TryGetValue(key, out known))
            {
                return known;
            }

            known = new FloatParams();
            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].type != AnimatorControllerParameterType.Float)
                {
                    continue;
                }

                string name = parameters[i].name;
                if (name == "forward_speed")
                {
                    known.Forward = true;
                }
                else if (name == "sideway_speed")
                {
                    known.Sideway = true;
                }
                else if (name == "turn_speed")
                {
                    known.Turn = true;
                }
            }

            floatParams[key] = known;
            return known;
        }

        // Layer 1 and above carry upper-body actions such as equipping and using items.
        // The resting state of each of those layers is remembered while the player is otherwise idle.
        // A different state means another animation is playing, unless that new state stays put while the player remains otherwise idle,
        // in which case it is a new resting stance, such as after swapping weapons, and becomes the resting state.
        private static bool UpperBodyIdle(Animator animator, Blend blend, float dt)
        {
            int layers = animator.layerCount;
            if (layers <= 1)
            {
                return true;
            }

            if (blend.UpperIdle == null || blend.UpperIdle.Length != layers)
            {
                blend.UpperIdle = new int[layers];
                for (int layer = 1; layer < layers; layer++)
                {
                    blend.UpperIdle[layer] = animator.GetCurrentAnimatorStateInfo(layer).fullPathHash;
                }

                blend.UpperChanged = 0f;
                return true;
            }

            bool same = true;
            for (int layer = 1; layer < layers; layer++)
            {
                if (animator.GetCurrentAnimatorStateInfo(layer).fullPathHash != blend.UpperIdle[layer])
                {
                    same = false;
                    break;
                }
            }

            if (same)
            {
                blend.UpperChanged = 0f;
                return true;
            }

            blend.UpperChanged += Mathf.Max(0f, dt);
            if (blend.UpperChanged >= StanceSettleSeconds)
            {
                for (int layer = 1; layer < layers; layer++)
                {
                    blend.UpperIdle[layer] = animator.GetCurrentAnimatorStateInfo(layer).fullPathHash;
                }

                blend.UpperChanged = 0f;
                return true;
            }

            return false;
        }

        private static void PoseTwoHands(Player player, Animator animator, float weight)
        {
            Transform basis = player.transform;
            Vector3 forward = basis.forward;
            Vector3 right = basis.right;
            Vector3 up = basis.up;
            float time = Time.time;
            float circle = time * 2.5f;
            float push = Mathf.Sin(time * 1.55f);
            float reach = 0.58f + (push * 0.34f);

            float rightX = Mathf.Cos(circle);
            float rightY = Mathf.Sin(circle);
            float leftX = Mathf.Cos(circle + Mathf.PI);
            float leftY = Mathf.Sin(circle + Mathf.PI);
            float slow = time * 0.55f;
            float slowX = Mathf.Cos(slow);
            float slowY = Mathf.Sin(slow);

            // The right arm stays raised and forward, on the right side of the body, so a held staff points skyward and stays clear of the torso.
            Vector3 rightUpper = (forward * 0.46f) + (right * (0.5f + (slowX * 0.04f))) + (up * (0.78f + (slowY * 0.04f)));
            Vector3 leftUpper = (forward * (0.42f + (reach * 0.22f))) - (right * (0.48f - (leftX * 0.16f))) + (up * (0.2f + (leftY * 0.14f) + (push * 0.06f)));
            Vector3 rightLower = (forward * (0.5f + (slowY * 0.04f))) + (right * (0.36f + (slowX * 0.05f))) + (up * (1.05f + (slowY * 0.05f)));
            Vector3 leftLower = (forward * reach) - (right * (-0.08f - (leftX * 0.3f))) + (up * (0.34f + (leftY * 0.34f)));

            Aim(animator, HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, (right * 0.55f) + (up * 0.62f) + (forward * 0.28f), weight * 0.55f);
            Aim(animator, HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, (-right * 0.85f) + (up * (0.12f + (leftY * 0.1f))) + (forward * 0.15f), weight * 0.45f);
            Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, rightUpper, weight);
            Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, leftUpper, weight);
            Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, rightLower, weight);
            Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, leftLower, weight);
            TurnHand(animator, HumanBodyBones.RightHand, new Vector3(slowY * 6f, slowX * 7f, slowY * 4f), weight);
            TurnHand(animator, HumanBodyBones.LeftHand, new Vector3(leftY * 32f, -leftX * 40f, -push * 26f), weight);
        }

        private static void PoseOneHand(Player player, Animator animator, float weight)
        {
            Transform basis = player.transform;
            float time = Time.time;
            float circle = time * 2.7f;
            float cx = Mathf.Cos(circle);
            float cy = Mathf.Sin(circle);
            float push = Mathf.Sin(time * 1.8f);
            float reach = 0.62f + (push * 0.36f);

            Vector3 aim = basis.forward;
            Vector3 target;
            if (ElementalBeam.TryTargetPoint(player, out target))
            {
                Vector3 to = target - (basis.position + (basis.up * 1.2f));
                if (to.sqrMagnitude > 0.01f)
                {
                    aim = to.normalized;
                }
            }

            Vector3 side = Vector3.Cross(basis.up, aim);
            if (side.sqrMagnitude < 0.01f)
            {
                side = basis.right;
            }
            else
            {
                side.Normalize();
            }

            // Left arm reaches outward toward the target. The right arm stays relaxed.
            Vector3 upper = (aim * (0.4f + (reach * 0.28f))) - (side * (0.2f + (cx * 0.18f))) + (basis.up * (0.18f + (cy * 0.16f)));
            Vector3 lower = (aim * reach) - (side * (0.04f + (cx * 0.32f))) + (basis.up * (0.3f + (cy * 0.36f)));

            Aim(animator, HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, (-side * 0.8f) + (basis.up * (0.1f + (cy * 0.12f))) + (aim * 0.2f), weight * 0.4f);
            Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, upper, weight);
            Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, lower, weight);
            TurnHand(animator, HumanBodyBones.LeftHand, new Vector3(cy * 34f, -cx * 42f, -push * 28f), weight);
        }

        // The local caster uses the smooth cast fraction.
        // Other clients only receive that fraction in steps of 1 percent, so the shown progress eases toward each step.
        private static float ShownSummonProgress(Player player, Blend blend, float dt)
        {
            float target;
            if (player == Player.m_localPlayer && localSummonPose)
            {
                target = localSummonProgress;
            }
            else
            {
                target = ReadProgress(player);
                if (target <= 0f && blend.SummonAge > 0f && player != Player.m_localPlayer)
                {
                    target = Mathf.Clamp01(blend.SummonAge / 6f);
                }
            }

            if (!blend.SummonShownSet)
            {
                blend.SummonShown = target;
                blend.SummonShownSet = true;
                return blend.SummonShown;
            }

            float follow = 1f - Mathf.Exp(-10f * Mathf.Max(0f, dt));
            blend.SummonShown = Mathf.Lerp(blend.SummonShown, target, follow);
            return blend.SummonShown;
        }

        private static void PoseSummon(Player player, Animator animator, float weight, float progress, float elapsed)
        {
            Transform basis = player.transform;
            Vector3 forward = basis.forward;
            Vector3 right = basis.right;
            Vector3 up = basis.up;
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
            // Constant frequency, timed from the start of this summon, so the pull stays smooth however long the session has been running.
            float heave = (Mathf.Sin(elapsed * 2.1f) + 1f) * 0.5f;
            float pull = heave * 0.07f;

            float lift = Mathf.Lerp(-0.62f, 0.48f, rise) + pull;
            float reach = Mathf.Lerp(0.78f, 0.64f, rise);
            float side = 0.24f;

            Vector3 rightUpper = (forward * 0.62f) + (right * 0.26f) + (up * (Mathf.Lerp(-0.48f, 0.22f, rise) + (pull * 0.4f)));
            Vector3 leftUpper = (forward * 0.62f) - (right * 0.26f) + (up * (Mathf.Lerp(-0.48f, 0.22f, rise) + (pull * 0.4f)));
            Vector3 rightLower = (forward * reach) + (right * side) + (up * lift);
            Vector3 leftLower = (forward * reach) - (right * side) + (up * lift);

            Aim(animator, HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, (right * 0.35f) + (forward * 0.7f) + (up * Mathf.Lerp(-0.28f, 0.18f, rise)), weight * 0.4f);
            Aim(animator, HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, (-right * 0.35f) + (forward * 0.7f) + (up * Mathf.Lerp(-0.28f, 0.18f, rise)), weight * 0.4f);
            Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, rightUpper, weight);
            Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, leftUpper, weight);
            Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, rightLower, weight);
            Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, leftLower, weight);
            TurnHand(animator, HumanBodyBones.RightHand, new Vector3(Mathf.Lerp(10f, -6f, rise), 4f, 6f), weight);
            TurnHand(animator, HumanBodyBones.LeftHand, new Vector3(Mathf.Lerp(10f, -6f, rise), -4f, -6f), weight);
        }

        private static void TurnHand(Animator animator, HumanBodyBones bone, Vector3 euler, float weight)
        {
            Transform hand = animator.GetBoneTransform(bone);
            if (hand == null || weight <= 0f)
            {
                return;
            }

            hand.localRotation = hand.localRotation * Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(euler), weight);
        }

        // If a posed bone still has the local rotation this code wrote, the animator has not replaced it, so restore the rotation captured before that write.
        // If the bone differs, the animator wrote a new pose, and that pose becomes the base.
        private static void RestoreBasePose(Player player, Animator animator)
        {
            int key = player.GetInstanceID();
            BonePose[] poses;
            if (!bonePoses.TryGetValue(key, out poses))
            {
                poses = new BonePose[PosedBones.Length];
                for (int i = 0; i < poses.Length; i++)
                {
                    poses[i] = new BonePose();
                }

                bonePoses[key] = poses;
            }

            for (int i = 0; i < PosedBones.Length; i++)
            {
                Transform bone = animator.GetBoneTransform(PosedBones[i]);
                BonePose pose = poses[i];
                if (bone == null)
                {
                    pose.Bone = null;
                    pose.Written = false;
                    continue;
                }

                if (pose.Written && pose.Bone == bone && SameRotation(bone.localRotation, pose.WrittenLocal))
                {
                    bone.localRotation = pose.BaseLocal;
                }
                else
                {
                    pose.BaseLocal = bone.localRotation;
                }

                pose.Bone = bone;
                pose.Written = false;
            }
        }

        private static void RememberWrittenPose(Player player, Animator animator)
        {
            BonePose[] poses;
            if (!bonePoses.TryGetValue(player.GetInstanceID(), out poses))
            {
                return;
            }

            for (int i = 0; i < PosedBones.Length; i++)
            {
                Transform bone = animator.GetBoneTransform(PosedBones[i]);
                BonePose pose = poses[i];
                if (bone == null || pose.Bone != bone)
                {
                    pose.Written = false;
                    continue;
                }

                pose.WrittenLocal = bone.localRotation;
                pose.Written = true;
            }
        }

        private static bool SameRotation(Quaternion a, Quaternion b)
        {
            return Mathf.Abs(Quaternion.Dot(a, b)) > 0.99999f;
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
