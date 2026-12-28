using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Crafting and travel secondaries. Ranks cap at 10. Rates stay small on purpose.
    /// </summary>
    public static class Fieldwork
    {
        private static readonly Dictionary<int, float> smeltTime = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> tameTime = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> pregTime = new Dictionary<int, float>();
        private static readonly Dictionary<int, int> loveNeed = new Dictionary<int, int>();
        private static readonly Dictionary<int, float> cartMass = new Dictionary<int, float>();
        private static float ranksUntil;
        private static int handlerRank;
        private static int packerRank;
        private static int sailorRank;

        /// <summary>
        /// Reads the travel and husbandry ranks twice a second. Per-creature updates must not parse saves on their own.
        /// </summary>
        private static void RefreshRanks()
        {
            if (Time.time < ranksUntil)
            {
                return;
            }

            ranksUntil = Time.time + 0.5f;
            handlerRank = MaxRank("handler");
            packerRank = MaxRank("packer");
            sailorRank = MaxRank("sailor");
        }

        private static int MaxRank(string id)
        {
            int best = 0;
            if (GameRefs.Players == null)
            {
                return 0;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player == null || player.IsDead() || GameRefs.IsDummy(player))
                {
                    continue;
                }

                best = Mathf.Max(best, Progress.SecondaryRank(player, id));
            }

            return best;
        }

        /// <summary>
        /// Speeds smelters and kilns near a smith. Fermenters and cooking stations are left alone.
        /// The server calls this once a second. The original time is cached so the bonus does not compound.
        /// </summary>
        public static void TickSmelters()
        {
            Smelter[] all = Object.FindObjectsOfType<Smelter>();
            for (int i = 0; i < all.Length; i++)
            {
                Smelter smelter = all[i];
                if (smelter == null)
                {
                    continue;
                }

                int id = smelter.GetInstanceID();
                if (!smeltTime.ContainsKey(id))
                {
                    smeltTime[id] = smelter.m_secPerProduct;
                }

                float original = smeltTime[id];
                if (original <= 0f)
                {
                    continue;
                }

                int rank = NearbyRank(smelter.transform.position, "smith", 12f);
                smelter.m_secPerProduct = rank > 0 ? original / (1f + (rank * 0.04f)) : original;
            }
        }

        private static int NearbyRank(Vector3 pos, string secondary, float radius)
        {
            int best = 0;
            if (GameRefs.Players == null)
            {
                return 0;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player == null || player.IsDead() || GameRefs.IsDummy(player))
                {
                    continue;
                }

                if (Vector3.Distance(player.transform.position, pos) > radius)
                {
                    continue;
                }

                best = Mathf.Max(best, Progress.SecondaryRank(player, secondary));
            }

            return best;
        }

        /// <summary>
        /// Mason lowers hammer, hoe, and cultivator stamina. Build actions spend stamina through GetBuildStamina, and hoe and cultivator swings spend it through Attack.GetAttackStamina.
        /// </summary>
        public static class MasonTools
        {
            /// <summary>
            /// True when the item is a hammer, hoe, or cultivator.
            /// </summary>
            /// <param name="weapon">The equipped item.</param>
            /// <returns>True when Mason applies to this item.</returns>
            public static bool IsMasonTool(ItemDrop.ItemData weapon)
            {
                if (weapon == null)
                {
                    return false;
                }

                string name = string.Empty;
                if (weapon.m_dropPrefab != null)
                {
                    name = weapon.m_dropPrefab.name;
                }

                if (weapon.m_shared != null && weapon.m_shared.m_name != null)
                {
                    name = name + " " + weapon.m_shared.m_name;
                }

                string lower = name.ToLowerInvariant();
                return lower.Contains("hammer") || lower.Contains("hoe") || lower.Contains("cultivator");
            }

            /// <summary>
            /// Scales a tool stamina cost by the player's Mason rank.
            /// </summary>
            /// <param name="player">The player spending stamina.</param>
            /// <param name="weapon">The tool being used.</param>
            /// <param name="cost">The stamina cost to scale.</param>
            public static void Scale(Player player, ItemDrop.ItemData weapon, ref float cost)
            {
                if (player == null || !IsMasonTool(weapon))
                {
                    return;
                }

                int rank = Progress.SecondaryRank(player, "mason");
                if (rank > 0)
                {
                    cost *= Mathf.Clamp(1f - (rank * 0.04f), 0.2f, 1f);
                }
            }
        }

        /// <summary>Mason discount for placing, repairing, and removing pieces.</summary>
        [HarmonyPatch(typeof(Player), "GetBuildStamina")]
        public static class MasonBuildPatch
        {
            /// <summary>Reduces the build stamina cost.</summary>
            /// <param name="__instance">The building player.</param>
            /// <param name="__result">The build stamina cost.</param>
            public static void Postfix(Player __instance, ref float __result)
            {
                if (__instance == null)
                {
                    return;
                }

                MasonTools.Scale(__instance, __instance.GetCurrentWeapon(), ref __result);
            }
        }

        /// <summary>Mason discount for hoe and cultivator swings.</summary>
        [HarmonyPatch(typeof(Attack), "GetAttackStamina")]
        public static class MasonAttackPatch
        {
            /// <summary>Reduces the attack stamina cost when the weapon is a Mason tool.</summary>
            /// <param name="__instance">The attack being started.</param>
            /// <param name="__result">The attack stamina cost.</param>
            public static void Postfix(Attack __instance, ref float __result)
            {
                if (__instance == null)
                {
                    return;
                }

                Player player = Player.m_localPlayer;
                ItemDrop.ItemData weapon = __instance.GetWeapon();
                if (player == null || weapon == null || player.GetCurrentWeapon() != weapon)
                {
                    return;
                }

                MasonTools.Scale(player, weapon, ref __result);
            }
        }

        /// <summary>
        /// Smith: when crafting or upgrading at a crafting station, each unit of each material actually consumed
        /// rolls a 4% chance per Smith rank to be saved and returned to the inventory.
        /// Building pieces (quality level 0) is not affected.
        /// </summary>
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeResources))]
        public static class SmithPatch
        {
            /// <summary>Chance for one material unit to be saved, per Smith rank.</summary>
            private const float SaveChancePerRank = 0.04f;

            /// <summary>
            /// Rolls the Smith save chance once for every unit of every material the craft or upgrade consumed.
            /// </summary>
            /// <param name="__instance">The player who crafted or upgraded.</param>
            /// <param name="requirements">The recipe materials that were consumed.</param>
            /// <param name="qualityLevel">Quality of the crafted item; 1 for a new craft, 2 or more for an upgrade, 0 for building.</param>
            /// <param name="multiplier">Number of copies crafted at once.</param>
            public static void Postfix(Player __instance, Piece.Requirement[] requirements, int qualityLevel, int multiplier)
            {
                if (__instance == null || requirements == null || qualityLevel < 1)
                {
                    return;
                }

                CraftingStation station = __instance.GetCurrentCraftingStation();
                if (station == null)
                {
                    return;
                }

                int rank = Progress.SecondaryRank(__instance, "smith");
                if (rank <= 0 || __instance.GetInventory() == null)
                {
                    return;
                }

                int copies = multiplier < 1 ? 1 : multiplier;
                float chance = Mathf.Clamp01(rank * SaveChancePerRank);
                for (int i = 0; i < requirements.Length; i++)
                {
                    Piece.Requirement req = requirements[i];
                    if (req == null || req.m_resItem == null || req.m_resItem.gameObject == null)
                    {
                        continue;
                    }

                    // Match Player.ConsumeResources: an upgrader station only consumes upgrader resources, and any other station only the rest.
                    if (station.m_upgrader != req.m_upgraderResource)
                    {
                        continue;
                    }

                    int units = req.GetAmount(qualityLevel) * copies;
                    int saved = 0;
                    for (int u = 0; u < units; u++)
                    {
                        if (Random.value < chance)
                        {
                            saved++;
                        }
                    }

                    if (saved > 0)
                    {
                        __instance.GetInventory().AddItem(req.m_resItem.gameObject, saved);
                    }
                }
            }
        }

        [HarmonyPatch(typeof(Ship), nameof(Ship.CustomFixedUpdate))]
        public static class SailPatch
        {
            public static void Postfix(Ship __instance)
            {
                RefreshRanks();
                if (__instance == null || sailorRank <= 0 || __instance.GetSpeed() < 0.3f || GameRefs.Players == null)
                {
                    return;
                }

                int rank = 0;
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Player player = GameRefs.Players[i];
                    if (player == null || !__instance.IsPlayerInBoat(player))
                    {
                        continue;
                    }

                    rank = Mathf.Max(rank, Progress.SecondaryRank(player, "sailor"));
                }

                if (rank <= 0)
                {
                    return;
                }

                Rigidbody body = __instance.GetComponent<Rigidbody>();
                if (body == null)
                {
                    return;
                }

                body.AddForce(__instance.transform.forward * (rank * 0.2f), ForceMode.Acceleration);
            }
        }

        [HarmonyPatch(typeof(Vagon), "Update")]
        public static class CartPatch
        {
            public static void Postfix(Vagon __instance)
            {
                RefreshRanks();
                if (__instance == null || GameRefs.Players == null)
                {
                    return;
                }

                if (packerRank <= 0)
                {
                    float stored;
                    if (cartMass.TryGetValue(__instance.GetInstanceID(), out stored))
                    {
                        __instance.m_baseMass = stored;
                    }

                    return;
                }

                int id = __instance.GetInstanceID();
                if (!cartMass.ContainsKey(id))
                {
                    cartMass[id] = __instance.m_baseMass;
                }

                float original = cartMass[id];
                int rank = 0;
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Player player = GameRefs.Players[i];
                    if (player != null && __instance.IsAttached(player))
                    {
                        rank = Mathf.Max(rank, Progress.SecondaryRank(player, "packer"));
                    }
                }

                __instance.m_baseMass = rank > 0 ? original * (1f - (rank * 0.035f)) : original;
            }
        }

        private static readonly System.Reflection.MethodInfo FloatOwnerMethod = AccessTools.Method(typeof(FishingFloat), "GetOwner");

        /// <summary>
        /// Returns the player whose rod owns a fishing float, or null when the owner is not a player.
        /// </summary>
        /// <param name="fishingFloat">Float to look up.</param>
        /// <returns>The owning player, or null.</returns>
        private static Player FloatOwner(FishingFloat fishingFloat)
        {
            if (fishingFloat == null || FloatOwnerMethod == null)
            {
                return null;
            }

            return FloatOwnerMethod.Invoke(fishingFloat, null) as Player;
        }

        [HarmonyPatch(typeof(FishingFloat), "SetCatch")]
        public static class AnglerBaitPatch
        {
            /// <summary>
            /// Refunds the bait when Angler's 3% per rank chance to not use bait succeeds.
            /// Valheim removes the bait when the rod is cast and only gives it back (ReturnBait) if no fish was hooked.
            /// Hooking a fish sets m_baitConsumed, so the bait is lost from that point; giving one bait back here is the save.
            /// </summary>
            /// <param name="__instance">Float that hooked or released a fish.</param>
            /// <param name="fish">Hooked fish, or null when the catch is released.</param>
            /// <param name="__state">Whether a fish was already hooked before this call.</param>
            public static void Prefix(FishingFloat __instance, Fish fish, out bool __state)
            {
                __state = __instance != null && __instance.GetCatch() != null;
            }

            /// <summary>
            /// Rolls the bait save once, when a fish is first hooked on this float.
            /// </summary>
            /// <param name="__instance">Float that hooked or released a fish.</param>
            /// <param name="fish">Hooked fish, or null when the catch is released.</param>
            /// <param name="__state">Whether a fish was already hooked before this call.</param>
            public static void Postfix(FishingFloat __instance, Fish fish, bool __state)
            {
                if (__instance == null || fish == null || __state)
                {
                    return;
                }

                Player player = FloatOwner(__instance);
                if (player == null || player != Player.m_localPlayer)
                {
                    return;
                }

                int rank = Progress.SecondaryRank(player, "angler");
                if (rank <= 0 || UnityEngine.Random.value >= rank * 0.03f)
                {
                    return;
                }

                string bait = __instance.GetBait();
                GameObject prefab = string.IsNullOrEmpty(bait) || ZNetScene.instance == null ? null : ZNetScene.instance.GetPrefab(bait);
                if (prefab == null)
                {
                    return;
                }

                if (!player.GetInventory().AddItem(prefab, 1))
                {
                    ItemDrop dropped = ItemDrop.DropItem(prefab.GetComponent<ItemDrop>().m_itemData.Clone(), 1, player.transform.position + (Vector3.up * 0.5f), Quaternion.identity);
                    if (dropped != null)
                    {
                        dropped.m_itemData.m_stack = 1;
                    }
                }

                player.Message(MessageHud.MessageType.TopLeft, "Angler: bait saved");
            }
        }

        [HarmonyPatch(typeof(FishingFloat), nameof(FishingFloat.Catch))]
        public static class AnglerQualityPatch
        {
            /// <summary>
            /// Raises a reeled-in fish's quality by 1 when Angler's 1% per rank chance succeeds, before it enters the inventory.
            /// Only FishingFloat.Catch is hooked, so picking a dropped fish up from the ground never rerolls its quality.
            /// </summary>
            /// <param name="fish">Fish being reeled in.</param>
            /// <param name="owner">Character that owns the rod.</param>
            public static void Prefix(Fish fish, Character owner)
            {
                Player player = owner as Player;
                if (fish == null || player == null || player != Player.m_localPlayer)
                {
                    return;
                }

                int rank = Progress.SecondaryRank(player, "angler");
                if (rank <= 0 || UnityEngine.Random.value >= rank * 0.01f)
                {
                    return;
                }

                ItemDrop itemDrop = fish.GetComponent<ItemDrop>();
                if (itemDrop == null || itemDrop.m_itemData == null || itemDrop.m_itemData.m_shared == null)
                {
                    return;
                }

                int max = Mathf.Max(1, itemDrop.m_itemData.m_shared.m_maxQuality);
                if (itemDrop.m_itemData.m_quality >= max)
                {
                    return;
                }

                itemDrop.SetQuality(itemDrop.m_itemData.m_quality + 1);
                player.Message(MessageHud.MessageType.TopLeft, "Angler: better fish");
            }
        }

        [HarmonyPatch(typeof(Tameable), nameof(Tameable.Update))]
        public static class HandlerPatch
        {
            public static void Postfix(Tameable __instance)
            {
                if (__instance == null)
                {
                    return;
                }

                RefreshRanks();
                int id = __instance.GetInstanceID();
                if (handlerRank <= 0)
                {
                    float stored;
                    if (tameTime.TryGetValue(id, out stored))
                    {
                        __instance.m_tamingTime = stored;
                    }

                    return;
                }
                if (!tameTime.ContainsKey(id))
                {
                    tameTime[id] = __instance.m_tamingTime;
                }

                int rank = NearbyRank(__instance.transform.position, "handler", 16f);
                float tame = tameTime[id];
                if (tame > 0f)
                {
                    __instance.m_tamingTime = rank > 0 ? tame / (1f + (rank * 0.05f)) : tame;
                }

                Procreation born = __instance.GetComponent<Procreation>();
                if (born == null)
                {
                    return;
                }

                if (!pregTime.ContainsKey(id))
                {
                    pregTime[id] = born.m_pregnancyDuration;
                    loveNeed[id] = born.m_requiredLovePoints;
                }

                float preg = pregTime[id];
                int love = loveNeed[id];
                if (rank > 0)
                {
                    float factor = 1f + (rank * 0.05f);
                    born.m_pregnancyDuration = preg > 0f ? Mathf.Max(1f, preg / factor) : preg;
                    born.m_requiredLovePoints = Mathf.Max(1, Mathf.RoundToInt(love / factor));
                }
                else
                {
                    born.m_pregnancyDuration = preg;
                    born.m_requiredLovePoints = love;
                }
            }
        }

        /// <summary>
        /// Taming counts down a stored remaining time and ignores m_tamingTime, so Handler speeds the countdown itself.
        /// </summary>
        [HarmonyPatch(typeof(Tameable), "DecreaseRemainingTime")]
        public static class HandlerTamePatch
        {
            /// <summary>Speeds taming while a Handler is nearby.</summary>
            /// <param name="__instance">The creature being tamed.</param>
            /// <param name="time">Seconds removed from the remaining taming time.</param>
            public static void Prefix(Tameable __instance, ref float time)
            {
                if (__instance == null)
                {
                    return;
                }

                int rank = NearbyRank(__instance.transform.position, "handler", 16f);
                if (rank > 0)
                {
                    time *= 1f + (rank * 0.05f);
                }
            }
        }
    }
}
