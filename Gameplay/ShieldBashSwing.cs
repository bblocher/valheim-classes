using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Pushes the shield arm forward and back for paladin Shield Bash, in place of the weapon swing.
    /// The left upper arm and forearm are turned so the left hand, and the shield held in it, move straight forward
    /// from the blocking stance, and the arm and shield move together. The shield keeps its blocking angle.
    /// </summary>
    public class ShieldBashSwing : MonoBehaviour
    {
        private const float Seconds = 0.45f;
        private const float PushDistance = 0.55f;

        private Player player;
        private float elapsed;

        private Transform upper;
        private Transform lower;
        private Quaternion upperBase;
        private Quaternion lowerBase;
        private Quaternion upperWritten;
        private Quaternion lowerWritten;
        private bool posed;

        private static readonly HumanBodyBones[] BodyBones =
        {
            HumanBodyBones.Hips,
            HumanBodyBones.Spine,
            HumanBodyBones.Chest,
            HumanBodyBones.Neck,
            HumanBodyBones.LeftUpperLeg,
            HumanBodyBones.LeftLowerLeg,
            HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg,
            HumanBodyBones.RightLowerLeg,
            HumanBodyBones.RightFoot,
            HumanBodyBones.RightUpperArm,
            HumanBodyBones.RightLowerArm
        };

        private readonly Transform[] body = new Transform[BodyBones.Length];
        private readonly Quaternion[] bodyBase = new Quaternion[BodyBones.Length];
        private readonly Quaternion[] bodyWritten = new Quaternion[BodyBones.Length];
        private Vector3 hipsBase;
        private Vector3 hipsWritten;
        private bool bodyPosed;
        private float lungeDistance = 0.7f;

        private const string SyncRpc = "VC_ShieldBashLunge";
        private static ZRoutedRpc listening;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID>(SyncRpc, OnRemote);
        }

        private static void OnRemote(long sender, ZDOID id)
        {
            if (ZNet.instance != null && (sender == ZNet.GetUID() || ZNet.instance.IsDedicated()))
            {
                return;
            }

            if (ZNetScene.instance == null)
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Player remote = go != null ? go.GetComponent<Player>() : null;
            if (remote != null)
            {
                PlayLocal(remote);
            }
        }

        /// <summary>
        /// Starts a shield push on the player, restarting one that is already running.
        /// </summary>
        /// <param name="player">The paladin who used Shield Bash.</param>
        public static void Play(Player player)
        {
            if (player == null)
            {
                return;
            }

            PlayLocal(player);
            Register();
            ZNetView view = State.GameRefs.View(player);
            if (ZRoutedRpc.instance != null && view != null && view.IsValid())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, SyncRpc, player.GetZDOID());
            }
        }

        private static void PlayLocal(Player player)
        {
            if (player == null)
            {
                return;
            }

            ShieldBashSwing swing = player.GetComponent<ShieldBashSwing>();
            if (swing == null)
            {
                swing = player.gameObject.AddComponent<ShieldBashSwing>();
            }

            swing.Restore();
            swing.player = player;
            swing.lungeDistance = swing.ClearLunge();
            swing.elapsed = 0f;
            swing.enabled = true;
        }

        private void LateUpdate()
        {
            Restore();
            if (player == null || player.IsDead())
            {
                enabled = false;
                return;
            }

            elapsed += Time.deltaTime;
            if (elapsed >= Seconds)
            {
                enabled = false;
                return;
            }

            Animator animator = player.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
            {
                return;
            }

            upper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            lower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            Transform hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (upper == null || lower == null || hand == null)
            {
                return;
            }

            upperBase = upper.localRotation;
            lowerBase = lower.localRotation;

            float t = elapsed / Seconds;
            float push = Mathf.Sin(t * Mathf.PI);
            PoseBody(animator, push);
            Vector3 target = hand.position + (player.transform.forward * (PushDistance * push));
            SolveArm(upper, lower, hand, target, player.transform.position);

            upperWritten = upper.localRotation;
            lowerWritten = lower.localRotation;
            posed = true;
        }

        // Drives the hips, torso, legs, and free arm forward into a lunge before the shield arm extends.
        private void PoseBody(Animator animator, float push)
        {
            for (int i = 0; i < BodyBones.Length; i++)
            {
                Transform bone = animator.GetBoneTransform(BodyBones[i]);
                body[i] = bone;
                if (bone != null)
                {
                    bodyBase[i] = bone.localRotation;
                }
            }

            Transform basis = player.transform;
            Vector3 forward = basis.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 up = Vector3.up;

            Transform hips = body[0];
            if (hips != null)
            {
                hipsBase = hips.localPosition;
                hips.position += ((forward * lungeDistance) - (up * 0.16f)) * push;
                hipsWritten = hips.localPosition;
            }

            Aim(animator, HumanBodyBones.Spine, HumanBodyBones.Chest,
                (up * 0.94f) + (forward * 0.34f), push * 0.65f);
            Aim(animator, HumanBodyBones.Chest, HumanBodyBones.Neck,
                (up * 0.88f) + (forward * 0.47f), push * 0.7f);

            // Keep the head looking ahead while the torso leans into the shield.
            Aim(animator, HumanBodyBones.Neck, HumanBodyBones.Head,
                (up * 0.98f) + (forward * 0.12f), push * 0.6f);

            // The shield-side leg steps forward and the other leg braces behind.
            Aim(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg,
                (forward * 0.78f) - (up * 0.62f) - (right * 0.10f), push);
            Aim(animator, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
                (-forward * 0.12f) - (up * 0.99f) - (right * 0.04f), push);
            Aim(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg,
                (-forward * 0.48f) - (up * 0.87f) + (right * 0.12f), push);
            Aim(animator, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
                (-forward * 0.78f) - (up * 0.62f) + (right * 0.06f), push);

            // The opposite arm swings back and out to balance the drive.
            Aim(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm,
                (-forward * 0.48f) - (up * 0.72f) + (right * 0.40f), push * 0.75f);
            Aim(animator, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                (-forward * 0.20f) - (up * 0.78f) + (right * 0.35f), push * 0.6f);

            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] != null)
                {
                    bodyWritten[i] = body[i].localRotation;
                }
            }

            bodyPosed = true;
        }

        private static void Aim(Animator animator, HumanBodyBones bone, HumanBodyBones child, Vector3 direction, float weight)
        {
            Transform from = animator.GetBoneTransform(bone);
            Transform to = animator.GetBoneTransform(child);
            if (from == null || to == null)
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

        // Shorten the visual lunge when a wall is directly in front of the paladin.
        private float ClearLunge()
        {
            const float wanted = 0.7f;
            Vector3 forward = player.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                return wanted;
            }

            int mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");
            RaycastHit hit;
            if (Physics.SphereCast(player.transform.position + (Vector3.up * 1.1f), 0.25f, forward.normalized, out hit, wanted + 0.25f, mask, QueryTriggerInteraction.Ignore))
            {
                return Mathf.Clamp(hit.distance - 0.25f, 0f, wanted);
            }

            return wanted;
        }

        // Two-bone IK: puts the hand at the target by turning the upper arm and forearm, keeping the elbow on the side it already bends toward.
        private static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 bodyCenter)
        {
            Vector3 a = upper.position;
            Vector3 b = lower.position;
            Vector3 c = hand.position;
            float lab = Vector3.Distance(a, b);
            float lbc = Vector3.Distance(b, c);
            if (lab < 0.001f || lbc < 0.001f)
            {
                return;
            }

            Vector3 toTarget = target - a;
            float lat = Mathf.Clamp(toTarget.magnitude, 0.01f, (lab + lbc) * 0.999f);
            if (toTarget.sqrMagnitude < 0.000001f)
            {
                return;
            }

            Vector3 dir = toTarget.normalized;

            // Bend direction: the current elbow offset from the shoulder-hand line, or outward from the body if the arm is straight.
            Vector3 line = c - a;
            Vector3 bend = (b - a) - Vector3.Project(b - a, line.sqrMagnitude > 0.000001f ? line.normalized : dir);
            if (bend.sqrMagnitude < 0.00001f)
            {
                bend = (b - bodyCenter) - Vector3.Project(b - bodyCenter, dir);
            }

            if (bend.sqrMagnitude < 0.00001f)
            {
                bend = Vector3.Cross(dir, Vector3.up);
            }

            bend.Normalize();
            bend = (bend - Vector3.Project(bend, dir)).normalized;

            float along = ((lab * lab) - (lbc * lbc) + (lat * lat)) / (2f * lat);
            float height = Mathf.Sqrt(Mathf.Max(0f, (lab * lab) - (along * along)));
            Vector3 elbow = a + (dir * along) + (bend * height);

            upper.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, target - lower.position) * lower.rotation;
        }

        private void OnDisable()
        {
            Restore();
        }

        // If a posed bone still has the rotation this code wrote, the animator has not replaced it, so put back the rotation captured before that write.
        private void Restore()
        {
            RestoreArms();
            if (!bodyPosed)
            {
                return;
            }

            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] != null && SameRotation(body[i].localRotation, bodyWritten[i]))
                {
                    body[i].localRotation = bodyBase[i];
                }
            }

            Transform hips = body[0];
            if (hips != null && (hips.localPosition - hipsWritten).sqrMagnitude < 0.0000001f)
            {
                hips.localPosition = hipsBase;
            }

            bodyPosed = false;
        }

        private void RestoreArms()
        {
            if (!posed)
            {
                return;
            }

            if (upper != null && SameRotation(upper.localRotation, upperWritten))
            {
                upper.localRotation = upperBase;
            }

            if (lower != null && SameRotation(lower.localRotation, lowerWritten))
            {
                lower.localRotation = lowerBase;
            }

            posed = false;
        }

        private static bool SameRotation(Quaternion x, Quaternion y)
        {
            return Mathf.Abs(Quaternion.Dot(x, y)) > 0.99999f;
        }
    }
}
