using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    // Monk Flying Kick: a short vertical jump, a front flip, then a flight toward one enemy with the torso leaned back.
    // A targeted flight ends at the target and applies the hit there. Other clients play the same flip and lean from RPCs.
    internal sealed class MonkFlyingKick : MonoBehaviour
    {
        private const float JumpSeconds = 0.25f;
        private const float KickSeconds = 0.30f;
        private const float MaxSeconds = 1.8f;
        private static readonly int KickState = Animator.StringToHash("Base Layer.Unarmed kick");
        private static readonly AccessTools.FieldRef<Character, float> Altitude =
            AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");

        private static MonkFlyingKick current;

        private Player player;
        private Character target;
        private SkillDef skill;
        private Rigidbody body;
        private Animator animator;
        private bool active;
        private bool landing;
        private bool flying;
        private bool kicked;
        private bool kickEntered;
        private bool contacted;
        private bool untargeted;
        private bool reachedForwardEnd;
        private Vector3 forwardDir;
        private float elapsed;
        private float flightTime;
        private float flightDuration;
        private float kickTime;
        private float contactTime;
        private float endedAt;
        private float stalled;
        private float traveled;
        private float maxDistance;
        private float lastHorizontalSpeed;
        private Vector3 start;
        private Vector3 flightStart;
        private Vector3 last;
        private MonkFlyPose pose;
        private Character lockedTarget;
        private bool resolved;
        private float peakHeight;
        private float flierCap;
        private bool wasKinematic;
        private bool heldBody;

        /// <summary>
        /// Registers the RPCs that play the Flying Kick flip and lean on other clients.
        /// </summary>
        internal static void Register()
        {
            MonkFlyPose.Register();
        }

        internal static bool Is(SkillDef s)
        {
            return s != null && s.ClassId == "monk" && s.Button == "flykick" && s.Op == "stun";
        }

        internal static float Range(SkillDef s)
        {
            return Mathf.Clamp(s.B * 2f, 8f, 10f);
        }

        /// <summary>
        /// True when the enemy is within the 10 m horizontal range and no higher than the Fists-scaled height cap.
        /// </summary>
        /// <param name="player">The monk. Null is out of reach.</param>
        /// <param name="foe">The enemy being checked. Null is out of reach.</param>
        /// <param name="skill">The Flying Kick skill, used for the horizontal range.</param>
        /// <returns>True when Flying Kick can reach this enemy.</returns>
        internal static bool InReach(Player player, Character foe, SkillDef skill)
        {
            if (player == null || foe == null || skill == null)
            {
                return false;
            }

            Vector3 way = foe.transform.position - player.transform.position;
            float horizontal = new Vector3(way.x, 0f, way.z).magnitude;
            if (horizontal > Range(skill))
            {
                return false;
            }

            float cap = 5f + (3f * MonkFists.Unarmed(player) / 100f);
            float rise = foe.GetCenterPoint().y - player.transform.position.y;
            if (rise > cap)
            {
                return false;
            }

            if (-way.y > Range(skill))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Writes the one-line Flying Kick log for a cast that was refused before it started.
        /// </summary>
        /// <param name="reason">Why the kick did not start.</param>
        internal static void LogRefusal(string reason)
        {
            Debug.Log("Valheim Classes Flying Kick skipped: " + reason + ".");
        }

        internal static bool Begin(Player who, Character foe, SkillDef s)
        {
            if (who == null || s == null)
            {
                return false;
            }

            Rigidbody rb = who.GetComponent<Rigidbody>();
            if (rb == null || rb.isKinematic)
            {
                return false;
            }

            MonkFlyingKick move = who.GetComponent<MonkFlyingKick>();
            if (move == null)
            {
                move = who.gameObject.AddComponent<MonkFlyingKick>();
            }

            move.enabled = true;
            move.player = who;
            move.target = foe;
            move.untargeted = foe == null;
            move.reachedForwardEnd = false;
            Vector3 look = who.GetLookDir();
            look.y = 0f;
            if (look.sqrMagnitude < 0.001f)
            {
                look = who.transform.forward;
                look.y = 0f;
            }

            move.forwardDir = look.sqrMagnitude > 0.001f ? look.normalized : Vector3.forward;
            move.skill = s;
            move.body = rb;
            move.animator = GameRefs.AnimatorOf(who);
            move.active = true;
            move.landing = false;
            move.flying = false;
            move.kicked = false;
            move.kickEntered = false;
            move.contacted = false;
            move.elapsed = 0f;
            move.flightTime = 0f;
            move.kickTime = 0f;
            move.contactTime = 0f;
            move.stalled = 0f;
            move.traveled = 0f;
            move.lastHorizontalSpeed = 0f;
            move.maxDistance = Range(s) + 2f;
            move.start = who.transform.position;
            move.last = move.start;
            current = move;
            move.pose = MonkFlyPose.Start(who);
            move.lockedTarget = foe;
            move.resolved = false;
            float fists = MonkFists.Unarmed(who);
            move.peakHeight = 3f + (5f * fists / 100f);
            move.flierCap = 5f + (3f * fists / 100f);
            if (move.pose != null)
            {
                move.pose.SetAirtime(0.70f + (0.08f * move.peakHeight));
            }

            move.Face();
            move.wasKinematic = rb.isKinematic;
            rb.isKinematic = true;
            move.heldBody = true;
            rb.linearVelocity = Vector3.zero;
            return true;
        }

        internal static void OnCast(Player who, SkillDef s)
        {
            if (current != null && current.active && current.player == who && !Is(s))
            {
                current.EndEarly("cancelled by another skill");
            }
        }

        internal static void Cancel(Player who)
        {
            if (current != null && current.active && current.player == who)
            {
                current.EndEarly("cancelled");
            }
        }

        private void Update()
        {
            if (active && (player == null || Interrupted()))
            {
                EndEarly(player == null ? "player gone" : "interrupted");
            }

            if (!active && landing)
            {
                if (player == null || player.IsDead())
                {
                    landing = false;
                }
                else if (Time.time - endedAt > 20f)
                {
                    landing = false;
                }
            }
        }

        private bool Interrupted()
        {
            return player == null || body == null || player != Player.m_localPlayer
                || player.IsDead() || !player.IsOwner()
                || player.IsStaggering() || player.IsKnockedBack() || player.InDodge()
                || player.IsTeleporting() || player.IsAttached() || player.IsSwimming()
                || player.InCutscene() || DownedBody.Active(player) || FeignBody.Active(player)
                || ClassSave.GetClassId(player) != "monk"
                || !SkillMath.Unlocked(player, skill);
        }

        private float ContactDistance()
        {
            return Mathf.Max(0.4f, player.GetRadius()) + Mathf.Max(0.2f, target.GetRadius()) + 0.55f;
        }

        private bool Touching(float extra)
        {
            Vector3 delta = target.transform.position - player.transform.position;
            float vertical = Mathf.Abs(delta.y);
            delta.y = 0f;
            if (delta.magnitude > ContactDistance() + extra)
            {
                return false;
            }

            // Large enemies can stand below or have their center well above the player's feet.
            float low = target.transform.position.y - 1.8f;
            float high = target.transform.position.y + Mathf.Max(1.8f, target.GetCenterPoint().y - target.transform.position.y + 0.8f);
            return vertical <= 1.8f || (player.transform.position.y >= low && player.transform.position.y <= high);
        }

        private void Step(float dt)
        {
            if (!active)
            {
                return;
            }

            if (Interrupted())
            {
                if (!untargeted && lockedTarget != null && !lockedTarget.IsDead() && player != null && !player.IsDead())
                {
                    target = lockedTarget;
                    FinishAtTarget("interrupted");
                }
                else
                {
                    if (!resolved)
                    {
                        resolved = true;
                        LogSkip("interrupted");
                    }

                    Stop(false);
                }

                return;
            }

            if (!untargeted && (target == null || target.IsDead() || SkillCast.FriendlyTo(player, target)))
            {
                if (lockedTarget != null && !lockedTarget.IsDead() && !SkillCast.FriendlyTo(player, lockedTarget))
                {
                    target = lockedTarget;
                }
                else
                {
                    if (!resolved)
                    {
                        resolved = true;
                        LogSkip(target == null ? "target lost" : (target.IsDead() ? "target dead" : "target friendly"));
                    }

                    Stop(true);
                    return;
                }
            }

            dt = dt > 0f ? dt : Time.fixedDeltaTime;
            elapsed += dt;
            if (kicked)
            {
                kickTime += dt;
            }

            Vector3 pos = player.transform.position;
            Vector3 moved = pos - last;
            moved.y = 0f;
            traveled += moved.magnitude;
            last = pos;

            Vector3 fromStart = pos - start;
            fromStart.y = 0f;
            bool targetedLimit = !untargeted && elapsed > MaxSeconds;
            bool untargetedLimit = untargeted && (elapsed > MaxSeconds || traveled >= maxDistance + 1.5f || fromStart.magnitude >= maxDistance);
            if (targetedLimit || untargetedLimit)
            {
                if (!untargeted)
                {
                    FinishAtTarget("flight time ended");
                }
                else
                {
                    FinishForward("timeout");
                }

                return;
            }

            Face();

            if (elapsed <= JumpSeconds)
            {
                float riseT = Mathf.Clamp01(elapsed / JumpSeconds);
                Vector3 next = start;
                next.y = start.y + (JumpRise() * Mathf.SmoothStep(0f, 1f, riseT));
                Place(next);
                lastHorizontalSpeed = 0f;
                return;
            }

            if (untargeted)
            {
                StepForward(pos, moved, dt);
                return;
            }

            Vector3 toward = target.transform.position - pos;
            toward.y = 0f;

            if (!flying)
            {
                flying = true;
                flightStart = pos;
                float gap = Mathf.Max(0f, toward.magnitude - ContactDistance());
                flightDuration = Mathf.Clamp(gap / 14f, 0.32f, 0.75f);
                flightDuration = Mathf.Max(flightDuration, 0.45f + (0.08f * peakHeight));
            }

            flightTime += dt;

            float remaining = Mathf.Max(0f, flightDuration - flightTime);
            if (!kicked && remaining <= KickSeconds)
            {
                Kick();
            }

            if (flightTime >= flightDuration || NearCenter(1.5f))
            {
                FinishAtTarget(flightTime >= flightDuration ? "flight time ended" : "contact");
                return;
            }

            float t = Mathf.Clamp01(flightTime / flightDuration);
            Vector3 end = MeetPoint(target);
            Vector3 desired = Vector3.Lerp(flightStart, end, t);
            desired.y += 4f * ArcHeight() * t * (1f - t);
            Place(desired);
        }

        // With no enemy chosen, fly straight ahead for the whole range and kick at the end.
        private void StepForward(Vector3 pos, Vector3 moved, float dt)
        {
            Vector3 end = start + (forwardDir * Range(skill));
            if (!flying)
            {
                flying = true;
                flightStart = pos;
                flightDuration = Mathf.Max(0.75f, 0.45f + (0.08f * peakHeight));
                int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
                RaycastHit ground;
                if (Physics.Raycast(end + (Vector3.up * 1.5f), Vector3.down, out ground, 4f, mask, QueryTriggerInteraction.Ignore))
                {
                    forwardEndHeight = ground.point.y;
                }
                else
                {
                    forwardEndHeight = start.y + 0.2f;
                }
            }

            end.y = forwardEndHeight;
            flightTime += dt;
            float remaining = Mathf.Max(0f, flightDuration - flightTime);
            if (!kicked && remaining <= KickSeconds)
            {
                Kick();
            }

            Character touched = reachedForwardEnd ? ForwardVictim() : null;
            if (!contacted && touched != null && (reachedForwardEnd || flightTime <= flightDuration))
            {
                contacted = true;
                if (!kicked)
                {
                    Kick();
                }
            }

            if (contacted || reachedForwardEnd)
            {
                contactTime += dt;
                Place(player.transform.position);
                if (KickExtended() || contactTime > 0.5f)
                {
                    FinishForward("forward end");
                }

                return;
            }

            if (flightTime > dt * 2f && lastHorizontalSpeed > 3f && moved.magnitude < lastHorizontalSpeed * dt * 0.15f)
            {
                stalled += dt;
                if (stalled >= 0.14f)
                {
                    // An obstacle ended the flight. Still play the kick.
                    if (!kicked)
                    {
                        Kick();
                    }

                    reachedForwardEnd = true;
                    return;
                }
            }
            else
            {
                stalled = 0f;
            }

            float t = Mathf.Clamp01(flightTime / flightDuration);
            Vector3 desired = Vector3.Lerp(flightStart, end, t);
            desired.y = Mathf.Lerp(flightStart.y, end.y, t) + (4f * ArcHeight() * t * (1f - t));
            Vector3 flat = desired - pos;
            flat.y = 0f;
            lastHorizontalSpeed = dt > 0f ? flat.magnitude / dt : 0f;
            if (flightTime >= flightDuration)
            {
                reachedForwardEnd = true;
            }

            Place(desired);
        }

        private float forwardEndHeight;

        // The nearest enemy in front whose body is within reach of the final kick.
        private Character ForwardVictim()
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            foreach (Character foe in Character.GetAllCharacters())
            {
                if (foe == null || foe == player || foe.IsDead() || SkillCast.FriendlyTo(player, foe))
                {
                    continue;
                }

                Vector3 delta = foe.transform.position - player.transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude > 0.04f && Vector3.Dot(forwardDir, delta.normalized) < 0f)
                {
                    continue;
                }

                target = foe;
                bool touching = Touching(0f);
                target = null;
                if (!touching)
                {
                    continue;
                }

if (delta.sqrMagnitude < bestDistance)
                {
                    best = foe;
                    bestDistance = delta.sqrMagnitude;
                }
            }

            return best;
        }

        private void Drive(Vector3 velocity, float dt)
        {
            // Offset this physics step's gravity without changing the body's gravity setting.
            body.linearVelocity = body.useGravity ? velocity - Physics.gravity * dt : velocity;
        }

        private void Face()
        {
            if (untargeted)
            {
                player.transform.rotation = Quaternion.LookRotation(forwardDir);
                return;
            }

            if (target == null)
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

        private void Kick()
        {
            kicked = true;
            kickTime = 0f;
            if (pose != null)
            {
                pose.SetLegOut();
            }
            ZSyncAnimation anim = player.GetZAnim();
            if (anim != null)
            {
                anim.SetTrigger("unarmed_kick");
            }
        }

        private bool KickExtended()
        {
            float time;
            if (PaladinSwing.ClipTime(animator, KickState, true, out time))
            {
                kickEntered = true;
                return time >= 0.5f;
            }

            if (kickEntered)
            {
                return true;
            }

            return kickTime >= KickSeconds;
        }


        // The opening jump covers about 35% of the peak. The flight arc supplies the rest, so the top of the flip is about peakHeight above the start.
        private float JumpRise()
        {
            return 0.35f * peakHeight;
        }

        private float JumpLaunch()
        {
            return JumpRise() / (0.775f * JumpSeconds);
        }

        private float ArcHeight()
        {
            float risen = Mathf.Max(0f, flightStart.y - start.y);
            return Mathf.Max(0.7f, peakHeight - risen);
        }

        // Meet the target at its live center, so a flier is kicked in the air at its own height.
        private Vector3 MeetPoint(Character foe)
        {
            Vector3 center = foe.GetCenterPoint();
            Vector3 dest = foe.transform.position;
            Vector3 away = player.transform.position - dest;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
            {
                away = -forwardDir;
            }

            away.Normalize();
            float stand = Mathf.Min(0.8f, Mathf.Max(0.35f, player.GetRadius() * 0.5f));
            Vector3 land = dest + (away * stand);
            float body = player.GetCenterPoint().y - player.transform.position.y;
            land.y = center.y - body;
            return land;
        }

        private bool NearCenter(float radius)
        {
            if (target == null || player == null)
            {
                return false;
            }

            return Vector3.Distance(player.GetCenterPoint(), target.GetCenterPoint()) <= radius;
        }

        private void Place(Vector3 next)
        {
            if (player == null)
            {
                return;
            }

            player.transform.position = next;
            if (body != null)
            {
                body.position = next;
                body.linearVelocity = Vector3.zero;
            }
        }

        private Vector3 LandingPoint(Character foe)
        {
            Vector3 dest = foe.transform.position;
            Vector3 away = player.transform.position - dest;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
            {
                away = -forwardDir;
            }

            away.Normalize();
            float stand = Mathf.Max(0.55f, player.GetRadius() + (foe.GetRadius() * 0.35f));
            return MeetPoint(foe);
        }

        private void FinishAtTarget()
        {
            FinishAtTarget("arrived");
        }

        private void FinishAtTarget(string reason)
        {
            if (resolved)
            {
                Stop(true);
                return;
            }

            Character victim = target != null ? target : lockedTarget;
            SkillDef used = skill;
            if (victim != null && !victim.IsDead() && player != null && !SkillCast.FriendlyTo(player, victim))
            {
                Vector3 land = LandingPoint(victim);
                player.transform.position = land;
                if (body != null)
                {
                    body.position = land;
                }

                if (!kicked)
                {
                    Kick();
                }

                resolved = true;
                Stop(true);
                float amount = SkillCast.FinishFlyingKick(player, victim, used);
                if (amount > 0f)
                {
                    Debug.Log("Valheim Classes Flying Kick hit " + victim.GetHoverName() + " for " + amount.ToString("0.#") + " (" + reason + ").");
                }
                else
                {
                    LogSkip("damage not applied (" + reason + ")");
                }
                return;
            }

            resolved = true;
            LogSkip(victim == null ? "no target" : (victim.IsDead() ? "target dead" : "target friendly"));
            Stop(true);
        }

        private void LogSkip(string reason)
        {
            Debug.Log("Valheim Classes Flying Kick skipped: " + reason + ".");
        }

        private void EndEarly(string reason)
        {
            if (!active)
            {
                return;
            }

            if (!untargeted && lockedTarget != null && !lockedTarget.IsDead() && player != null && !player.IsDead())
            {
                target = lockedTarget;
                FinishAtTarget(reason);
                return;
            }

            if (untargeted)
            {
                FinishForward(reason);
                return;
            }

            if (!resolved)
            {
                resolved = true;
                LogSkip(reason);
            }

            Stop(false);
        }

        private void FinishForward(string reason)
        {
            if (resolved)
            {
                Stop(true);
                return;
            }

            Character victim = ForwardVictim();
            SkillDef used = skill;
            resolved = true;
            Stop(true);
            if (victim != null && player != null && !victim.IsDead())
            {
                float amount = SkillCast.FinishFlyingKick(player, victim, used);
                if (amount > 0f)
                {
                    Debug.Log("Valheim Classes Flying Kick hit " + victim.GetHoverName() + " for " + amount.ToString("0.#") + " (" + reason + ").");
                }
                else
                {
                    LogSkip("damage not applied (" + reason + ")");
                }
            }
            else
            {
                LogSkip("no enemy in front (" + reason + ")");
            }
        }

        private void Stop(bool halt)
        {
            if (!active)
            {
                return;
            }

            active = false;
            if (pose != null)
            {
                pose.End();
                pose = null;
            }
            landing = true;
            endedAt = Time.time;
            target = null;

            if (heldBody && body != null)
            {
                body.isKinematic = wasKinematic;
                heldBody = false;
            }

            if (body != null && player != null && !player.IsDead())
            {
                body.linearVelocity = Vector3.zero;
            }
        }

        private void OnDisable()
        {
            Stop(true);
        }

        private void OnDestroy()
        {
            if (heldBody && body != null)
            {
                body.isKinematic = wasKinematic;
                heldBody = false;
            }

            active = false;
            landing = false;
            target = null;
            if (current == this)
            {
                current = null;
            }
        }

        [HarmonyPatch(typeof(Character), nameof(Character.CustomFixedUpdate))]
        private static class MovePatch
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Character __instance, float dt)
            {
                MonkFlyingKick move = current;
                if (move == null || move.player == null || move.player != __instance)
                {
                    return;
                }

                try
                {
                    if (move.active)
                    {
                        move.Step(dt);
                    }
                    else if (move.landing)
                    {
                        Player p = move.player;
                        if (Time.time - move.endedAt > 0.05f && (p.IsOnGround() || p.IsSwimming() || p.InWater() || p.IsDead()))
                        {
                            move.landing = false;
                        }
                    }
                }
                catch (System.Exception e)
                {
                    Debug.LogException(e);
                    move.EndEarly("error");
                }
            }
        }

        [HarmonyPatch(typeof(Character), "UpdateGroundContact")]
        private static class FallPatch
        {
            private static void Prefix(Character __instance)
            {
                MonkFlyingKick move = current;
                if (move != null && move.player != null && move.player == __instance && (move.active || move.landing))
                {
                    Altitude(__instance) = __instance.transform.position.y;
                }
            }
        }
    }


    /// <summary>
    /// Plays the Flying Kick front flip and the backward torso lean on the visual model.
    /// The flip turns the Visual child forward through 360 degrees while airborne before the leg extends.
    /// The lean tilts the spine back while the kicking leg is out. Both are restored when the kick ends.
    /// </summary>
    internal sealed class MonkFlyPose : MonoBehaviour
    {
        private const string StartRpc = "VC_MonkFlyPose";
        private const string EndRpc = "VC_MonkFlyEnd";
        private const float LeanDegrees = 20f;
        private static ZRoutedRpc listening;

        private Player player;
        private Transform visual;
        private Quaternion visualBase;
        private bool holding;
        private Transform spine;
        private Quaternion spineBase;
        private Quaternion spineWritten;
        private bool leaning;
        private float elapsed;
        private bool legOut;
        private bool remote;
        private bool ended;
        private float airtime = 0.55f;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID>(StartRpc, OnRemoteStart);
            listening.Register<ZDOID>(EndRpc, OnRemoteEnd);
        }

        private static void OnRemoteStart(long sender, ZDOID id)
        {
            Player remotePlayer = FindPlayer(sender, id);
            if (remotePlayer != null && remotePlayer != Player.m_localPlayer)
            {
                MonkFlyPose pose = Attach(remotePlayer);
                pose.player = remotePlayer;
                pose.remote = true;
                pose.legOut = false;
                pose.elapsed = 0f;
                pose.ended = false;
                pose.Capture();
                pose.enabled = true;
            }
        }

        private static void OnRemoteEnd(long sender, ZDOID id)
        {
            Player remotePlayer = FindPlayer(sender, id);
            if (remotePlayer == null)
            {
                return;
            }

            MonkFlyPose pose = remotePlayer.GetComponent<MonkFlyPose>();
            if (pose != null)
            {
                pose.End();
            }
        }

        private static Player FindPlayer(long sender, ZDOID id)
        {
            if (ZNet.instance != null && (sender == ZNet.GetUID() || ZNet.instance.IsDedicated()))
            {
                return null;
            }

            if (ZNetScene.instance == null)
            {
                return null;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            return go != null ? go.GetComponent<Player>() : null;
        }

        private static MonkFlyPose Attach(Player player)
        {
            MonkFlyPose pose = player.GetComponent<MonkFlyPose>();
            if (pose == null)
            {
                pose = player.gameObject.AddComponent<MonkFlyPose>();
            }

            return pose;
        }

        internal static MonkFlyPose Start(Player player)
        {
            if (player == null)
            {
                return null;
            }

            MonkFlyPose pose = Attach(player);
            pose.player = player;
            pose.remote = false;
            pose.legOut = false;
            pose.elapsed = 0f;
            pose.ended = false;
            pose.Capture();
            pose.enabled = true;
            Register();
            Send(player, StartRpc);
            return pose;
        }

        /// <summary>
        /// Sets how long the front flip should take, so it stays timed to the Flying Kick airtime.
        /// </summary>
        /// <param name="seconds">Seconds from the start of the pose until the flip should be finished.</param>
        internal void SetAirtime(float seconds)
        {
            airtime = Mathf.Clamp(seconds, 0.45f, 1.4f);
        }

        internal void SetLegOut()
        {
            legOut = true;
        }

        internal void End()
        {
            bool notify = !ended && !remote;
            ended = true;
            Restore();
            if (notify)
            {
                Send(player, EndRpc);
            }

            enabled = false;
        }

        private static void Send(Player player, string rpc)
        {
            if (player == null)
            {
                return;
            }

            Register();
            ZNetView view = State.GameRefs.View(player);
            if (ZRoutedRpc.instance != null && view != null && view.IsValid())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, rpc, player.GetZDOID());
            }
        }

        private void Capture()
        {
            Restore();
            if (player == null)
            {
                player = GetComponent<Player>();
            }

            GameObject vis = player != null ? player.GetVisual() : null;
            visual = vis != null ? vis.transform : null;
            if (visual != null)
            {
                visualBase = visual.localRotation;
                holding = true;
            }

            spine = null;
            Animator animator = visual != null ? visual.GetComponentInChildren<Animator>() : null;
            if (animator == null && player != null)
            {
                animator = State.GameRefs.AnimatorOf(player);
            }

            if (animator != null && animator.isHuman)
            {
                spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                if (spine == null)
                {
                    spine = animator.GetBoneTransform(HumanBodyBones.Chest);
                }
            }
        }

        private void LateUpdate()
        {
            RestoreLean();
            if (ended || player == null || player.IsDead() || visual == null)
            {
                End();
                return;
            }

            elapsed += Time.deltaTime;
            if (remote && elapsed > airtime)
            {
                legOut = true;
            }

            if (remote && elapsed > 2.4f)
            {
                End();
                return;
            }

            float flipSpan = Mathf.Max(0.40f, airtime - 0.12f);
            float flipTime = Mathf.Clamp01((elapsed - 0.12f) / flipSpan);
            if (flipTime < 1f)
            {
                float angle = 360f * Mathf.SmoothStep(0f, 1f, flipTime);
                visual.localRotation = Quaternion.Euler(angle, 0f, 0f) * visualBase;
                holding = true;
                return;
            }

            if (!legOut)
            {
                visual.localRotation = visualBase;
                return;
            }

            visual.localRotation = visualBase;
            ApplyLean();
        }

        private void ApplyLean()
        {
            if (spine == null || visual == null)
            {
                return;
            }

            Transform parent = visual.parent;
            Vector3 up = parent != null ? parent.up : Vector3.up;
            Vector3 forward = visual.forward;
            forward = Vector3.ProjectOnPlane(forward, up).normalized;
            if (forward.sqrMagnitude < 0.001f)
            {
                return;
            }

            float angle = LeanDegrees * Mathf.Deg2Rad;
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

        private void Restore()
        {
            RestoreLean();
            if (holding && visual != null)
            {
                visual.localRotation = visualBase;
            }

            holding = false;
        }

        private static bool SameRotation(Quaternion a, Quaternion b)
        {
            float same = Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) + Mathf.Abs(a.z - b.z) + Mathf.Abs(a.w - b.w);
            float opposite = Mathf.Abs(a.x + b.x) + Mathf.Abs(a.y + b.y) + Mathf.Abs(a.z + b.z) + Mathf.Abs(a.w + b.w);
            return Mathf.Min(same, opposite) < 0.00001f;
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
}
