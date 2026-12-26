using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// While a Warder is being cast, the pack is seen running in and arrives as the cast ends.
    /// The runners are pictures only: they have no body to hit, no AI, and no network record. The real wolves appear where they stop.
    /// </summary>
    public static class PackArrival
    {
        private const string RunRpc = "VC_WolfRun";
        private const string StopRpc = "VC_WolfStop";

        // Metres a second, so a 10 second cast starts 35 m out and a 5 second cast 17.5 m out.
        private const float Speed = 3.5f;

        private static readonly Dictionary<long, List<GameObject>> packs = new Dictionary<long, List<GameObject>>();
        private static readonly HashSet<long> calling = new HashSet<long>();

        /// <summary>Registers the start and stop messages.</summary>
        public static void Register()
        {
            ZRoutedRpc.instance.Register<long, int, float>(RunRpc, OnRun);
            ZRoutedRpc.instance.Register<long>(StopRpc, OnStop);
        }

        /// <summary>Shows everyone this caster's wolves setting out.</summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        /// <param name="count">How many wolves are coming.</param>
        /// <param name="seconds">The cast time.</param>
        public static void Start(long ownerId, int count, float seconds)
        {
            if (ZRoutedRpc.instance == null)
            {
                return;
            }

            calling.Add(ownerId);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, RunRpc, ownerId, count, seconds);
        }

        /// <summary>Removes the runners when the cast finishes or is broken.</summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        public static void Stop(long ownerId)
        {
            if (calling.Remove(ownerId) && ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, StopRpc, ownerId);
            }
        }

        private static void OnStop(long sender, long ownerId)
        {
            List<GameObject> runners;
            if (!packs.TryGetValue(ownerId, out runners))
            {
                return;
            }

            packs.Remove(ownerId);
            for (int i = 0; i < runners.Count; i++)
            {
                if (runners[i] != null)
                {
                    Object.Destroy(runners[i]);
                }
            }
        }

        private static void OnRun(long sender, long ownerId, int count, float seconds)
        {
            OnStop(sender, ownerId);
            Player owner = null;
            List<Player> players = Player.GetAllPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != null && players[i].GetPlayerID() == ownerId)
                {
                    owner = players[i];
                }
            }

            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Wolf") : null;
            if (owner == null || prefab == null || seconds <= 0f)
            {
                return;
            }

            List<GameObject> runners = new List<GameObject>();
            packs[ownerId] = runners;
            runners.Add(WolfCall.Start(owner));
            count = Mathf.Clamp(count, 1, 5);
            for (int i = 0; i < count; i++)
            {
                // Built under an inactive holder, so no creature script ever wakes before it is stripped.
                GameObject hold = new GameObject("vc-wolf-hold");
                hold.SetActive(false);
                GameObject wolf = Object.Instantiate(prefab, hold.transform);
                wolf.name = "vc-wolf-runner";
                ShapeBody.Strip(wolf);
                float bearing = (i - ((count - 1) * 0.5f)) * 18f;
                Vector3 ahead = Quaternion.Euler(0f, bearing, 0f) * owner.transform.forward;
                Vector3 from = owner.transform.position + (ahead * (Speed * seconds));
                from.y = Ground(from, owner.transform.position.y);
                wolf.transform.SetParent(null, false);
                wolf.transform.position = from;
                Object.DestroyImmediate(hold);
                wolf.AddComponent<Runner>().Set(owner, i, from, seconds);
                runners.Add(wolf);
            }
        }

        private static float Ground(Vector3 at, float near)
        {
            RaycastHit hit;
            int mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");
            Vector3 top = new Vector3(at.x, near + 20f, at.z);
            return Physics.Raycast(top, Vector3.down, out hit, 60f, mask) ? hit.point.y : near;
        }

        private sealed class Runner : MonoBehaviour
        {
            private Player owner;
            private int index;
            private Vector3 from;
            private float seconds;
            private float age;
            private Animator[] animators;

            public void Set(Player caster, int slot, Vector3 start, float time)
            {
                owner = caster;
                index = slot;
                from = start;
                seconds = time;
                animators = GetComponentsInChildren<Animator>(true);
            }

            private void Update()
            {
                age += Time.deltaTime;
                // The extra seconds only matter if the caster's stop message is lost.
                if (owner == null || owner.IsDead() || age > seconds + 1.5f)
                {
                    Destroy(gameObject);
                    return;
                }

                // The same spots the real wolves are spawned on.
                Vector3 to = owner.transform.position + (index == 0 ? owner.transform.forward * 2f : Quaternion.Euler(0f, index * 72f, 0f) * (owner.transform.forward * 2.2f));
                float along = Mathf.Clamp01(age / seconds);
                Vector3 next = Vector3.Lerp(from, to, along);
                next.y = Ground(next, next.y);
                Vector3 way = to - next;
                if (along >= 1f)
                {
                    way = owner.transform.forward;
                }

                way.y = 0f;
                if (way.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.LookRotation(way);
                }

                transform.position = next;
                float pace = along < 1f ? Vector3.Distance(from, to) / seconds : 0f;
                for (int i = 0; i < animators.Length; i++)
                {
                    Animator anim = animators[i];
                    if (anim == null || anim.runtimeAnimatorController == null)
                    {
                        continue;
                    }

                    anim.applyRootMotion = false;
                    foreach (AnimatorControllerParameter parameter in anim.parameters)
                    {
                        if (parameter.name == "forward_speed")
                        {
                            anim.SetFloat(parameter.nameHash, pace);
                        }
                        else if (parameter.name == "onGround")
                        {
                            anim.SetBool(parameter.nameHash, true);
                        }
                    }
                }
            }
        }
    }
}
