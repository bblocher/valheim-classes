using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Ranger Arrow Recovery (level 24). Each arrow a bow fires that consumes ammo has a chance equal to the player's bow skill
    /// (bow 40 means 40%) to return one arrow of that type to the inventory.
    /// Extra arrows created by Multi Shot, Double Shot, Shared Quarry, and Volley do not consume ammo, so they never roll.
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
            if (player == null || player != Player.m_localPlayer || weapon == null || weapon.m_shared == null)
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
            if (prefab != null && inventory.AddItem(prefab.name, 1, ammo.m_quality, ammo.m_variant, 0L, string.Empty, false, false) != null)
            {
                EffectVisuals.Say(player, "Arrow recovered.");
            }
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
