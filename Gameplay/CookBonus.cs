using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cook bonus is stamped onto food when it is crafted or cooked, and whoever eats that food receives the stamp.
    /// </summary>
    public static class CookBonus
    {
        /// <summary>Custom data key holding the Cook rank stamped when the food was made.</summary>
        public const string RankKey = "ValheimClasses.CookRank";

        private const string EatenPrefix = "ValheimClasses.EatenCook.";
        private const string SlotPrefix = "ValheimClasses.CookSlot";
        private const string FermentKey = "ValheimClasses.CookFerment";

        private static int pendingCraftRank;
        private static ItemDrop.ItemData incoming;

        /// <summary>
        /// True when the item grants food health, stamina, or eitr.
        /// </summary>
        /// <param name="item">The item to check.</param>
        /// <returns>True when the item is food.</returns>
        public static bool IsFood(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null)
            {
                return false;
            }

            return item.m_shared.m_food > 0f || item.m_shared.m_foodStamina > 0f || item.m_shared.m_foodEitr > 0f;
        }

        /// <summary>
        /// Reads the Cook rank stamped on an item.
        /// </summary>
        /// <param name="item">The item to read.</param>
        /// <returns>The stamped rank, or 0 when the item has no Cook stamp.</returns>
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
        /// Stamps a Cook rank onto a food item.
        /// </summary>
        /// <param name="item">The food item.</param>
        /// <param name="rank">The crafter's Cook rank.</param>
        public static void Stamp(ItemDrop.ItemData item, int rank)
        {
            if (!IsFood(item) || rank <= 0)
            {
                return;
            }

            if (item.m_customData == null)
            {
                item.m_customData = new Dictionary<string, string>();
            }

            item.m_customData[RankKey] = Mathf.Clamp(rank, 1, 10).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Stores the Cook stamp of food that was just eaten, so the bonus survives the food ticks and a relog.
        /// </summary>
        /// <param name="player">The player who ate the food.</param>
        /// <param name="item">The food that was eaten.</param>
        public static void RememberEaten(Player player, ItemDrop.ItemData item)
        {
            if (player == null || item == null || item.m_shared == null)
            {
                return;
            }

            int rank = StampedRank(item);
            SaveSync.Write(player, EatenPrefix + item.m_shared.m_name, rank.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Cook rank stamped on the food that filled this food slot.
        /// </summary>
        /// <param name="player">The player who ate the food.</param>
        /// <param name="food">The active food slot.</param>
        /// <returns>The stamped Cook rank, or 0.</returns>
        public static int EatenRank(Player player, Player.Food food)
        {
            if (player == null || food == null || food.m_item == null || food.m_item.m_shared == null)
            {
                return 0;
            }

            string raw = SaveSync.Read(player, EatenPrefix + food.m_item.m_shared.m_name);
            int rank;
            if (!string.IsNullOrEmpty(raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out rank))
            {
                return Mathf.Clamp(rank, 0, 10);
            }

            return 0;
        }

        private static int RankOfSender(long sender)
        {
            List<Player> players = GameRefs.Players;
            if (players == null)
            {
                return 0;
            }

            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null && player.GetOwner() == sender)
                {
                    return Progress.SecondaryRank(player, "cook");
                }
            }

            if (Player.m_localPlayer != null && Player.m_localPlayer.GetOwner() == sender)
            {
                return Progress.SecondaryRank(Player.m_localPlayer, "cook");
            }

            return 0;
        }

        private static ZDO ViewZdo(Component component)
        {
            if (component == null)
            {
                return null;
            }

            ZNetView view = component.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return null;
            }

            return view.GetZDO();
        }

        private static string[] SlotNames(CookingStation station)
        {
            ZDO zdo = ViewZdo(station);
            if (zdo == null || station.m_slots == null)
            {
                return new string[0];
            }

            string[] names = new string[station.m_slots.Length];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = zdo.GetString("slot" + i, "");
            }

            return names;
        }

        private static void StampDrop(ItemDrop drop, int rank)
        {
            if (drop == null || rank <= 0)
            {
                return;
            }

            Stamp(drop.m_itemData, rank);
        }

        /// <summary>Records the crafter's Cook rank for the duration of a craft.</summary>
        [HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
        public static class CraftStartPatch
        {
            /// <summary>Stores the crafting player's Cook rank.</summary>
            /// <param name="player">The crafting player.</param>
            public static void Prefix(Player player)
            {
                pendingCraftRank = player != null ? Progress.SecondaryRank(player, "cook") : 0;
            }

            /// <summary>Clears the crafting Cook rank.</summary>
            public static void Finalizer()
            {
                pendingCraftRank = 0;
            }
        }

        /// <summary>Stamps crafted food before it is stacked into the inventory.</summary>
        [HarmonyPatch(typeof(Inventory), nameof(Inventory.AddItem), typeof(ItemDrop.ItemData))]
        public static class CraftAddPatch
        {
            /// <summary>Stamps the item and remembers it for stack matching.</summary>
            /// <param name="item">The item being added.</param>
            public static void Prefix(ItemDrop.ItemData item)
            {
                if (pendingCraftRank > 0)
                {
                    Stamp(item, pendingCraftRank);
                }

                incoming = item;
            }

            /// <summary>Clears the incoming item.</summary>
            public static void Finalizer()
            {
                incoming = null;
            }
        }

        /// <summary>Stamps crafted food added to a specific slot.</summary>
        [HarmonyPatch(typeof(Inventory), nameof(Inventory.AddItem), typeof(ItemDrop.ItemData), typeof(Vector2i))]
        public static class CraftAddPosPatch
        {
            /// <summary>Stamps the item and remembers it for stack matching.</summary>
            /// <param name="item">The item being added.</param>
            public static void Prefix(ItemDrop.ItemData item)
            {
                if (pendingCraftRank > 0)
                {
                    Stamp(item, pendingCraftRank);
                }

                incoming = item;
            }

            /// <summary>Clears the incoming item.</summary>
            public static void Finalizer()
            {
                incoming = null;
            }
        }

        /// <summary>Tracks the item being moved so stacks with a different Cook stamp stay separate.</summary>
        [HarmonyPatch(typeof(Inventory), "AddItem", typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int), typeof(bool))]
        public static class MoveAddPatch
        {
            /// <summary>Remembers the item being added.</summary>
            /// <param name="item">The item being added.</param>
            public static void Prefix(ItemDrop.ItemData item)
            {
                incoming = item;
            }

            /// <summary>Clears the incoming item.</summary>
            public static void Finalizer()
            {
                incoming = null;
            }
        }

        /// <summary>Checks carried items before a pickup or craft decides there is room.</summary>
        [HarmonyPatch(typeof(Inventory), nameof(Inventory.CanAddItem), typeof(ItemDrop.ItemData), typeof(int))]
        public static class CanAddPatch
        {
            /// <summary>Remembers the item being checked.</summary>
            /// <param name="item">The item being checked.</param>
            public static void Prefix(ItemDrop.ItemData item)
            {
                incoming = item;
            }

            /// <summary>Clears the incoming item.</summary>
            public static void Finalizer()
            {
                incoming = null;
            }
        }

        /// <summary>Keeps food with different Cook stamps in separate stacks.</summary>
        [HarmonyPatch(typeof(Inventory), "FindFreeStackItem")]
        public static class StackPatch
        {
            /// <summary>Finds a stack whose Cook stamp matches the incoming item.</summary>
            /// <param name="__instance">The inventory receiving the item.</param>
            /// <param name="name">Shared item name.</param>
            /// <param name="quality">Item quality.</param>
            /// <param name="worldLevel">Item world level.</param>
            /// <param name="__result">The stack that can accept the item.</param>
            /// <returns>False so the original search is skipped.</returns>
            public static bool Prefix(Inventory __instance, string name, int quality, float worldLevel, ref ItemDrop.ItemData __result)
            {
                if (incoming == null || __instance == null)
                {
                    return true;
                }

                int want = StampedRank(incoming);
                List<ItemDrop.ItemData> items = __instance.GetAllItems();
                __result = null;
                for (int i = 0; i < items.Count; i++)
                {
                    ItemDrop.ItemData item = items[i];
                    if (item == null || item.m_shared == null)
                    {
                        continue;
                    }

                    if (item.m_shared.m_name == name && item.m_quality == quality && item.m_stack < item.m_shared.m_maxStackSize && item.m_worldLevel == worldLevel && StampedRank(item) == want)
                    {
                        __result = item;
                        break;
                    }
                }

                return false;
            }
        }

        /// <summary>Counts stack space only in stacks with the same Cook stamp.</summary>
        [HarmonyPatch(typeof(Inventory), nameof(Inventory.FindFreeStackSpace))]
        public static class StackSpacePatch
        {
            /// <summary>Counts compatible stack space.</summary>
            /// <param name="__instance">The inventory being checked.</param>
            /// <param name="name">Shared item name.</param>
            /// <param name="worldLevel">Item world level.</param>
            /// <param name="__result">Free stack space.</param>
            /// <returns>False when the incoming item is known, so incompatible stacks are ignored.</returns>
            public static bool Prefix(Inventory __instance, string name, float worldLevel, ref int __result)
            {
                if (incoming == null || __instance == null)
                {
                    return true;
                }

                int want = StampedRank(incoming);
                int space = 0;
                List<ItemDrop.ItemData> items = __instance.GetAllItems();
                for (int i = 0; i < items.Count; i++)
                {
                    ItemDrop.ItemData item = items[i];
                    if (item == null || item.m_shared == null)
                    {
                        continue;
                    }

                    if (item.m_shared.m_name == name && item.m_stack < item.m_shared.m_maxStackSize && item.m_worldLevel == worldLevel && StampedRank(item) == want)
                    {
                        space += item.m_shared.m_maxStackSize - item.m_stack;
                    }
                }

                __result = space;
                return false;
            }
        }

        /// <summary>Prevents dragging food onto a stack with a different Cook stamp.</summary>
        [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.IsSameType))]
        public static class SameTypePatch
        {
            /// <summary>Treats different Cook stamps as different stacks.</summary>
            /// <param name="__instance">The stack already in the slot.</param>
            /// <param name="other">The item being compared.</param>
            /// <param name="__result">Whether the items can stack.</param>
            public static void Postfix(ItemDrop.ItemData __instance, ItemDrop.ItemData other, ref bool __result)
            {
                if (__result && StampedRank(__instance) != StampedRank(other))
                {
                    __result = false;
                }
            }
        }

        /// <summary>Stores the placer's Cook rank on the cooking station slot.</summary>
        [HarmonyPatch(typeof(CookingStation), "RPC_AddItem")]
        public static class StationAddPatch
        {
            /// <summary>Records slot contents before the item is placed.</summary>
            /// <param name="__instance">The cooking station.</param>
            /// <param name="__state">Slot item names before the add.</param>
            public static void Prefix(CookingStation __instance, out string[] __state)
            {
                __state = SlotNames(__instance);
            }

            /// <summary>Writes the placer's Cook rank onto the slot that was filled.</summary>
            /// <param name="__instance">The cooking station.</param>
            /// <param name="sender">The peer that placed the item.</param>
            /// <param name="__state">Slot item names before the add.</param>
            public static void Postfix(CookingStation __instance, long sender, string[] __state)
            {
                ZDO zdo = ViewZdo(__instance);
                if (zdo == null || __state == null)
                {
                    return;
                }

                int rank = RankOfSender(sender);
                string[] now = SlotNames(__instance);
                for (int i = 0; i < now.Length && i < __state.Length; i++)
                {
                    if (string.IsNullOrEmpty(__state[i]) && !string.IsNullOrEmpty(now[i]))
                    {
                        zdo.Set(SlotPrefix + i, rank);
                    }
                }
            }
        }

        /// <summary>Stamps cooked food when it is taken off the station.</summary>
        [HarmonyPatch(typeof(CookingStation), "SpawnItem")]
        public static class StationSpawnPatch
        {
            /// <summary>Stamps newly spawned cooked food with the slot's stored Cook rank.</summary>
            /// <param name="__instance">The cooking station.</param>
            /// <param name="slot">The slot the food came from.</param>
            public static void Prefix(out HashSet<int> __state)
            {
                __state = SnapshotDrops();
            }

            /// <summary>Stamps newly spawned cooked food with the slot's stored Cook rank.</summary>
            /// <param name="__instance">The cooking station.</param>
            /// <param name="slot">The slot the food came from.</param>
            /// <param name="__state">Item drops that already existed.</param>
            public static void Postfix(CookingStation __instance, int slot, HashSet<int> __state)
            {
                ZDO zdo = ViewZdo(__instance);
                if (zdo == null)
                {
                    return;
                }

                StampNewDrops(__state, zdo.GetInt(SlotPrefix + slot, 0));
            }
        }

        /// <summary>Slot ranks and existing drops captured before a station drops its food.</summary>
        public sealed class DropState
        {
            /// <summary>Stored Cook rank for each slot.</summary>
            public int[] Ranks;

            /// <summary>Item drops that already existed.</summary>
            public HashSet<int> Before;
        }

        /// <summary>Remembers slot ranks before a destroyed station drops its food.</summary>
        [HarmonyPatch(typeof(CookingStation), "DropAllItems")]
        public static class StationDropPatch
        {
            /// <summary>Records each slot's stored Cook rank and the drops already on the ground.</summary>
            /// <param name="__instance">The cooking station.</param>
            /// <param name="__state">Stored ranks and existing drops.</param>
            public static void Prefix(CookingStation __instance, out DropState __state)
            {
                __state = new DropState();
                __state.Before = SnapshotDrops();
                ZDO zdo = ViewZdo(__instance);
                if (zdo == null || __instance.m_slots == null)
                {
                    __state.Ranks = new int[0];
                    return;
                }

                __state.Ranks = new int[__instance.m_slots.Length];
                for (int i = 0; i < __state.Ranks.Length; i++)
                {
                    __state.Ranks[i] = zdo.GetInt(SlotPrefix + i, 0);
                }
            }

            /// <summary>Stamps food dropped by the station with the highest Cook rank stored on its slots.</summary>
            /// <param name="__instance">The cooking station.</param>
            /// <param name="__state">Stored ranks and existing drops.</param>
            public static void Postfix(CookingStation __instance, DropState __state)
            {
                if (__instance == null || __state == null || __state.Ranks == null)
                {
                    return;
                }

                int rank = 0;
                for (int i = 0; i < __state.Ranks.Length; i++)
                {
                    rank = Mathf.Max(rank, __state.Ranks[i]);
                }

                StampNewDrops(__state.Before, rank);
            }
        }

        /// <summary>Stores the fermenter user's Cook rank.</summary>
        [HarmonyPatch(typeof(Fermenter), "RPC_AddItem")]
        public static class FermentAddPatch
        {
            /// <summary>Writes the adder's Cook rank onto the fermenter.</summary>
            /// <param name="__instance">The fermenter.</param>
            /// <param name="sender">The peer that added the base.</param>
            public static void Postfix(Fermenter __instance, long sender)
            {
                ZDO zdo = ViewZdo(__instance);
                if (zdo != null)
                {
                    zdo.Set(FermentKey, RankOfSender(sender));
                }
            }
        }

        /// <summary>Stamps fermented output with the rank stored when the base was added.</summary>
        [HarmonyPatch(typeof(Fermenter), "DelayedTap")]
        public static class FermentTapPatch
        {
            /// <summary>Stamps food produced by the tap.</summary>
            /// <param name="__instance">The fermenter.</param>
            public static void Prefix(out HashSet<int> __state)
            {
                __state = SnapshotDrops();
            }

            /// <summary>Stamps food produced by the tap.</summary>
            /// <param name="__instance">The fermenter.</param>
            /// <param name="__state">Item drops that already existed.</param>
            public static void Postfix(Fermenter __instance, HashSet<int> __state)
            {
                ZDO zdo = ViewZdo(__instance);
                if (zdo == null)
                {
                    return;
                }

                StampNewDrops(__state, zdo.GetInt(FermentKey, 0));
            }
        }

        /// <summary>Shows the Cook stamp on a food tooltip.</summary>
        [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip), typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool))]
        public static class CookTipPatch
        {
            /// <summary>Appends the stamped Cook bonus.</summary>
            /// <param name="item">The item whose tooltip is open.</param>
            /// <param name="__result">The tooltip text.</param>
            public static void Postfix(ItemDrop.ItemData item, ref string __result)
            {
                int rank = StampedRank(item);
                if (rank <= 0 || string.IsNullOrEmpty(__result))
                {
                    return;
                }

                __result += "\n<color=orange>Cooked with Cook bonus (+" + (rank * 2).ToString(CultureInfo.InvariantCulture) + "%)</color>";
            }
        }

        private static HashSet<int> SnapshotDrops()
        {
            HashSet<int> ids = new HashSet<int>();
            ItemDrop[] drops = Object.FindObjectsOfType<ItemDrop>();
            for (int i = 0; i < drops.Length; i++)
            {
                if (drops[i] != null)
                {
                    ids.Add(drops[i].GetInstanceID());
                }
            }

            return ids;
        }

        private static void StampNewDrops(HashSet<int> before, int rank)
        {
            if (rank <= 0 || before == null)
            {
                return;
            }

            ItemDrop[] drops = Object.FindObjectsOfType<ItemDrop>();
            for (int i = 0; i < drops.Length; i++)
            {
                ItemDrop drop = drops[i];
                if (drop == null || before.Contains(drop.GetInstanceID()))
                {
                    continue;
                }

                Stamp(drop.m_itemData, rank);
            }
        }
    }
}
