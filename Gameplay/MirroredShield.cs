using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Exact mirror of the left-hand shield attachment, and a mirrored right-arm block.
    /// VisEquipment creates this on every client; Humanoid.IsBlocking reads the synchronized block state.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    internal sealed class MirroredShield : MonoBehaviour
    {
        private VisEquipment vis;
        private Player player;
        private GameObject wrapper;
        private Transform[] left;
        private Transform[] right;
        private Transform[] bones;
        private Quaternion[] saved;
        private Quaternion[] applied;
        private bool captured;
        private float weight;
        private int leftHash;
        private bool leftIsShield;
        private float spread;
        private Transform leftAttach;
        private Transform rightAttach;
        private Vector3 savedLeftAttach;
        private Vector3 savedRightAttach;
        private Vector3 appliedLeftAttach;
        private Vector3 appliedRightAttach;

        private const float UpperArmSpread = 10f;
        private const float ForearmSpread = 6f;
        private const float HandSpread = 4f;
        private const float ShieldOutward = 0.05f;
        private const float ShieldPullBack = 0.11f;
        private const float BlockShieldAngle = 18f;
        private const float IdleSpread = 0.5f;

        internal void Setup(VisEquipment equipment, GameObject item)
        {
            vis = equipment;
            player = equipment.m_playerComponent != null ? equipment.m_playerComponent : equipment.GetComponentInParent<Player>();
            wrapper = item.transform.parent.gameObject;

            if (player == null)
            {
                return;
            }

            Animator anim = equipment.GetComponentInChildren<Animator>();
            if (anim == null)
            {
                anim = player.GetComponentInChildren<Animator>();
            }

            if (anim == null || !anim.isHuman)
            {
                return;
            }

            left = new Transform[]
            {
                anim.GetBoneTransform(HumanBodyBones.LeftShoulder),
                anim.GetBoneTransform(HumanBodyBones.LeftUpperArm),
                anim.GetBoneTransform(HumanBodyBones.LeftLowerArm),
                anim.GetBoneTransform(HumanBodyBones.LeftHand)
            };
            right = new Transform[]
            {
                anim.GetBoneTransform(HumanBodyBones.RightShoulder),
                anim.GetBoneTransform(HumanBodyBones.RightUpperArm),
                anim.GetBoneTransform(HumanBodyBones.RightLowerArm),
                anim.GetBoneTransform(HumanBodyBones.RightHand)
            };
            bones = new Transform[left.Length + right.Length];
            System.Array.Copy(left, 0, bones, 0, left.Length);
            System.Array.Copy(right, 0, bones, left.Length, right.Length);
            saved = new Quaternion[bones.Length];
            applied = new Quaternion[bones.Length];
        }

        internal static bool Attach(VisEquipment vis, GameObject item)
        {
            if (vis == null || item == null || vis.m_leftHand == null || vis.m_rightHand == null || item.transform.parent != vis.m_rightHand)
            {
                return false;
            }

            Player player = vis.m_playerComponent != null ? vis.m_playerComponent : vis.GetComponentInParent<Player>();
            Animator anim = vis.GetComponentInChildren<Animator>();
            if (anim == null && player != null)
            {
                anim = player.GetComponentInChildren<Animator>();
            }

            Transform leftHand = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftHand) : vis.m_leftHand.parent;
            Transform rightHand = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightHand) : vis.m_rightHand.parent;
            if (leftHand == null || rightHand == null || !vis.m_leftHand.IsChildOf(leftHand) || !vis.m_rightHand.IsChildOf(rightHand))
            {
                return false;
            }

            Matrix4x4 leftAttach = Relative(vis.m_leftHand, leftHand);
            Matrix4x4 rightAttach = Relative(vis.m_rightHand, rightHand);
            Matrix4x4 flip = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));
            Matrix4x4 map = rightAttach.inverse * flip * leftAttach;

            Transform t = item.transform;
            Vector3 position = t.localPosition;
            Quaternion rotation = t.localRotation;
            Vector3 scale = t.localScale;

            // Split the reflection into a rotation and a negative X scale.
            // The mirrored object's X axis is reversed, so use its Y and Z axes for a proper rotation.
            Vector3 y = map.MultiplyVector(Vector3.up);
            Vector3 z = map.MultiplyVector(Vector3.forward);
            Vector3 x = map.MultiplyVector(Vector3.right);
            Quaternion wrapperRotation = Quaternion.LookRotation(z, y);

            GameObject offset = new GameObject("vc_mirrored_right_shield");
            offset.layer = item.layer;
            offset.transform.SetParent(vis.m_rightHand, false);
            offset.transform.localPosition = map.GetColumn(3);
            offset.transform.localRotation = wrapperRotation;
            offset.transform.localScale = new Vector3(-x.magnitude, y.magnitude, z.magnitude);

            t.SetParent(offset.transform, false);
            t.localPosition = position;
            t.localRotation = rotation;
            t.localScale = scale;

            MirroredShield mirror = item.AddComponent<MirroredShield>();
            mirror.Setup(vis, item);
            return true;
        }

        private static Matrix4x4 Relative(Transform t, Transform ancestor)
        {
            Matrix4x4 result = Matrix4x4.identity;
            while (t != null && t != ancestor)
            {
                result = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * result;
                t = t.parent;
            }

            return result;
        }

        private void Update()
        {
            Restore();
        }

        private void LateUpdate()
        {
            Restore();
            if (player == null || vis == null || left == null || player.IsDead())
            {
                weight = 0f;
                spread = 0f;
                return;
            }

            if (ShieldBashSwing.IsPlaying(player) || ShieldingGongEffect.IsPlaying(player))
            {
                weight = 0f;
                spread = 0f;
                return;
            }

            bool dual = gameObject.activeInHierarchy && HasLeftShield();
            bool blocking = dual && player.IsBlocking();
            weight = Mathf.MoveTowards(weight, blocking ? 1f : 0f, Time.deltaTime / 0.12f);
            float desiredSpread = dual ? (blocking ? 1f : IdleSpread) : 0f;
            spread = Mathf.MoveTowards(spread, desiredSpread, Time.deltaTime / 0.12f);
            if (weight <= 0f && spread <= 0f)
            {
                return;
            }

            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null)
                {
                    saved[i] = bones[i].localRotation;
                }
            }

            leftAttach = vis.m_leftHand;
            rightAttach = vis.m_rightHand;
            if (leftAttach != null)
            {
                savedLeftAttach = leftAttach.localPosition;
            }

            if (rightAttach != null)
            {
                savedRightAttach = rightAttach.localPosition;
            }

            Vector3 normal = vis.transform.right.normalized;
            if (weight > 0f)
            {
                for (int i = 0; i < right.Length; i++)
                {
                    if (left[i] == null || right[i] == null)
                    {
                        continue;
                    }

                    // Reflect the left bone's Y and Z axes. Reconstructing the rotation reverses
                    // its X axis, matching the right arm's bone convention in the Player prefab.
                    Vector3 forward = Reflect(left[i].forward, normal);
                    Vector3 up = Reflect(left[i].up, normal);
                    Quaternion desired = Quaternion.LookRotation(forward, up);
                    right[i].rotation = Quaternion.Slerp(right[i].rotation, desired, weight);
                }
            }

            // Separate the arms and shields after mirroring, and when blocking angle them inward
            // and pull them back slightly so both shields wrap and cover more of the body.
            if (spread > 0f)
            {
                SpreadArm(left, -normal, leftAttach, spread, weight);
                SpreadArm(right, normal, rightAttach, spread, weight);
            }

            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null)
                {
                    applied[i] = bones[i].localRotation;
                }
            }

            if (leftAttach != null)
            {
                appliedLeftAttach = leftAttach.localPosition;
            }

            if (rightAttach != null)
            {
                appliedRightAttach = rightAttach.localPosition;
            }

            captured = true;
        }

        private void SpreadArm(Transform[] arm, Vector3 outward, Transform attach, float amount, float blockWeight)
        {
            TurnOutward(arm[1], arm[3], outward, UpperArmSpread * amount);
            TurnOutward(arm[2], arm[3], outward, ForearmSpread * amount);
            if (arm[3] != null)
            {
                Vector3 forward = vis.transform.forward;
                float totalAngle = (HandSpread * amount) + (BlockShieldAngle * blockWeight);
                Vector3 turned = (forward + (outward * Mathf.Tan(totalAngle * Mathf.Deg2Rad))).normalized;
                arm[3].rotation = Quaternion.FromToRotation(forward, turned) * arm[3].rotation;
            }

            if (attach != null)
            {
                float scale = Mathf.Abs(vis.transform.lossyScale.x);
                float s = scale > 0.001f ? scale : 1f;
                attach.position += outward * (ShieldOutward * amount * s);
                if (blockWeight > 0f)
                {
                    attach.position -= vis.transform.forward * (ShieldPullBack * blockWeight * s);
                }
            }
        }

        private static void TurnOutward(Transform bone, Transform end, Vector3 outward, float degrees)
        {
            if (bone == null || end == null || degrees <= 0f)
            {
                return;
            }

            Vector3 direction = end.position - bone.position;
            if (direction.sqrMagnitude < 0.000001f)
            {
                return;
            }

            direction.Normalize();
            Vector3 tangent = outward - (direction * Vector3.Dot(outward, direction));
            if (tangent.sqrMagnitude < 0.000001f)
            {
                return;
            }

            tangent.Normalize();
            float radians = degrees * Mathf.Deg2Rad;
            Vector3 desired = (direction * Mathf.Cos(radians)) + (tangent * Mathf.Sin(radians));
            bone.rotation = Quaternion.FromToRotation(direction, desired) * bone.rotation;
        }

        private static Vector3 Reflect(Vector3 v, Vector3 normal)
        {
            return v - (2f * Vector3.Dot(v, normal) * normal);
        }

        private bool HasLeftShield()
        {
            if (vis.m_leftHand == null || ObjectDB.instance == null)
            {
                return false;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return TurtleKing.DualShielding(player);
            }

            int hash = view.GetZDO().GetInt(ZDOVars.s_leftItem);
            if (hash != leftHash)
            {
                leftHash = hash;
                GameObject prefab = hash != 0 ? ObjectDB.instance.GetItemPrefab(hash) : null;
                ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                leftIsShield = drop != null && TurtleKing.IsShield(drop.m_itemData);
            }

            if (!leftIsShield)
            {
                return false;
            }

            for (int i = 0; i < vis.m_leftHand.childCount; i++)
            {
                if (vis.m_leftHand.GetChild(i).gameObject.activeInHierarchy)
                {
                    return true;
                }
            }

            return false;
        }

        private void Restore()
        {
            if (!captured)
            {
                return;
            }

            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null && Quaternion.Angle(bones[i].localRotation, applied[i]) < 0.01f)
                {
                    bones[i].localRotation = saved[i];
                }
            }

            if (leftAttach != null && (leftAttach.localPosition - appliedLeftAttach).sqrMagnitude < 0.00000001f)
            {
                leftAttach.localPosition = savedLeftAttach;
            }

            if (rightAttach != null && (rightAttach.localPosition - appliedRightAttach).sqrMagnitude < 0.00000001f)
            {
                rightAttach.localPosition = savedRightAttach;
            }

            captured = false;
        }

        private void OnDisable()
        {
            Restore();
            weight = 0f;
            spread = 0f;
        }

        private void OnDestroy()
        {
            Restore();
            if (wrapper != null)
            {
                Destroy(wrapper);
            }
        }
    }
}
