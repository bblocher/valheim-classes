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
        private const string PetRunRpc = "VC_PetRun";
        private const string StopRpc = "VC_WolfStop";
        private const string ArriveRpc = "VC_WolfArrive";

        // Metres a second, so a 10 second cast starts 35 m out and a 5 second cast 17.5 m out.
        private const float Speed = 3.5f;
        private const float CompanionSpeed = 4.5f;

        private static readonly Dictionary<long, List<GameObject>> packs = new Dictionary<long, List<GameObject>>();
        private static readonly HashSet<long> calling = new HashSet<long>();

        /// <summary>Registers the start, arrive, and stop messages.</summary>
        public static void Register()
        {
            ZRoutedRpc.instance.Register<ZPackage>(RunRpc, OnRun);
            ZRoutedRpc.instance.Register<ZPackage>(PetRunRpc, OnPetRun);
            ZRoutedRpc.instance.Register<long>(StopRpc, OnStop);
            ZRoutedRpc.instance.Register<long>(ArriveRpc, OnArrive);
        }

        /// <summary>Shows everyone a single summoned companion running in during a Ranger or Druid cast.</summary>
        /// <param name="ownerId">The caster's player id.</param>
        /// <param name="prefabName">The Valheim creature prefab name (e.g. Boar, Wolf, or Neck).</param>
        /// <param name="seconds">The cast time.</param>
        /// <param name="at">Where the call was made.</param>
        /// <param name="forward">Which way the caster faced when calling.</param>
        public static void StartCompanion(long ownerId, string prefabName, float seconds, Vector3 at, Vector3 forward)
        {
            if (ZRoutedRpc.instance == null || string.IsNullOrEmpty(prefabName))
            {
                return;
            }

            calling.Add(ownerId);
            ZPackage call = new ZPackage();
            call.Write(ownerId);
            call.Write(prefabName);
            call.Write(seconds);
            call.Write(at);
            call.Write(forward);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, PetRunRpc, call);
        }

        /// <summary>Shows everyone this caster's wolves setting out.</summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        /// <param name="count">How many wolves are coming.</param>
        /// <param name="seconds">The cast time.</param>
        /// <param name="at">Where the call was made.</param>
        /// <param name="forward">Which way the Beastlord faced when calling.</param>
        public static void Start(long ownerId, int count, float seconds, Vector3 at, Vector3 forward)
        {
            if (ZRoutedRpc.instance == null)
            {
                return;
            }

            calling.Add(ownerId);
            ZPackage call = new ZPackage();
            call.Write(ownerId);
            call.Write(count);
            call.Write(seconds);
            call.Write(at);
            call.Write(forward);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, RunRpc, call);
        }

        /// <summary>Lets the runners stand on their spots until the real wolves take their places.</summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        public static void Arrive(long ownerId)
        {
            if (calling.Remove(ownerId) && ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ArriveRpc, ownerId);
            }
        }

        private static void OnArrive(long sender, long ownerId)
        {
            List<GameObject> runners;
            if (!packs.TryGetValue(ownerId, out runners))
            {
                return;
            }

            packs.Remove(ownerId);
            for (int i = 0; i < runners.Count; i++)
            {
                if (runners[i] == null)
                {
                    continue;
                }

                Runner runner = runners[i].GetComponent<Runner>();
                if (runner != null)
                {
                    runner.Arrive();
                }
                else
                {
                    Object.Destroy(runners[i]);
                }
            }
        }

        /// <summary>Removes the runners when the cast is broken.</summary>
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

        private static void OnRun(long sender, ZPackage call)
        {
            long ownerId = call.ReadLong();
            int count = call.ReadInt();
            float seconds = call.ReadSingle();
            Vector3 at = call.ReadVector3();
            SummonSpot called = SummonSpot.At(at, call.ReadVector3());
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
                Vector3 spot;
                Quaternion facing;
                PetService.PackSpot(called, i, out spot, out facing);
                // Straight in toward the Beastlord, so it arrives already facing the way the real wolf will.
                Vector3 from = spot - (facing * Vector3.forward * (Speed * seconds));
                from.y = Ground(from, called.Position.y);
                wolf.transform.SetParent(null, false);
                wolf.transform.position = from;
                Object.DestroyImmediate(hold);
                wolf.transform.rotation = facing;
                wolf.AddComponent<Runner>().Set(owner, called, i, from, seconds);
                runners.Add(wolf);
            }
        }

        private static void OnPetRun(long sender, ZPackage call)
        {
            long ownerId = call.ReadLong();
            string prefabName = call.ReadString();
            float seconds = call.ReadSingle();
            Vector3 at = call.ReadVector3();
            SummonSpot called = SummonSpot.At(at, call.ReadVector3());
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

            GameObject prefab = ZNetScene.instance != null && !string.IsNullOrEmpty(prefabName) ? ZNetScene.instance.GetPrefab(prefabName) : null;
            if (owner == null || prefab == null || seconds <= 0f)
            {
                return;
            }

            List<GameObject> runners = new List<GameObject>();
            packs[ownerId] = runners;
            GameObject hold = new GameObject("vc-pet-hold");
            hold.SetActive(false);
            GameObject animal = Object.Instantiate(prefab, hold.transform);
            animal.name = "vc-pet-runner";
            ShapeBody.Strip(animal);
            Vector3 spot;
            Quaternion facing;
            PetService.PackSpot(called, 0, out spot, out facing);
            Vector3 from = spot - (facing * Vector3.forward * (CompanionSpeed * seconds));
            from.y = Ground(from, called.Position.y);
            animal.transform.SetParent(null, false);
            animal.transform.position = from;
            Object.DestroyImmediate(hold);
            animal.transform.rotation = facing;
            animal.AddComponent<Runner>().Set(owner, called, 0, from, seconds);
            runners.Add(animal);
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
            private SummonSpot called;
            private int index;
            private Vector3 from;
            private float seconds;
            private float age;
            private Animator[] animators;
            private HashSet<Character> before;
            private float waited = -1f;

            public void Arrive()
            {
                age = seconds;
                waited = 0f;
                Place();
            }

            private void LateUpdate()
            {
                // Gone on the same frame the real wolf stands here.
                if (owner != null && age >= seconds - 0.5f && PetService.Joined(owner.GetPlayerID(), transform.position, before))
                {
                    gameObject.SetActive(false);
                    Destroy(gameObject);
                }
            }

            public void Set(Player caster, SummonSpot spot, int slot, Vector3 start, float time)
            {
                owner = caster;
                called = spot;
                index = slot;
                from = start;
                seconds = time;
                before = PetService.StampedNow(owner.GetPlayerID());
                animators = GetComponentsInChildren<Animator>(true);
            }

            private void Update()
            {
                age += Time.deltaTime;
                if (waited >= 0f)
                {
                    waited += Time.deltaTime;
                }

                // The extra seconds only matter if the real wolf or the caster's message is lost.
                if (owner == null || owner.IsDead() || waited > 1.5f || age > seconds + 3f)
                {
                    Destroy(gameObject);
                    return;
                }

                Place();
            }

            private void Place()
            {
                if (owner == null)
                {
                    return;
                }

                // The same spots the real wolves are spawned on.
                Vector3 to;
                Quaternion facing;
                PetService.PackSpot(called, index, out to, out facing);
                float along = Mathf.Clamp01(age / seconds);
                Vector3 next = Vector3.Lerp(from, to, along);
                next.y = along >= 1f ? to.y : Ground(next, next.y);
                Vector3 way = to - next;
                way.y = 0f;
                transform.rotation = along < 1f && way.sqrMagnitude > 0.01f ? Quaternion.LookRotation(way) : facing;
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
