using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Follows the paladin's weapon each frame through the active part of a Cleave animation.
    /// It only observes the animation, so the clip, its speed and the weapon's trails stay as they are.
    /// </summary>
    [DefaultExecutionOrder(1200)]
    internal sealed class CleaveTracker : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");

        internal enum Kind { Sword, Axe, Battleaxe }

        private sealed class Profile
        {
            internal readonly int State;
            internal readonly float Direction;
            internal readonly float[] Times;
            internal readonly float[] Angles;
            internal readonly float Length;

            internal Profile(string state, float direction, float length, float[] times, float[] angles)
            {
                State = Animator.StringToHash("Base Layer." + state);
                Direction = direction;
                Length = length;
                Times = times;
                Angles = angles;
            }

            internal float Start { get { return Times[0]; } }
            internal float End { get { return Times[Times.Length - 1]; } }

            internal float At(float time)
            {
                if (time <= Start)
                {
                    return Angles[0];
                }

                for (int i = 1; i < Times.Length; i++)
                {
                    if (time <= Times[i])
                    {
                        return Mathf.Lerp(Angles[i - 1], Angles[i], Mathf.InverseLerp(Times[i - 1], Times[i], time));
                    }
                }

                return Angles[Angles.Length - 1];
            }
        }

        // Measured from the game's clips between TrailOn and TrailOff.
        // Angles run in the direction of each swing: left to right for the sword and axe, right to left for the battleaxe.
        private static readonly Profile Sword = new Profile("swing_sword 1", 1f, 0.833333f / 0.7f,
            new[] { 0.2424f, 0.2612f, 0.2800f, 0.2988f, 0.3176f, 0.3364f, 0.3552f, 0.3740f, 0.3928f, 0.4116f, 0.4304f, 0.4492f, 0.4680f },
            new[] { -185.8f, -161.9f, -136.3f, -109.1f, -81.1f, -52.9f, -24.7f, 1.8f, 26.8f, 48.4f, 67.1f, 81.1f, 90.3f });

        private static readonly Profile Axe = new Profile("swing_axe 1", 1f, 0.9f / 1.4f,
            new[] { 0.5333f, 0.5681f, 0.6028f, 0.6375f, 0.6722f, 0.7069f, 0.7417f, 0.7764f, 0.8111f, 0.8458f, 0.8806f, 0.9153f, 0.9500f },
            new[] { -185.5f, -179.0f, -173.5f, -167.6f, -155.5f, -129.5f, -81.8f, -35.0f, -9.3f, 6.3f, 28.3f, 68.9f, 103.3f });

        private static readonly Profile Battleaxe = new Profile("battleaxe_attack 0", -1f, 2.133333f,
            new[] { 0.5302f, 0.5503f, 0.5704f, 0.5905f, 0.6106f, 0.6307f, 0.6509f, 0.6710f, 0.6911f, 0.7112f, 0.7313f, 0.7514f, 0.7716f },
            new[] { -217.7f, -192.3f, -167.8f, -141.6f, -115.5f, -86.6f, -53.4f, -26.8f, -1.1f, 34.9f, 72.8f, 108.1f, 133.4f });

        private readonly HashSet<Character> struck = new HashSet<Character>();
        private Player player;
        private Animator animator;
        private Transform hand;
        private Attack attack;
        private Profile profile;
        private Vector3 forward;
        private Action<float, float, HashSet<Character>> onSweep;
        private Action<HashSet<Character>> onEnd;
        private float elapsed;
        private float reached;
        private float previousTime;
        private bool known;
        private bool entered;
        private bool restarting;
        private bool running;

        /// <summary>Sword blade angle at a point in its clip, used to draw the sword's slash on other clients.</summary>
        internal static float SwordAngle(float time)
        {
            return Mathf.Clamp(Sword.At(time), -90f, 90f);
        }

        /// <summary>Stops the current Cleave without hitting any enemy the weapon has not crossed.</summary>
        internal static void Cancel(Player player)
        {
            if (player == null)
            {
                return;
            }

            CleaveTracker tracker = player.GetComponent<CleaveTracker>();
            if (tracker != null)
            {
                tracker.Stop();
            }
        }

        /// <summary>
        /// Starts following a Cleave. Call before triggering the animation.
        /// </summary>
        internal static CleaveTracker Begin(Player player, Kind kind, ItemDrop.ItemData weapon, Vector3 forward,
            Action<float, float, HashSet<Character>> onSweep, Action<HashSet<Character>> onEnd)
        {
            CleaveTracker tracker = player.GetComponent<CleaveTracker>();
            if (tracker == null)
            {
                tracker = player.gameObject.AddComponent<CleaveTracker>();
            }

            tracker.Stop();
            tracker.player = player;
            CharacterAnimEvent events = player.GetComponentInChildren<CharacterAnimEvent>();
            Animator anim = events != null ? events.GetComponent<Animator>() : null;
            tracker.animator = anim != null ? anim : State.GameRefs.AnimatorOf(player);
            VisEquipment vis = player.GetComponent<VisEquipment>();
            tracker.hand = null;
            if (vis != null)
            {
                bool left = weapon != null && weapon.m_shared != null
                    && weapon.m_shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft;
                tracker.hand = left ? vis.m_leftHand : vis.m_rightHand;
            }

            tracker.profile = kind == Kind.Sword ? Sword : kind == Kind.Battleaxe ? Battleaxe : Axe;
            tracker.known = tracker.animator != null && tracker.animator.HasState(0, tracker.profile.State);
            tracker.attack = CurrentAttack(player);
            tracker.forward = forward;
            tracker.onSweep = onSweep;
            tracker.onEnd = onEnd;
            tracker.struck.Clear();
            tracker.elapsed = 0f;
            tracker.reached = -90f;
            tracker.entered = false;
            float time;
            tracker.restarting = tracker.Read(out time);
            tracker.previousTime = time;
            tracker.running = true;
            tracker.enabled = true;
            return tracker;
        }

        private bool Read(out float time)
        {
            time = 0f;
            if (animator == null || profile == null)
            {
                return false;
            }

            AnimatorStateInfo info = animator.IsInTransition(0)
                ? animator.GetNextAnimatorStateInfo(0)
                : animator.GetCurrentAnimatorStateInfo(0);
            if (info.fullPathHash != profile.State)
            {
                return false;
            }

            time = info.normalizedTime;
            return true;
        }

        private void LateUpdate()
        {
            if (!running)
            {
                return;
            }

            if (player == null || player.IsDead() || Rescue.IsDowned(player)
                || CurrentAttack(player) != attack || player.IsStaggering() || player.InDodge())
            {
                Stop();
                return;
            }

            elapsed += Time.deltaTime;
            if (elapsed > 5f)
            {
                Stop();
                return;
            }

            float time;
            if (known)
            {
                bool inState = Read(out time);
                if (restarting)
                {
                    // The same clip was still playing when Cleave was used again. Its old frames do not count.
                    if (!inState)
                    {
                        restarting = false;
                    }
                    else if (time < previousTime)
                    {
                        restarting = false;
                    }
                    else
                    {
                        previousTime = time;
                        if (elapsed > 1f)
                        {
                            Stop();
                        }

                        return;
                    }
                }

                if (inState)
                {
                    entered = true;
                }
                else if (entered || elapsed > 1f)
                {
                    Stop();
                    return;
                }
                else
                {
                    return;
                }
            }
            else
            {
                // Only an animator that does not have this clip falls back to a clock over the same clip.
                time = elapsed / profile.Length;
            }

            if (time < profile.Start)
            {
                return;
            }

            float expected = profile.At(time);
            float directed = expected;
            if (known && hand != null)
            {
                Vector3 blade = hand.forward;
                blade.y = 0f;
                // Every held weapon is attached under this joint with its blade along the joint's forward axis.
                if (blade.sqrMagnitude > 0.0025f)
                {
                    float live = Vector3.SignedAngle(forward, blade, Vector3.up) * profile.Direction;
                    // The wind-up is behind the paladin, where the angle wraps. Pick the turn that belongs to this sweep.
                    float resolved = expected + Mathf.DeltaAngle(expected, live);
                    if (Mathf.Abs(resolved - expected) <= 135f)
                    {
                        directed = resolved;
                    }
                }
            }

            bool complete = time >= profile.End;
            if (complete)
            {
                // The full active window played without interruption.
                directed = 90f;
            }

            if (directed < -90f)
            {
                return;
            }

            reached = Mathf.Max(reached, Mathf.Clamp(directed, -90f, 90f));
            if (onSweep != null)
            {
                onSweep(reached, profile.Direction, struck);
            }

            if (running && (complete || reached >= 90f))
            {
                Stop();
            }
        }

        private void Stop()
        {
            if (!running)
            {
                return;
            }

            running = false;
            onSweep = null;
            Action<HashSet<Character>> end = onEnd;
            onEnd = null;
            if (end != null)
            {
                end(struck);
            }

            enabled = false;
        }

        private void OnDisable()
        {
            Stop();
        }
    }
}
