using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Keeps the replayed bow animation of Double Shot and Multi Shot visual only.
    /// The burst already fires and pays for its own arrows, so the replayed animation must not fire another vanilla arrow.
    /// </summary>
    internal static class BowBurstAnimation
    {
        private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
        private static readonly List<Attack> Suppressed = new List<Attack>();
        private const int MaxRemembered = 16;

        internal static Attack Capture(Player owner)
        {
            return owner != null ? CurrentAttack(owner) : null;
        }

        internal static void Suppress(Attack attack)
        {
            if (attack == null || Suppressed.Contains(attack))
            {
                return;
            }

            while (Suppressed.Count >= MaxRemembered)
            {
                Suppressed.RemoveAt(0);
            }

            Suppressed.Add(attack);
        }

        internal static bool IsSuppressed(Attack attack)
        {
            // Every new attack is a separate clone, so the player's next shot is not affected.
            return attack != null && Suppressed.Contains(attack);
        }
    }

    /// <summary>
    /// Stops a replayed Double Shot or Multi Shot animation from consuming ammo and firing another arrow.
    /// </summary>
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.OnAttackTrigger))]
    internal static class BowBurstAnimationPatch
    {
        private static bool Prefix(Humanoid __instance)
        {
            Player player = __instance as Player;
            return player == null || !BowBurstAnimation.IsSuppressed(BowBurstAnimation.Capture(player));
        }
    }
}
