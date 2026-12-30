using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Pushes an enemy hit by Paladin Shield Bash a short distance away, on the client that owns the enemy.
    /// The displacement still applies while the bash keeps the enemy stunned.
    /// </summary>
    internal sealed class ShieldBashKnockback : MonoBehaviour
    {
        private const string Rpc = "VC_ShieldBashKnockback";
        private const float Distance = 0.8f;
        private const float Seconds = 0.22f;
        private static ZRoutedRpc listening;

        private Character foe;
        private Rigidbody body;
        private Vector3 direction;
        private float distance;
        private float age;
        private float moved;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, Vector3, float>(Rpc, OnKnockback);
        }

        internal static void Send(Player player, Character target)
        {
            Send(player, target, Distance);
        }

        internal static void Send(Player player, Character target, float customDistance)
        {
            if (player == null || target == null || target.IsDead() || State.GameRefs.IsTrainingDummy(target))
            {
                return;
            }

            Vector3 away = target.transform.position - player.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
            {
                away = player.transform.forward;
                away.y = 0f;
            }

            if (away.sqrMagnitude < 0.0001f)
            {
                return;
            }

            away.Normalize();
            ZNetView view = State.GameRefs.View(target);
            if (view == null || !view.IsValid())
            {
                return;
            }

            float dist = customDistance > 0.1f ? customDistance : Distance;
            if (view.IsOwner())
            {
                Begin(target, away, dist);
                return;
            }

            Register();
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(view.GetZDO().GetOwner(), Rpc, target.GetZDOID(), away, dist);
            }
        }

        private static void OnKnockback(long sender, ZDOID id, Vector3 away, float dist)
        {
            if (ZNetScene.instance == null)
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Character target = go != null ? go.GetComponent<Character>() : null;
            if (target != null)
            {
                away.y = 0f;
                if (away.sqrMagnitude > 0.0001f)
                {
                    Begin(target, away.normalized, dist);
                }
            }
        }

        private static void Begin(Character target, Vector3 away, float dist)
        {
            ZNetView view = State.GameRefs.View(target);
            if (target.IsDead() || view == null || !view.IsValid() || !view.IsOwner() || target.IsAttached())
            {
                return;
            }

            Rigidbody rb = target.GetComponent<Rigidbody>();
            if (rb == null || rb.isKinematic)
            {
                return;
            }

            ShieldBashKnockback push = target.GetComponent<ShieldBashKnockback>();
            if (push == null)
            {
                push = target.gameObject.AddComponent<ShieldBashKnockback>();
            }

            push.foe = target;
            push.body = rb;
            push.direction = away;
            push.distance = target.IsBoss() || SkillCast.Boss(target) ? dist * 0.35f : dist;
            push.age = 0f;
            push.moved = 0f;
        }

        private void FixedUpdate()
        {
            ZNetView view = State.GameRefs.View(foe);
            if (foe == null || foe.IsDead() || body == null || body.isKinematic || view == null || !view.IsValid() || !view.IsOwner())
            {
                Destroy(this);
                return;
            }

            age += Time.fixedDeltaTime;
            float t = Mathf.Clamp01(age / Seconds);
            float progress = 1f - ((1f - t) * (1f - t));
            float step = (distance * progress) - moved;

            if (step > 0f)
            {
                Vector3 position = body.position;
                float height = Mathf.Max(0.5f, foe.GetHeight());
                float radius = Mathf.Clamp(foe.GetRadius() * 0.75f, 0.15f, 1.2f);
                Vector3 origin = position + (Vector3.up * Mathf.Max(radius + 0.25f, height * 0.5f));
                int mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");
                RaycastHit hit;
                bool blocked = Physics.SphereCast(origin, radius, direction, out hit, step + 0.05f, mask, QueryTriggerInteraction.Ignore);
                if (blocked)
                {
                    step = Mathf.Clamp(hit.distance - 0.05f, 0f, step);
                }

                Vector3 next = position + (direction * step);
                body.position = next;
                foe.transform.position = next;
                moved += step;

                if (blocked)
                {
                    Destroy(this);
                    return;
                }
            }

            if (t >= 1f)
            {
                Destroy(this);
            }
        }
    }
}
