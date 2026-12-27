using System.Reflection;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Makes Tiny Bones and Big Bones walk right up to what they are fighting. The skeleton sword's reach is meant
    /// for a full size body, so at half size it stopped short and swung over low targets.
    /// </summary>
    internal sealed class TinyReach : MonoBehaviour
    {
        // The game stops a running creature 1 m from its goal, so the stand-off cannot be tighter than this.
        private const float Closest = 1.15f;
        private const float BlockedAfter = 1.5f;
        private const float BlockedSlack = 1f;

        private float scale = 0.5f;
        private float gap = 0.2f;
        private Humanoid human;
        private MonsterAI ai;
        private ItemDrop.ItemData sword;
        private Character last;
        private float blocked;

        internal static void Attach(GameObject go)
        {
            if (go != null && go.GetComponent<TinyReach>() == null)
            {
                go.AddComponent<TinyReach>();
            }
        }

        // Big Bones keeps the reach of its own swing and only gets the closer stand-off.
        internal static void AttachBig(GameObject go)
        {
            if (go != null && go.GetComponent<TinyReach>() == null)
            {
                TinyReach reach = go.AddComponent<TinyReach>();
                reach.scale = 1f;
                reach.gap = 0.3f;
            }
        }

        private void Awake()
        {
            human = GetComponent<Humanoid>();
            ai = GetComponent<MonsterAI>();
        }

        private void Update()
        {
            if (human == null || ai == null)
            {
                return;
            }

            // Stay on the target between swings instead of circling or wandering off.
            ai.m_circleTargetInterval = 0f;
            ai.m_circulateWhileCharging = false;

            ItemDrop.ItemData held = human.RightItem;
            if (held == null || held.m_shared == null || held.m_shared.m_attack == null)
            {
                return;
            }

            if (held != sword)
            {
                Tune(held);
                sword = held;
            }

            Character target = ai.GetTargetCreature();
            if (target == null)
            {
                last = null;
                blocked = 0f;
                held.m_shared.m_aiAttackRange = Closest;
                return;
            }

            float stand = Mathf.Max(Closest, Width(human) + Width(target) + gap);
            float distance = Vector3.Distance(transform.position, target.transform.position);
            if (target != last || distance > stand + 2f)
            {
                last = target;
                blocked = 0f;
            }
            else if (distance >= stand && human.GetVelocity().magnitude < 0.3f)
            {
                blocked += Time.deltaTime;
            }

            // A wide body can stop it short of the goal. Let it swing from where it got to.
            if (blocked > BlockedAfter)
            {
                stand += BlockedSlack;
            }

            // The game measures this from the edge it estimates for the target, so take that edge back out.
            held.m_shared.m_aiAttackRange = stand - target.GetRadius();
        }

        // This item gets its own copy of the sword data, so wild skeletons keep theirs.
        private void Tune(ItemDrop.ItemData item)
        {
            MethodInfo copy = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
            ItemDrop.ItemData.SharedData shared = (ItemDrop.ItemData.SharedData)copy.Invoke(item.m_shared, null);
            Attack attack = item.m_shared.m_attack.Clone();
            if (string.IsNullOrEmpty(attack.m_attackOriginJoint))
            {
                // The ray starts at a fixed height that does not shrink with the body.
                attack.m_attackHeight *= scale;
                attack.m_attackHeightChar1 *= scale;
                attack.m_attackHeightChar2 *= scale;
                attack.m_attackOffset *= scale;
            }

            shared.m_attack = attack;
            shared.m_aiAttackRange = Closest;
            // A negative minimum keeps it closing in while the target is already in range.
            shared.m_aiAttackRangeMin = -1f;
            item.m_shared = shared;
        }

        private static float Width(Character character)
        {
            CapsuleCollider body = character.GetComponent<CapsuleCollider>();
            if (body == null)
            {
                return 0.5f;
            }

            Vector3 size = character.transform.lossyScale;
            return body.radius * Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.z));
        }
    }
}
