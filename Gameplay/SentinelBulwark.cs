using System.Globalization;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>Sentinel Bulwark raises total armor by 0.625% per class level, reaching 50% at level 80.</summary>
    internal static class SentinelBulwark
    {
        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "warrior" && skill.Button == "bulwark";
        }

        internal static float Percent(Player player)
        {
            return player == null ? 0f : Mathf.Clamp(Progress.GetLevel(player), 0, 80) * (50f / 80f);
        }

        internal static string Line(Player player)
        {
            return "Armor bonus: +" + Percent(player).ToString("0.###", CultureInfo.InvariantCulture) + "%";
        }

        internal static float Apply(Player player, float armor)
        {
            if (player == null || GameRefs.IsDummy(player) || ClassSave.GetClassId(player) != "warrior" || armor <= 0f)
            {
                return armor;
            }

            if (SkillMath.Stat(player, "bulwarkArmor") <= 0f)
            {
                return armor;
            }

            return armor * (1f + Percent(player) / 100f);
        }
    }

    /// <summary>
    /// Players override Character.GetBodyArmor without calling it, so Bulwark patches the Player method.
    /// Damage reduction and the inventory armor number both read this value.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.GetBodyArmor))]
    internal static class SentinelBulwarkArmorPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Player __instance, ref float __result)
        {
            __result = SentinelBulwark.Apply(__instance, __result);
        }
    }
}
