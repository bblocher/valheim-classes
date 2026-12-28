using System.Globalization;
using System.Text.RegularExpressions;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Attribute damage on weapon tooltips: the expected damage range includes the Dexterity bonus on bows,
    /// crossbows, and knives, and the Strength bonus on other melee weapons. Each point of Dexterity also
    /// shortens bow draw time by 0.25%.
    /// </summary>
    public static class DexterityBow
    {
        /// <summary>Damage multiplier Dexterity adds per point to bows, crossbows, and knives. Matches DamagePatch.ScaleWeapon.</summary>
        public const float DamagePerPoint = 0.003f;

        /// <summary>Damage multiplier Strength adds per point to non-ranged weapons other than knives. Matches DamagePatch.ScaleWeapon.</summary>
        public const float StrengthDamagePerPoint = 0.003f;

        /// <summary>Share of bow draw time each point of Dexterity removes.</summary>
        public const float DrawCutPerPoint = 0.0025f;

        // The yellow expected range vanilla writes after each damage value, such as "<color=yellow>(12-21) </color>".
        private static readonly Regex ExpectedRange = new Regex(@"<color=yellow>\((\d+)-(\d+)\)( ?)</color>", RegexOptions.CultureInvariant);

        /// <summary>
        /// Damage multiplier from a player's Dexterity for bows, crossbows, and knives.
        /// </summary>
        /// <param name="player">The player whose Dexterity is counted.</param>
        /// <returns>1 at zero Dexterity, then 0.3% more per point.</returns>
        public static float DamageMultiplier(Player player)
        {
            if (player == null)
            {
                return 1f;
            }

            return 1f + (Progress.AttributePoints(player, "dex") * DamagePerPoint);
        }

        /// <summary>
        /// Bow draw duration multiplier from a player's Dexterity: 0.25% shorter per point, never below 10% of the normal time.
        /// </summary>
        /// <param name="player">The player drawing the bow.</param>
        /// <returns>1 at zero Dexterity, down to 0.1 at most.</returns>
        public static float DrawDurationMultiplier(Player player)
        {
            if (player == null)
            {
                return 1f;
            }

            return Mathf.Max(0.1f, 1f - (DrawCutPerPoint * Progress.AttributePoints(player, "dex")));
        }

        /// <summary>
        /// True for a weapon whose hits gain damage from Dexterity: bows, crossbows, and knives. Ammunition is left out.
        /// </summary>
        /// <param name="item">The item whose tooltip is open.</param>
        /// <returns>True when the item is a Dexterity-scaled weapon.</returns>
        public static bool DexWeapon(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null)
            {
                return false;
            }

            ItemDrop.ItemData.ItemType type = item.m_shared.m_itemType;
            if (type == ItemDrop.ItemData.ItemType.Ammo || type == ItemDrop.ItemData.ItemType.AmmoNonEquipable)
            {
                return false;
            }

            Skills.SkillType skill = item.m_shared.m_skillType;
            return skill == Skills.SkillType.Bows || skill == Skills.SkillType.Crossbows || skill == Skills.SkillType.Knives;
        }


        /// <summary>
        /// Damage multiplier from a player's Strength for non-ranged weapons other than knives.
        /// </summary>
        /// <param name="player">The player whose Strength is counted.</param>
        /// <returns>1 at zero Strength, then 0.3% more per point.</returns>
        public static float StrengthDamageMultiplier(Player player)
        {
            if (player == null)
            {
                return 1f;
            }

            return 1f + (Progress.AttributePoints(player, "str") * StrengthDamagePerPoint);
        }

        /// <summary>
        /// True for a weapon whose primary hits gain damage from Strength: not a bow, crossbow, knife, or ammunition,
        /// not a magic staff, and not a weapon whose primary attack is a projectile.
        /// Melee swings and area attacks leave the hit not ranged, so those hits gain Strength in DamagePatch.ScaleWeapon.
        /// Projectile and area-effect hits set the hit ranged, so those hits do not.
        /// A thrown spear is a secondary projectile, so the spear's listed melee damage still uses Strength.
        /// </summary>
        /// <param name="item">The item whose tooltip is open.</param>
        /// <returns>True when the item is a Strength-scaled melee weapon.</returns>
        public static bool StrengthWeapon(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null || DexWeapon(item))
            {
                return false;
            }

            ItemDrop.ItemData.ItemType type = item.m_shared.m_itemType;
            if (type == ItemDrop.ItemData.ItemType.Ammo || type == ItemDrop.ItemData.ItemType.AmmoNonEquipable)
            {
                return false;
            }

            if (type != ItemDrop.ItemData.ItemType.OneHandedWeapon
                && type != ItemDrop.ItemData.ItemType.TwoHandedWeapon
                && type != ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft
                && type != ItemDrop.ItemData.ItemType.Torch
                && type != ItemDrop.ItemData.ItemType.Tool)
            {
                return false;
            }

            Skills.SkillType skill = item.m_shared.m_skillType;
            if (skill == Skills.SkillType.ElementalMagic || skill == Skills.SkillType.BloodMagic
                || skill == Skills.SkillType.Bows || skill == Skills.SkillType.Crossbows)
            {
                return false;
            }

            Attack attack = item.m_shared.m_attack;
            if (attack == null)
            {
                return false;
            }

            return attack.m_attackType != Attack.AttackType.Projectile
                && attack.m_attackType != Attack.AttackType.TriggerProjectile;
        }

        /// <summary>
        /// Scales the yellow expected damage ranges in a tooltip by a multiplier, rounding like vanilla.
        /// </summary>
        /// <param name="tooltip">The tooltip text built by the game.</param>
        /// <param name="multiplier">The Dexterity or Strength damage multiplier.</param>
        /// <returns>The tooltip with each expected range scaled.</returns>
        public static string ScaleExpectedRanges(string tooltip, float multiplier)
        {
            if (string.IsNullOrEmpty(tooltip) || Mathf.Abs(multiplier - 1f) < 0.0001f)
            {
                return tooltip;
            }

            return ExpectedRange.Replace(tooltip, delegate (Match match)
            {
                int low = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                int high = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                return "<color=yellow>(" + Mathf.RoundToInt(low * multiplier).ToString(CultureInfo.InvariantCulture)
                    + "-" + Mathf.RoundToInt(high * multiplier).ToString(CultureInfo.InvariantCulture)
                    + ")" + match.Groups[3].Value + "</color>";
            });
        }
    }

    /// <summary>
    /// Shows the local player's Dexterity bonus in the expected damage range of bow, crossbow, and knife tooltips,
    /// and the local player's Strength bonus in the expected damage range of other melee weapon tooltips.
    /// Display only: combat damage is still scaled once, in DamagePatch.ScaleWeapon.
    /// </summary>
    [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip), typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool))]
    public static class DexterityTooltipPatch
    {
        /// <summary>
        /// Scales the yellow expected damage ranges by the viewing player's Dexterity or Strength damage multiplier.
        /// </summary>
        /// <param name="item">The item whose tooltip is open.</param>
        /// <param name="__result">The tooltip text already built by the game.</param>
        public static void Postfix(ItemDrop.ItemData item, ref string __result)
        {
            Player player = Player.m_localPlayer;
            if (player == null || string.IsNullOrEmpty(__result))
            {
                return;
            }

            if (DexterityBow.DexWeapon(item))
            {
                __result = DexterityBow.ScaleExpectedRanges(__result, DexterityBow.DamageMultiplier(player));
                return;
            }

            if (DexterityBow.StrengthWeapon(item))
            {
                __result = DexterityBow.ScaleExpectedRanges(__result, DexterityBow.StrengthDamageMultiplier(player));
            }
        }
    }

    /// <summary>
    /// Dexterity shortens bow draw time by 0.25% per point. Draw time is counted in real seconds, so the attack-speed bonus does not shorten it.
    /// </summary>
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.GetAttackDrawPercentage))]
    public static class DexterityBowDrawPatch
    {
        /// <summary>
        /// Raises the draw percentage so a full draw is reached in the Dexterity-shortened time.
        /// </summary>
        /// <param name="__instance">The character drawing.</param>
        /// <param name="__result">The vanilla draw percentage, 0 to 1.</param>
        public static void Postfix(Humanoid __instance, ref float __result)
        {
            Player player = __instance as Player;
            if (player == null || __result <= 0f || __result >= 1f)
            {
                return;
            }

            ItemDrop.ItemData weapon = player.GetCurrentWeapon();
            if (weapon == null || weapon.m_shared == null || !weapon.m_shared.m_attack.m_bowDraw)
            {
                return;
            }

            float duration = DexterityBow.DrawDurationMultiplier(player);
            if (duration >= 1f)
            {
                return;
            }

            __result = Mathf.Clamp01(__result / duration);
        }
    }
}
