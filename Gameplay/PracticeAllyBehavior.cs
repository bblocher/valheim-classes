using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Lets monsters notice the vcalle practice ally, and keeps that ally still unless vcalle follow turns mirroring on.
    /// </summary>
    internal static class PracticeAllyBehavior
    {
        private const string Marker = "VC_PracticeAlly";
        private static readonly AccessTools.FieldRef<Player, float> Stealth = AccessTools.FieldRefAccess<Player, float>("m_stealthFactor");
        private static readonly AccessTools.FieldRef<Player, float> StealthTarget = AccessTools.FieldRefAccess<Player, float>("m_stealthFactorTarget");
        private static readonly AccessTools.FieldRef<Character, bool> RunInput = AccessTools.FieldRefAccess<Character, bool>("m_run");

        internal static bool Mirroring;

        internal static bool IsAlly(Character character)
        {
            return character != null && character != Player.m_localPlayer && character.GetComponent<PracticeAlly>() != null;
        }

        internal static void Setup(Player ally, Player local)
        {
            if (ally == null)
            {
                return;
            }

            ZNetView view = ally.GetComponent<ZNetView>();
            if (view != null && view.IsValid())
            {
                if (!view.IsOwner())
                {
                    view.ClaimOwnership();
                }

                view.GetZDO().Set(Marker, true);
            }

            ally.m_faction = Character.Faction.Players;
            ally.m_aiSkipTarget = false;
            ally.SetGhostMode(false);

            // Player.Awake randomly turns a new player. Start the ally facing the same way as the local player.
            if (local != null)
            {
                ally.SetLookDir(local.transform.forward);
                ally.transform.rotation = local.transform.rotation;
            }

            if (ally.GetMaxHealth() < 25f)
            {
                ally.SetMaxHealth(25f);
            }

            Stop(ally);
            KeepTargetable(ally);
        }

        internal static void KeepTargetable(Player ally)
        {
            if (ally == null || ally.IsDead())
            {
                return;
            }

            List<Character> characters = Character.GetAllCharacters();
            if (characters != null && !characters.Contains(ally))
            {
                characters.Add(ally);
            }

            List<Player> players = Player.GetAllPlayers();
            if (players != null && !players.Contains(ally))
            {
                players.Add(ally);
            }

            // The mod skips Player.FixedUpdate for this ally, so Player.UpdateStealth never runs.
            // Its visibility would otherwise stay at 0, and monsters would never see it.
            Stealth(ally) = 1f;
            StealthTarget(ally) = 1f;
            ZNetView view = ally.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.IsOwner())
            {
                ZDO zdo = view.GetZDO();
                if (zdo.GetFloat("Stealth", 0f) != 1f)
                {
                    zdo.Set("Stealth", 1f);
                }
            }
        }

        internal static void Stop(Player ally)
        {
            if (ally == null)
            {
                return;
            }

            ally.m_autoRun = false;
            ally.SetMoveDir(Vector3.zero);
            ally.SetRun(false);
        }

        internal static void Drive(Player ally)
        {
            if (ally == null)
            {
                return;
            }

            Player local = Player.m_localPlayer;
            if (!Mirroring || local == null || ally.IsDead() || DownedBody.IsDowned(ally)
                || local.IsDead() || DownedBody.IsDowned(local))
            {
                Stop(ally);
                return;
            }

            ally.m_autoRun = false;
            // Character.GetMoveDir is in world space, so the ally moves the same way as the local player.
            ally.SetMoveDir(local.GetMoveDir());
            ally.SetLookDir(local.GetLookDir());
            ally.SetRun(RunInput(local));
        }

        internal static void StopAll()
        {
            foreach (Player player in Player.GetAllPlayers())
            {
                if (IsAlly(player))
                {
                    Drive(player);
                }
            }
        }

        internal static bool RemoteAlly(Player player)
        {
            ZNetView view = player != null ? player.GetComponent<ZNetView>() : null;
            return view != null && view.IsValid() && view.GetZDO().GetBool(Marker, false);
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetStealthFactor))]
    [HarmonyPriority(Priority.First)]
    internal static class PracticeAllyStealthPatch
    {
        private static bool Prefix(Player __instance, ref float __result)
        {
            if (__instance == null || __instance == Player.m_localPlayer)
            {
                return true;
            }

            if (__instance.GetComponent<PracticeAlly>() != null || PracticeAllyBehavior.RemoteAlly(__instance))
            {
                __result = 1f;
                return false;
            }

            return true;
        }
    }

    /// <summary>
    /// The spawned ally has its own PlayerController, which otherwise reads the local keyboard and mouse.
    /// </summary>
    [HarmonyPatch(typeof(PlayerController), "FixedUpdate")]
    internal static class PracticeAllyControllerPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(PlayerController __instance)
        {
            return __instance == null || !PracticeAllyBehavior.IsAlly(__instance.GetComponent<Player>());
        }
    }

    [HarmonyPatch(typeof(PlayerController), "LateUpdate")]
    internal static class PracticeAllyLookPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(PlayerController __instance)
        {
            return __instance == null || !PracticeAllyBehavior.IsAlly(__instance.GetComponent<Player>());
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
    internal static class PracticeAllyControlsPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static bool Prefix(Player __instance)
        {
            return !PracticeAllyBehavior.IsAlly(__instance);
        }
    }
}
