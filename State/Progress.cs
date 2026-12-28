using System;
using System.Globalization;
using ValheimClasses.Gameplay;

namespace ValheimClasses.State
{
    public static class Progress
    {
        private const string LevelKey = "ValheimClasses.Level";
        private const string XpKey = "ValheimClasses.Xp";

        public static int GetLevel(Player player)
        {
            return ReadInt(player, LevelKey, 1);
        }

        public static int GetXp(Player player)
        {
            return ReadInt(player, XpKey, 0);
        }

        /// <summary>
        /// Experience required to leave this level. The cost rises inside a biome,
        /// and each biome's creatures are worth about three times the biome before it.
        /// </summary>
        /// <param name="level">The player's current level, from 1 to 79.</param>
        /// <returns>Experience the next kill total has to reach.</returns>
        public static int XpForNextLevel(int level)
        {
            if (level < 1)
            {
                level = 1;
            }

            if (level > 79)
            {
                level = 79;
            }

            int tier = ((level - 1) / 10) + 1;
            int step = (level - 1) % 10;
            return Experience.BiomeBase(tier) * (10 + (step * 2));
        }

        public static int AttributePoints(Player player, string id)
        {
            return ReadInt(player, "ValheimClasses.Attr." + id, 0);
        }

        public static int SecondaryRank(Player player, string id)
        {
            return ReadInt(player, "ValheimClasses.Sec." + id, 0);
        }

        public static int UnspentAttributes(Player player)
        {
            int spent = 0;
            foreach (string id in Catalog.AttributeCatalog.Ids)
            {
                spent += AttributePoints(player, id);
            }

            return (GetLevel(player) * 5) - spent;
        }

        public static int UnspentSecondaries(Player player)
        {
            ClearRetiredSecondaries(player);
            int spent = 0;
            foreach (string id in Catalog.SecondaryCatalog.Ids)
            {
                spent += SecondaryRank(player, id);
            }

            return GetLevel(player) - spent;
        }

        public static bool TrySpendAttribute(Player player, string id, int delta)
        {
            int current = AttributePoints(player, id);
            int next = current + delta;
            if (next < 0 || next > 100)
            {
                return false;
            }

            if (delta > 0 && UnspentAttributes(player) < delta)
            {
                return false;
            }

            WriteInt(player, "ValheimClasses.Attr." + id, next);
            return true;
        }

        public static bool TrySpendSecondary(Player player, string id, int delta)
        {
            int current = SecondaryRank(player, id);
            int next = current + delta;
            if (next < 0 || next > 10)
            {
                return false;
            }

            if (delta > 0 && UnspentSecondaries(player) < delta)
            {
                return false;
            }

            WriteInt(player, "ValheimClasses.Sec." + id, next);
            FoodScale.Apply(player);
            return true;
        }

        /// <summary>
        /// Clears spent attribute and secondary points. The class and level stay.
        /// </summary>
        public static void Refund(Player player)
        {
            if (player == null)
            {
                return;
            }

            foreach (string id in Catalog.AttributeCatalog.Ids)
            {
                WriteInt(player, "ValheimClasses.Attr." + id, 0);
            }

            foreach (string id in Catalog.SecondaryCatalog.Ids)
            {
                WriteInt(player, "ValheimClasses.Sec." + id, 0);
            }

            ClearRetiredSecondaries(player);

            FoodScale.Apply(player);
        }

        /// <summary>
        /// Clears spent attribute points only. Secondary ranks, the class, and level stay.
        /// </summary>
        /// <param name="player">The player whose attribute points are refunded.</param>
        public static void RefundAttributes(Player player)
        {
            if (player == null)
            {
                return;
            }

            foreach (string id in Catalog.AttributeCatalog.Ids)
            {
                WriteInt(player, "ValheimClasses.Attr." + id, 0);
            }
        }

        /// <summary>
        /// Clears spent secondary ranks only. Attribute points, the class, and level stay.
        /// </summary>
        /// <param name="player">The player whose secondary ranks are refunded.</param>
        public static void RefundSecondaries(Player player)
        {
            if (player == null)
            {
                return;
            }

            foreach (string id in Catalog.SecondaryCatalog.Ids)
            {
                WriteInt(player, "ValheimClasses.Sec." + id, 0);
            }

            ClearRetiredSecondaries(player);

            FoodScale.Apply(player);
        }

        /// <summary>
        /// Zeroes saved ranks of secondaries that were removed from the catalog (Forager and Farmer), so no stale
        /// rank stays in the save. Their points are already unspent again, because spent points only count catalog ids.
        /// </summary>
        /// <param name="player">The player whose retired secondary ranks are cleared.</param>
        private static void ClearRetiredSecondaries(Player player)
        {
            if (player == null)
            {
                return;
            }

            foreach (string id in RetiredSecondaries)
            {
                string key = "ValheimClasses.Sec." + id;
                if (SaveSync.Read(player, key) != null && SecondaryRank(player, id) != 0)
                {
                    WriteInt(player, key, 0);
                }
            }
        }

        private static readonly string[] RetiredSecondaries = { "forager", "farmer" };

