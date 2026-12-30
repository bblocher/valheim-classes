using System;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Drives a flat 180 degree sweep for Paladin Cleave with a one-handed sword.
    /// The sword arm and blade travel level from the paladin's right side, across the front, to the left side,
    /// with the torso turning along and a pale arc drawn behind the blade. Every client plays the same sweep.
    /// </summary>
    [DefaultExecutionOrder(1050)]
    internal sealed class CleaveSweep : MonoBehaviour
    {
        private const float WindUp = 0.1f;
        private const float Sweep = 0.3f;
        private const float Hold = 0.08f;
        private const float Recover = 0.22f;
        private const float Total = WindUp + Sweep + Hold + Recover;
        private const float HitAt = WindUp + (Sweep * 0.5f);
        private const int ArcPoints = 28;
        private const string Rpc = "VC_CleaveSweep";

        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightItem = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightItemInstance");
        private static readonly HumanBodyBones[] Bones =
        {
            HumanBodyBones.Spine,
            HumanBodyBones.Chest,
            HumanBodyBones.UpperChest,
            HumanBodyBones.Head,
            HumanBodyBones.RightUpperArm,
            HumanBodyBones.RightLowerArm,
            HumanBodyBones.RightHand
        };

        private static ZRoutedRpc listening;

        private readonly Transform[] bones = new Transform[Bones.Length];
        private readonly Quaternion[] before = new Quaternion[Bones.Length];
        private readonly Quaternion[] written = new Quaternion[Bones.Length];
        private Player player;
        private Animator animator;
        private Quaternion facing;
        private float elapsed;
        private bool posed;
        private bool sounded;
        private Action onHit;
        private bool hasBlade;
        private Quaternion bladeInHand;
        private float bladeLength = 1f;
        private float height = 1.25f;
        private GameObject arcRoot;
        private LineRenderer arc;
        private LineRenderer inner;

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
        /// <param name="onHit">Runs once, halfway through the sweep, on the caster's client.</param>
        internal static void Play(Player player, Action onHit)
        {
            if (player == null)
            {
                return;
            }

            float yaw = player.transform.eulerAngles.y;
            Begin(player, yaw, onHit);
            Register();
            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, yaw);
            }
        }

        private static void Begin(Player player, float yaw, Action onHit)
        {
            CleaveSweep sweep = player.GetComponent<CleaveSweep>();
            if (sweep == null)
            {
                sweep = player.gameObject.AddComponent<CleaveSweep>();
            }

            sweep.Restore();
            sweep.Land();
            sweep.player = player;
            sweep.facing = Quaternion.Euler(0f, yaw, 0f);
            sweep.elapsed = 0f;
            sweep.sounded = false;
            sweep.onHit = onHit;
            sweep.animator = player.GetComponentInChildren<Animator>();
            for (int i = 0; i < Bones.Length; i++)
            {
                sweep.bones[i] = sweep.animator != null && sweep.animator.isHuman ? sweep.animator.GetBoneTransform(Bones[i]) : null;
            }

            sweep.MeasureBlade();
            sweep.BuildArc();
            sweep.enabled = true;
        }

        // Finds the blade's long axis and flat side from the held sword's largest mesh, in the hand's space.
        private void MeasureBlade()
        {
            hasBlade = false;
            bladeLength = 1f;
            Transform hand = bones[6];
            Transform shoulder = bones[4];
            height = shoulder != null ? Mathf.Clamp(shoulder.position.y - player.transform.position.y - 0.12f, 0.9f, 1.6f) : 1.25f;
            VisEquipment vis = player.GetComponent<VisEquipment>();
            GameObject held = vis != null ? RightItem(vis) : null;
            if (hand == null || held == null)
            {
                return;
            }

            MeshFilter pick = null;
            float pickSize = 0f;
            foreach (MeshFilter filter in held.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || filter.GetComponent<MeshRenderer>() == null)
                {
                    continue;
                }

                Vector3 s = Vector3.Scale(filter.sharedMesh.bounds.size, filter.transform.lossyScale);
                float size = Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)));
                if (size > pickSize)
                {
                    pickSize = size;
                    pick = filter;
                }
            }

            if (pick == null)
            {
                return;
            }

            Bounds b = pick.sharedMesh.bounds;
            Transform t = pick.transform;
            Vector3[] axes =
            {
                t.TransformVector(new Vector3(b.size.x, 0f, 0f)),
                t.TransformVector(new Vector3(0f, b.size.y, 0f)),
                t.TransformVector(new Vector3(0f, 0f, b.size.z))
            };
            Array.Sort(axes, (x, y) => x.sqrMagnitude.CompareTo(y.sqrMagnitude));
            Vector3 flat = axes[0];
            Vector3 along = axes[2];
            if (along.sqrMagnitude < 0.0001f || Vector3.Cross(along, flat).sqrMagnitude < 1e-10f)
            {
                return;
            }

            // The tip is the end farther from the hand.
            if (Vector3.Dot(along, t.TransformPoint(b.center) - hand.position) < 0f)
            {
                along = -along;
            }

            bladeLength = Mathf.Clamp(along.magnitude, 0.6f, 1.6f);
            bladeInHand = Quaternion.Inverse(hand.rotation) * Quaternion.LookRotation(along.normalized, flat.normalized);
            hasBlade = true;
        }

        private void BuildArc()
        {
            DropArc();
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            arcRoot = new GameObject("vc-cleave-arc");
            arc = Line("vc-cleave-edge", 0.16f);
            inner = Line("vc-cleave-inner", 0.07f);
        }

        private LineRenderer Line(string label, float width)
        {
            GameObject go = new GameObject(label);
            go.transform.SetParent(arcRoot.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 0;
            line.startWidth = width * 0.25f;
            line.endWidth = width;
            line.numCapVertices = 2;
            line.sharedMaterial = StormArt.Plain();
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void Land()
        {
            Action hit = onHit;
            onHit = null;
            if (hit != null && player != null && !player.IsDead())
            {
                hit();
            }
        }

        private Vector3 Toward(float yaw)
        {
            return facing * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        }

        private void LateUpdate()
        {
            Restore();
            if (player == null || player.IsDead())
            {
                Finish();
                return;
            }

            elapsed += Time.deltaTime;
            if (!sounded && elapsed >= WindUp * 0.5f)
            {
                sounded = true;
                WildSounds.GameFor(player.transform.position + Vector3.up, 0.9f, 0.9f, ClassAudio.IsLocalPlayer(player), "sfx_sword_swing", "sfx_club_swing");
            }

            if (elapsed >= HitAt)
            {
                Land();
            }

            if (elapsed >= Total)
            {
                Finish();
                return;
            }

            float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - WindUp) / Sweep));
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / WindUp))
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - WindUp - Sweep - Hold) / Recover)));
            float yaw = Mathf.Lerp(90f, -90f, progress);
            Pose(yaw, weight);
            DrawArc(progress);
        }

        private void Pose(float yaw, float weight)
        {
            Transform upper = bones[4];
            Transform lower = bones[5];
            Transform hand = bones[6];
            if (upper == null || lower == null || hand == null || weight <= 0f)
            {
                return;
            }

            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null)
                {
                    before[i] = bones[i].localRotation;
                }
            }

            // The torso winds up to the right and follows the blade across; the head stays nearer the front.
            float twist = yaw * 0.6f * weight;
            int spine = (bones[0] != null ? 1 : 0) + (bones[1] != null ? 1 : 0) + (bones[2] != null ? 1 : 0);
            for (int i = 0; i < 3; i++)
            {
                if (bones[i] != null)
                {
                    bones[i].rotation = Quaternion.AngleAxis(twist / spine, Vector3.up) * bones[i].rotation;
                }
            }

            if (bones[3] != null)
            {
                bones[3].rotation = Quaternion.AngleAxis(-twist * 0.6f, Vector3.up) * bones[3].rotation;
            }

            Vector3 dir = Toward(yaw);
            float reach = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
            Vector3 center = player.transform.position;
            center.y = player.transform.position.y + height;
            Vector3 toTarget = (center + (dir * (reach + 0.35f))) - upper.position;
            toTarget.y = Mathf.Clamp(toTarget.y, -0.2f, 0.2f);
            Vector3 arm = toTarget.normalized;
            // A slight bend keeps the elbow natural, tucked below the line of the arm.
            Vector3 bend = Vector3.down - (Toward(yaw - 90f) * 0.5f);
            Aim(upper, lower, (arm + (bend * 0.12f)).normalized, weight);
            Aim(lower, hand, (arm - (bend * 0.12f)).normalized, weight);

            if (hasBlade)
            {
                // Blade level and pointing out along the arc, flat side up so the edge leads.
                Quaternion wanted = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Inverse(bladeInHand);
                hand.rotation = Quaternion.Slerp(hand.rotation, wanted, weight);
            }

            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null)
                {
                    written[i] = bones[i].localRotation;
                }
            }

            posed = true;
        }

        private static void Aim(Transform from, Transform to, Vector3 direction, float weight)
        {
            Vector3 current = to.position - from.position;
            if (current.sqrMagnitude < 0.000001f)
            {
                return;
            }

            from.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(current, direction), weight) * from.rotation;
        }

        private void DrawArc(float progress)
        {
            if (arc == null || progress <= 0f)
            {
                return;
            }

            float fade = 1f - Mathf.Clamp01((elapsed - WindUp - Sweep) / (Hold + Recover));
            Vector3 center = player.transform.position + (Vector3.up * height);
            float outer = 0.7f + bladeLength;
            Fill(arc, center, outer, progress, fade);
            Fill(inner, center, outer - (bladeLength * 0.45f), progress, fade * 0.5f);
        }

        private void Fill(LineRenderer line, Vector3 center, float radius, float progress, float fade)
        {
            int count = Mathf.Max(2, Mathf.CeilToInt(ArcPoints * progress) + 1);
            line.positionCount = count;
            for (int i = 0; i < count; i++)
            {
                float u = progress * i / (count - 1);
                line.SetPosition(i, center + (Toward(Mathf.Lerp(90f, -90f, u)) * radius));
            }

            line.startColor = new Color(1f, 0.95f, 0.82f, 0.15f * fade);
            line.endColor = new Color(1f, 0.97f, 0.88f, 0.8f * fade);
        }

        private void Restore()
        {
            if (!posed)
            {
                return;
            }

            // A bone still holding the rotation written here was not refreshed by the animator.
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null && Mathf.Abs(Quaternion.Dot(bones[i].localRotation, written[i])) > 0.99999f)
                {
                    bones[i].localRotation = before[i];
                }
            }

            posed = false;
        }

        private void DropArc()
        {
            if (arcRoot != null)
            {
                Destroy(arcRoot);
            }

            arcRoot = null;
            arc = null;
            inner = null;
        }

        private void Finish()
        {
            onHit = null;
            enabled = false;
        }

        private void OnDisable()
        {
            Restore();
            DropArc();
        }
    }
}
