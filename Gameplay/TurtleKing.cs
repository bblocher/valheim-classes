using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Sentinel Turtle King passive: lets a Sentinel equip a second shield in the main hand while
    /// holding a shield in the off hand. Both shields add their block armor together, parry is disabled,
    /// and normal weapon attacks are disabled while dual-shielding.
    /// </summary>
    public static class TurtleKing
    {
        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> RightItemRef =
            AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_rightItem");

        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> HiddenRightItemRef =
            AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_hiddenRightItem");

        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> HiddenLeftItemRef =
            AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_hiddenLeftItem");

        private static readonly AccessTools.FieldRef<Humanoid, VisEquipment> VisEquipmentRef =
            AccessTools.FieldRefAccess<Humanoid, VisEquipment>("m_visEquipment");

        private static readonly AccessTools.FieldRef<Humanoid, float> BlockTimerRef =
            AccessTools.FieldRefAccess<Humanoid, float>("m_blockTimer");

        private static readonly MethodInfo SetupEquipmentMethod =
            AccessTools.Method(typeof(Humanoid), "SetupEquipment");

        private static readonly MethodInfo TriggerEquipEffectMethod =
            AccessTools.Method(typeof(Humanoid), "TriggerEquipEffect");

        [System.ThreadStatic]
        private static int hidingHandItemsDepth;

        [System.ThreadStatic]
        private static Humanoid activeDualShieldBlocker;

        /// <summary>
        /// True when the player is a Sentinel who has unlocked Turtle King.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True when Turtle King is active on the player.</returns>
        public static bool Has(Player player)
        {
            return player != null
                && ClassSave.GetClassId(player) == "warrior"
                && SkillMath.Stat(player, "turtleKing") > 0f;
        }

        /// <summary>
        /// True when the item is a shield.
        /// </summary>
        /// <param name="item">The inventory item to test.</param>
        /// <returns>True when the item has Shield item type.</returns>
        public static bool IsShield(ItemDrop.ItemData item)
        {
            return item != null
                && item.m_shared != null
                && item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield;
        }

        /// <summary>
        /// True when the humanoid is a Turtle King Sentinel currently holding shields in both hands.
        /// </summary>
        /// <param name="human">The humanoid to test.</param>
        /// <returns>True when both left and right items are shields and Turtle King is unlocked.</returns>
        public static bool DualShielding(Humanoid human)
        {
            Player player = human as Player;
            return player != null
                && Has(player)
                && IsShield(player.LeftItem)
                && IsShield(player.RightItem);
        }

        internal static void BeginHideHandItems()
        {
            hidingHandItemsDepth++;
        }

        internal static void EndHideHandItems()
        {
            if (hidingHandItemsDepth > 0)
            {
                hidingHandItemsDepth--;
            }
        }

        internal static bool HidingHandItems => hidingHandItemsDepth > 0;

        internal static bool TryEquipMainHandShield(Humanoid human, ItemDrop.ItemData item, bool triggerEquipEffects)
        {
            Player player = human as Player;
            if (player == null || !IsShield(item) || !Has(player) || !IsShield(player.LeftItem))
            {
                return false;
            }

            if (human.IsItemEquiped(item))
            {
                return false;
            }

            Inventory inv = human.GetInventory();
            if (inv == null || !inv.ContainsItem(item))
            {
                return false;
            }

            if (human.InAttack() || human.InDodge())
            {
                return false;
            }

            if (human.IsPlayer() && !human.IsDead() && human.IsSwimming() && !human.IsOnGround())
            {
                return false;
            }

            if (item.m_shared.m_useDurability && item.m_durability <= 0f)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(item.m_shared.m_dlc) && !DLCMan.instance.IsDLCInstalled(item.m_shared.m_dlc))
            {
                return false;
            }

            ItemDrop.ItemData previousRight = human.RightItem;
            if (previousRight != null)
            {
                human.UnequipItem(previousRight, triggerEquipEffects);
            }

            RightItemRef(human) = item;
            HiddenRightItemRef(human) = null;
            HiddenLeftItemRef(human) = null;

            VisEquipment vis = VisEquipmentRef(human);
            bool inMenu = FejdStartup.instance != null;
            if (vis != null && vis.m_isPlayer && !inMenu && vis.m_rightHand != null)
            {
                item.m_shared.m_equipEffect.Create(vis.m_rightHand.position, vis.m_rightHand.rotation, null, 1f, -1, human.GetZDOID());
            }

            if (human.IsItemEquiped(item))
            {
                item.m_equipped = true;
            }

            SetupEquipmentMethod?.Invoke(human, null);
            if (triggerEquipEffects)
            {
                TriggerEquipEffectMethod?.Invoke(human, new object[] { item });
            }

            return true;
        }

        internal static void DropOrphanMainHandShield(Humanoid human, bool triggerEquipEffects)
        {
            if (human == null || HidingHandItems)
            {
                return;
            }

            if (!IsShield(human.LeftItem) && IsShield(human.RightItem))
            {
                human.UnequipItem(human.RightItem, triggerEquipEffects);
            }
        }

        internal static void BeginDualShieldBlock(Humanoid human)
        {
            if (!DualShielding(human))
            {
                activeDualShieldBlocker = null;
                return;
            }

            // Disable parry: push m_blockTimer past the 0.25s timed-block window so every block is a normal block.
            float timer = BlockTimerRef(human);
            if (timer >= 0f && timer < 0.25f)
            {
                BlockTimerRef(human) = 1f;
            }

            activeDualShieldBlocker = human;
        }

        internal static void EndDualShieldBlock()
        {
            activeDualShieldBlocker = null;
        }

        internal static float CombineShieldStat(float a, float b)
        {
            return Mathf.Max(a, b) + (0.5f * Mathf.Min(a, b));
        }

        internal static void AddSecondShieldBlockPower(ItemDrop.ItemData item, float skillFactor, ref float blockPower)
        {
            Humanoid blocker = activeDualShieldBlocker;
            if (blocker == null || item == null || item != blocker.LeftItem)
            {
                return;
            }

            ItemDrop.ItemData right = blocker.RightItem;
            if (IsShield(right))
            {
                float rightPower = right.GetBlockPower(right.m_quality, skillFactor);
                blockPower = CombineShieldStat(blockPower, rightPower);
            }
        }

        internal static void AddSecondShieldDeflectionForce(ItemDrop.ItemData item, ref float deflectionForce)
        {
            Humanoid blocker = activeDualShieldBlocker;
            if (blocker == null || item == null || item != blocker.LeftItem)
            {
                return;
            }

            ItemDrop.ItemData right = blocker.RightItem;
            if (IsShield(right))
            {
                float rightForce = right.GetDeflectionForce(right.m_quality);
                deflectionForce = CombineShieldStat(deflectionForce, rightForce);
            }
        }

        internal static void AddDualShieldBodyArmor(Player player, ref float armor)
        {
            if (!DualShielding(player))
            {
                return;
            }

            ItemDrop.ItemData left = player.LeftItem;
            ItemDrop.ItemData right = player.RightItem;
            float leftArmor = left != null ? left.GetArmor() : 0f;
            float rightArmor = right != null ? right.GetArmor() : 0f;
            if (leftArmor > 0f || rightArmor > 0f)
            {
                armor += CombineShieldStat(leftArmor, rightArmor);
            }
        }

        internal static void OrientRightHandShield(VisEquipment vis, int itemHash, Transform joint, bool backAttach, GameObject instance)
        {
            if (instance == null || vis == null || joint == null || backAttach || joint != vis.m_rightHand)
            {
                return;
            }

            if (ObjectDB.instance == null)
            {
                return;
            }

            GameObject prefab = ObjectDB.instance.GetItemPrefab(itemHash);
            if (prefab == null)
            {
                return;
            }

            ItemDrop drop = prefab.GetComponent<ItemDrop>();
            if (drop == null || !IsShield(drop.m_itemData))
            {
                return;
            }

            // Preserve the shield's own attachment offset inside an exact reflection of the left-hand attachment.
            MirroredShield.Attach(vis, instance);
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.EquipItem))]
    internal static class TurtleKingEquipPatch
    {
        private static bool Prefix(Humanoid __instance, ItemDrop.ItemData item, bool triggerEquipEffects, ref bool __result)
        {
            if (TurtleKing.TryEquipMainHandShield(__instance, item, triggerEquipEffects))
            {
                __result = true;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.HideHandItems))]
    internal static class TurtleKingHideHandPatch
    {
        private static void Prefix()
        {
            TurtleKing.BeginHideHandItems();
        }

        private static void Finalizer()
        {
            TurtleKing.EndHideHandItems();
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UnequipItem))]
    internal static class TurtleKingUnequipPatch
    {
        private static void Postfix(Humanoid __instance, bool triggerEquipEffects)
        {
            TurtleKing.DropOrphanMainHandShield(__instance, triggerEquipEffects);
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.BlockAttack))]
    internal static class TurtleKingBlockPatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Humanoid __instance)
        {
            TurtleKing.BeginDualShieldBlock(__instance);
        }

        private static void Finalizer()
        {
            TurtleKing.EndDualShieldBlock();
        }
    }

    [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetBlockPower), typeof(float))]
    internal static class TurtleKingBlockPowerPatch
    {
        private static void Postfix(ItemDrop.ItemData __instance, float skillFactor, ref float __result)
        {
            TurtleKing.AddSecondShieldBlockPower(__instance, skillFactor, ref __result);
        }
    }

    [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetDeflectionForce), typeof(int))]
    internal static class TurtleKingDeflectionPatch
    {
        private static void Postfix(ItemDrop.ItemData __instance, ref float __result)
        {
            TurtleKing.AddSecondShieldDeflectionForce(__instance, ref __result);
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetBodyArmor))]
    internal static class TurtleKingBodyArmorPatch
    {
        private static void Postfix(Player __instance, ref float __result)
        {
            TurtleKing.AddDualShieldBodyArmor(__instance, ref __result);
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
    internal static class TurtleKingAttackPatch
    {
        private static bool Prefix(Humanoid __instance, ref bool __result)
        {
            if (TurtleKing.DualShielding(__instance))
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(VisEquipment), "AttachItem")]
    internal static class TurtleKingRightShieldVisualPatch
    {
        private static void Postfix(VisEquipment __instance, int itemHash, Transform joint, bool backAttach, GameObject __result)
        {
            TurtleKing.OrientRightHandShield(__instance, itemHash, joint, backAttach, __result);
        }
    }
}
