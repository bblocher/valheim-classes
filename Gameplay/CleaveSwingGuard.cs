using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Keeps Paladin Cleave to one hit per enemy.
    /// The vanilla sweep clips Cleave plays carry a Hit event, which calls OnAttackTrigger on the player's last vanilla attack.
    /// That attack object stays after its swing ends, so its hit would land again on top of Cleave's own arc hit.
    /// The attack that was current when Cleave started is skipped while the sweep plays. A new attack started afterwards is a new clone and still hits.
    /// </summary>
    internal static class CleaveSwingGuard
    {
        private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
        private static Player owner;
        private static Attack stale;
        private static float until;

        /// <summary>
        /// Remembers the attack that is current as Cleave starts its swing.
        /// </summary>
        /// <param name="player">The paladin using Cleave.</param>
        /// <param name="seconds">How long the sweep animation can still fire its Hit event.</param>
        internal static void Begin(Player player, float seconds)
        {
            owner = player;
            stale = player != null ? CurrentAttack(player) : null;
            until = Time.time + seconds;
        }

        /// <summary>
        /// True when this attack trigger comes from the Cleave sweep and would repeat the earlier vanilla attack.
        /// </summary>
        /// <param name="humanoid">The character whose animation fired the trigger.</param>
        /// <returns>True when the trigger should be skipped.</returns>
        internal static bool ShouldSkip(Humanoid humanoid)
        {
            if (stale == null || owner == null || humanoid != owner || Time.time > until)
            {
                return false;
            }

            return CurrentAttack(owner) == stale;
        }
    }

    /// <summary>
    /// Skips the vanilla attack hit that the Cleave sweep animation would otherwise trigger.
    /// </summary>
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.OnAttackTrigger))]
    internal static class CleaveSwingGuardPatch
    {
        private static bool Prefix(Humanoid __instance)
        {
            return !CleaveSwingGuard.ShouldSkip(__instance);
        }
    }
}
