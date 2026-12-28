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

            FoodScale.Apply(player);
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
