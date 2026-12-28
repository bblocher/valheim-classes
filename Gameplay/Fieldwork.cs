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
        private static readonly Dictionary<int, float> hookChance = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> pickedAt = new Dictionary<int, float>();
        private static float ranksUntil;
        private static int handlerRank;
        private static int anglerRank;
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
            anglerRank = MaxRank("angler");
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

        private static int ExtraYield(int rank)
        {
            if (rank <= 0)
            {
                return 0;
            }

            int extra = rank / 5;
            int rest = rank % 5;
            if (rest > 0 && Random.value < rest * 0.2f)
            {
                extra += 1;
            }

            return extra;
        }

        private static bool ForageName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            string lower = name.ToLowerInvariant();
            return lower.Contains("berry") || lower.Contains("mushroom") || lower.Contains("magecap") || lower.Contains("jotunpuffs");
        }

        [HarmonyPatch(typeof(Pickable), nameof(Pickable.Interact))]
        public static class GatherYieldPatch
        {
            /// <summary>
            /// Remembers whether this pickable was still available. Interact returns the interact-animation flag, not whether the pick succeeded.
            /// </summary>
            /// <param name="__instance">The pickable being used.</param>
            /// <param name="__state">True when the pickable had not been picked yet.</param>
            public static void Prefix(Pickable __instance, out bool __state)
            {
                __state = __instance != null && !__instance.GetPicked() && __instance.GetEnabled != 0;
                if (__state && __instance.m_tarPreventsPicking)
                {
                    Floating floating = __instance.GetComponent<Floating>();
                    if (floating != null && floating.IsInTar())
                    {
                        __state = false;
                    }
                }
            }

            public static void Postfix(Pickable __instance, Humanoid character, bool __state)
            {
                if (!__state || __instance == null || __instance.m_itemPrefab == null)
                {
                    return;
                }

                Player player = character as Player;
                if (player == null)
                {
                    return;
                }

                int id = __instance.GetInstanceID();
                float when;
                if (pickedAt.TryGetValue(id, out when) && Time.time - when < 0.75f)
                {
                    return;
                }

                pickedAt[id] = Time.time;

                int extra;
                if (!__instance.m_harvestable && ForageName(__instance.m_itemPrefab.name))
                {
                    extra = ExtraYield(Progress.SecondaryRank(player, "forager"));
                }
                else if (__instance.m_harvestable)
                {
                    extra = ExtraYield(Progress.SecondaryRank(player, "farmer"));
                }
                else
                {
                    return;
                }

                if (extra > 0)
                {
                    player.PickupPrefab(__instance.m_itemPrefab, extra, true);
                }
            }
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

        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeResources))]
        public static class SmithPatch
        {
            public static void Postfix(Player __instance, Piece.Requirement[] requirements, int qualityLevel, int multiplier)
            {
                if (__instance == null || requirements == null || qualityLevel < 2 || __instance.GetCurrentCraftingStation() == null)
                {
                    return;
                }

                int rank = Progress.SecondaryRank(__instance, "smith");
                if (rank <= 0 || __instance.GetInventory() == null)
                {
                    return;
                }

                int copies = multiplier < 1 ? 1 : multiplier;
                float back = rank * 0.04f;
                for (int i = 0; i < requirements.Length; i++)
                {
                    Piece.Requirement req = requirements[i];
                    if (req == null || req.m_resItem == null || req.m_resItem.gameObject == null)
                    {
                        continue;
                    }

                    int each = (req.m_amount + (req.m_amountPerLevel * (qualityLevel - 1))) * copies;
                    float exact = each * back;
                    int refund = Mathf.FloorToInt(exact);
                    if (Random.value < exact - refund)
                    {
                        refund++;
                    }
                    if (refund > 0)
                    {
                        __instance.GetInventory().AddItem(req.m_resItem.gameObject, refund);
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

        [HarmonyPatch(typeof(Fish), nameof(Fish.GetStaminaUse))]
        public static class AnglerStaminaPatch
        {
            public static void Postfix(ref float __result)
            {
                RefreshRanks();
                if (anglerRank <= 0)
                {
                    return;
                }

                Player player = Player.m_localPlayer;
                if (player == null)
                {
                    return;
                }

                int rank = Progress.SecondaryRank(player, "angler");
                if (rank > 0)
                {
                    __result *= Mathf.Clamp(1f - (rank * 0.04f), 0.2f, 1f);
                }
            }
        }

        [HarmonyPatch(typeof(Fish), nameof(Fish.CustomFixedUpdate))]
        public static class AnglerHookPatch
        {
            public static void Postfix(Fish __instance)
            {
                if (__instance == null)
                {
                    return;
                }

                RefreshRanks();
                int id = __instance.GetInstanceID();
                if (anglerRank <= 0)
                {
                    float stored;
                    if (hookChance.TryGetValue(id, out stored))
                    {
                        __instance.m_baseHookChance = stored;
                    }

                    return;
                }
                if (!hookChance.ContainsKey(id))
                {
                    hookChance[id] = __instance.m_baseHookChance;
                }

                Player player = Player.m_localPlayer;
                int rank = player != null ? Progress.SecondaryRank(player, "angler") : 0;
                float original = hookChance[id];
                __instance.m_baseHookChance = rank > 0 ? original * (1f + (rank * 0.08f)) : original;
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
