using System;
using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The one-handed sword sweep for Paladin Cleave.
    /// It plays the vanilla one-handed sword combo's second swing (swing_longsword1), the one clip in the game's
    /// one-handed set whose blade stays level while it crosses the whole front, from the left side to the right.
    /// The sweep is slowed a little so the arc reads, each enemy is hit once as the blade passes it,
    /// and a steel-colored slash follows the blade on every client.
    /// </summary>
    internal sealed class CleaveSweep : MonoBehaviour
    {
        private const string Trigger = "swing_longsword1";
        private const string StateName = "swing_sword 1";
        private const float Speed = 0.7f;
        private const float HitSeconds = 0.255f;
        private const float HitPoint = 0.311f;
        private const float FadeSeconds = 0.22f;
        private const float Height = 1.15f;
        private const int ArcPoints = 32;
        private const string Rpc = "VC_CleaveSweep";

        // Where the blade points through the clip, measured from the game's animation: clip time, then degrees from straight ahead.
        private static readonly float[] Times = { 0.258f, 0.269f, 0.303f, 0.336f, 0.370f, 0.403f, 0.437f, 0.48f };
        private static readonly float[] Angles = { -90f, -78f, -41f, -7f, 24f, 51f, 74f, 90f };

        private static ZRoutedRpc listening;

        private readonly HashSet<Character> struck = new HashSet<Character>();
        private Player player;
        private Animator animator;
        private PaladinSwing swing;
        private Quaternion facing;
        private Action<float, HashSet<Character>> onSweep;
        private float angle = -90f;
        private float elapsed;
        private float fadeAge = -1f;
        private bool seen;
        private bool sounded;
        private GameObject arcRoot;
        private HolyMesh mesh;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, float>(Rpc, OnRemote);
        }

        private static void OnRemote(long sender, ZDOID id, float yaw)
        {
            if (ZNetScene.instance == null || ZNet.instance == null || sender == ZNet.GetUID() || ZNet.instance.IsDedicated())
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Player remote = go != null ? go.GetComponent<Player>() : null;
            if (remote != null)
            {
                Begin(remote, yaw, null);
            }
        }

        /// <summary>Starts the sweep here and on every other client.</summary>
        /// <param name="player">The paladin using Cleave.</param>
        /// <param name="onSweep">Called as the blade moves, with the degrees it has reached (-90 left to 90 right) and the enemies already hit.</param>
        internal static void Play(Player player, Action<float, HashSet<Character>> onSweep)
        {
            if (player == null)
            {
                return;
            }

            float yaw = player.transform.eulerAngles.y;
            CleaveSweep sweep = Begin(player, yaw, onSweep);
            sweep.swing = PaladinSwing.Begin(player, Trigger, StateName, Speed, HitSeconds, HitPoint, null, sweep.Ended);
            Register();
            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, yaw);
            }
        }

        private static CleaveSweep Begin(Player player, float yaw, Action<float, HashSet<Character>> onSweep)
        {
            CleaveSweep sweep = player.GetComponent<CleaveSweep>();
            if (sweep == null)
            {
                sweep = player.gameObject.AddComponent<CleaveSweep>();
            }
            else if (sweep.enabled)
            {
                sweep.Finish();
            }

            sweep.player = player;
            sweep.animator = GameRefs.AnimatorOf(player);
            sweep.swing = null;
            sweep.facing = Quaternion.Euler(0f, yaw, 0f);
            sweep.onSweep = onSweep;
            sweep.struck.Clear();
            sweep.angle = -90f;
            sweep.elapsed = 0f;
            sweep.fadeAge = -1f;
            sweep.seen = false;
            sweep.sounded = false;
            sweep.BuildArc();
            sweep.enabled = true;
            return sweep;
        }

        private static float AngleAt(float time)
        {
            if (time <= Times[0])
            {
                return -90f;
            }

            for (int i = 1; i < Times.Length; i++)
            {
                if (time <= Times[i])
                {
                    return Mathf.Lerp(Angles[i - 1], Angles[i], Mathf.InverseLerp(Times[i - 1], Times[i], time));
                }
            }

            return 90f;
        }

        private void Ended(bool cutShort)
        {
            if (!cutShort && player != null && !player.IsDead())
            {
                Advance(90f);
            }

            onSweep = null;
            if (fadeAge < 0f)
            {
                fadeAge = 0f;
            }
        }

        private void Advance(float to)
        {
            angle = Mathf.Max(angle, to);
            if (onSweep != null)
            {
                onSweep(angle, struck);
            }

            if (angle >= 90f)
            {
                onSweep = null;
                if (fadeAge < 0f)
                {
                    fadeAge = 0f;
                }
            }
        }

        private void LateUpdate()
        {
            if (player == null || player.IsDead())
            {
                Finish();
                return;
            }

            elapsed += Time.deltaTime;
            if (!sounded && elapsed >= 0.15f)
            {
                sounded = true;
                WildSounds.GameFor(player.transform.position + Vector3.up, 0.85f, 0.9f, ClassAudio.IsLocalPlayer(player), "sfx_sword_swing", "sfx_club_swing");
            }

            if (fadeAge < 0f)
            {
                float time = -1f;
                if (swing != null)
                {
                    time = swing.Progress;
                }
                else
                {
                    int state = Animator.StringToHash("Base Layer." + StateName);
                    bool known = animator != null && animator.HasState(0, state);
                    float clip;
                    if (PaladinSwing.ClipTime(animator, state, known, out clip))
                    {
                        seen = true;
                        time = clip;
                    }
                    else if (seen)
                    {
                        fadeAge = 0f;
                    }
                    else if (elapsed > 0.5f)
                    {
                        time = (elapsed - 0.3f) / (HitSeconds / Speed) * HitPoint;
                    }
                }

                if (time >= Times[0])
                {
                    Advance(AngleAt(time));
                }

                if (elapsed > 4f && fadeAge < 0f)
                {
                    Ended(false);
                }
            }
            else
            {
                fadeAge += Time.deltaTime;
                if (fadeAge >= FadeSeconds)
                {
                    Finish();
                    return;
                }
            }

            DrawArc();
        }

        private void BuildArc()
        {
            DropArc();
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            arcRoot = new GameObject("vc-cleave-arc");
            mesh = new HolyMesh(arcRoot);
        }

        // A flat crescent slash: a crisp steel edge outside, fading inward, tapering to the tail.
        private void DrawArc()
        {
            if (mesh == null)
            {
                return;
            }

            mesh.Clear();
            float fade = fadeAge < 0f ? 1f : 1f - Mathf.Clamp01(fadeAge / FadeSeconds);
            float span = angle + 90f;
            if (span > 1f)
            {
                Vector3 center = player.transform.position + (Vector3.up * Height);
                float tail = Mathf.Max(-90f, angle - 150f);
                Vector3 lastOut = Vector3.zero, lastMid = Vector3.zero, lastIn = Vector3.zero;
                float lastA = 0f;
                for (int i = 0; i <= ArcPoints; i++)
                {
                    float u = i / (float)ArcPoints;
                    Vector3 dir = facing * Quaternion.Euler(0f, Mathf.Lerp(tail, angle, u), 0f) * Vector3.forward;
                    float width = 0.75f * Mathf.Sin(Mathf.Min(1f, u * 1.05f) * Mathf.PI * 0.62f);
                    Vector3 outer = center + (dir * 2.05f);
                    Vector3 mid = center + (dir * (2.05f - (width * 0.18f)));
                    Vector3 inner = center + (dir * (2.05f - width));
                    float a = u * fade;
                    if (i > 0)
                    {
                        mesh.Quad(lastOut, outer, mid, lastMid, Steel(0.95f * lastA), Steel(0.95f * a), Steel(0.6f * a), Steel(0.6f * lastA));
                        mesh.Quad(lastMid, mid, inner, lastIn, Steel(0.6f * lastA), Steel(0.6f * a), Steel(0f), Steel(0f));
                    }

                    lastOut = outer;
                    lastMid = mid;
                    lastIn = inner;
                    lastA = a;
                }
            }

            mesh.Apply();
        }

        private static Color Steel(float alpha)
        {
            return new Color(0.80f, 0.84f, 0.88f, alpha);
        }

        private void DropArc()
        {
            if (mesh != null)
            {
                mesh.Dispose();
                mesh = null;
            }

            if (arcRoot != null)
            {
                Destroy(arcRoot);
            }

            arcRoot = null;
        }

        private void Finish()
        {
            onSweep = null;
            DropArc();
            enabled = false;
        }

        private void OnDestroy()
        {
            DropArc();
        }
    }
}
