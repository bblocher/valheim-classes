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

        /// <summary>
        /// True when a character is a Valheim training dummy.
        /// </summary>
        /// <param name="character">The character to test.</param>
        /// <returns>True when the character is a training dummy.</returns>
        public static bool IsTrainingDummy(Character character)
        {
            if (character == null)
            {
                return false;
            }

            if (character.GetFaction() == Character.Faction.TrainingDummy)
            {
                return true;
            }

            string objectName = character.name;
            if (!string.IsNullOrEmpty(objectName) && objectName.IndexOf("trainingdummy", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return !string.IsNullOrEmpty(character.m_name)
                && character.m_name.IndexOf("trainingdummy", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static readonly System.Reflection.MethodInfo stopEmote =
            AccessTools.Method(typeof(Character), "StopEmote");
        private static readonly System.Reflection.MethodInfo setCrouch =
            AccessTools.Method(typeof(Character), "SetCrouch");

        /// <summary>
        /// Ends a character's emote. The game's StopEmote is protected, so it is called through reflection.
        /// </summary>
        /// <param name="character">The character whose emote ends.</param>
        public static void StopEmote(Character character)
        {
            if (character != null && stopEmote != null)
            {
                stopEmote.Invoke(character, null);
            }
        }

        /// <summary>
        /// Sets whether a character crouches. The game's SetCrouch is protected, so it is called through reflection.
        /// </summary>
        /// <param name="character">The character to crouch or stand.</param>
        /// <param name="crouch">True to crouch, false to stand.</param>
        public static void SetCrouch(Character character, bool crouch)
        {
            if (character != null && setCrouch != null)
            {
                setCrouch.Invoke(character, new object[] { crouch });
            }
        }

        /// <summary>
        /// Sets the hit the game treats as the one that killed this character.
        /// </summary>
        /// <param name="character">The character whose last hit is set.</param>
        /// <param name="hit">The hit to record.</param>
        public static void SetLastHit(Character character, HitData hit)
        {
            if (character != null)
            {
                lastHit(character) = hit;
            }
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
