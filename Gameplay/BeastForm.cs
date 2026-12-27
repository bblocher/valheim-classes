using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Reshapes a Valheim creature into one of the Beastlord's own beasts. The form is written on the network record,
    /// so every client gives the same creature the same size, coat, speed, and reach.
    /// </summary>
    public sealed class BeastForm : MonoBehaviour
    {
        internal const string Key = "vc_form";
        internal const string Leopard = "leopard";
        internal const string Chimera = "chimera";
        internal const string Crocodile = "crocodile";
        internal const string DamageKey = "vc_damage";

        private const float ChimeraScale = 1.35f;
        private const float ChimeraReach = 1.3f;

        private readonly HashSet<ItemDrop.ItemData> tuned = new HashSet<ItemDrop.ItemData>();
        private string form = string.Empty;
        private float next;

        /// <summary>
        /// Stamps a form on a freshly spawned creature and applies it. Runs on the server.
        /// </summary>
        /// <param name="go">The creature.</param>
        /// <param name="form">The form name.</param>
        internal static void Set(GameObject go, string form)
        {
            ZNetView view = go.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.GetZDO() != null)
            {
                view.GetZDO().Set(Key, form);
            }

            Apply(go);
        }

        /// <summary>
        /// True when this creature is the Primal Behemoth. The form is read from the network record, so it is known on every client.
        /// </summary>
        /// <param name="go">The creature.</param>
        /// <returns>True for the Behemoth.</returns>
        internal static bool IsChimera(GameObject go)
        {
            ZNetView view = go != null ? go.GetComponent<ZNetView>() : null;
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo != null && zdo.GetString(Key, string.Empty) == Chimera;
        }

        /// <summary>
        /// Applies the form to creatures this client has not reshaped yet.
        /// </summary>
        internal static void Sweep()
        {
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && !(all[i] is Player))
                {
                    Apply(all[i].gameObject);
                }
            }
        }

        private static void Apply(GameObject go)
        {
            if (go.GetComponent<BeastForm>() != null || ZNetScene.instance == null)
            {
                return;
            }

            ZNetView view = go.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            string form = zdo != null ? zdo.GetString(Key, string.Empty) : string.Empty;
            if (form.Length == 0)
            {
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
            Character character = go.GetComponent<Character>();
            Character model = prefab != null ? prefab.GetComponent<Character>() : null;
            if (character == null || model == null)
            {
                return;
            }

            go.AddComponent<BeastForm>().form = form;
            if (form == Leopard)
            {
                // Longer and narrower than a wolf.
                go.transform.localScale = Vector3.Scale(prefab.transform.localScale, new Vector3(0.9f, 0.95f, 1.15f));
                Speed(character, model, 1.35f);
                Dress(go, prefab, form);
                // The wolf's own corpse would not look like this creature; the leopard leaves its own.
                character.m_deathEffects = new EffectList();
                return;
            }

            if (form == Crocodile)
            {
                SetUpCrocodile(go, prefab, character, model);
                return;
            }

            if (form != Chimera)
            {
                return;
            }

            go.transform.localScale = prefab.transform.localScale * ChimeraScale;
            Dress(go, prefab, form);
            go.AddComponent<BehemothLife>();
            // The bear's own corpse would not look like this creature, so it simply vanishes in the flash.
            character.m_deathEffects = new EffectList();
            Speed(character, model, 1.6f);
            character.m_staggerDamageFactor = 0f;
            MonsterAI ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.m_fleeIfLowHealth = 0f;
                ai.m_fleeIfNotAlerted = false;
                ai.m_fleeIfHurtWhenTargetCantBeReached = false;
                ai.m_afraidOfFire = false;
                ai.m_avoidFire = false;
            }
        }

        // A Neck underneath: it already walks, swims, and bites. Bigger, braver, and faster here.
        private static void SetUpCrocodile(GameObject go, GameObject prefab, Character character, Character model)
        {
            Speed(character, model, 1.4f);
            character.m_swimDepth = 0.55f;
            character.m_swimSpeed = 4f;
            character.m_swimAcceleration = 0.1f;
            character.m_deathEffects = new EffectList();
            GameObject wolf = ZNetScene.instance.GetPrefab("Wolf");
            Character tough = wolf != null ? wolf.GetComponent<Character>() : null;
            if (tough != null)
            {
                // No Neck weakness to fire or spirit.
                character.m_damageModifiers = tough.m_damageModifiers;
            }

            CapsuleCollider hull = go.GetComponent<CapsuleCollider>();
            if (hull != null)
            {
                hull.radius = 0.55f;
                hull.height = 1.2f;
                hull.center = new Vector3(0f, 0.6f, 0f);
            }

            MonsterAI ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.m_viewRange = 30f;
                ai.m_hearRange = 9999f;
                ai.m_alertRange = 20f;
                ai.m_fleeIfLowHealth = 0f;
                ai.m_fleeIfNotAlerted = false;
                ai.m_fleeIfHurtWhenTargetCantBeReached = false;
                ai.m_afraidOfFire = false;
                ai.m_avoidFire = false;
                ai.m_avoidWater = false;
                ai.m_idleSound = new EffectList();
            }

            try
            {
                CrocBody.Dress(go, prefab);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Valheim Classes could not dress a crocodile: " + e);
            }
        }

        private static void Speed(Character character, Character model, float factor)
        {
            character.m_speed = model.m_speed * factor;
            character.m_runSpeed = model.m_runSpeed * factor;
            character.m_turnSpeed = model.m_turnSpeed * factor;
            character.m_runTurnSpeed = model.m_runTurnSpeed * factor;
            character.m_acceleration = model.m_acceleration * factor;
        }

        // The creature's attacks arrive after it spawns, so keep watching for them.
        private void Update()
        {
            if (Time.time < next)
            {
                return;
            }

            next = Time.time + 0.25f;
            Humanoid human = GetComponent<Humanoid>();
            Inventory inventory = human != null ? human.GetInventory() : null;
            if (inventory == null)
            {
                return;
            }

            List<ItemDrop.ItemData> items = inventory.GetAllItems();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].m_shared != null && tuned.Add(items[i]))
                {
                    Tune(items[i]);
                }
            }
        }

        // Gives this one creature its own copy of the attack, so wild creatures of the same kind are untouched.
        private void Tune(ItemDrop.ItemData item)
        {
            ItemDrop.ItemData.SharedData shared = new ItemDrop.ItemData.SharedData();
            FieldInfo[] fields = typeof(ItemDrop.ItemData.SharedData).GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                fields[i].SetValue(shared, fields[i].GetValue(item.m_shared));
            }

            if (form == Leopard)
            {
                shared.m_aiAttackInterval *= 0.65f;
                item.m_shared = shared;
                return;
            }

            if (form == Crocodile)
            {
                // The long jaws reach well past a Neck's.
                shared.m_aiAttackRange = 2.2f;
                shared.m_aiAttackInterval = 2f;
                shared.m_attack = Jaws(shared.m_attack);
                item.m_shared = shared;
                return;
            }

            shared.m_aiAttackRange *= ChimeraReach;
            shared.m_attack = Reach(shared.m_attack);
            shared.m_secondaryAttack = Reach(shared.m_secondaryAttack);
            Empower(shared);
            item.m_shared = shared;
        }

        // A longer, wider swing for the bigger body. It starts at the bear's own height so small foes are still caught,
        // and it never stops on the ground: a wide swing that touches terrain first would otherwise hit nothing else.
        private static Attack Reach(Attack attack)
        {
            if (attack == null)
            {
                return null;
            }

            Attack copy = attack.Clone();
            copy.m_attackRange = attack.m_attackRange * ChimeraReach;
            copy.m_attackRayWidth = attack.m_attackRayWidth * ChimeraReach;
            copy.m_hitTerrain = false;
            copy.m_lowerDamagePerHit = false;
            return copy;
        }

        private static Attack Jaws(Attack attack)
        {
            if (attack == null)
            {
                return null;
            }

            Attack copy = attack.Clone();
            copy.m_attackRange = 2.4f;
            copy.m_attackHeight = 0.6f;
            copy.m_attackRayWidth = 0.55f;
            copy.m_hitTerrain = false;
            return copy;
        }

        // Every attack deals the five animals' damage together, in the same mix of damage types the bear had.
        private void Empower(ItemDrop.ItemData.SharedData shared)
        {
            ZNetView view = GetComponent<ZNetView>();
            float wanted = view != null && view.IsValid() && view.GetZDO() != null ? view.GetZDO().GetFloat(DamageKey, 0f) : 0f;
            HitData.DamageTypes damage = shared.m_damages;
            damage.m_chop = 0f;
            damage.m_pickaxe = 0f;
            float basis = damage.GetTotalDamage();
            if (wanted <= 0f || basis <= 0f)
            {
                return;
            }

            damage.Modify(wanted / basis);
            shared.m_damages = damage;
            shared.m_damagesPerLevel = new HitData.DamageTypes();
        }

        // A running picture of the snow leopard gets the same build and coat as the real one.
        internal static void DressRunner(GameObject go, GameObject prefab)
        {
            go.transform.localScale = Vector3.Scale(prefab.transform.localScale, new Vector3(0.9f, 0.95f, 1.15f));
            Dress(go, prefab, Leopard);
        }

        // Looks are only for machines that draw, and a failure here must never leave the beast half made.
        private static void Dress(GameObject go, GameObject prefab, string form)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return;
            }

            try
            {
                if (form == Leopard)
                {
                    LeopardBody.Dress(go, prefab);
                }
                else
                {
                    BeastBody.Chimera(go, prefab);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Valheim Classes could not dress a " + form + ": " + e);
            }
        }
    }


    /// <summary>
    /// Keeps the Primal Behemoth from crowding the Beastlord it follows. Valheim's own follow stops 3 m away,
    /// which leaves the large chimera standing on top of its owner, so it stops about 10 m away instead.
    /// </summary>
    [HarmonyPatch(typeof(BaseAI), "Follow")]
    internal static class BehemothFollowPatch
    {
        private const float StopDistance = 10f;

        /// <summary>
        /// Stops the Primal Behemoth once it is within its wider following distance.
        /// </summary>
        /// <param name="__instance">The creature deciding whether to walk closer.</param>
        /// <param name="go">The player or creature being followed.</param>
        /// <returns>False when the Behemoth is already far enough away and should stand still; otherwise true.</returns>
        public static bool Prefix(BaseAI __instance, GameObject go)
        {
            if (__instance == null || go == null || !(go.GetComponent<Player>() is Player))
            {
                return true;
            }

            if (!BeastForm.IsChimera(__instance.gameObject))
            {
                return true;
            }

            if (Vector3.Distance(go.transform.position, __instance.transform.position) < StopDistance)
            {
                __instance.StopMoving();
                return false;
            }

            return true;
        }
    }
}
