using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.State
{
    /// <summary>
    /// Reads game fields that are private at runtime. The publicized assembly lets the
    /// compiler see them, but the live game still rejects a direct read.
    /// </summary>
    public static class GameRefs
    {
        private static readonly List<Player> none = new List<Player>();
        private static readonly AccessTools.FieldRef<Character, HitData> lastHit =
            AccessTools.FieldRefAccess<Character, HitData>("m_lastHit");

        public static List<Player> Players
        {
            get
            {
                List<Player> list = Player.GetAllPlayers();
                return list ?? none;
            }
        }

        public static ZNetView View(Character character)
        {
            if (character == null)
            {
                return null;
            }

            return character.GetComponent<ZNetView>();
        }

        public static Animator AnimatorOf(Character character)
        {
            if (character == null)
            {
                return null;
            }

            return character.GetComponentInChildren<Animator>();
        }

        /// <summary>
        /// True for the naked leftover bodies a failed spawn used to leave behind.
        /// </summary>
        /// <param name="player">Player object to test.</param>
        public static bool IsDummy(Player player)
        {
            if (player == null || player == Player.m_localPlayer)
            {
                return false;
            }

            if (string.Equals(player.GetPlayerName(), "Dummy", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.Equals(player.GetHoverName(), "Dummy", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return string.Equals(player.m_name, "Dummy", StringComparison.OrdinalIgnoreCase);
        }

        public static HitData LastHit(Character character)
        {
            if (character == null)
            {
                return null;
            }

            return lastHit(character);
        }
    }
}
