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

            ShieldBashSwing swing = player.GetComponent<ShieldBashSwing>();
            if (swing == null)
            {
                swing = player.gameObject.AddComponent<ShieldBashSwing>();
            }

            swing.Restore();
            swing.player = player;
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
            Vector3 target = hand.position + (player.transform.forward * (PushDistance * push));
            SolveArm(upper, lower, hand, target, player.transform.position);

            upperWritten = upper.localRotation;
            lowerWritten = lower.localRotation;
            posed = true;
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
