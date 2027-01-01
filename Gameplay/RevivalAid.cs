using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Shared pieces of Druid Rebirth, the Rune of Revival, and the Scroll of Revival: finding and reviving a
    /// fallen ally, the four second item channel, and the custom items and class-gated recipes.
    /// None of this uses the single Resurrection channel in <see cref="Rescue"/>.
    /// </summary>
    public static class RevivalAid
    {
        /// <summary>How close the fallen ally must be when a revival starts.</summary>
        public const float Range = 5f;

        /// <summary>Share of maximum health the ally stands up with.</summary>
        public const float HealFraction = 0.45f;

        /// <summary>Share of lost skill experience given back, the same as the Revive spell.</summary>
        public const float SkillRestore = ReviveSkills.ReviveRestore;

        /// <summary>
        /// Tooltip sentence saying how much lost skill experience a finished Rune of Revival or Scroll of Revival gives back,
        /// read from <see cref="SkillRestore"/>.
        /// </summary>
        internal static string RestoreTip()
        {
            return "Restores " + Mathf.RoundToInt(SkillRestore * 100f).ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "% of lost skill experience.";
        }

        /// <summary>Length of the channel when a finished rune or scroll is used.</summary>
        public const float UseSeconds = 4f;

        /// <summary>Class level needed to craft and inscribe.</summary>
        public const int CraftLevel = 40;

        internal sealed class Target
        {
            public long Id;
            public Player Practice;
            public bool IsPractice;
        }

        private sealed class Gate
        {
            public string Prefab;
            public string ClassId;
        }

        private static readonly List<Gate> gates = new List<Gate>();

        private static Player user;
        private static ItemDrop.ItemData usedItem;
        private static Target usedTarget;
        private static string usedName = string.Empty;
        private static bool needsHeld;
        private static float started;
        private static float ends;

        /// <summary>
        /// Hooks up the Rune of Revival and Scroll of Revival items. Call once when the plugin loads.
        /// </summary>
        public static void Register()
        {
            PrefabManager.OnVanillaPrefabsAvailable += CreateItems;
        }

        private static void CreateItems()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= CreateItems;
            try
            {
                RuneOfRevival.CreateItems();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not create the rune items: " + ex);
            }

            try
            {
                ScrollOfRevival.CreateItems();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not create the scroll items: " + ex);
            }

            try
            {
                RecallItems.CreateItems();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not create the recall items: " + ex);
            }
        }

        // ---- Fallen allies ----

        internal static Target FindTarget(Player caster)
        {
            Player best = null;
            float bestDist = Range;
            Player practice = DownedBody.PracticeDowned();
            if (practice != null && practice != caster)
            {
                float dist = Vector3.Distance(caster.transform.position, DownedBody.BodyPosition(practice));
                if (dist <= bestDist)
                {
                    best = practice;
                    bestDist = dist;
                }
            }

            List<Player> players = GameRefs.Players;
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    Player other = players[i];
                    if (other == null || other == caster || other == practice || !DownedBody.IsDowned(other))
                    {
                        continue;
                    }

                    float dist = Vector3.Distance(caster.transform.position, DownedBody.BodyPosition(other));
                    if (dist <= bestDist)
                    {
                        best = other;
                        bestDist = dist;
                    }
                }
            }

            if (best == null)
            {
                EffectVisuals.Say(caster, "No fallen ally here.");
                return null;
            }

            Target target = new Target();
            target.Id = best.GetPlayerID();
            target.IsPractice = DownedBody.IsPracticeDowned(best);
            target.Practice = target.IsPractice ? best : null;
            return target;
        }

        internal static bool Revive(Player caster, Target target, float heal)
        {
            if (caster == null || target == null)
            {
                return false;
            }

            Player ally = null;
            if (target.IsPractice)
            {
                ally = target.Practice;
                if (ally == null || !DownedBody.IsPracticeDowned(ally))
                {
                    return false;
                }
            }
            else
            {
                List<Player> players = GameRefs.Players;
                for (int i = 0; players != null && i < players.Count; i++)
                {
                    if (players[i] != null && players[i] != caster && players[i].GetPlayerID() == target.Id && DownedBody.IsDowned(players[i]))
                    {
                        ally = players[i];
                        break;
                    }
                }

                if (ally == null)
                {
                    return false;
                }
            }

            string who = caster.GetPlayerName();
            Vector3 at = DownedBody.BodyPosition(ally);
            if (target.IsPractice)
            {
                DownedBody.RevivePractice(ally, who, heal, SkillRestore);
            }
            else
            {
                DownedBody.RequestRevive(ally.GetPlayerID(), who, heal, SkillRestore);
            }

            EffectVisuals.Flash(at, "gold", 6f);
            return true;
        }

        internal static bool Down(Player player)
        {
            return player == null || player != Player.m_localPlayer || player.IsDead() || DownedBody.IsDowned(player);
        }

        // ---- The four second item channel ----

        internal static bool Using
        {
            get { return ends > 0f; }
        }

        internal static void BeginUse(Player player, ItemDrop.ItemData item, string label, bool held)
        {
            if (Down(player) || FeignBody.Active(player) || Using)
            {
                return;
            }

            Target target = FindTarget(player);
            if (target == null)
            {
                return;
            }

            user = player;
            usedItem = item;
            usedTarget = target;
            usedName = label;
            needsHeld = held;
            started = Time.time;
            ends = started + UseSeconds;
        }

        /// <summary>
        /// Finishes the rune or scroll channel when its time is up. Walking and hits leave it alone.
        /// Dying, leaving the world, or putting the item away ends it and keeps the item.
        /// </summary>
        public static void Tick()
        {
            if (!Using)
            {
                return;
            }

            if (Down(user) || !Carries(user, usedItem) || (needsHeld && user.GetCurrentWeapon() != usedItem))
            {
                Clear();
                return;
            }

            if (Time.time < ends)
            {
                return;
            }

            Player player = user;
            ItemDrop.ItemData item = usedItem;
            Target target = usedTarget;
            Clear();
            if (Revive(player, target, HealFraction))
            {
                Take(player, item);
            }
        }

        private static void Clear()
        {
            user = null;
            usedItem = null;
            usedTarget = null;
            ends = 0f;
        }

        /// <summary>
        /// The rune or scroll channel this player is running, for the cast bar.
        /// </summary>
        /// <param name="player">The player using the item. Null is nobody.</param>
        /// <param name="name">The item name printed on the bar.</param>
        /// <param name="fraction">How far the channel has come, from 0 at the start to 1 at the end.</param>
        /// <param name="left">Seconds still left.</param>
        /// <returns>False when that player is not using a rune or scroll.</returns>
        public static bool Channel(Player player, out string name, out float fraction, out float left)
        {
            name = string.Empty;
            fraction = 0f;
            left = 0f;
            if (!Using || player == null || player != user)
            {
                return false;
            }

            float span = ends - started;
            left = Mathf.Max(0f, ends - Time.time);
            fraction = span <= 0.05f ? 1f : Mathf.Clamp01(1f - (left / span));
            name = usedName;
            return true;
        }

        // ---- Items ----

        internal static bool Is(ItemDrop.ItemData item, string prefab)
        {
            return item != null && item.m_dropPrefab != null && item.m_dropPrefab.name == prefab;
        }

        internal static bool Carries(Player player, ItemDrop.ItemData item)
        {
            Inventory inventory = player != null ? player.GetInventory() : null;
            return inventory != null && item != null && inventory.ContainsItem(item);
        }

        internal static ItemDrop.ItemData Carried(Player player, string prefab)
        {
            Inventory inventory = player != null ? player.GetInventory() : null;
            if (inventory == null)
            {
                return null;
            }

            List<ItemDrop.ItemData> items = inventory.GetAllItems();
            for (int i = 0; i < items.Count; i++)
            {
                if (Is(items[i], prefab))
                {
                    return items[i];
                }
            }

            return null;
        }

        internal static void Take(Player player, ItemDrop.ItemData item)
        {
            if (player.IsItemEquiped(item))
            {
                player.UnequipItem(item, false);
            }

            player.GetInventory().RemoveItem(item);
        }

        // Swaps one blank item for its finished form. Returns the finished item when it landed in the inventory.
        internal static ItemDrop.ItemData Replace(Player player, ItemDrop.ItemData blank, string prefab, out bool made)
        {
            made = false;
            GameObject source = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
            ItemDrop drop = source != null ? source.GetComponent<ItemDrop>() : null;
            if (drop == null || !Carries(player, blank))
            {
                return null;
            }

            ItemDrop.ItemData item = drop.m_itemData.Clone();
            item.m_dropPrefab = source;
            item.m_stack = 1;
            item.m_quality = 1;
            item.m_equipped = false;
            item.m_worldLevel = blank.m_worldLevel;
            item.m_cheated = blank.m_cheated;
            item.m_pickedUp = true;
            item.m_crafterID = player.GetPlayerID();
            item.m_crafterName = player.GetPlayerName();

            Vector2i slot = blank.m_gridPos;
            Take(player, blank);
            made = true;
            Inventory inventory = player.GetInventory();
            if (inventory.AddItem(item, slot) || inventory.AddItem(item))
            {
                return item;
            }

            ItemDrop.DropItem(item, 1, player.transform.position + Vector3.up, Quaternion.identity);
            return null;
        }

        internal static CustomItem CreateItem(string prefab, string basePrefab, string name, string description, string iconSkill,
            ItemDrop.ItemData.ItemType type, float weight, string ingredient, string crafterClass,
            string craftingStation = null, string extraIngredient = null)
        {
            ItemConfig config = new ItemConfig();
            config.Name = name;
            config.Description = description;
            config.Weight = weight;
            config.StackSize = 1;
            config.Amount = 1;
            // Null keeps the recipe craftable by hand.
            config.CraftingStation = craftingStation;
            if (!GUIManager.IsHeadless())
            {
                SkillDef skill = SkillCatalog.Find(iconSkill);
                Sprite icon = skill != null ? SkillIcons.SpriteFor(skill) : null;
                if (icon != null)
                {
                    config.Icon = icon;
                }
            }

            if (!string.IsNullOrEmpty(ingredient))
            {
                config.AddRequirement(ingredient, 1, 0);
            }

            if (!string.IsNullOrEmpty(extraIngredient))
            {
                config.AddRequirement(extraIngredient, 1, 0);
            }

            CustomItem custom = new CustomItem(prefab, basePrefab, config);
            if (custom.ItemDrop == null)
            {
                Debug.LogWarning("Valheim Classes could not clone " + basePrefab + " for " + prefab + ".");
                return null;
            }

            ItemDrop.ItemData data = custom.ItemDrop.m_itemData;
            ItemDrop.ItemData.SharedData shared = data.m_shared;
            data.m_stack = 1;
            shared.m_itemType = type;
            shared.m_maxStackSize = 1;
            shared.m_maxQuality = 1;
            shared.m_weight = weight;
            shared.m_value = 0;
            shared.m_teleportable = true;
            shared.m_useDurability = false;
            shared.m_canBeReparied = false;
            shared.m_damages = new HitData.DamageTypes();
            shared.m_damagesPerLevel = new HitData.DamageTypes();
            shared.m_attackForce = 0f;
            shared.m_backstabBonus = 1f;
            shared.m_blockPower = 0f;
            shared.m_deflectionForce = 0f;
            shared.m_food = 0f;
            shared.m_foodStamina = 0f;
            shared.m_foodEitr = 0f;
            shared.m_consumeStatusEffect = null;
            shared.m_buildPieces = null;
            if (shared.m_attack == null)
            {
                shared.m_attack = new Attack();
            }

            if (shared.m_secondaryAttack == null)
            {
                shared.m_secondaryAttack = new Attack();
            }

            // No vanilla swing: the attack button is handled by the rune itself.
            shared.m_attack.m_attackAnimation = string.Empty;
            shared.m_secondaryAttack.m_attackAnimation = string.Empty;
            shared.m_attack.m_attackStamina = 0f;
            shared.m_secondaryAttack.m_attackStamina = 0f;

            if (!string.IsNullOrEmpty(ingredient))
            {
                Gate gate = new Gate();
                gate.Prefab = prefab;
                gate.ClassId = crafterClass;
                gates.Add(gate);
            }

            ItemManager.Instance.AddItem(custom);
            return custom;
        }

        private static Gate GateFor(Recipe recipe)
        {
            if (recipe == null || recipe.m_item == null)
            {
                return null;
            }

            for (int i = 0; i < gates.Count; i++)
            {
                if (recipe.m_item.gameObject.name == gates[i].Prefab)
                {
                    return gates[i];
                }
            }

            return null;
        }

        private static bool MayCraft(Player player, Gate gate)
        {
            return player != null && player == Player.m_localPlayer
                && ClassSave.GetClassId(player) == gate.ClassId && Progress.GetLevel(player) >= CraftLevel;
        }

        [HarmonyPatch(typeof(Player), nameof(Player.GetAvailableRecipes))]
        private static class RecipeListPatch
        {
            // Eligibility is read live, so the recipe follows the current class and level.
            private static void Postfix(Player __instance, ref List<Recipe> available)
            {
                if (gates.Count == 0 || available == null || ObjectDB.instance == null)
                {
                    return;
                }

                for (int i = available.Count - 1; i >= 0; i--)
                {
                    Gate gate = GateFor(available[i]);
                    if (gate != null && !MayCraft(__instance, gate))
                    {
                        available.RemoveAt(i);
                    }
                }

                List<Recipe> all = ObjectDB.instance.m_recipes;
                for (int i = 0; i < all.Count; i++)
                {
                    Recipe recipe = all[i];
                    Gate gate = GateFor(recipe);
                    if (gate != null && recipe.m_enabled && MayCraft(__instance, gate) && !available.Contains(recipe)
                        && __instance.RequiredCraftingStation(recipe, 1, false))
                    {
                        available.Add(recipe);
                    }
                }
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.HaveRequirements), new System.Type[] { typeof(Recipe), typeof(bool), typeof(int), typeof(int) })]
        private static class RecipeGatePatch
        {
            private static bool Prefix(Player __instance, Recipe recipe, ref bool __result)
            {
                Gate gate = gates.Count == 0 ? null : GateFor(recipe);
                if (gate == null || MayCraft(__instance, gate))
                {
                    return true;
                }

                __result = false;
                return false;
            }
        }
    }
}
