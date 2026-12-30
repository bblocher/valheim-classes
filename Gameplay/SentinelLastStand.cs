using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Sentinel Last Stand (level 60): low-health threshold, armor percentage, and health regeneration.
    /// Health threshold rises 1% per level from 10% at level 60 to 30% at level 80.
    /// Armor rises from 5% to 15%, and regeneration from 1 to 3 health per second.
    /// </summary>
    internal static class SentinelLastStand
    {
        private static float Along(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 60;
            return Mathf.Clamp01((level - 60f) / 20f);
        }

        internal static float Threshold(Player player)
        {
            return Mathf.Lerp(0.10f, 0.30f, Along(player));
        }

        internal static float ArmorBonus(Player player)
        {
            return Mathf.Lerp(0.05f, 0.15f, Along(player));
        }

        internal static float Regen(Player player)
        {
            return Mathf.Lerp(1f, 3f, Along(player));
        }

        internal static bool Below(Player player)
        {
            return player != null
                && player.GetHealth() / Mathf.Max(1f, player.GetMaxHealth()) < Threshold(player);
        }
    }
}
