using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Pushes the shield hand forward and back for paladin Shield Bash, in place of the weapon swing.
    /// The left hand moves straight forward from the blocking stance, and the shield keeps its blocking angle.
    /// </summary>
    public class ShieldBashSwing : MonoBehaviour
    {
        private const float Seconds = 0.45f;
        private const float PushDistance = 0.55f;

        private Player player;
        private Transform hand;
        private float elapsed;
        private Vector3 handBefore;
        private bool handMoved;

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

            VisEquipment vis = player.GetComponent<VisEquipment>();
            Transform next = vis != null ? vis.m_leftHand : null;
            if (next == null)
            {
                Animator animator = player.GetComponentInChildren<Animator>();
                next = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
            }

            if (next == null)
            {
                return;
            }

            hand = next;
            handBefore = hand.localPosition;
            handMoved = true;

            float t = elapsed / Seconds;
            float push = Mathf.Sin(t * Mathf.PI);
            hand.position += player.transform.forward * (PushDistance * push);
        }

        private void OnDisable()
        {
            Restore();
        }

        private void Restore()
        {
            if (handMoved && hand != null)
            {
                hand.localPosition = handBefore;
            }

            handMoved = false;
        }
    }
}
