using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // When the bite of a death roll kills, the body goes round in the crocodile's jaws. Whoever runs the prey sees it
    // die, and tells every client which crocodile has which ragdoll, so each can carry its own picture of it.
    internal static class CrocCatch
    {
        private const string CatchRpc = "VC_CrocCatch";

        // How long after the killing bite the ragdoll may still appear.
        private const float Fresh = 5f;

        private struct Kill
        {
            public ZDOID Croc;
            public float Time;
        }

        private static readonly Dictionary<Character, Kill> kills = new Dictionary<Character, Kill>();

        internal static void Register()
        {
            kills.Clear();
            ZRoutedRpc.instance.Register<ZDOID, ZDOID>(CatchRpc, OnCatch);
        }

        private static void OnCatch(long sender, ZDOID croc, ZDOID prey)
        {
            if (ZNetScene.instance == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return;
            }

            new GameObject("vc-croc-catch").AddComponent<CrocGrip>().Set(croc, prey);
        }

        // Notes a creature whose health a crocodile's third bite has just emptied.
        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class LethalBitePatch
        {
            private static void Postfix(Character __instance, HitData hit)
            {
                if (__instance == null || __instance is Player || hit == null || ZDOMan.instance == null || hit.m_attacker.IsNone() || __instance.GetHealth() > 0f)
                {
                    return;
                }

                ZDO croc = ZDOMan.instance.GetZDO(hit.m_attacker);
                if (croc == null || croc.GetString(BeastForm.Key, string.Empty) != BeastForm.Crocodile)
                {
                    return;
                }

                int bites = croc.GetInt(CrocBody.BitesKey, 0);
                if (bites > 0 && bites % 3 == 0)
                {
                    kills[__instance] = new Kill { Croc = hit.m_attacker, Time = Time.time };
                }
            }
        }

        // The game hands every new ragdoll to the creature it came from. A creature that leaves none never gets here.
        // Humanoids have their own version of the hand-over, so both are watched.
        [HarmonyPatch(typeof(Character), "OnRagdollCreated")]
        private static class RagdollPatch
        {
            private static void Postfix(Character __instance, Ragdoll __0)
            {
                Caught(__instance, __0);
            }
        }

        [HarmonyPatch(typeof(Humanoid), "OnRagdollCreated")]
        private static class HumanoidRagdollPatch
        {
            private static void Postfix(Humanoid __instance, Ragdoll __0)
            {
                Caught(__instance, __0);
            }
        }

        private static void Caught(Character prey, Ragdoll ragdoll)
        {
            Kill kill;
            if (prey == null || !kills.TryGetValue(prey, out kill))
            {
                return;
            }

            kills.Remove(prey);
            ZNetView view = ragdoll != null ? ragdoll.GetComponent<ZNetView>() : null;
            if (view != null && view.IsValid() && ZRoutedRpc.instance != null && Time.time - kill.Time < Fresh)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, CatchRpc, kill.Croc, view.GetZDO().m_uid);
            }
        }
    }

    // Holds one ragdoll between one crocodile's jaws until its roll is over.
    internal sealed class CrocGrip : MonoBehaviour
    {
        private ZDOID crocId;
        private ZDOID preyId;
        private CrocBody croc;
        private GameObject prey;
        private Rigidbody[] bodies;
        private bool[] wasKinematic;
        private Vector3 held;
        private Quaternion turnedLast;
        private float waited;

        /// <summary>Names the crocodile and the ragdoll. Either may take a moment to reach this client.</summary>
        /// <param name="catcher">The crocodile.</param>
        /// <param name="caught">The ragdoll.</param>
        public void Set(ZDOID catcher, ZDOID caught)
        {
            crocId = catcher;
            preyId = caught;
        }

        private void Update()
        {
            if (bodies != null)
            {
                return;
            }

            waited += Time.deltaTime;
            if (waited > 1.5f || ZNetScene.instance == null)
            {
                Destroy(gameObject);
                return;
            }

            GameObject catcher = ZNetScene.instance.FindInstance(crocId);
            GameObject caught = ZNetScene.instance.FindInstance(preyId);
            if (catcher == null || caught == null)
            {
                return;
            }

            CrocBody body = catcher.GetComponent<CrocBody>();
            Rigidbody[] parts = caught.GetComponentsInChildren<Rigidbody>();
            if (body == null || parts.Length == 0 || !body.Seize())
            {
                Destroy(gameObject);
                return;
            }

            croc = body;
            prey = caught;
            Take(parts);
        }

        // The heaviest middle of the body is clamped; the rest stays loose and flops about it.
        private void Take(Rigidbody[] parts)
        {
            Vector3 middle = Vector3.zero;
            float mass = 0f;
            for (int i = 0; i < parts.Length; i++)
            {
                middle += parts[i].worldCenterOfMass * parts[i].mass;
                mass += parts[i].mass;
            }

            middle /= Mathf.Max(0.001f, mass);
            int core = 0;
            for (int i = 1; i < parts.Length; i++)
            {
                if ((parts[i].worldCenterOfMass - middle).sqrMagnitude < (parts[core].worldCenterOfMass - middle).sqrMagnitude)
                {
                    core = i;
                }
            }

            bodies = parts;
            wasKinematic = new bool[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                wasKinematic[i] = parts[i].isKinematic;
                // Nothing held should shove the crocodile or snag on the ground while it spins.
                parts[i].detectCollisions = false;
            }

            parts[core].isKinematic = true;
            held = parts[core].worldCenterOfMass;
            croc.Mouth(out turnedLast);
        }

        private void FixedUpdate()
        {
            if (bodies == null)
            {
                return;
            }

            if (croc == null || !croc.Holding || prey == null)
            {
                Destroy(gameObject);
                return;
            }

            // Carry every part by the same move and turn as the jaws, so no joint is stretched.
            Quaternion turned;
            Vector3 mouth = croc.Mouth(out turned);
            Quaternion turn = turned * Quaternion.Inverse(turnedLast);
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody part = bodies[i];
                if (part == null)
                {
                    continue;
                }

                part.position = mouth + (turn * (part.position - held));
                part.rotation = turn * part.rotation;
                if (!part.isKinematic)
                {
                    part.linearVelocity *= 0.5f;
                    part.angularVelocity *= 0.5f;
                }
            }

            held = mouth;
            turnedLast = turned;
        }

        // Lets go with ordinary physics and a small toss.
        private void OnDestroy()
        {
            if (bodies == null || prey == null)
            {
                return;
            }

            Vector3 toss = (croc != null ? croc.transform.forward * 1.5f : Vector3.zero) + Vector3.up;
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody part = bodies[i];
                if (part == null)
                {
                    continue;
                }

                part.isKinematic = wasKinematic[i];
                part.detectCollisions = true;
                part.maxDepenetrationVelocity = 3f;
                if (!part.isKinematic)
                {
                    part.linearVelocity = toss;
                    part.angularVelocity = Vector3.zero;
                }
            }
        }
    }
}
