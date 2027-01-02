using HarmonyLib;
using Jotunn.Entities;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Wizard Rune of Recall and Enchanter Scroll of Recall items, plus their 60 s -> 10 s inscription helpers.
    /// Uses the same blank Rune Stone and Blank Scroll pipeline as Rune of Revival and Scroll of Revival.
    /// </summary>
    public static class RecallItems
    {
        /// <summary>Catalog op for Wizard Inscribe Rune of Recall.</summary>
        public const string RuneOp = "inscriberecall";

        /// <summary>Catalog op for Enchanter Inscribe Scroll of Recall.</summary>
        public const string ScrollOp = "scrollrecall";

        /// <summary>Prefab name of the finished Rune of Recall.</summary>
        public const string RunePrefab = "vc_recall_rune";

        /// <summary>Prefab name of the finished Scroll of Recall.</summary>
        public const string ScrollPrefab = "vc_recall_scroll";

        private const string RuneSkillId = "wizard.25.inscribe_recall";
        private const string ScrollSkillId = "enchanter.25.scroll_recall";
        private const int UnlockLevel = 25;
        private static float lastPress = -10f;

        /// <summary>
        /// Crafting time in seconds: 60 s at unlock level (25), dropping linearly with class level to 10 s at level 80.
        /// </summary>
        /// <param name="player">The casting player, or null for the base 60 s unlock time.</param>
        /// <returns>Cast time in seconds, clamped between 10 and 60.</returns>
        public static float CraftSeconds(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : UnlockLevel;
            float t = Mathf.Clamp01((level - UnlockLevel) / (80f - UnlockLevel));
            return Mathf.Lerp(60f, 10f, t);
        }

        /// <summary>
        /// True when the skill is either Inscribe Rune of Recall or Inscribe Scroll of Recall.
        /// </summary>
        /// <param name="skill">The skill definition to check.</param>
        /// <returns>True for either recall-inscription op.</returns>
        internal static bool IsRecallCraft(SkillDef skill)
        {
            return skill != null && (skill.Op == RuneOp || skill.Op == ScrollOp);
        }

        /// <summary>
        /// True when the player currently holds a Rune of Recall or Scroll of Recall in their inventory.
        /// </summary>
        /// <param name="player">The player to inspect.</param>
        /// <returns>True when either recall item is carried.</returns>
        internal static bool CarriesRecallItem(Player player)
        {
            if (player == null || player.GetInventory() == null)
            {
                return false;
            }

            foreach (ItemDrop.ItemData item in player.GetInventory().GetAllItems())
            {
                if (RevivalAid.Is(item, RunePrefab) || RevivalAid.Is(item, ScrollPrefab))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Registers the Rune of Recall and Scroll of Recall custom items once prefabs are ready.
        /// </summary>
        internal static void CreateItems()
        {
            PrepareRune(RevivalAid.CreateItem(
                RunePrefab,
                "Stone",
                "Rune of Recall",
                "A sealed recall rune. Hold it and use it to return to your Grounding Stone or spawn bed. The rune is destroyed.",
                RuneSkillId,
                ItemDrop.ItemData.ItemType.OneHandedWeapon,
                2f,
                null,
                null));

            PrepareScroll(RevivalAid.CreateItem(
                ScrollPrefab,
                "LeatherScraps",
                "Scroll of Recall",
                "A written recall scroll. Hold it and use it to return to your Grounding Stone or spawn bed. The scroll is destroyed.",
                ScrollSkillId,
                ItemDrop.ItemData.ItemType.OneHandedWeapon,
                1f,
                null,
                null));
        }

        private static void PrepareRune(CustomItem custom)
        {
            if (custom == null)
            {
                return;
            }

            ItemDrop.ItemData.SharedData shared = custom.ItemDrop.m_itemData.m_shared;
            shared.m_animationState = ItemDrop.ItemData.AnimationState.Unarmed;
            shared.m_skillType = Skills.SkillType.Unarmed;
            shared.m_equipDuration = 0f;
        }

        private static void PrepareScroll(CustomItem custom)
        {
            if (custom == null)
            {
                return;
            }

            ItemDrop.ItemData.SharedData shared = custom.ItemDrop.m_itemData.m_shared;
            shared.m_animationState = ItemDrop.ItemData.AnimationState.Unarmed;
            shared.m_skillType = Skills.SkillType.Unarmed;
            shared.m_equipDuration = 0f;
        }

        internal static bool CanInscribe(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return false;
            }

            if (skill.Op == RuneOp)
            {
                return RuneOfRevival.CanInscribe(player);
            }

            if (skill.Op == ScrollOp)
            {
                return ScrollOfRevival.CanInscribe(player);
            }

            return false;
        }

        internal static ItemDrop.ItemData HeldBlank(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return null;
            }

            if (skill.Op == RuneOp)
            {
                return RuneOfRevival.HeldEmpty(player);
            }

            if (skill.Op == ScrollOp)
            {
                return ScrollOfRevival.HeldBlank(player);
            }

            return null;
        }

        internal static bool Finish(Player player, SkillDef skill, ItemDrop.ItemData blank)
        {
            if (player == null || skill == null || blank == null)
            {
                return false;
            }

            if (HeldBlank(player, skill) != blank)
            {
                return false;
            }

            string targetPrefab = skill.Op == RuneOp ? RunePrefab : ScrollPrefab;
            bool made;
            ItemDrop.ItemData finished = RevivalAid.Replace(player, blank, targetPrefab, out made);
            if (!made || finished == null)
            {
                return false;
            }

            if (skill.Op == ScrollOp)
            {
                EnchantmentSkill.Train(player, 1.0f);
            }

            EffectVisuals.Flash(player.transform.position + Vector3.up, skill.Op == RuneOp ? "blue" : "violet", 3.5f);
            EffectVisuals.Say(player, skill.Op == RuneOp ? "Rune of Recall inscribed." : "Scroll of Recall written.");
            return true;
        }

        private static bool TryUseRecallItem(Player player)
        {
            if (player == null || player != Player.m_localPlayer || player.IsDead())
            {
                return false;
            }

            ItemDrop.ItemData held = player.GetCurrentWeapon();
            bool isRune = RevivalAid.Is(held, RunePrefab);
            bool isScroll = RevivalAid.Is(held, ScrollPrefab);
            if (!isRune && !isScroll)
            {
                return false;
            }

            if (Time.time - lastPress < 0.75f)
            {
                return true;
            }

            lastPress = Time.time;

            Vector3 spot;
            bool stoneGone;
            if (Grounding.TryGet(player, out spot, out stoneGone))
            {
                if (ArcaneTravel.Go(player, spot, player.transform.rotation))
                {
                    ConsumeOne(player, held);
                }

                return true;
            }

            PlayerProfile profile = Game.instance != null ? Game.instance.GetPlayerProfile() : null;
            if (profile != null && profile.HaveCustomSpawnPoint())
            {
                Vector3 dest = profile.GetCustomSpawnPoint();
                if (ArcaneTravel.Go(player, dest, player.transform.rotation))
                {
                    ConsumeOne(player, held);
                }

                return true;
            }

            EffectVisuals.Say(player, stoneGone ? "Your Grounding Stone was destroyed and you have no spawn bed." : "You are not grounded to a Grounding Stone and have no spawn bed.");
            return true;
        }

        private static void ConsumeOne(Player player, ItemDrop.ItemData held)
        {
            if (player == null || held == null || player.GetInventory() == null)
            {
                return;
            }

            player.UnequipItem(held, false);
            player.GetInventory().RemoveOneItem(held);
        }

        [HarmonyPatch(typeof(Player), "PlayerAttackInput")]
        private static class UseRecallItemPatch
        {
            // Player.PlayerAttackInput only receives dt; attack input is stored on the character.
            private static bool Prefix(Player __instance, bool ___m_attack, bool ___m_secondaryAttack)
            {
                if (!___m_attack && !___m_secondaryAttack)
                {
                    return true;
                }

                return !TryUseRecallItem(__instance);
            }
        }
    }
}
