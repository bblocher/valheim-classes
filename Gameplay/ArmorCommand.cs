using HarmonyLib;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vcarmor console command after the game builds its terminal.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class ArmorCommand
    {
        private static bool added;

        /// <summary>
        /// Registers vcarmor once. vcarmor heavy equips a padded set. The other words are robes, leather, and medium.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vcarmor",
                "Equip a class weight. vcarmor robes, leather, medium, or heavy.",
                delegate (Terminal.ConsoleEventArgs args)
                {
                    Run(args);
                },
                true);
        }

        private static void Run(Terminal.ConsoleEventArgs args)
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.GetInventory() == null)
            {
                args.Context.AddString("No player.");
                return;
            }

            if (args.Length < 2)
            {
                args.Context.AddString("vcarmor robes, leather, medium, or heavy.");
                return;
            }

            string[] names;
            switch (args[1].ToLowerInvariant())
            {
                case "robes":
                    names = new string[] { "ArmorRagsChest", "ArmorRagsLegs" };
                    break;
                case "leather":
                    names = new string[] { "HelmetLeather", "ArmorLeatherChest", "ArmorLeatherLegs" };
                    break;
                case "medium":
                    names = new string[] { "HelmetIron", "ArmorIronChest", "ArmorIronLegs" };
                    break;
                case "heavy":
                    names = new string[] { "HelmetPadded", "ArmorPaddedCuirass", "ArmorPaddedGreaves" };
                    break;
                default:
                    args.Context.AddString("Use robes, leather, medium, or heavy.");
                    return;
            }

            UnequipWorn(player);
            int equipped = 0;
            for (int i = 0; i < names.Length; i++)
            {
                if (Equip(player, names[i]))
                {
                    equipped++;
                }
                else
                {
                    args.Context.AddString("Missing " + names[i] + ".");
                }
            }

            args.Context.AddString("Equipped " + equipped + " pieces.");
        }

        private static void UnequipWorn(Player player)
        {
            System.Collections.Generic.List<ItemDrop.ItemData> worn = player.GetInventory().GetAllItems();
            for (int i = 0; i < worn.Count; i++)
            {
                ItemDrop.ItemData item = worn[i];
                if (item == null || !item.m_equipped || item.m_shared == null)
                {
                    continue;
                }

                string slot = item.m_shared.m_itemType.ToString();
                if (slot == "Helmet" || slot == "Chest" || slot == "Legs")
                {
                    player.UnequipItem(item, false);
                }
            }
        }

        private static bool Equip(Player player, string prefabName)
        {
            if (ObjectDB.instance == null)
            {
                return false;
            }

            UnityEngine.GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            if (prefab == null)
            {
                return false;
            }

            ItemDrop drop = prefab.GetComponent<ItemDrop>();
            if (drop == null || drop.m_itemData == null)
            {
                return false;
            }

            ItemDrop.ItemData item = drop.m_itemData.Clone();
            if (!player.GetInventory().AddItem(item))
            {
                return false;
            }

            return player.EquipItem(item);
        }
    }
}
