using HarmonyLib;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Stacks the class-skill penalty from each worn helm, chest, or legs piece above the class home weight.
    /// </summary>
    public static class ArmorCheck
    {
        public static int Steps(Player player)
        {
            return PenaltyPercent(player);
        }

        /// <summary>
        /// Class-skill penalty percent from worn helm, chest, and legs above the class home weight.
        /// Pieces stack: a wrong head is 15%, a wrong chest is 35%, and wrong legs are 25%.
        /// A piece at or under the home weight adds nothing. Capes do not count.
        /// </summary>
        /// <param name="player">The character whose worn armor is checked.</param>
        /// <returns>The stacked penalty percent, or 0 when nothing worn is above the home weight.</returns>
        public static int PenaltyPercent(Player player)
        {
            if (player == null)
            {
                return 0;
            }

            GameClass gameClass = ClassCatalog.Find(ClassSave.GetClassId(player));
            if (gameClass == null)
            {
                return 0;
            }

            int home = (int)gameClass.Armor;
            Inventory inventory = player.GetInventory();
            if (inventory == null)
            {
                return 0;
            }

            int penalty = 0;
            foreach (ItemDrop.ItemData item in inventory.GetAllItems())
            {
                if (item == null || !item.m_equipped || item.m_shared == null)
                {
                    continue;
                }

                string slot = item.m_shared.m_itemType.ToString();
                if (slot != "Helmet" && slot != "Chest" && slot != "Legs")
                {
                    continue;
                }

                int weight = WeightOf(item.m_shared.m_name);
                if (weight <= home)
                {
                    continue;
                }

                if (slot == "Helmet")
                {
                    penalty += 15;
                }
                else if (slot == "Chest")
                {
                    penalty += 35;
                }
                else
                {
                    penalty += 25;
                }
            }

            return penalty > 100 ? 100 : penalty;
        }

        /// <summary>
        /// The class-skill penalty for wearing this helm, chest, or legs piece.
        /// Empty when the piece is at or under the class home weight, or the weight is unknown.
        /// </summary>
        /// <param name="item">The armor piece under the cursor.</param>
        /// <returns>A one-line penalty, or an empty string.</returns>
        public static string Tip(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null || Player.m_localPlayer == null)
            {
                return string.Empty;
            }

            string slot = item.m_shared.m_itemType.ToString();
            if (slot != "Helmet" && slot != "Chest" && slot != "Legs")
            {
                return string.Empty;
            }

            GameClass gameClass = ClassCatalog.Find(ClassSave.GetClassId());
            if (gameClass == null)
            {
                return string.Empty;
            }

            int weight = WeightOf(item.m_shared.m_name);
            if (weight < 0)
            {
                return string.Empty;
            }

            int steps = weight - (int)gameClass.Armor;
            if (steps <= 0)
            {
                return string.Empty;
            }

            string percent = slot == "Helmet" ? "15" : slot == "Chest" ? "35" : "25";
            return "Class skills lose " + percent + "% in this.";
        }

        private static int WeightOf(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return -1;
            }

            string n = name.ToLowerInvariant();
            if (Has(n, "rag") || Has(n, "eitrweave") || Has(n, "embla"))
            {
                return 0;
            }

            if (Has(n, "leather") || Has(n, "troll") || Has(n, "bear") || Has(n, "root") || Has(n, "fenris") || Has(n, "lox") || Has(n, "asksvin") || Has(n, "ask"))
            {
                return 1;
            }

            if (Has(n, "bronze") || Has(n, "iron"))
            {
                return 2;
            }

            if (Has(n, "wolf") || Has(n, "padded") || Has(n, "carapace") || Has(n, "flametal"))
            {
                return 3;
            }

            return -1;
        }

        private static bool Has(string name, string token)
        {
            return name.IndexOf(token) >= 0;
        }
    }

    /// <summary>
    /// Adds the class armor penalty to helm, chest, and legs tooltips.
    /// </summary>
    [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip), typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool))]
    public static class ArmorTipPatch
    {
        /// <summary>
        /// Appends the penalty for a piece above the class home weight.
        /// </summary>
        /// <param name="item">The item whose tooltip is open.</param>
        /// <param name="__result">The tooltip text already built by the game.</param>
        public static void Postfix(ItemDrop.ItemData item, ref string __result)
        {
            if (item == null || string.IsNullOrEmpty(__result))
            {
                return;
            }

            string line = ArmorCheck.Tip(item);
            if (line.Length == 0)
            {
                return;
            }

            __result += "\n" + line;
        }
    }
}
