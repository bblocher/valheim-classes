using HarmonyLib;
using Jotunn.Entities;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Wizard's Empty Rune Stone and Rune of Revival. Both are held in the weapon slot.
    /// </summary>
    public static class RuneOfRevival
    {
        /// <summary>Catalog op of Inscribe Rune.</summary>
        public const string Op = "inscribe";

        /// <summary>Prefab name of the Empty Rune Stone.</summary>
        public const string EmptyPrefab = "vc_empty_rune";

        /// <summary>Prefab name of the Rune of Revival.</summary>
        public const string SealedPrefab = "vc_revival_rune";

        private const string SkillId = "wizard.40.inscribe";
        private static float lastPress = -10f;

        internal static void CreateItems()
        {
            Prepare(RevivalAid.CreateItem(EmptyPrefab, "Stone", "Empty Rune Stone", "A blank stone. A Wizard can etch it.",
                SkillId, ItemDrop.ItemData.ItemType.OneHandedWeapon, 2f, "Stone", "wizard"));
            Prepare(RevivalAid.CreateItem(SealedPrefab, "Stone", "Rune of Revival",
                "A sealed rune. Hold it and use it on a fallen ally. They stand at 45% health. The rune is destroyed.",
                SkillId, ItemDrop.ItemData.ItemType.OneHandedWeapon, 2f, null, null));
        }

        private static void Prepare(CustomItem custom)
        {
            if (custom == null)
            {
                return;
            }

            ItemDrop.ItemData.SharedData shared = custom.ItemDrop.m_itemData.m_shared;
            shared.m_animationState = ItemDrop.ItemData.AnimationState.Unarmed;
            shared.m_skillType = Skills.SkillType.Unarmed;
            shared.m_equipDuration = 0f;
            AddHeldModel(custom.ItemPrefab);
        }

        // The game only draws a held item that has a child named "attach", which a plain stone lacks.
        private static void AddHeldModel(GameObject prefab)
        {
            if (prefab == null || prefab.transform.Find("attach") != null)
            {
                return;
            }

            MeshFilter source = null;
            MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                if (filters[i].sharedMesh != null && filters[i].GetComponent<MeshRenderer>() != null)
                {
                    source = filters[i];
                    break;
                }
            }

            if (source == null)
            {
                return;
            }

            GameObject attach = new GameObject("attach");
            attach.transform.SetParent(prefab.transform, false);
            attach.SetActive(false);

            GameObject model = new GameObject("model");
            model.transform.SetParent(attach.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            model.AddComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;

            Bounds bounds = source.sharedMesh.bounds;
            float largest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            float scale = largest > 0.0001f ? 0.2f / largest : 1f;
            model.transform.localScale = Vector3.one * scale;
            model.transform.localPosition = -bounds.center * scale;
        }

        internal static ItemDrop.ItemData HeldEmpty(Player player)
        {
            ItemDrop.ItemData held = player != null ? player.GetCurrentWeapon() : null;
            return RevivalAid.Is(held, EmptyPrefab) ? held : null;
        }

        internal static bool CanInscribe(Player player)
        {
            if (HeldEmpty(player) != null)
            {
                return true;
            }

            EffectVisuals.Say(player, RevivalAid.Is(player.GetCurrentWeapon(), SealedPrefab) ? "That rune is already sealed." : "Equip an Empty Rune Stone.");
            return false;
        }

        internal static bool Finish(Player player, ItemDrop.ItemData blank)
        {
            if (blank == null || HeldEmpty(player) != blank)
            {
                return false;
            }

            bool made;
            ItemDrop.ItemData sealedRune = RevivalAid.Replace(player, blank, SealedPrefab, out made);
            if (!made)
            {
                return false;
            }

            // If the weapon slot refuses it, the rune stays in the inventory.
            if (sealedRune != null)
            {
                player.EquipItem(sealedRune);
            }

            EffectVisuals.Say(player, "The rune is sealed.");
            return true;
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
        private static class AttackPatch
        {
            [HarmonyPriority(Priority.Low)]
            private static bool Prefix(Humanoid __instance, bool secondaryAttack, ref bool __result, bool __runOriginal)
            {
                Player player = __instance as Player;
                if (player == null || player != Player.m_localPlayer)
                {
                    return true;
                }

                ItemDrop.ItemData held = player.GetCurrentWeapon();
                bool empty = RevivalAid.Is(held, EmptyPrefab);
                if (!empty && !RevivalAid.Is(held, SealedPrefab))
                {
                    return true;
                }

                __result = false;
                if (!__runOriginal || secondaryAttack || RevivalAid.Down(player) || FeignBody.Active(player))
                {
                    return false;
                }

                // The game repeats this call while the button is held. Act once per press.
                bool fresh = Time.time - lastPress > 0.25f;
                lastPress = Time.time;
                if (!fresh)
                {
                    return false;
                }

                __result = true;
                if (empty)
                {
                    EffectVisuals.Say(player, "The rune is blank.");
                }
                else
                {
                    RevivalAid.BeginUse(player, held, "Rune of Revival", true);
                }

                return false;
            }
        }
    }
}
