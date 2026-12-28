using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Berserker Crashing Leap (level 14, replacing the Thick Skin passive).
    /// The berserker jumps forward in a high arc with a random airborne pose, striking each hostile creature it touches in the air once,
    /// and is immune to fall damage until it lands. On landing it crouches and slams the ground, dealing
    /// blunt damage to hostile creatures within the computed AoE radius,
    /// with a burst of dust and smoke and a heavy thud. Costs 50 stamina; cooldown falls from 60s at level 0 to 25s at level 80.
    /// The pose and animation variant are written to the owner's ZDO so other players see them too.
    /// </summary>
    public static class CrashingLeap
    {
        /// <summary>Catalog op of Crashing Leap.</summary>
        public const string Op = "crashleap";

        /// <summary>Stamina spent on each Crashing Leap.</summary>
        public const float StaminaCost = 50f;

        private const float CooldownAtZero = 60f;
        private const float CooldownDrop = 35f;
        private const float UpSpeed = 11f;
        private const float ForwardSpeed = 7.5f;
        private const float ContactRadius = 2.3f;
        private const float LeaveGroundGrace = 0.25f;
        private const float MaxAirSeconds = 12f;
        private const float ImmunityCapSeconds = 20f;
        private const float CrouchSeconds = 0.55f;
        private const string PoseKey = "vc_crashleap_pose";
        private const string AnimKey = "vc_crashleap_anim";
        private const string SlamRpc = "VC_CrashingLeapSlam";

        private const int PoseNone = 0;
        private const int PoseAir = 1;
        private const int PoseCrouch = 2;

        private const int AnimSpread = 1;
        private const int AnimFrontflip = 2;
        private const int AnimTPose = 3;
        private const int AnimMissile = 4;
        private const int AnimSitting = 5;
        private const int AnimElbowSlam = 6;
        private const int AnimWindmill = 7;
        private const float WindmillDegreesPerSecond = 570f;

        // Shuffle bag of airborne animations for the local berserker: each of 1..7 plays once before any repeats.
        private static readonly List<int> animBag = new List<int>();
        private static int lastAnim;

        private static readonly AccessTools.FieldRef<Character, float> altitudeRef = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");

        private static Player jumper;
        private static bool airborne;
        private static bool immune;
        private static float startedAt;
        private static float crouchUntil;
        private static float traveled;
        private static Vector3 lastPos;
        private static Vector3 takeoff;
        private static float peakY;
        private static float leapHeight;
        private static readonly HashSet<Character> touched = new HashSet<Character>();
        private static ZRoutedRpc listening;

        /// <summary>
        /// True when the skill row is Berserker Crashing Leap.
        /// </summary>
        /// <param name="skill">The skill row to test. Null is not Crashing Leap.</param>
        /// <returns>True for Crashing Leap.</returns>
        public static bool Is(SkillDef skill)
        {
            return skill != null && skill.Op == Op;
        }

        /// <summary>
        /// Crashing Leap cooldown: 60 seconds at level 0, falling evenly to 25 seconds at level 80.
        /// </summary>
        /// <param name="player">The berserker. Null uses the level 0 cooldown.</param>
        /// <returns>Cooldown in seconds.</returns>
        public static float Cooldown(Player player)
        {
            float level = player != null ? Progress.GetLevel(player) : 0f;
            return CooldownAtZero - (CooldownDrop * Mathf.Clamp01(level / 80f));
        }

        /// <summary>
        /// Starts Crashing Leap: launches the berserker forward and up in a high arc.
        /// A refused leap (already leaping, not on the ground, swimming, or dead) spends nothing.
        /// </summary>
        /// <param name="player">The berserker leaping.</param>
        /// <param name="skill">The Crashing Leap skill row.</param>
        /// <returns>True when the leap started and the cast should be paid for.</returns>
        public static bool Begin(Player player, SkillDef skill)
        {
            if (player == null || player.IsDead())
            {
                return false;
            }

            if (airborne && jumper == player)
            {
                EffectVisuals.Say(player, "You are already leaping.");
                return false;
            }

            if (player.IsSwimming() || player.InWater() || !player.IsOnGround())
            {
                EffectVisuals.Say(player, "You need to be on the ground.");
                return false;
            }

            Vector3 forward = player.GetLookDir();
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f)
            {
                forward = player.transform.forward;
                forward.y = 0f;
            }

            forward.Normalize();
            if (airborne || crouchUntil > 0f)
            {
                Finish(false);
            }

            jumper = player;
            airborne = true;
            immune = true;
            startedAt = Time.time;
            crouchUntil = 0f;
            traveled = 0f;
            takeoff = player.transform.position;
            peakY = takeoff.y;
            lastPos = takeoff;
            touched.Clear();
            // Jump height: (Jump skill / 100) * (Strength / 100) * (level / 80) * 10 meters above takeoff.
            float jumpSkill = Mathf.Clamp01(player.GetSkillFactor(Skills.SkillType.Jump));
            leapHeight = Mathf.Max(0f, jumpSkill * (Progress.AttributePoints(player, "str") / 100f) * (Progress.GetLevel(player) / 80f) * 10f);
            float gravity = Mathf.Abs(Physics.gravity.y);
            float upSpeed = gravity > 0.01f ? Mathf.Sqrt(2f * gravity * leapHeight) : UpSpeed;
            player.ForceJump((forward * ForwardSpeed) + (Vector3.up * upSpeed), true);
            WriteAnim(player, NextAnim());
            WritePose(player, PoseAir);
            SkillAudit.Detail("crashing leap");
            return true;
        }

        /// <summary>
        /// Advances the local berserker's leap: tracks distance, deals mid-air contact hits, and slams on landing.
        /// Also registers the landing burst RPC. Call once a frame.
        /// </summary>
        public static void Tick()
        {
            Register();
            if (jumper == null)
            {
                if (airborne || immune || crouchUntil > 0f)
                {
                    airborne = false;
                    immune = false;
                    crouchUntil = 0f;
                }

                return;
            }

            Player player = jumper;
            if (player != Player.m_localPlayer || player.IsDead() || player.IsTeleporting())
            {
                Finish(true);
                return;
            }

            float now = Time.time;
            if (airborne)
            {
                Vector3 pos = player.transform.position;
                traveled += Vector3.Distance(lastPos, pos);
                lastPos = pos;
                peakY = Mathf.Max(peakY, pos.y);
                float age = now - startedAt;

                if (player.IsSwimming() || (player.InWater() && age > LeaveGroundGrace))
                {
                    // Water landing: the leap ends with no slam.
                    airborne = false;
                    immune = false;
                    crouchUntil = now + (CrouchSeconds * 0.5f);
                    WritePose(player, PoseCrouch);
                    return;
                }

                if (age > LeaveGroundGrace && player.IsOnGround())
                {
                    Land(player);
                    return;
                }

                if (age > MaxAirSeconds)
                {
                    // Safety: stop the leap and its pose, but keep fall immunity until the real landing (capped).
                    airborne = false;
                    crouchUntil = 0f;
                    WritePose(player, PoseNone);
                    return;
                }

                Contact(player);
                return;
            }

            if (immune)
            {
                float age = now - startedAt;
                if (player.IsOnGround() || player.IsSwimming() || player.InWater() || age > ImmunityCapSeconds)
                {
                    immune = false;
                }
            }

            if (crouchUntil > 0f && now >= crouchUntil)
            {
                crouchUntil = 0f;
                WritePose(player, PoseNone);
                if (!immune)
                {
                    jumper = null;
                }
            }
            else if (crouchUntil <= 0f && !immune)
            {
                jumper = null;
            }
        }

        /// <summary>
        /// True while the character is in a Crashing Leap and must take no fall damage, including the landing frame.
        /// </summary>
        /// <param name="character">The character about to check ground contact.</param>
        /// <returns>True when fall damage should be suppressed.</returns>
        public static bool ImmuneToFall(Character character)
        {
            return immune && jumper != null && character == jumper;
        }

        /// <summary>
        /// Forgets the fall height of a leaping berserker, so the landing itself deals no fall damage.
        /// </summary>
        /// <param name="character">The character checking for ground.</param>
        public static void GuardFall(Character character)
        {
            if (ImmuneToFall(character))
            {
                altitudeRef(character) = character.transform.position.y;
            }
        }

        private static void Land(Player player)
        {
            airborne = false;
            immune = false;
            float now = Time.time;
            crouchUntil = now + CrouchSeconds;
            WritePose(player, PoseCrouch);

            int level = Progress.GetLevel(player);
            // Slam AoE: (Strength / 100) * (level / 80) * vertical meters fallen from the leap's peak * 20.
            float fallen = Mathf.Max(0f, peakY - player.transform.position.y);
            float strength = Progress.AttributePoints(player, "str");
            float damage = (strength / 100f) * (level / 80f) * fallen * 20f;
            // Slam AoE radius: (level / 80) * (jump height / 5) * (Jump skill / 100).
            float jumpSkill = Mathf.Clamp01(player.GetSkillFactor(Skills.SkillType.Jump));
            float slamRadius = Mathf.Max(0f, (level / 80f) * (leapHeight / 5f) * jumpSkill);
            Vector3 center = player.transform.position;
            int hits = 0;
            if (damage > 0f && slamRadius > 0f)
            {
                List<Character> all = Character.GetAllCharacters();
                for (int i = 0; i < all.Count; i++)
                {
                    Character foe = all[i];
                    if (!Hostile(player, foe))
                    {
                        continue;
                    }

                    Vector3 d = foe.transform.position - center;
                    float flat = new Vector2(d.x, d.z).magnitude;
                    if (flat <= slamRadius && Mathf.Abs(d.y) <= 4f)
                    {
                        Strike(player, foe, damage, 45f, 1.5f);
                        hits++;
                    }
                }
            }

            SkillAudit.Detail("crashing leap landed after " + traveled.ToString("0.0") + "m, fell " + fallen.ToString("0.0") + "m from the peak, radius " + slamRadius.ToString("0.00") + "m, for " + damage.ToString("0.0") + " on " + hits);
            ShowSlam(center, slamRadius);
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, SlamRpc, center, slamRadius);
            }
        }

        private static void Contact(Player player)
        {
            Vector3 body = player.transform.position + (Vector3.up * 0.9f);
            // Aerial contact: (Strength / 100) * (leap jump height - height jumped so far) * 10.
            // Height jumped is clamped to [0, leap jump height], so damage stays between 0 and the takeoff value,
            // including when the berserker drops below the takeoff height or slightly overshoots the apex.
            float heightJumped = Mathf.Clamp(player.transform.position.y - takeoff.y, 0f, leapHeight);
            float damage = (Progress.AttributePoints(player, "str") / 100f) * Mathf.Max(0f, leapHeight - heightJumped) * 10f;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (!Hostile(player, foe) || touched.Contains(foe))
                {
                    continue;
                }

                Vector3 closest = foe.transform.position + (Vector3.up * 0.9f);
                Collider col = foe.GetComponentInChildren<Collider>();
                if (col != null)
                {
                    closest = col.ClosestPoint(body);
                }

                if (Vector3.Distance(body, closest) <= ContactRadius)
                {
                    touched.Add(foe);
                    Strike(player, foe, damage, 30f, 1f);
                    EffectVisuals.Flash(foe.transform.position + Vector3.up, "blunt", 2.5f);
                }
            }
        }

        private static bool Hostile(Player owner, Character foe)
        {
            if (foe == null || foe == owner || foe.IsDead())
            {
                return false;
            }

            return !SkillCast.FriendlyTo(owner, foe);
        }

        private static void Strike(Player owner, Character foe, float damage, float push, float stagger)
        {
            HitData hit = new HitData();
            hit.m_damage.m_blunt = damage;
            hit.m_point = foe.transform.position + Vector3.up;
            Vector3 dir = foe.transform.position - owner.transform.position;
            dir.y = 0f;
            hit.m_dir = dir.sqrMagnitude < 0.01f ? owner.transform.forward : dir.normalized;
            hit.m_pushForce = push;
            hit.m_staggerMultiplier = stagger;
            hit.m_toolTier = 99;
            hit.m_hitType = HitData.HitType.PlayerHit;
            hit.SetAttacker(owner);
            foe.Damage(hit);
        }

        private static void Finish(bool clearPose)
        {
            if (clearPose && jumper != null && jumper == Player.m_localPlayer)
            {
                WritePose(jumper, PoseNone);
            }

            jumper = null;
            airborne = false;
            immune = false;
            crouchUntil = 0f;
            touched.Clear();
        }

        private static void WritePose(Player player, int pose)
        {
            if (player == null)
            {
                return;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            if (zdo != null && zdo.GetInt(PoseKey, 0) != pose)
            {
                zdo.Set(PoseKey, pose);
            }
        }

        /// <summary>
        /// Draws the next airborne animation from the local shuffle bag. The bag holds animations 1 to 7 in random order and is
        /// refilled and reshuffled when empty; across a refill, the first draw is swapped away if it would repeat the last animation played.
        /// </summary>
        /// <returns>An animation id from 1 to 7.</returns>
        public static int NextAnim()
        {
            if (animBag.Count == 0)
            {
                for (int anim = AnimSpread; anim <= AnimWindmill; anim++)
                {
                    animBag.Add(anim);
                }

                for (int i = animBag.Count - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    int swap = animBag[i];
                    animBag[i] = animBag[j];
                    animBag[j] = swap;
                }

                // The bag is drawn from the end, so keep the last animation played from coming straight back.
                int end = animBag.Count - 1;
                if (animBag[end] == lastAnim && end > 0)
                {
                    int other = Random.Range(0, end);
                    int swap = animBag[end];
                    animBag[end] = animBag[other];
                    animBag[other] = swap;
                }
            }

            int chosen = animBag[animBag.Count - 1];
            animBag.RemoveAt(animBag.Count - 1);
            lastAnim = chosen;
            return chosen;
        }

        private static void WriteAnim(Player player, int anim)
        {
            if (player == null)
            {
                return;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            if (zdo != null && zdo.GetInt(AnimKey, AnimSpread) != anim)
            {
                zdo.Set(AnimKey, anim);
            }
        }

        private static int ReadPose(Player player)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return PoseNone;
            }

            ZDO zdo = view.GetZDO();
            return zdo == null ? PoseNone : zdo.GetInt(PoseKey, 0);
        }

        private static int ReadAnim(Player player)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return AnimSpread;
            }

            ZDO zdo = view.GetZDO();
            int anim = zdo == null ? AnimSpread : zdo.GetInt(AnimKey, AnimSpread);
            return anim >= AnimSpread && anim <= AnimWindmill ? anim : AnimSpread;
        }

        private static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<Vector3, float>(SlamRpc, OnSlamRpc);
        }

        private static void OnSlamRpc(long sender, Vector3 at, float radius)
        {
            if (ZNet.instance != null && sender == ZNet.GetUID())
            {
                return;
            }

            ShowSlam(at, radius, false);
        }

        private static void ShowSlam(Vector3 at, float radius, bool isLocalPlayer = true)
        {
            GameObject go = new GameObject("vc_crashing_leap_slam");
            go.transform.position = at;
            SlamBurst burst = go.AddComponent<SlamBurst>();
            burst.Init(radius);
            PlayThud(at, isLocalPlayer);
        }

        // ---------- Pose ----------

        private static readonly HumanBodyBones[] PosedBones =
        {
            HumanBodyBones.Hips,
            HumanBodyBones.Spine,
            HumanBodyBones.Chest,
            HumanBodyBones.Neck,
            HumanBodyBones.Head,
            HumanBodyBones.RightUpperArm,
            HumanBodyBones.LeftUpperArm,
            HumanBodyBones.RightLowerArm,
            HumanBodyBones.LeftLowerArm,
            HumanBodyBones.RightUpperLeg,
            HumanBodyBones.LeftUpperLeg,
            HumanBodyBones.RightLowerLeg,
            HumanBodyBones.LeftLowerLeg
        };

        private sealed class BoneState
        {
            public Transform Bone;
            public Quaternion BaseLocal;
            public Quaternion WrittenLocal;
            public Vector3 BaseLocalPos;
            public Vector3 WrittenLocalPos;
            public bool Written;
            public bool Moved;
        }

        private sealed class PoseState
        {
            public float Air;
            public float Crouch;
            public float PoseSeenAt;
            public int LastPose;
            public int AirAnim = AnimSpread;
            public float AirTime;
            public float AirPeakY;
            public float FallBlend;
            public BoneState[] Bones;
        }

        private static readonly Dictionary<int, PoseState> poses = new Dictionary<int, PoseState>();

        /// <summary>
        /// Poses every player whose synced Crashing Leap pose is set: random airborne animation while leaping, crouched on landing.
        /// Call from LateUpdate, after the animator has posed the bones.
        /// </summary>
        public static void LateTick()
        {
            List<Player> players = GameRefs.Players;
            if (players == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player == null)
                {
                    continue;
                }

                int key = player.GetInstanceID();
                PoseState state;
                if (!poses.TryGetValue(key, out state))
                {
                    state = new PoseState();
                    poses[key] = state;
                }

                int pose = player.IsDead() ? PoseNone : ReadPose(player);
                if (pose != state.LastPose)
                {
                    state.LastPose = pose;
                    state.PoseSeenAt = Time.time;
                    if (pose == PoseAir)
                    {
                        state.AirAnim = ReadAnim(player);
                        state.AirTime = 0f;
                        state.AirPeakY = player.transform.position.y;
                        state.FallBlend = 0f;
                    }
                }

                // A pose left on a ZDO (logout mid-leap, crash) expires on its own.
                if ((pose == PoseAir && Time.time - state.PoseSeenAt > ImmunityCapSeconds)
                    || (pose == PoseCrouch && Time.time - state.PoseSeenAt > 3f))
                {
                    pose = PoseNone;
                }

                if (pose == PoseAir)
                {
                    state.AirAnim = ReadAnim(player);
                    state.AirTime += dt;
                    float y = player.transform.position.y;
                    if (y > state.AirPeakY)
                    {
                        state.AirPeakY = y;
                    }

                    bool falling = (player.IsOwner() && player.GetVelocity().y < -0.5f) || (y < state.AirPeakY - 0.18f);
                    state.FallBlend = Mathf.MoveTowards(state.FallBlend, falling ? 1f : 0f, dt * 8f);
                }

                float airTarget = pose == PoseAir ? 1f : 0f;
                float crouchTarget = pose == PoseCrouch ? 1f : 0f;
                state.Air = Mathf.MoveTowards(state.Air, airTarget, dt * (airTarget > state.Air ? 10f : 10f));
                state.Crouch = Mathf.MoveTowards(state.Crouch, crouchTarget, dt * (crouchTarget > state.Crouch ? 10f : 4f));

                Animator animator = GameRefs.AnimatorOf(player);
                if (animator == null || !animator.isHuman)
                {
                    continue;
                }

                bool active = state.Air > 0.001f || state.Crouch > 0.001f;
                if (!active && (state.Bones == null || !AnyWritten(state)))
                {
                    continue;
                }

                RestoreBase(state, animator);
                if (active)
                {
                    ApplyPose(player, animator, state);
                    RememberWritten(state, animator);
                }
            }
        }

        private static bool AnyWritten(PoseState state)
        {
            for (int i = 0; i < state.Bones.Length; i++)
            {
                if (state.Bones[i].Written)
                {
                    return true;
                }
            }

            return false;
        }

        private static void RestoreBase(PoseState state, Animator animator)
        {
            if (state.Bones == null)
            {
                state.Bones = new BoneState[PosedBones.Length];
                for (int i = 0; i < state.Bones.Length; i++)
                {
                    state.Bones[i] = new BoneState();
                }
            }

            for (int i = 0; i < PosedBones.Length; i++)
            {
                Transform bone = animator.GetBoneTransform(PosedBones[i]);
                BoneState b = state.Bones[i];
                if (bone == null)
                {
                    b.Bone = null;
                    b.Written = false;
                    continue;
                }

                if (b.Written && b.Bone == bone && Mathf.Abs(Quaternion.Dot(bone.localRotation, b.WrittenLocal)) > 0.99999f)
                {
                    bone.localRotation = b.BaseLocal;
                }
                else
                {
                    b.BaseLocal = bone.localRotation;
                }

                if (b.Moved && b.Bone == bone && (bone.localPosition - b.WrittenLocalPos).sqrMagnitude < 0.0000001f)
                {
                    bone.localPosition = b.BaseLocalPos;
                }
                else
                {
                    b.BaseLocalPos = bone.localPosition;
                }

                b.Bone = bone;
                b.Written = false;
                b.Moved = false;
            }
        }

        private static void RememberWritten(PoseState state, Animator animator)
        {
            for (int i = 0; i < PosedBones.Length; i++)
            {
                Transform bone = animator.GetBoneTransform(PosedBones[i]);
                BoneState b = state.Bones[i];
                if (bone == null || b.Bone != bone)
                {
                    continue;
                }

                b.WrittenLocal = bone.localRotation;
                b.Written = true;
                if (PosedBones[i] == HumanBodyBones.Hips)
                {
                    b.WrittenLocalPos = bone.localPosition;
                    b.Moved = true;
                }
            }
        }

        private static void ApplyPose(Player player, Animator animator, PoseState state)
        {
            Transform basis = player.transform;
            Vector3 forward = basis.forward;
            Vector3 right = basis.right;
            Vector3 up = basis.up;
            float air = Mathf.SmoothStep(0f, 1f, state.Air);
            float crouch = Mathf.SmoothStep(0f, 1f, state.Crouch);

            if (air > 0.001f)
            {
                ApplyAirPose(animator, forward, right, up, air, state);
            }

            if (crouch > 0.001f)
            {
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                if (hips != null)
                {
                    hips.position -= up * (0.38f * crouch);
                }

                // Deep crouch: thighs forward, shins back down, torso leaning in, arms reaching toward the ground.
                Aim(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, (forward * 0.85f) - (up * 0.35f) + (right * 0.25f), crouch);
                Aim(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, (forward * 0.85f) - (up * 0.35f) - (right * 0.25f), crouch);
                Aim(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, (-forward * 0.45f) - (up * 0.9f), crouch);
                Aim(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, (-forward * 0.45f) - (up * 0.9f), crouch);
                Aim(animator, HumanBodyBones.Spine, HumanBodyBones.Neck, (up * 0.75f) + (forward * 0.65f), crouch * 0.8f);
                Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, (forward * 0.55f) - (up * 0.8f) + (right * 0.2f), crouch);
                Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, (forward * 0.55f) - (up * 0.8f) - (right * 0.2f), crouch);
                Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, (forward * 0.7f) - (up * 0.7f), crouch);
                Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, (forward * 0.7f) - (up * 0.7f), crouch);
            }
        }

        private static void ApplyAirPose(Animator animator, Vector3 forward, Vector3 right, Vector3 up, float air, PoseState state)
        {
            switch (state.AirAnim)
            {
                case AnimFrontflip:
                {
                    // Continuous forward somersault until landing, with legs and arms slightly tucked.
                    Quaternion spin = Quaternion.Slerp(Quaternion.identity, Quaternion.AngleAxis(state.AirTime * 600f, right), air);
                    Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                    if (hips != null)
                    {
                        hips.rotation = spin * hips.rotation;
                    }

                    Vector3 bForward = spin * forward;
                    Vector3 bRight = spin * right;
                    Vector3 bUp = spin * up;
                    Aim(animator, HumanBodyBones.Spine, HumanBodyBones.Neck, (bUp * 0.8f) + (bForward * 0.45f), air);
                    Aim(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, (bForward * 0.85f) + (bUp * 0.3f) + (bRight * 0.1f), air);
                    Aim(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, (bForward * 0.85f) + (bUp * 0.3f) - (bRight * 0.1f), air);
                    Aim(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, (-bForward * 0.35f) - (bUp * 0.9f), air);
                    Aim(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, (-bForward * 0.35f) - (bUp * 0.9f), air);
                    Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, (bForward * 0.75f) - (bUp * 0.55f) - (bRight * 0.15f), air);
                    Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, (bForward * 0.75f) - (bUp * 0.55f) + (bRight * 0.15f), air);
                    Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, (bForward * 0.55f) - (bUp * 0.75f) - (bRight * 0.3f), air);
                    Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, (bForward * 0.55f) - (bUp * 0.75f) + (bRight * 0.3f), air);
                    break;
                }

                case AnimTPose:
                {
                    // T-pose with chin up and feet together.
                    Aim(animator, HumanBodyBones.Spine, HumanBodyBones.Neck, up, air);
                    Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                    if (head != null)
                    {
                        head.rotation = Quaternion.AngleAxis(-28f * air, right) * head.rotation;
                    }

                    Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, right, air);
                    Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, -right, air);
                    Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, right, air);
                    Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -right, air);
                    Aim(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, -up - (right * 0.08f), air);
                    Aim(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, -up + (right * 0.08f), air);
                    Aim(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, -up, air);
                    Aim(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, -up, air);
                    break;
                }

                case AnimMissile:
                {
                    // Jump straight up with arms straight at sides and feet together; pitch head-first downward once falling.
                    float fall = Mathf.SmoothStep(0f, 1f, state.FallBlend);
                    Quaternion spin = Quaternion.Slerp(Quaternion.identity, Quaternion.AngleAxis(165f * fall, right), air);
                    Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                    if (hips != null)
                    {
                        hips.rotation = spin * hips.rotation;
                    }

                    Vector3 bRight = spin * right;
                    Vector3 bUp = spin * up;
                    Aim(animator, HumanBodyBones.Spine, HumanBodyBones.Neck, bUp, air);
                    Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, -bUp - (bRight * 0.06f), air);
                    Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, -bUp + (bRight * 0.06f), air);
                    Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, -bUp, air);
                    Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -bUp, air);
                    Aim(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, -bUp - (bRight * 0.08f), air);
                    Aim(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, -bUp + (bRight * 0.08f), air);
                    Aim(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, -bUp, air);
                    Aim(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, -bUp, air);
                    break;
                }

                case AnimWindmill:
                {
                    // Animation 7: arms out and up, legs out and down in an X, while the whole body spins like a windmill
                    // around the forward axis until landing.
                    Quaternion spin = Quaternion.Slerp(Quaternion.identity, Quaternion.AngleAxis(state.AirTime * WindmillDegreesPerSecond, forward), air);
                    Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                    if (hips != null)
                    {
                        hips.rotation = spin * hips.rotation;
                    }

                    Vector3 bRight = spin * right;
                    Vector3 bUp = spin * up;
                    Aim(animator, HumanBodyBones.Spine, HumanBodyBones.Neck, bUp, air);
                    Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, (bRight * 0.72f) + (bUp * 0.7f), air);
                    Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, (-bRight * 0.72f) + (bUp * 0.7f), air);
                    Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, (bRight * 0.72f) + (bUp * 0.7f), air);
                    Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, (-bRight * 0.72f) + (bUp * 0.7f), air);
                    Aim(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, (bRight * 0.56f) - (bUp * 0.83f), air);
                    Aim(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, (-bRight * 0.56f) - (bUp * 0.83f), air);
                    Aim(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, (bRight * 0.56f) - (bUp * 0.83f), air);
                    Aim(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, (-bRight * 0.56f) - (bUp * 0.83f), air);
                    break;
                }

                case AnimSitting:
                {
                    // Sitting in midair: legs straight out forward, back straight upright, arms crossed across the chest.
                    Aim(animator, HumanBodyBones.Spine, HumanBodyBones.Neck, up, air);
                    Aim(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, forward - (right * 0.05f), air);
                    Aim(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, forward + (right * 0.05f), air);
                    Aim(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, forward, air);
                    Aim(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, forward, air);
                    Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, (-up * 0.65f) + (forward * 0.65f) - (right * 0.25f), air);
                    Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, (-up * 0.65f) + (forward * 0.65f) + (right * 0.25f), air);
                    Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, (-right * 0.92f) + (forward * 0.25f) + (up * 0.15f), air);
                    Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, (right * 0.92f) + (forward * 0.25f) - (up * 0.10f), air);
                    break;
                }

                case AnimElbowSlam:
                {
                    // Wrestler's flying elbow slam: rolled onto right side, right elbow pointed straight down, legs bent in a falling pose.
                    Quaternion spin = Quaternion.Slerp(Quaternion.identity, Quaternion.AngleAxis(-82f, forward), air);
                    Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                    if (hips != null)
                    {
                        hips.rotation = spin * hips.rotation;
                    }

                    Vector3 bUp = spin * up;
                    Aim(animator, HumanBodyBones.Spine, HumanBodyBones.Neck, bUp, air);
                    Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, (-up * 0.95f) + (forward * 0.20f), air);
                    Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, (bUp * 0.75f) + (forward * 0.55f) + (up * 0.25f), air);
                    Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, (up * 0.75f) - (forward * 0.35f) + (bUp * 0.35f), air);
                    Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, (up * 0.65f) - (forward * 0.55f), air);
                    Aim(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, (-bUp * 0.75f) + (forward * 0.55f) - (up * 0.20f), air);
                    Aim(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, (-bUp * 0.85f) - (forward * 0.45f) + (up * 0.15f), air);
                    Aim(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, (-bUp * 0.65f) + (forward * 0.65f) + (up * 0.35f), air);
                    Aim(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, (-bUp * 0.85f) - (forward * 0.40f) + (up * 0.25f), air);
                    Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                    if (head != null)
                    {
                        head.rotation = Quaternion.AngleAxis(20f * air, forward) * head.rotation;
                    }

                    break;
                }

                default:
                {
                    // Animation 1 (original): spread eagle with arms and legs spread out.
                    Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, (right * 1f) + (up * 0.25f) + (forward * 0.1f), air);
                    Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, (-right * 1f) + (up * 0.25f) + (forward * 0.1f), air);
                    Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, (right * 1f) + (up * 0.15f), air);
                    Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, (-right * 1f) + (up * 0.15f), air);
                    Aim(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, (right * 0.75f) - (up * 0.7f) + (forward * 0.15f), air);
                    Aim(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, (-right * 0.75f) - (up * 0.7f) + (forward * 0.15f), air);
                    Aim(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, (right * 0.6f) - (up * 0.8f), air);
                    Aim(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, (-right * 0.6f) - (up * 0.8f), air);
                    break;
                }
            }
        }

        private static void Aim(Animator animator, HumanBodyBones bone, HumanBodyBones child, Vector3 direction, float weight)
        {
            Transform from = animator.GetBoneTransform(bone);
            Transform to = animator.GetBoneTransform(child);
            if (from == null || to == null || direction.sqrMagnitude < 0.0001f || weight <= 0f)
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

        // ---------- Landing burst ----------

        private sealed class SlamBurst : MonoBehaviour
        {
            private const float Duration = 2.2f;
            private ParticleSystem dust;
            private ParticleSystem smoke;
            private ParticleSystem debris;
            private LineRenderer ring;
            private Material ringMat;
            private float maxRadius;
            private float age;

            internal void Init(float radius)
            {
                maxRadius = Mathf.Max(0f, radius);
            }

            private void Start()
            {
                dust = StormArt.Particles(transform, "dust", 160, 0.35f);
                smoke = StormArt.Particles(transform, "smoke", 160, -0.05f);
                debris = StormArt.Particles(transform, "debris", 60, 1.2f);

                for (int i = 0; i < 46; i++)
                {
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 at = transform.position + (dir * Random.Range(0.2f, 1.2f)) + (Vector3.up * 0.15f);
                    Vector3 vel = (dir * Random.Range(3.5f, 7.5f)) + (Vector3.up * Random.Range(1.2f, 3.2f));
                    Color c = Color.Lerp(new Color(0.55f, 0.43f, 0.29f, 0.75f), new Color(0.72f, 0.62f, 0.46f, 0.65f), Random.value);
                    StormArt.Emit(dust, at, vel, Random.Range(0.9f, 1.8f), Random.Range(0.9f, 1.5f), c);
                }

                for (int i = 0; i < 34; i++)
                {
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 at = transform.position + (dir * Random.Range(0.4f, 2.2f)) + (Vector3.up * 0.3f);
                    Vector3 vel = (dir * Random.Range(1.6f, 3.8f)) + (Vector3.up * Random.Range(0.6f, 1.6f));
                    float g = Random.Range(0.42f, 0.6f);
                    StormArt.Emit(smoke, at, vel, Random.Range(1.6f, 3.0f), Random.Range(1.4f, 2.1f), new Color(g, g, g * 0.96f, 0.55f));
                }

                for (int i = 0; i < 22; i++)
                {
                    Vector3 dir = Random.onUnitSphere;
                    dir.y = Mathf.Abs(dir.y) + 0.4f;
                    StormArt.Emit(debris, transform.position + (Vector3.up * 0.1f), dir.normalized * Random.Range(3f, 7f), Random.Range(0.08f, 0.2f), Random.Range(0.6f, 1.0f), new Color(0.32f, 0.26f, 0.2f, 1f));
                }

                if (maxRadius > 0.01f)
                {
                    GameObject ringGo = new GameObject("shockwave");
                    ringGo.transform.SetParent(transform, false);
                    ring = ringGo.AddComponent<LineRenderer>();
                    ring.useWorldSpace = false;
                    ring.loop = true;
                    ring.positionCount = 48;
                    ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    Shader shader = Shader.Find("Sprites/Default");
                    if (shader != null)
                    {
                        ringMat = new Material(shader);
                        ring.sharedMaterial = ringMat;
                    }
                }
            }

            private void Update()
            {
                age += Time.deltaTime;
                float t = Mathf.Clamp01(age / 0.7f);
                if (ring != null)
                {
                    float startRadius = Mathf.Min(0.4f, maxRadius * 0.25f);
                    float radius = Mathf.Lerp(startRadius, maxRadius, 1f - ((1f - t) * (1f - t)));
                    for (int i = 0; i < ring.positionCount; i++)
                    {
                        float a = (i / (float)ring.positionCount) * Mathf.PI * 2f;
                        ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0.12f, Mathf.Sin(a) * radius));
                    }

                    float alpha = (1f - t) * 0.7f;
                    Color c = new Color(0.78f, 0.68f, 0.52f, alpha);
                    ring.startColor = c;
                    ring.endColor = c;
                    ring.startWidth = 0.35f * (1f - t) + 0.05f;
                    ring.endWidth = ring.startWidth;
                }

                if (age >= Duration)
                {
                    Destroy(gameObject);
                }
            }

            private void OnDestroy()
            {
                if (ringMat != null)
                {
                    Destroy(ringMat);
                }
            }
        }

        // ---------- Sound ----------

        private static AudioClip thud;

        private static void PlayThud(Vector3 at, bool isLocalPlayer)
        {
            AudioClip clip = Thud();
            if (clip == null || State.ClassAudio.ScaleFor(isLocalPlayer) <= 0.0001f)
            {
                return;
            }
            GameObject go = new GameObject("vc_crashing_leap_thud");
            go.transform.position = at;
            AudioSource source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 6f;
            source.maxDistance = 45f;
            State.ClassAudio.Apply(source, 0.95f, isLocalPlayer);
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            source.Play();
            Object.Destroy(go, clip.length + 0.25f);
        }

        // Heavy earth impact: low filtered brown/pink noise body, a gritty crunch of short noise grains, and a dusty tail.
        private static AudioClip Thud()
        {
            if (thud != null)
            {
                return thud;
            }

            const int rate = 22050;
            int n = (int)(rate * 1.1f);
            float[] data = new float[n];
            System.Random rng = new System.Random(1414);
            float brown = 0f;
            float lp1 = 0f;
            float lp2 = 0f;
            float dustLp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = ((float)rng.NextDouble() * 2f) - 1f;
                brown = (brown + (0.04f * white)) / 1.04f;
                // Low body that drops in pitch-like brightness as it decays.
                float cutoff = 0.10f * Mathf.Exp(-t * 3f) + 0.015f;
                lp1 += cutoff * ((brown * 6f) - lp1);
                lp2 += cutoff * (lp1 - lp2);
                float body = lp2 * 9f * Mathf.Clamp01(t / 0.006f) * Mathf.Exp(-t * 5.5f);

                // Crunch: irregular grain bursts in the first 180 ms.
                float crunch = 0f;
                if (t < 0.18f)
                {
                    float grain = ((float)rng.NextDouble() * 2f) - 1f;
                    float gate = rng.NextDouble() < 0.35 ? 1f : 0.25f;
                    crunch = grain * gate * Mathf.Exp(-t * 16f) * 0.45f;
                }

                dustLp += 0.25f * (white - dustLp);
                float tail = (white - dustLp) * 0.12f * Mathf.Clamp01((t - 0.03f) / 0.05f) * Mathf.Exp(-t * 3.2f);
                data[i] = (float)System.Math.Tanh((body * 1.3f) + crunch + tail);
            }

            thud = GroveCastVfx.Clip("vc_crashing_leap_thud", data, rate);
            return thud;
        }
    }

    /// <summary>
    /// Clears the fall height of a berserker in a Crashing Leap just before the game measures the landing fall.
    /// </summary>
    [HarmonyPatch(typeof(Character), "UpdateGroundContact")]
    public static class CrashingLeapFallPatch
    {
        /// <summary>
        /// Suppresses fall damage for a Crashing Leap, including the landing frame.
        /// </summary>
        /// <param name="__instance">The character checking for ground.</param>
        public static void Prefix(Character __instance)
        {
            CrashingLeap.GuardFall(__instance);
        }
    }
}
