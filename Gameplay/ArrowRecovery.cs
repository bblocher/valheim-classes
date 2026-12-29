using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Ranger Arrow Recovery (level 24). Each arrow a bow fires that consumes ammo has a chance equal to the player's bow skill
    /// (bow 40 means 40%) to return one arrow of that type to the inventory.
    /// Extra arrows fired by Multi Shot and Double Shot and arrows used by Volley also consume ammo and roll once per arrow.
    /// Shared Quarry's seeking arrows and Ricochet bounces do not consume ammo, so they never roll.
    /// </summary>
    internal static class ArrowRecovery
    {
        private static readonly AccessTools.FieldRef<Attack, Humanoid> CharacterRef = AccessTools.FieldRefAccess<Attack, Humanoid>("m_character");
        private static readonly AccessTools.FieldRef<Attack, ItemDrop.ItemData> WeaponRef = AccessTools.FieldRefAccess<Attack, ItemDrop.ItemData>("m_weapon");

        /// <summary>
        /// Rolls Arrow Recovery after a bow attack used its ammo.
        /// </summary>
        /// <param name="attack">The attack that used ammo.</param>
        /// <param name="ammo">The ammo item that was used. Null when nothing was used.</param>
        /// <param name="used">True when the ammo was used.</param>
        public static void AfterAmmo(Attack attack, ItemDrop.ItemData ammo, bool used)
        {
            if (!used || attack == null || ammo == null || ammo.m_shared == null)
            {
                return;
            }

            Player player = CharacterRef(attack) as Player;
            ItemDrop.ItemData weapon = WeaponRef(attack);
            Roll(player, weapon, ammo);
        }

        private static void Roll(Player player, ItemDrop.ItemData weapon, ItemDrop.ItemData ammo)
        {
            if (player == null || player != Player.m_localPlayer || weapon == null || weapon.m_shared == null || ammo == null || ammo.m_shared == null)
            {
                return;
            }

            if (weapon.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Bow || string.IsNullOrEmpty(weapon.m_shared.m_ammoType))
            {
                return;
            }

            if (ammo.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Ammo || ClassSave.GetClassId(player) != "ranger" || SkillMath.Best(player, "arrowrecovery") == null)
            {
                return;
            }

            float chance = RangerShots.BowLevel(player) / 100f;
            if (chance <= 0f || Random.value >= chance)
            {
                return;
            }

            Inventory inventory = player.GetInventory();
            if (inventory == null)
            {
                return;
            }

            GameObject prefab = ammo.m_dropPrefab;
            if (prefab != null && prefab.GetComponent<ItemDrop>() != null)
            {
                // Add the arrow item itself, so a drop prefab whose name is not the item's ObjectDB name still returns the arrow.
                ItemDrop.ItemData copy = ammo.Clone();
                copy.m_stack = 1;
                copy.m_dropPrefab = prefab;
                inventory.AddItem(copy);
            }
            else if (prefab != null && ObjectDB.instance != null && ObjectDB.instance.GetItemPrefab(prefab.name) != null)
            {
                inventory.AddItem(prefab.name, 1, ammo.m_quality, ammo.m_variant, 0L, string.Empty, false, false);
            }
        }

        private static bool SameAmmo(ItemDrop.ItemData a, ItemDrop.ItemData b)
        {
            if (a == null || b == null || a.m_shared == null || b.m_shared == null)
            {
                return false;
            }

            if (a.m_dropPrefab != null && b.m_dropPrefab != null)
            {
                return a.m_dropPrefab.name == b.m_dropPrefab.name;
            }

            return a.m_shared.m_name == b.m_shared.m_name;
        }

        private static ItemDrop.ItemData FindAmmo(Player player, ItemDrop.ItemData ammo)
        {
            if (player == null || player != Player.m_localPlayer || ammo == null || ammo.m_shared == null)
            {
                return null;
            }

            Inventory inventory = player.GetInventory();
            if (inventory == null)
            {
                return null;
            }

            if (ammo.m_stack > 0 && inventory.ContainsItem(ammo))
            {
                return ammo;
            }

            List<ItemDrop.ItemData> items = inventory.GetAllItems();
            for (int i = 0; i < items.Count; i++)
            {
                ItemDrop.ItemData item = items[i];
                if (item != null && item.m_stack > 0 && SameAmmo(item, ammo))
                {
                    return item;
                }
            }

            return null;
        }

        /// <summary>
        /// Tells whether the local player has any ammo of the fired type left.
        /// </summary>
        /// <param name="player">The player whose inventory is checked.</param>
        /// <param name="ammo">The ammo stack that was fired.</param>
        /// <returns>True when at least one matching arrow or bolt remains.</returns>
        internal static bool HasAmmo(Player player, ItemDrop.ItemData ammo)
        {
            return FindAmmo(player, ammo) != null;
        }

        /// <summary>
        /// Takes one arrow of the fired type, preferring the stack that was fired, and rolls Arrow Recovery for it.
        /// </summary>
        /// <param name="player">The player using the arrow.</param>
        /// <param name="weapon">The weapon that fired the original shot.</param>
        /// <param name="ammo">The ammo stack that was fired.</param>
        /// <returns>True when an arrow was taken.</returns>
        internal static bool TakeAmmo(Player player, ItemDrop.ItemData weapon, ItemDrop.ItemData ammo)
        {
            ItemDrop.ItemData stack = FindAmmo(player, ammo);
            if (stack == null)
            {
                return false;
            }

            Inventory inventory = player.GetInventory();
            if (!inventory.RemoveOneItem(stack))
            {
                return false;
            }

            Roll(player, weapon, stack);
            return true;
        }
    }

    /// <summary>
    /// Rolls Ranger Arrow Recovery when a bow shot consumes an arrow.
    /// </summary>
    [HarmonyPatch(typeof(Attack), "UseAmmo")]
    internal static class ArrowRecoveryPatch
    {
        /// <summary>
        /// Gives the fired arrow a chance to return to the inventory.
        /// </summary>
        /// <param name="__instance">The attack that used ammo.</param>
        /// <param name="ammoItem">The ammo item that was used.</param>
        /// <param name="__result">True when the ammo was used.</param>
        public static void Postfix(Attack __instance, ItemDrop.ItemData ammoItem, bool __result)
        {
            ArrowRecovery.AfterAmmo(__instance, ammoItem, __result);
        }
    }
}