        private const string AttrRefundsKey = "ValheimClasses.AttrRefunds";
        private const string SecondaryRefundsKey = "ValheimClasses.SecondaryRefunds";

        /// <summary>Shared item name of Valheim's gold coins.</summary>
        public const string CoinsName = "$item_coins";

        /// <summary>
        /// Reads how many paid or free refunds this player has already taken on one tab.
        /// </summary>
        /// <param name="player">The player to read.</param>
        /// <param name="attributes">True for the Attributes counter, false for the Secondaries counter.</param>
        /// <returns>Refunds already taken on that tab, or 0 when none.</returns>
        public static int RefundCount(Player player, bool attributes)
        {
            return Math.Max(0, ReadInt(player, attributes ? AttrRefundsKey : SecondaryRefundsKey, 0));
        }

        /// <summary>
        /// Counts one completed refund on the Attributes or Secondaries tab.
        /// </summary>
        /// <param name="player">The player who refunded.</param>
        /// <param name="attributes">True for the Attributes counter, false for the Secondaries counter.</param>
        public static void AddRefund(Player player, bool attributes)
        {
            if (player == null)
            {
                return;
            }

            WriteInt(player, attributes ? AttrRefundsKey : SecondaryRefundsKey, RefundCount(player, attributes) + 1);
        }

        /// <summary>
        /// Sets both refund counters (Attributes and Secondaries) back to zero, so the next refund on each tab is free again.
        /// </summary>
        /// <param name="player">The player whose refund counters are cleared.</param>
        public static void ResetRefundCounts(Player player)
        {
            if (player == null)
            {
                return;
            }

            WriteInt(player, AttrRefundsKey, 0);
            WriteInt(player, SecondaryRefundsKey, 0);
        }

        /// <summary>
        /// Gold cost of the next refund on a tab. The first refund (count 0) is free; later ones cost 2^count Coins,
        /// capped at 999 Coins.
        /// </summary>
        /// <param name="count">Refunds already taken on that tab.</param>
        /// <returns>Coins the next refund costs.</returns>
        public static int RefundCost(int count)
        {
            if (count <= 0)
            {
                return 0;
            }

            return Math.Min(1 << Math.Min(count, 20), 999);
        }

        /// <summary>
        /// Counts the Coins in the player's inventory, including coins from any world level.
        /// </summary>
        /// <param name="player">The player whose inventory is counted.</param>
        /// <returns>Coins held, or 0 when there is no inventory.</returns>
        public static int CoinsHeld(Player player)
        {
            Inventory inventory = player != null ? player.GetInventory() : null;
            return inventory != null ? inventory.CountItems(CoinsName, -1, false) : 0;
        }

        /// <summary>
        /// Removes Coins from the player's inventory when they hold enough.
        /// </summary>
        /// <param name="player">The player who pays.</param>
        /// <param name="cost">Coins to remove.</param>
        /// <returns>True when nothing was owed or the Coins were removed.</returns>
        public static bool TryPayCoins(Player player, int cost)
        {
            if (cost <= 0)
            {
                return true;
            }

            Inventory inventory = player != null ? player.GetInventory() : null;
            if (inventory == null || CoinsHeld(player) < cost)
            {
                return false;
            }

            inventory.RemoveItem(CoinsName, cost, -1, false);
            return true;
        }

        /// <summary>
        /// Sets the class level and clears leftover experience toward the next level.
        /// </summary>
        /// <param name="player">The player whose level changes.</param>
        /// <param name="level">The new level. Values outside 1 to 80 are clamped.</param>
        public static void SetLevel(Player player, int level)
        {
            if (player == null)
            {
                return;
            }

            if (level < 1)
            {
                level = 1;
            }

            if (level > 80)
            {
                level = 80;
            }

            WriteInt(player, LevelKey, level);
            WriteInt(player, XpKey, 0);
            string classId = ClassSave.GetClassId(player);
            if (!string.IsNullOrEmpty(classId))
            {
                BarLayout.Ensure(player, classId);
            }

            if (player == Player.m_localPlayer)
            {
                player.Message(MessageHud.MessageType.Center, "Level " + level.ToString(CultureInfo.InvariantCulture));
            }
        }

        public static void AddKillXp(Player player, int amount)
        {
            if (player == null || amount <= 0)
            {
                return;
            }

            int level = GetLevel(player);
            int xp = GetXp(player) + amount;
            bool gained = false;
            while (level < 80 && xp >= XpForNextLevel(level))
            {
                xp -= XpForNextLevel(level);
                level++;
                gained = true;
            }

            if (level >= 80)
            {
                xp = 0;
            }

            WriteInt(player, LevelKey, level);
            WriteInt(player, XpKey, xp);
            if (gained && player == Player.m_localPlayer)
            {
                player.Message(MessageHud.MessageType.Center, "Level " + level.ToString(CultureInfo.InvariantCulture));
            }
        }

        private static int ReadInt(Player player, string key, int fallback)
        {
            string raw = SaveSync.Read(player, key);
            int value;
            if (raw != null && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return value;
            }

            return fallback;
        }

        private static void WriteInt(Player player, string key, int value)
        {
            SaveSync.Write(player, key, value.ToString(CultureInfo.InvariantCulture));
        }
    }
}
