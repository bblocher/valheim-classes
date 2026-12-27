using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>Marks a dying creature that will be reanimated, so one death never raises two.</summary>
    internal sealed class DyingForRaise : MonoBehaviour
    {
    }

    /// <summary>
    /// The short beat between a death and its reanimation. It lives on its own object, on the machine that ran
    /// the death, because the dead body is removed at once.
    /// </summary>
    internal sealed class PendingRaise : MonoBehaviour
    {
        private const float Beat = 1.5f;
        private float age;
        internal long CasterId;
        internal GameObject Prefab;
        internal Vector3 At;
        internal Quaternion Facing;
        internal int Level;
        internal float Health;
        internal float MaxHealth;
        internal float DamageScale;
        internal string Name;

        private void Update()
        {
            age += Time.deltaTime;
            if (age < Beat)
            {
                return;
            }

            if (ZNetScene.instance != null)
            {
                Possession.Spawn(this);
            }

            Destroy(gameObject);
        }
    }

    /// <summary>Shared by Possession, Grim Possesion, and Convert Undead: die, drop loot, then come back.</summary>
    internal static class Reanimation
    {
        /// <summary>Records what to bring back while the dying creature can still be read.</summary>
        /// <param name="dead">The creature that is dying.</param>
        /// <param name="owner">The necromancer it will serve.</param>
        /// <param name="health">Health the reanimated creature starts with.</param>
        /// <param name="maxHealth">Max health of the reanimated creature.</param>
        /// <param name="name">Name tag for it, or null for none.</param>
        internal static void Queue(Character dead, Player owner, float health, float maxHealth, string name)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(Utils.GetPrefabName(dead.gameObject));
            if (prefab == null)
            {
                return;
            }

            dead.gameObject.AddComponent<DyingForRaise>();
            PendingRaise raise = new GameObject("vc-raise").AddComponent<PendingRaise>();
            raise.CasterId = owner.GetPlayerID();
            raise.Prefab = prefab;
            raise.At = dead.transform.position;
            raise.Facing = dead.transform.rotation;
            raise.Level = dead.GetLevel();
            raise.Health = health;
            raise.MaxHealth = maxHealth;
            raise.DamageScale = NecroFormula.DamageScale(owner);
            raise.Name = name;
        }

        /// <summary>
        /// A ragdoll normally holds the loot until it fades. For a creature about to be reanimated the loot
        /// drops at the moment of death instead, so it is on the ground before the creature gets back up.
        /// </summary>
        [HarmonyPatch(typeof(Ragdoll), nameof(Ragdoll.Setup))]
        private static class LootBeforeRising
        {
            private static void Prefix(Ragdoll __instance, CharacterDrop characterDrop)
            {
                if (characterDrop != null && characterDrop.GetComponent<DyingForRaise>() != null)
                {
                    __instance.m_dropItems = false;
                }
            }
        }
    }
}
