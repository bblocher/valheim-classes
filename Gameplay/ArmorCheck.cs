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

                int weight = WeightOf(item);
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

            int weight = WeightOf(item);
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
            return "<color=#ff4d4d>Armor class penalty: -" + percent + "% to damage and healing</color>";
        }

        private static int WeightOf(ItemDrop.ItemData item)
        {
            if (item == null)
            {
                return -1;
            }

            string shared = item.m_shared != null ? item.m_shared.m_name : null;
            string prefab = item.m_dropPrefab != null ? item.m_dropPrefab.name : null;
            int weight = WeightOfName(shared);
            if (weight >= 0)
            {
                return weight;
            }

            return WeightOfName(prefab);
        }

        private static int WeightOfName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return -1;
            }

            string n = name.ToLowerInvariant();
            // Shared names are localization tokens. Eitr-weave, Embla, and Caller use "mage",
            // padded chest and legs use pcuirass and pgreaves, the wolf helmet is HelmetDrake,
            // bear armor uses berserker, and Ask uses medium_ashlands.
            // Weight 0 and 1 are the light sets. Wizard, Magician, Enchanter, and Necromancer
            // use the leather home, so those pieces are free. Bronze, iron, and weight 3 still penalize.
            if (Has(n, "rag") || Has(n, "eitrweave") || Has(n, "embla") || Has(n, "mage"))
            {
                return 0;
            }

            if (Has(n, "leather") || Has(n, "troll") || Has(n, "bear") || Has(n, "berserker") || Has(n, "root") || Has(n, "fenris") || Has(n, "lox") || Has(n, "vilebone") || Has(n, "asksvin") || Has(n, "medium_ashlands") || Has(n, "ashlandsmedium") || Has(n, "medium_deepnorth") || Has(n, "deepnorthmedium"))
            {
                return 1;
            }

            if (Has(n, "bronze") || Has(n, "iron"))
            {
                return 2;
            }

            if (Has(n, "wolf") || Has(n, "drake") || Has(n, "padded") || Has(n, "pcuirass") || Has(n, "pgreaves") || Has(n, "carapace") || Has(n, "flametal") || Has(n, "heavy_deepnorth") || Has(n, "deepnorthheavy"))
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
