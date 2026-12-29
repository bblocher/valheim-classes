using System.IO;
using System.Reflection;
using HarmonyLib;
using Jotunn.Managers;
using ValheimClasses.UI;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Enchanter's Blank Scroll and Scroll of Revival. Neither takes the weapon slot.
    /// </summary>
    public static class ScrollOfRevival
    {
        /// <summary>Catalog op of Inscribe Scroll.</summary>
        public const string Op = "scroll";

        /// <summary>Prefab name of the Blank Scroll.</summary>
        public const string BlankPrefab = "vc_blank_scroll";

        /// <summary>Prefab name of the Scroll of Revival.</summary>
        public const string WrittenPrefab = "vc_revival_scroll";

        private const string SkillId = "enchanter.40.scroll";

        internal static void CreateItems()
        {
            CustomScrollIcon(RevivalAid.CreateItem(BlankPrefab, "LeatherScraps", "Blank Scroll", "An unmarked page. An Enchanter can write on it.",
                SkillId, ItemDrop.ItemData.ItemType.Misc, 1f, "Coal", "enchanter", "piece_workbench"));
            CustomScrollIcon(RevivalAid.CreateItem(WrittenPrefab, "LeatherScraps", "Scroll of Revival",
                "A written scroll. Use it on a fallen ally. They stand at 45% health. The scroll is destroyed.",
                SkillId, ItemDrop.ItemData.ItemType.Consumable, 1f, null, null));
        }

        // Both scroll items show a drawn scroll from icons/revival_scroll.png instead of the Inscribe Scroll skill symbol.
        private static void CustomScrollIcon(Jotunn.Entities.CustomItem custom)
        {
            if (custom == null || custom.ItemDrop == null || GUIManager.IsHeadless())
            {
                return;
            }

            string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string path = Path.Combine(folder ?? string.Empty, "icons", "revival_scroll.png");
            if (!File.Exists(path))
            {
                return;
            }

            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!SkillIcons.TryLoadImage(texture, File.ReadAllBytes(path)))
            {
                return;
            }

            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            custom.ItemDrop.m_itemData.m_shared.m_icons = new[]
            {
                Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f)
            };
        }

        internal static bool CanInscribe(Player player)
        {
            if (RevivalAid.Carried(player, BlankPrefab) != null)
            {
                return true;
            }

            EffectVisuals.Say(player, RevivalAid.Carried(player, WrittenPrefab) != null ? "That scroll is already written." : "You need a Blank Scroll.");
            return false;
        }

        internal static bool HasBlank(Player player)
        {
            return RevivalAid.Carried(player, BlankPrefab) != null;
        }

        /// <summary>
        /// Turns the Blank Scroll this writing started with into a Scroll of Revival.
        /// </summary>
        /// <param name="player">The Enchanter who finished writing.</param>
        /// <param name="blank">The Blank Scroll recorded when the writing began.</param>
        /// <returns>True when the scroll was written.</returns>
        internal static bool Finish(Player player, ItemDrop.ItemData blank)
        {
            if (blank == null || !RevivalAid.Is(blank, BlankPrefab) || !RevivalAid.Carries(player, blank))
            {
                return false;
            }

            if (blank == null)
            {
                return false;
            }

            bool made;
            RevivalAid.Replace(player, blank, WrittenPrefab, out made);
            if (made)
            {
                EffectVisuals.Say(player, "The scroll is written.");
            }

            return made;
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UseItem))]
        private static class UsePatch
        {
            private static bool Prefix(Humanoid __instance, Inventory inventory, ItemDrop.ItemData item)
            {
                bool blank = RevivalAid.Is(item, BlankPrefab);
                if (!blank && !RevivalAid.Is(item, WrittenPrefab))
                {
                    return true;
                }

                Player player = __instance as Player;
                if (player == null || player != Player.m_localPlayer)
                {
                    return false;
                }

                if ((inventory != null && inventory != player.GetInventory()) || !RevivalAid.Carries(player, item))
                {
                    return false;
                }

                if (RevivalAid.Down(player) || FeignBody.Active(player))
                {
                    return false;
                }

                if (blank)
                {
                    EffectVisuals.Say(player, "The scroll is blank.");
                }
                else
                {
                    RevivalAid.BeginUse(player, item, "Scroll of Revival", false);
                }

                return false;
            }
        }

        // Only a finished channel may use up a scroll.
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeItem))]
        private static class ConsumePatch
        {
            private static bool Prefix(ItemDrop.ItemData item, ref bool __result)
            {
                if (!RevivalAid.Is(item, WrittenPrefab))
                {
                    return true;
                }

                __result = false;
                return false;
            }
        }
    }
}
