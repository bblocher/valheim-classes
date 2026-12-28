using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Smith durability: crafting or upgrading an item that uses durability stamps the crafter's Smith rank onto the item
    /// (key "vc_smith_dur" in the item's custom data, which the game saves and syncs with the item).
    /// A stamp never goes down: an upgrade keeps the higher of the existing stamp and the upgrader's Smith rank.
    /// Each stamped rank raises the item's maximum durability by 4%, applied on top of the base and quality durability.
    /// </summary>
    public static class SmithDurability
    {
        /// <summary>Custom data key holding the Smith rank stamped on the item.</summary>
        public const string RankKey = "vc_smith_dur";

        /// <summary>Maximum durability bonus per stamped Smith rank.</summary>
        public const float BonusPerRank = 0.04f;

        private static bool crafting;
        private static int pendingRank;
        private static string pendingName;

        /// <summary>
        /// Reads the Smith rank stamped on an item.
        /// </summary>
        /// <param name="item">The item to read.</param>
        /// <returns>The stamped rank from 0 to 10, or 0 when the item has no Smith stamp.</returns>
        public static int StampedRank(ItemDrop.ItemData item)
        {
            if (item == null || item.m_customData == null)
            {
                return 0;
            }

            string raw;
            int rank;
            if (item.m_customData.TryGetValue(RankKey, out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out rank))
            {
                return Mathf.Clamp(rank, 0, 10);
            }

            return 0;
        }

        /// <summary>
        /// Stamps a Smith rank onto an item that uses durability. A lower rank never replaces a higher existing stamp.
        /// </summary>
        /// <param name="item">The item to stamp.</param>
        /// <param name="rank">The Smith rank to stamp, from 1 to 10.</param>
        public static void Stamp(ItemDrop.ItemData item, int rank)
        {
            if (item == null || item.m_shared == null || !item.m_shared.m_useDurability || rank <= 0)
            {
                return;
            }

            rank = Mathf.Clamp(rank, 1, 10);
            if (StampedRank(item) >= rank)
            {
                return;
            }

            if (item.m_customData == null)
            {
                item.m_customData = new Dictionary<string, string>();
            }

            item.m_customData[RankKey] = rank.ToString(CultureInfo.InvariantCulture);
        }

        private static bool IsRecipeItem(ItemDrop.ItemData item)
        {
            return item != null && item.m_shared != null && pendingName != null && item.m_shared.m_name == pendingName;
        }

        private static void StampCrafted(ItemDrop.ItemData item)
        {
            if (!crafting || pendingRank <= 0 || !IsRecipeItem(item) || !item.m_shared.m_useDurability)
            {
                return;
            }

            Stamp(item, pendingRank);
            if (StampedRank(item) > 0)
            {
                item.m_durability = item.GetMaxDurability();
            }
        }

        /// <summary>Records the Smith stamp for the item a craft or upgrade is about to produce.</summary>
        [HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
        public static class CraftPatch
        {
            /// <summary>
            /// Works out the stamp: the higher of the crafter's Smith rank and, for an upgrade, the stamp already on the item being upgraded.
            /// </summary>
            /// <param name="player">The crafting player.</param>
            /// <param name="___m_craftRecipe">The recipe being crafted.</param>
            /// <param name="___m_craftUpgradeItem">The item being upgraded, or null for a new craft.</param>
            public static void Prefix(Player player, Recipe ___m_craftRecipe, ItemDrop.ItemData ___m_craftUpgradeItem)
            {
                crafting = false;
                pendingRank = 0;
                pendingName = null;
                if (player == null || ___m_craftRecipe == null || ___m_craftRecipe.m_item == null || ___m_craftRecipe.m_item.m_itemData == null
                    || ___m_craftRecipe.m_item.m_itemData.m_shared == null)
                {
                    return;
                }

                int rank = Mathf.Clamp(Progress.SecondaryRank(player, "smith"), 0, 10);
                if (___m_craftUpgradeItem != null)
                {
                    rank = Mathf.Max(rank, StampedRank(___m_craftUpgradeItem));
                }

                if (rank <= 0)
                {
                    return;
                }

                pendingRank = rank;
                pendingName = ___m_craftRecipe.m_item.m_itemData.m_shared.m_name;
                crafting = true;
            }

            /// <summary>Ends the craft, so later inventory changes are not stamped.</summary>
            public static void Finalizer()
            {
                crafting = false;
                pendingRank = 0;
                pendingName = null;
            }
        }

        /// <summary>Stamps a crafted item as it is placed into the inventory.</summary>
        [HarmonyPatch(typeof(Inventory), nameof(Inventory.AddItem), typeof(ItemDrop.ItemData))]
        public static class AddPatch
        {
            /// <summary>Stamps the item before the inventory stores it.</summary>
            /// <param name="item">The item being added.</param>
            public static void Prefix(ItemDrop.ItemData item)
            {
                StampCrafted(item);
            }
        }

        /// <summary>Stamps a crafted or upgraded item placed into a specific inventory slot (upgrades reuse the old item's slot).</summary>
        [HarmonyPatch(typeof(Inventory), nameof(Inventory.AddItem), typeof(ItemDrop.ItemData), typeof(Vector2i))]
        public static class AddPosPatch
        {
            /// <summary>Stamps the item before the inventory stores it.</summary>
            /// <param name="item">The item being added.</param>
            public static void Prefix(ItemDrop.ItemData item)
            {
                StampCrafted(item);
            }
        }

        /// <summary>Applies the stamped Smith durability bonus on top of the base and quality durability.</summary>
        [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetMaxDurability), typeof(int))]
        public static class MaxDurabilityPatch
        {
            /// <summary>Multiplies the maximum durability by 1 + 0.04 per stamped Smith rank.</summary>
            /// <param name="__instance">The item whose maximum durability is being read.</param>
            /// <param name="__result">The vanilla maximum durability for the requested quality.</param>
            public static void Postfix(ItemDrop.ItemData __instance, ref float __result)
            {
                int rank = StampedRank(__instance);
                if (rank > 0)
                {
                    __result *= 1f + (rank * BonusPerRank);
                }
            }
        }
    }
}
