using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Berserker Somer-Assault (level 8, replacing Thrown Axe while keeping button id "thrown").
    /// The berserker dives forward into a tucked tire roll, accelerating each second while draining stamina,
    /// until contacting a hostile creature (dealing blunt impact damage), running out of stamina, or activating
    /// the skill again to cancel and stand back up. The roll state and speed are synced via ZDO so all players see it.
    /// </summary>
    public static class SomerAssault
    {
        /// <summary>Catalog op of Somer-Assault.</summary>
        public const string Op = "somerassault";

        private const float FallbackBaseSpeed = 7f;
        private const float CooldownAtZero = 30f;
        private const float CooldownAtMax = 10f;
        private const float ContactRadius = 1.65f;
        private const float TurnRateRad = 2.4f;
        private const float DustInterval = 0.12f;
        private const string RollKey = "vc_somer_roll";
        private const string SpeedKey = "vc_somer_speed";
        private const string ImpactRpc = "VC_SomerAssaultImpact";

        private static Player roller;
        private static SkillDef activeSkill;
        private static bool rolling;
        private static float startedAt;
        private static float currentSpeed;
        private static float lastSyncedSpeed;
        private static Vector3 rollDir = Vector3.forward;
        private static ZRoutedRpc listening;

        /// <summary>
        /// True when the skill row is Berserker Somer-Assault.
        /// </summary>
        /// <param name="skill">The skill row to test. Null is not Somer-Assault.</param>
        /// <returns>True for Somer-Assault.</returns>
        public static bool Is(SkillDef skill)
        {
            return skill != null && skill.Op == Op;
        }

        /// <summary>
        /// True while the given player is currently rolling in Somer-Assault on this client.
        /// </summary>
        /// <param name="player">The player to test.</param>
        /// <returns>True when that player is actively rolling.</returns>
        public static bool IsRolling(Player player)
        {
            return rolling && roller != null && player == roller;
        }

        /// <summary>
        /// Initial stamina cost and per-second stamina drain while rolling: 5 * (level / 80).
        /// </summary>
        /// <param name="player">The berserker. Null returns 0.</param>
        /// <returns>Stamina cost (or stamina drained per second).</returns>
        public static float StaminaCost(Player player)
        {
            float level = player != null ? Progress.GetLevel(player) : 0f;
            return Mathf.Max(0f, 5f * (level / 80f));
        }

        /// <summary>
        /// Somer-Assault cooldown: 30 seconds at level 0, scaling linearly down to 10 seconds at level 80.
        /// </summary>
        /// <param name="player">The berserker. Null uses the level 0 cooldown.</param>
        /// <returns>Cooldown in seconds.</returns>
        public static float Cooldown(Player player)
        {
            float level = player != null ? Progress.GetLevel(player) : 0f;
            return Mathf.Lerp(CooldownAtZero, CooldownAtMax, Mathf.Clamp01(level / 80f));
        }

        /// <summary>
        /// Roll speed in meters per second after rolling for the given elapsed time:
        /// (baseSpeed * level/80 * strength/80) + (5% * baseSpeed * level/80 * strength/80 * elapsedSeconds).
        /// </summary>
        /// <param name="player">The rolling berserker.</param>
        /// <param name="elapsedSeconds">Seconds spent rolling so far.</param>
        /// <returns>Horizontal roll speed in meters per second.</returns>
        public static float RollSpeed(Player player, float elapsedSeconds)
        {
            if (player == null)
            {
                return 0f;
            }

            float baseSpeed = player.m_runSpeed > 0.1f ? player.m_runSpeed : FallbackBaseSpeed;
            float lvl = Progress.GetLevel(player) / 80f;
            float str80 = Progress.AttributePoints(player, "str") / 80f;
            float scale = lvl * str80;
            float seconds = Mathf.Max(0f, elapsedSeconds);
            return Mathf.Max(0f, (baseSpeed * scale) + (baseSpeed * 0.05f * scale * seconds));
        }

        /// <summary>
        /// Blunt impact damage on creature contact: speed * (level / 80) * (strength / 100) * 15.
        /// </summary>
        /// <param name="player">The rolling berserker.</param>
        /// <param name="speed">Current roll speed in meters per second at impact.</param>
        /// <returns>Blunt damage to deal.</returns>
        public static float ImpactDamage(Player player, float speed)
        {
            if (player == null || speed <= 0f)
            {
                return 0f;
            }

            float lvl = Progress.GetLevel(player) / 80f;
            float str100 = Progress.AttributePoints(player, "str") / 100f;
            return Mathf.Max(0f, speed * lvl * str100 * 15f);
        }

        /// <summary>
        /// Starts Somer-Assault: dives the berserker forward into a continuous tire roll.
        /// A refused start (dead, downed, swimming, attached, or already rolling) spends nothing.
        /// </summary>
        /// <param name="player">The berserker starting the roll.</param>
        /// <param name="skill">The Somer-Assault skill row.</param>
        /// <returns>True when the roll started and the initial stamina should be spent.</returns>
        public static bool Begin(Player player, SkillDef skill)
        {
            if (player == null || player.IsDead() || DownedBody.IsDowned(player))
            {
                return false;
            }

            if (rolling && roller == player)
            {
                return false;
            }

            if (player.IsSwimming() || player.IsAttached())
            {
                EffectVisuals.Say(player, "You cannot roll right now.");
                return false;
            }

            Vector3 forward = HorizontalLook(player);
            roller = player;
            activeSkill = skill;
            rolling = true;
            startedAt = Time.time;
            rollDir = forward;
            currentSpeed = RollSpeed(player, 0f);
            lastSyncedSpeed = -1f;

            WriteRoll(player, true, currentSpeed);
            SkillAudit.Detail("somer-assault");
            return true;
        }

        /// <summary>
        /// Cancels an active Somer-Assault roll, stands the berserker back up, and starts the skill cooldown.
        /// </summary>
        /// <param name="player">The berserker cancelling the roll.</param>
        /// <returns>True when an active roll was cancelled.</returns>
        public static bool Cancel(Player player)
        {
            if (!rolling || player == null || roller != player)
            {
                return false;
            }

            EndRoll(player, true);
            return true;
        }

        /// <summary>
        /// Advances the local berserker's roll each frame: drains stamina, checks for auto-cancel conditions,
        /// and tests for enemy creature contact. Also registers the impact RPC.
        /// </summary>
        public static void Tick()
        {
            Register();
            if (!rolling || roller == null)
            {
                if (rolling || roller != null || activeSkill != null)
                {
                    rolling = false;
                    roller = null;
                    activeSkill = null;
                }

                return;
            }

            Player player = roller;
            if (player != Player.m_localPlayer || player.IsDead() || DownedBody.IsDowned(player) || player.IsTeleporting() || player.IsSwimming() || player.IsAttached())
            {
                EndRoll(player, true);
                return;
            }

            float dt = Time.deltaTime;
            float elapsed = Mathf.Max(0f, Time.time - startedAt);
            currentSpeed = RollSpeed(player, elapsed);
            if (Mathf.Abs(currentSpeed - lastSyncedSpeed) > 0.08f)
            {
                WriteRoll(player, true, currentSpeed);
            }

            // Drain stamina continuously while rolling; auto-cancel if stamina runs dry.
            float drain = StaminaCost(player);
            if (drain > 0f && dt > 0f)
            {
                player.UseStamina(drain * dt);
            }

            if (player.GetStamina() <= 0.05f)
            {
                EndRoll(player, true);
                return;
            }

            CheckContact(player);
        }

        /// <summary>
        /// Drives horizontal velocity along the roll direction after Character.CustomFixedUpdate while
        /// preserving vertical velocity so gravity pulls the rolling berserker naturally down hills.
        /// </summary>
        /// <param name="character">The character updated this physics step.</param>
        /// <param name="dt">Physics step duration in seconds.</param>
        public static void ApplyPhysics(Character character, float dt)
        {
            if (!rolling || roller == null || character != roller || dt <= 0f || !character.IsOwner())
            {
                return;
            }

            if (roller.IsDead() || DownedBody.IsDowned(roller) || roller.IsSwimming() || roller.IsAttached())
            {
                return;
            }

            Vector3 wantDir = HorizontalLook(roller);
            rollDir = Vector3.RotateTowards(rollDir, wantDir, TurnRateRad * dt, 0f);
            rollDir.y = 0f;
            if (rollDir.sqrMagnitude < 0.001f)
            {
                rollDir = wantDir;
            }
            else
            {
                rollDir.Normalize();
            }

            Quaternion targetRot = Quaternion.LookRotation(rollDir, Vector3.up);
            roller.transform.rotation = Quaternion.Slerp(roller.transform.rotation, targetRot, Mathf.Clamp01(dt * 14f));

            currentSpeed = RollSpeed(roller, Mathf.Max(0f, Time.time - startedAt));
            Rigidbody body = roller.GetComponent<Rigidbody>();
            if (body == null)
            {
                return;
            }

            Vector3 vel = body.linearVelocity;
            if (float.IsNaN(vel.x) || float.IsNaN(vel.y) || float.IsNaN(vel.z))
            {
                return;
            }

            body.linearVelocity = new Vector3(rollDir.x * currentSpeed, vel.y, rollDir.z * currentSpeed);
        }

        /// <summary>
        /// Clears local Somer-Assault state and cached poses on plugin shutdown.
        /// </summary>
        public static void Clear()
        {
            if (roller != null && roller == Player.m_localPlayer)
            {
                WriteRoll(roller, false, 0f);
            }

            rolling = false;
            roller = null;
            activeSkill = null;
            poses.Clear();
        }

        private static void CheckContact(Player player)
        {
            Vector3 body = player.transform.position + (Vector3.up * 0.65f);
            List<Character> all = Character.GetAllCharacters();
            Character hitFoe = null;
            Vector3 hitPoint = body;
            float bestDist = ContactRadius;

            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (!Hostile(player, foe))
                {
                    continue;
                }

                Vector3 closest = foe.transform.position + (Vector3.up * 0.9f);
                Collider col = foe.GetComponentInChildren<Collider>();
                if (col != null)
                {
                    closest = col.ClosestPoint(body);
                }

                float dist = Vector3.Distance(body, closest);
                if (dist <= bestDist)
                {
                    bestDist = dist;
                    hitFoe = foe;
                    hitPoint = closest;
                }
            }

            if (hitFoe == null)
            {
                return;
            }

            float damage = ImpactDamage(player, currentSpeed);
            if (damage > 0f)
            {
                Strike(player, hitFoe, hitPoint, damage);
            }

            EffectVisuals.Flash(hitPoint, "blunt", 2.2f);
            ShowImpact(hitPoint, true);
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ImpactRpc, hitPoint);
            }

            EndRoll(player, true);
        }

        private static bool Hostile(Player owner, Character foe)
        {
            if (foe == null || foe == owner || foe.IsDead())
            {
                return false;
            }

            return !SkillCast.FriendlyTo(owner, foe);
        }

        private static void Strike(Player owner, Character foe, Vector3 point, float damage)
        {
            HitData hit = new HitData();
            hit.m_damage.m_blunt = damage;
            hit.m_point = point;
            Vector3 dir = rollDir.sqrMagnitude > 0.01f ? rollDir : owner.transform.forward;
            dir.y = 0f;
            hit.m_dir = dir.sqrMagnitude < 0.01f ? owner.transform.forward : dir.normalized;
            hit.m_pushForce = 35f;
            hit.m_staggerMultiplier = 1.25f;
            hit.m_toolTier = 99;
            hit.m_hitType = HitData.HitType.PlayerHit;
            hit.SetAttacker(owner);
            foe.Damage(hit);
        }

        private static void EndRoll(Player player, bool startCooldown)
        {
            SkillDef skill = activeSkill;
            rolling = false;
            roller = null;
            activeSkill = null;
            currentSpeed = 0f;
            lastSyncedSpeed = -1f;

            if (player != null)
            {
                WriteRoll(player, false, 0f);
                Rigidbody body = player.GetComponent<Rigidbody>();
                if (body != null && player.IsOwner())
                {
                    Vector3 vel = body.linearVelocity;
                    if (!float.IsNaN(vel.x) && !float.IsNaN(vel.y) && !float.IsNaN(vel.z))
                    {
                        body.linearVelocity = new Vector3(vel.x * 0.2f, vel.y, vel.z * 0.2f);
                    }
                }

                if (startCooldown)
                {
                    SkillCast.StartSomerAssaultCooldown(player, skill);
                }
            }
        }

        private static Vector3 HorizontalLook(Player player)
        {
            Vector3 dir = player.GetLookDir();
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
            {
                dir = player.transform.forward;
                dir.y = 0f;
            }

            return dir.sqrMagnitude < 0.001f ? Vector3.forward : dir.normalized;
        }

        private static void WriteRoll(Player player, bool active, float speed)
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
            if (zdo == null)
            {
                return;
            }

            int want = active ? 1 : 0;
            if (zdo.GetInt(RollKey, 0) != want)
            {
                zdo.Set(RollKey, want);
            }

            if (active)
            {
                zdo.Set(SpeedKey, speed);
                lastSyncedSpeed = speed;
            }
            else if (zdo.GetFloat(SpeedKey, 0f) != 0f)
            {
                zdo.Set(SpeedKey, 0f);
            }
        }

        private static bool ReadRoll(Player player, out float speed)
        {
            speed = 0f;
            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return false;
            }

            ZDO zdo = view.GetZDO();
            if (zdo == null || zdo.GetInt(RollKey, 0) == 0)
            {
                return false;
            }

            speed = zdo.GetFloat(SpeedKey, 4f);
            return true;
        }

        private static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<Vector3>(ImpactRpc, OnImpactRpc);
        }

        private static void OnImpactRpc(long sender, Vector3 at)
        {
            if (ZNet.instance != null && sender == ZNet.GetUID())
            {
                return;
            }

            ShowImpact(at, false);
        }

        private static void ShowImpact(Vector3 at, bool isLocalPlayer)
        {
            GameObject go = new GameObject("vc_somer_assault_impact");
            go.transform.position = at;
            go.AddComponent<ImpactBurst>();
            PlayImpactThud(at, isLocalPlayer);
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
            HumanBodyBones.LeftLowerLeg,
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
            public float Roll;
            public float SpinAngle;
            public float DustTimer;
            public BoneState[] Bones;
        }

        private static readonly Dictionary<int, PoseState> poses = new Dictionary<int, PoseState>();

        /// <summary>
        /// Drives the tucked forward tire-roll pose for every rolling player on this client.
        /// Call from LateUpdate so it overrides the Animator cleanly and restores bones when the roll ends.
        /// </summary>
        public static void LateTick()
        {
            List<Player> all = Player.GetAllPlayers();
            if (all == null || all.Count == 0)
            {
                return;
            }

            float dt = Time.deltaTime;
            for (int i = 0; i < all.Count; i++)
            {
                Player player = all[i];
                if (player == null)
                {
                    continue;
                }

                float speed = 0f;
                bool activeRoll = !player.IsDead() && ReadRoll(player, out speed);
                int id = player.GetInstanceID();
                PoseState state;
                if (!poses.TryGetValue(id, out state))
                {
                    if (!activeRoll)
                    {
                        continue;
                    }

                    state = new PoseState();
                    poses[id] = state;
                }

                float target = activeRoll ? 1f : 0f;
                state.Roll = Mathf.MoveTowards(state.Roll, target, dt * 12f);
                if (activeRoll)
                {
                    // Tire angular speed: v / r * (180 / pi) ~= 115 deg/s per m/s for a ~0.5m radius tucked roll.
                    float spinSpeed = Mathf.Max(speed, 2f) * 115f;
                    state.SpinAngle = (state.SpinAngle + (spinSpeed * dt)) % 360f;

                    state.DustTimer -= dt;
                    if (state.DustTimer <= 0f && player.IsOnGround())
                    {
                        state.DustTimer = DustInterval;
                        SpawnDustPuff(player.transform.position - (player.transform.forward * 0.35f) + (Vector3.up * 0.12f));
                    }
                }
                else if (state.Roll <= 0.001f)
                {
                    state.SpinAngle = 0f;
                    state.DustTimer = 0f;
                }

                Animator animator = GameRefs.AnimatorOf(player);
                if (animator == null || !animator.isHuman)
                {
                    continue;
                }

                bool posing = state.Roll > 0.001f;
                if (!posing && (state.Bones == null || !AnyWritten(state)))
                {
                    continue;
                }

                RestoreBase(state, animator);
                if (posing)
                {
                    ApplyRollPose(player, animator, state);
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

        private static void ApplyRollPose(Player player, Animator animator, PoseState state)
        {
            Transform basis = player.transform;
            Vector3 forward = basis.forward;
            Vector3 right = basis.right;
            Vector3 up = basis.up;
            float blend = Mathf.SmoothStep(0f, 1f, state.Roll);

            Quaternion spin = Quaternion.Slerp(Quaternion.identity, Quaternion.AngleAxis(state.SpinAngle, right), blend);
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (hips != null)
            {
                hips.position -= up * (0.38f * blend);
                hips.rotation = spin * hips.rotation;
            }

            Vector3 bForward = spin * forward;
            Vector3 bRight = spin * right;
            Vector3 bUp = spin * up;

            // Tight somersault tuck: spine/head curled forward, knees pulled to chest, arms wrapped around legs.
            Aim(animator, HumanBodyBones.Spine, HumanBodyBones.Neck, (bUp * 0.55f) + (bForward * 0.85f), blend);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
            {
                head.rotation = Quaternion.AngleAxis(35f * blend, bRight) * head.rotation;
            }

            Aim(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, (bForward * 0.9f) + (bUp * 0.55f) + (bRight * 0.08f), blend);
            Aim(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, (bForward * 0.9f) + (bUp * 0.55f) - (bRight * 0.08f), blend);
            Aim(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, (-bForward * 0.7f) - (bUp * 0.65f), blend);
            Aim(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, (-bForward * 0.7f) - (bUp * 0.65f), blend);

            Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, (bForward * 0.85f) - (bUp * 0.35f) - (bRight * 0.12f), blend);
            Aim(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, (bForward * 0.85f) - (bUp * 0.35f) + (bRight * 0.12f), blend);
            Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, (bForward * 0.35f) - (bUp * 0.65f) - (bRight * 0.45f), blend);
            Aim(animator, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, (bForward * 0.35f) - (bUp * 0.65f) + (bRight * 0.45f), blend);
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

        // ---------- VFX ----------

        private static void SpawnDustPuff(Vector3 at)
        {
            GameObject go = new GameObject("vc_somer_dust");
            go.transform.position = at;
            go.AddComponent<DustPuff>();
        }

        private sealed class DustPuff : MonoBehaviour
        {
            private const float Duration = 0.65f;
            private float age;

            private void Start()
            {
                ParticleSystem dust = StormArt.Particles(transform, "dust", 12, 0.08f);
                for (int i = 0; i < 4; i++)
                {
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 pos = transform.position + (dir * Random.Range(0.05f, 0.25f));
                    Vector3 vel = (dir * Random.Range(0.4f, 1.1f)) + (Vector3.up * Random.Range(0.35f, 0.9f));
                    Color c = Color.Lerp(new Color(0.58f, 0.48f, 0.34f, 0.45f), new Color(0.74f, 0.65f, 0.50f, 0.35f), Random.value);
                    StormArt.Emit(dust, pos, vel, Random.Range(0.35f, 0.65f), Random.Range(0.35f, 0.55f), c);
                }
            }

            private void Update()
            {
                age += Time.deltaTime;
                if (age >= Duration)
                {
                    Destroy(gameObject);
                }
            }
        }

        private sealed class ImpactBurst : MonoBehaviour
        {
            private const float Duration = 1.1f;
            private float age;

            private void Start()
            {
                ParticleSystem dust = StormArt.Particles(transform, "dust", 48, 0.3f);
                ParticleSystem debris = StormArt.Particles(transform, "debris", 24, 1.1f);
                for (int i = 0; i < 18; i++)
                {
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 pos = transform.position + (dir * Random.Range(0.1f, 0.4f));
                    Vector3 vel = (dir * Random.Range(2.2f, 5.2f)) + (Vector3.up * Random.Range(0.8f, 2.4f));
                    Color c = Color.Lerp(new Color(0.62f, 0.49f, 0.33f, 0.72f), new Color(0.78f, 0.68f, 0.52f, 0.6f), Random.value);
                    StormArt.Emit(dust, pos, vel, Random.Range(0.55f, 1.15f), Random.Range(0.5f, 0.9f), c);
                }

                for (int i = 0; i < 10; i++)
                {
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 vel = (dir * Random.Range(2.8f, 6.0f)) + (Vector3.up * Random.Range(1.8f, 4.0f));
                    StormArt.Emit(debris, transform.position, vel, Random.Range(0.14f, 0.28f), Random.Range(0.45f, 0.85f), new Color(0.52f, 0.44f, 0.34f, 0.85f));
                }
            }

            private void Update()
            {
                age += Time.deltaTime;
                if (age >= Duration)
                {
                    Destroy(gameObject);
                }
            }
        }

        // ---------- Sound ----------

        private static AudioClip impactClip;

        private static void PlayImpactThud(Vector3 at, bool isLocalPlayer)
        {
            AudioClip clip = ImpactClip();
            if (clip == null || State.ClassAudio.ScaleFor(isLocalPlayer) <= 0.0001f)
            {
                return;
            }

            GameObject go = new GameObject("vc_somer_assault_thud");
            go.transform.position = at;
            AudioSource source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 5f;
            source.maxDistance = 35f;
            State.ClassAudio.Apply(source, 0.9f, isLocalPlayer);
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            source.Play();
            Object.Destroy(go, clip.length + 0.2f);
        }

        private static AudioClip ImpactClip()
        {
            if (impactClip != null)
            {
                return impactClip;
            }

            const int rate = 22050;
            int n = (int)(rate * 0.45f);
            float[] data = new float[n];
            System.Random rng = new System.Random(25508);
            float brown = 0f;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = ((float)rng.NextDouble() * 2f) - 1f;
                brown = (brown + (0.06f * white)) / 1.06f;
                float cutoff = (0.14f * Mathf.Exp(-t * 6f)) + 0.02f;
                lp += cutoff * ((brown * 6f) - lp);
                float body = lp * 8f * Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * 9.5f);
                float punch = Mathf.Sin(2f * Mathf.PI * (95f * Mathf.Exp(-t * 5f) + 38f) * t) * 0.55f * Mathf.Exp(-t * 14f);
                float grit = t < 0.09f ? white * 0.35f * Mathf.Exp(-t * 24f) : 0f;
                data[i] = (float)System.Math.Tanh(body + punch + grit);
            }

            impactClip = GroveCastVfx.Clip("vc_somer_assault_thud", data, rate);
            return impactClip;
        }
    }

    /// <summary>
    /// Drives the berserker's horizontal rolling velocity after Character.CustomFixedUpdate.
    /// </summary>
    [HarmonyPatch(typeof(Character), nameof(Character.CustomFixedUpdate))]
    public static class SomerAssaultPhysicsPatch
    {
        /// <summary>
        /// Applies Somer-Assault horizontal roll velocity while keeping gravity intact.
        /// </summary>
        /// <param name="__instance">The character updated this physics step.</param>
        /// <param name="dt">Physics step duration.</param>
        [HarmonyPostfix]
        public static void Postfix(Character __instance, float dt)
        {
            SomerAssault.ApplyPhysics(__instance, dt);
        }
    }
}
