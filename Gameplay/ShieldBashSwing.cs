using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Thrusts the shield arm forward during Bash (or both shield arms with Turtle King dual shields)
    /// and lunges the torso into the hit, synced to all clients.
    /// </summary>
    public class ShieldBashSwing : MonoBehaviour
    {
        private const string SyncRpc = "VC_ShieldBashLunge";
        private const float TotalDuration = 0.42f;
        private const float WindupEnd = 0.08f;
        private const float PushEnd = 0.24f;
        private const float PushDistance = 0.72f;
        private const float BodyLeanDegrees = 18f;
        private const float BodyTwistDegrees = 20f;
        private const float LungeDistance = 0.28f;

        private static ZRoutedRpc listening;
        private static bool rpcReady;

        private Player player;
        private Animator anim;
        private Transform hips;
        private Transform spine;
        private Transform chest;
        private Transform leftUpper;
        private Transform leftLower;
        private Transform leftHand;
        private Transform rightUpper;
        private Transform rightLower;
        private Transform rightHand;

        private float elapsed;
        private bool active;
        private bool dualShields;

        private bool captured;
        private Vector3 savedHipsPos;
        private Quaternion savedSpineRot;
        private Quaternion savedChestRot;
        private Quaternion savedLeftUpperRot;
        private Quaternion savedLeftLowerRot;
        private Quaternion savedRightUpperRot;
        private Quaternion savedRightLowerRot;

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
        /// </summary>
        public static void Play(Player player)
        {
            if (player == null)
            {
                return;
            }

            bool dual = TurtleKing.DualShielding(player);
            Register();
            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, SyncRpc, id, dual);
                return;
            }

            PlayLocal(player, dual);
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
            if (player == null || player.IsDead())
            {
                return;
            }

            ShieldBashSwing swing = player.GetComponent<ShieldBashSwing>();
            if (swing == null)
            {
                swing = player.gameObject.AddComponent<ShieldBashSwing>();
            }

            swing.Begin(player, dual);
        }

        private void Begin(Player target, bool dual)
        {
            player = target;
            anim = target.GetComponentInChildren<Animator>();
            if (anim == null)
            {
                return;
            }

            hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            leftUpper = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftLower = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            rightUpper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightLower = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHand = anim.GetBoneTransform(HumanBodyBones.RightHand);

            dualShields = dual;
            elapsed = 0f;
            active = true;
            captured = false;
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
                active = false;
                return;
            }

            elapsed += Time.deltaTime;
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

            if (dualShields && rightUpper != null && rightLower != null && rightHand != null)
            {
                Vector3 target = rightHand.position + forward * (PushDistance * push);
                SolveArm(rightUpper, rightLower, rightHand, target, player.transform.right * 0.4f - Vector3.up * 0.3f);
            }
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

            // Single shield swings the weapon arm back to balance; dual shields thrust both arms forward instead.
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
            if (leftUpper != null) savedLeftUpperRot = leftUpper.rotation;
            if (leftLower != null) savedLeftLowerRot = leftLower.rotation;
            if (rightUpper != null) savedRightUpperRot = rightUpper.rotation;
            if (rightLower != null) savedRightLowerRot = rightLower.rotation;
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
            if (leftUpper != null) leftUpper.rotation = savedLeftUpperRot;
            if (leftLower != null) leftLower.rotation = savedLeftLowerRot;
            if (rightUpper != null) rightUpper.rotation = savedRightUpperRot;
            if (rightLower != null) rightLower.rotation = savedRightLowerRot;
            captured = false;
        }

        private void OnDisable()
        {
            Restore();
            active = false;
        }
    }
}
