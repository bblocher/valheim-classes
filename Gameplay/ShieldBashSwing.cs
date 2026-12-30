using System;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Thrusts the shield arm forward during Bash (or both shield arms symmetrically with
    /// Turtle King dual shields) and lunges the torso into the hit, synced to all clients.
    /// </summary>
    public class ShieldBashSwing : MonoBehaviour
    {
        private const string SyncRpc = "VC_ShieldBashLunge";
        private const float TotalDuration = 0.84f;
        private const float WindupEnd = 0.16f;
        private const float PushEnd = 0.48f;
        private const float PushDistance = 0.72f;
        private const float BodyLeanDegrees = 18f;
        private const float BodyTwistDegrees = 20f;
        private const float LungeDistance = 0.28f;

        private const float UpperArmSpread = 10f;
        private const float ForearmSpread = 6f;
        private const float HandSpread = 4f;
        private const float ShieldOutward = 0.05f;

        private static ZRoutedRpc listening;
        private static bool rpcReady;

        private Player player;
        private VisEquipment vis;
        private Animator anim;
        private Transform hips;
        private Transform spine;
        private Transform chest;
        private Transform leftShoulder;
        private Transform leftUpper;
        private Transform leftLower;
        private Transform leftHand;
        private Transform rightShoulder;
        private Transform rightUpper;
        private Transform rightLower;
        private Transform rightHand;

        private float elapsed;
        private bool active;
        private bool dualShields;
        private Action pendingImpact;
        private bool impactFired;

        private bool captured;
        private Vector3 savedHipsPos;
        private Quaternion savedSpineRot;
        private Quaternion savedChestRot;
        private Quaternion savedLeftShoulderRot;
        private Quaternion savedLeftUpperRot;
        private Quaternion savedLeftLowerRot;
        private Quaternion savedLeftHandRot;
        private Quaternion savedRightShoulderRot;
        private Quaternion savedRightUpperRot;
        private Quaternion savedRightLowerRot;
        private Quaternion savedRightHandRot;
        private Vector3 savedLeftAttach;
        private Vector3 savedRightAttach;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null)
            {
                return;
            }

            if (listening == ZRoutedRpc.instance && rpcReady)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            rpcReady = true;
            listening.Register<ZDOID, bool>(SyncRpc, OnSync);
        }

        /// <summary>
        /// Starts the shield bash thrust on this player and mirrors it to every other client.
        /// When <paramref name="onImpact"/> is provided, it runs on the local player at the frame
        /// where the shield reaches full extension.
        /// </summary>
        /// <param name="player">The player performing Bash.</param>
        /// <param name="onImpact">Optional callback run at full shield extension.</param>
        public static void Play(Player player, Action onImpact = null)
        {
            if (player == null)
            {
                return;
            }

            bool dual = TurtleKing.DualShielding(player);
            Register();

            // Arm the impact callback on the local player before broadcasting.
            ShieldBashSwing localSwing = EnsureComponent(player);
            if (localSwing != null)
            {
                localSwing.pendingImpact = onImpact;
                localSwing.impactFired = false;
            }

            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, SyncRpc, id, dual);
                return;
            }

            PlayLocal(player, dual);
        }

        private static ShieldBashSwing EnsureComponent(Player player)
        {
            if (player == null || player.IsDead())
            {
                return null;
            }

            ShieldBashSwing swing = player.GetComponent<ShieldBashSwing>();
            if (swing == null)
            {
                swing = player.gameObject.AddComponent<ShieldBashSwing>();
            }

            return swing;
        }

        private static void OnSync(long sender, ZDOID id, bool dual)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Player target = go != null ? go.GetComponent<Player>() : null;
            if (target != null)
            {
                PlayLocal(target, dual);
            }
        }

        internal static bool IsPlaying(Player player)
        {
            ShieldBashSwing effect = player != null ? player.GetComponent<ShieldBashSwing>() : null;
            return effect != null && effect.active;
        }

        private static void PlayLocal(Player player, bool dual)
        {
            ShieldBashSwing swing = EnsureComponent(player);
            if (swing != null)
            {
                swing.Begin(player, dual);
            }
        }

        private void Begin(Player target, bool dual)
        {
            player = target;
            vis = target.GetComponent<VisEquipment>();
            anim = target.GetComponentInChildren<Animator>();
            if (anim == null)
            {
                FireImpact();
                return;
            }

            hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            leftShoulder = anim.GetBoneTransform(HumanBodyBones.LeftShoulder);
            leftUpper = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftLower = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            rightShoulder = anim.GetBoneTransform(HumanBodyBones.RightShoulder);
            rightUpper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightLower = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHand = anim.GetBoneTransform(HumanBodyBones.RightHand);

            dualShields = dual;
            elapsed = 0f;
            active = true;
            captured = false;
            impactFired = false;
        }

        private void FireImpact()
        {
            if (impactFired)
            {
                return;
            }

            impactFired = true;
            Action callback = pendingImpact;
            pendingImpact = null;
            if (callback != null)
            {
                callback();
            }
        }

        private void Update()
        {
            if (!active)
            {
                return;
            }

            if (player == null || player.IsDead())
            {
                Restore();
                pendingImpact = null;
                active = false;
                return;
            }

            elapsed += Time.deltaTime;
            if (!impactFired && elapsed >= PushEnd)
            {
                FireImpact();
            }

            if (elapsed >= TotalDuration)
            {
                Restore();
                active = false;
            }
        }

        private void LateUpdate()
        {
            if (!active || player == null || anim == null)
            {
                return;
            }

            if (captured)
            {
                Restore();
            }

            Capture();

            float push = PushCurve(elapsed);
            PoseBody(push);

            Vector3 forward = player.transform.forward;
            if (leftUpper != null && leftLower != null && leftHand != null)
            {
                Vector3 target = leftHand.position + forward * (PushDistance * push);
                SolveArm(leftUpper, leftLower, leftHand, target, -player.transform.right * 0.4f - Vector3.up * 0.3f);
            }

            if (dualShields)
            {
                // Mirror the right arm symmetrically from the left arm so both shields move
                // in the exact same forward direction and preserve the 0.3.369 outward spread.
                Vector3 normal = player.transform.right.normalized;
                MirrorBone(leftShoulder, rightShoulder, normal);
                MirrorBone(leftUpper, rightUpper, normal);
                MirrorBone(leftLower, rightLower, normal);
                MirrorBone(leftHand, rightHand, normal);

                SpreadArm(leftUpper, leftLower, leftHand, vis != null ? vis.m_leftHand : null, -normal);
                SpreadArm(rightUpper, rightLower, rightHand, vis != null ? vis.m_rightHand : null, normal);
            }
        }

        private static void MirrorBone(Transform src, Transform dst, Vector3 normal)
        {
            if (src == null || dst == null)
            {
                return;
            }

            Vector3 fwd = src.forward - (2f * Vector3.Dot(src.forward, normal) * normal);
            Vector3 up = src.up - (2f * Vector3.Dot(src.up, normal) * normal);
            dst.rotation = Quaternion.LookRotation(fwd, up);
        }

        private void SpreadArm(Transform upper, Transform lower, Transform hand, Transform attach, Vector3 outward)
        {
            TurnOutward(upper, hand, outward, UpperArmSpread);
            TurnOutward(lower, hand, outward, ForearmSpread);
            if (hand != null)
            {
                Vector3 forward = player.transform.forward;
                Vector3 turned = (forward + (outward * Mathf.Tan(HandSpread * Mathf.Deg2Rad))).normalized;
                hand.rotation = Quaternion.FromToRotation(forward, turned) * hand.rotation;
            }

            if (attach != null)
            {
                float scale = Mathf.Abs(player.transform.lossyScale.x);
                attach.position += outward * (ShieldOutward * (scale > 0.001f ? scale : 1f));
            }
        }

        private static void TurnOutward(Transform joint, Transform hand, Vector3 outward, float degrees)
        {
            if (joint == null || hand == null || degrees <= 0.001f)
            {
                return;
            }

            Vector3 limb = hand.position - joint.position;
            if (limb.sqrMagnitude < 0.0001f)
            {
                return;
            }

            Vector3 axis = Vector3.Cross(limb.normalized, outward);
            if (axis.sqrMagnitude < 0.0001f)
            {
                return;
            }

            joint.rotation = Quaternion.AngleAxis(degrees, axis.normalized) * joint.rotation;
        }

        private static float PushCurve(float t)
        {
            if (t < WindupEnd)
            {
                return -0.22f * Mathf.Sin((t / WindupEnd) * Mathf.PI * 0.5f);
            }

            if (t < PushEnd)
            {
                float u = (t - WindupEnd) / (PushEnd - WindupEnd);
                return Mathf.Lerp(-0.22f, 1f, Mathf.Sin(u * Mathf.PI * 0.5f));
            }

            float v = Mathf.Clamp01((t - PushEnd) / (TotalDuration - PushEnd));
            return 1f - (v * v);
        }

        private void PoseBody(float push)
        {
            Vector3 forward = player.transform.forward;
            Vector3 right = player.transform.right;
            Vector3 up = Vector3.up;

            if (hips != null && push > 0f)
            {
                hips.position += forward * (LungeDistance * push);
            }

            if (spine != null)
            {
                float lean = BodyLeanDegrees * push;
                float twist = dualShields ? 0f : (BodyTwistDegrees * push);
                Quaternion delta = Quaternion.AngleAxis(lean, right) * Quaternion.AngleAxis(twist, up);
                spine.rotation = delta * spine.rotation;
            }

            if (chest != null)
            {
                float lean = (BodyLeanDegrees * 0.55f) * push;
                float twist = dualShields ? 0f : ((BodyTwistDegrees * 0.65f) * push);
                Quaternion delta = Quaternion.AngleAxis(lean, right) * Quaternion.AngleAxis(twist, up);
                chest.rotation = delta * chest.rotation;
            }

            if (!dualShields && rightUpper != null)
            {
                Quaternion back = Quaternion.AngleAxis(-24f * push, right) * Quaternion.AngleAxis(14f * push, up);
                rightUpper.rotation = back * rightUpper.rotation;
            }
        }

        private static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 elbowBias)
        {
            Vector3 p0 = upper.position;
            Vector3 p1 = lower.position;
            Vector3 p2 = hand.position;

            float len1 = Vector3.Distance(p0, p1);
            float len2 = Vector3.Distance(p1, p2);
            if (len1 < 0.01f || len2 < 0.01f)
            {
                return;
            }

            Vector3 toTarget = target - p0;
            float dist = toTarget.magnitude;
            float maxReach = (len1 + len2) * 0.995f;
            float minReach = Mathf.Abs(len1 - len2) + 0.01f;
            if (dist < 0.001f)
            {
                return;
            }

            float clamped = Mathf.Clamp(dist, minReach, maxReach);
            Vector3 dir = toTarget / dist;

            float cosAngle = Mathf.Clamp(((len1 * len1) + (clamped * clamped) - (len2 * len2)) / (2f * len1 * clamped), -1f, 1f);
            float angle = Mathf.Acos(cosAngle);

            Vector3 bendPlane = Vector3.Cross(dir, elbowBias);
            if (bendPlane.sqrMagnitude < 0.0001f)
            {
                bendPlane = Vector3.Cross(dir, Vector3.up);
            }

            bendPlane.Normalize();
            Vector3 elbowDir = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, bendPlane) * dir;
            Vector3 desiredElbow = p0 + elbowDir * len1;

            Vector3 curUpper = p1 - p0;
            if (curUpper.sqrMagnitude > 0.0001f)
            {
                upper.rotation = Quaternion.FromToRotation(curUpper.normalized, (desiredElbow - p0).normalized) * upper.rotation;
            }

            Vector3 newLowerPos = lower.position;
            Vector3 curLower = hand.position - newLowerPos;
            Vector3 wantLower = target - newLowerPos;
            if (curLower.sqrMagnitude > 0.0001f && wantLower.sqrMagnitude > 0.0001f)
            {
                lower.rotation = Quaternion.FromToRotation(curLower.normalized, wantLower.normalized) * lower.rotation;
            }
        }

        private void Capture()
        {
            if (hips != null) savedHipsPos = hips.position;
            if (spine != null) savedSpineRot = spine.rotation;
            if (chest != null) savedChestRot = chest.rotation;
            if (leftShoulder != null) savedLeftShoulderRot = leftShoulder.rotation;
            if (leftUpper != null) savedLeftUpperRot = leftUpper.rotation;
            if (leftLower != null) savedLeftLowerRot = leftLower.rotation;
            if (leftHand != null) savedLeftHandRot = leftHand.rotation;
            if (rightShoulder != null) savedRightShoulderRot = rightShoulder.rotation;
            if (rightUpper != null) savedRightUpperRot = rightUpper.rotation;
            if (rightLower != null) savedRightLowerRot = rightLower.rotation;
            if (rightHand != null) savedRightHandRot = rightHand.rotation;
            if (vis != null && vis.m_leftHand != null) savedLeftAttach = vis.m_leftHand.localPosition;
            if (vis != null && vis.m_rightHand != null) savedRightAttach = vis.m_rightHand.localPosition;
            captured = true;
        }

        private void Restore()
        {
            if (!captured)
            {
                return;
            }

            if (hips != null) hips.position = savedHipsPos;
            if (spine != null) spine.rotation = savedSpineRot;
            if (chest != null) chest.rotation = savedChestRot;
            if (leftShoulder != null) leftShoulder.rotation = savedLeftShoulderRot;
            if (leftUpper != null) leftUpper.rotation = savedLeftUpperRot;
            if (leftLower != null) leftLower.rotation = savedLeftLowerRot;
            if (leftHand != null) leftHand.rotation = savedLeftHandRot;
            if (rightShoulder != null) rightShoulder.rotation = savedRightShoulderRot;
            if (rightUpper != null) rightUpper.rotation = savedRightUpperRot;
            if (rightLower != null) rightLower.rotation = savedRightLowerRot;
            if (rightHand != null) rightHand.rotation = savedRightHandRot;
            if (vis != null && vis.m_leftHand != null) vis.m_leftHand.localPosition = savedLeftAttach;
            if (vis != null && vis.m_rightHand != null) vis.m_rightHand.localPosition = savedRightAttach;
            captured = false;
        }

        private void OnDisable()
        {
            Restore();
            pendingImpact = null;
            active = false;
        }
    }
}
