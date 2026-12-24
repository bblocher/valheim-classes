using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Swings the equipped shield forward and back for paladin Shield Bash, in place of the weapon swing.
    /// The left arm pushes out and the shield turns face-first toward the target, then both return.
    /// </summary>
    public class ShieldBashSwing : MonoBehaviour
    {
        private const float Seconds = 0.45f;

        private Player player;
        private Transform arm;
        private Transform shield;
        private float elapsed;
        private Quaternion armBefore;
        private Quaternion shieldBefore;
        private bool armMoved;
        private bool shieldMoved;

        /// <summary>
        /// Starts a shield swing on the player, restarting one that is already running.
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

            float t = elapsed / Seconds;
            float push = Mathf.Sin(t * Mathf.PI);
            VisEquipment vis = player.GetComponent<VisEquipment>();
            shield = vis != null && vis.m_leftHand != null && vis.m_leftHand.childCount > 0 ? vis.m_leftHand.GetChild(0) : null;
            Animator animator = player.GetComponentInChildren<Animator>();
            arm = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null;

            if (arm != null)
            {
                armBefore = arm.rotation;
                armMoved = true;
                Vector3 side = Vector3.Cross(Vector3.up, player.transform.forward);
                arm.rotation = Quaternion.AngleAxis(-55f * push, side) * arm.rotation;
            }

            if (shield != null)
            {
                shieldBefore = shield.rotation;
                shieldMoved = true;
                shield.rotation = Quaternion.AngleAxis(25f * push, player.transform.right) * shield.rotation;
            }
        }

        private void OnDisable()
        {
            Restore();
        }

        private void Restore()
        {
            if (armMoved && arm != null)
            {
                arm.rotation = armBefore;
            }

            if (shieldMoved && shield != null)
            {
                shield.rotation = shieldBefore;
            }

            armMoved = false;
            shieldMoved = false;
        }
    }
}
