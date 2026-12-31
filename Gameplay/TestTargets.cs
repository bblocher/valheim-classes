using System;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Finds the character a test command should hit: you, the practice ally, your pet, or the foe you look at.
    /// </summary>
    public static class TestTargets
    {
        /// <summary>
        /// Resolves self, ally, pet, or foe.
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <param name="who">self, ally, pet, or foe.</param>
        /// <param name="error">Why the target is missing. Empty when a character was found.</param>
        /// <returns>The character, or null.</returns>
        public static Character Resolve(Player player, string who, out string error)
        {
            error = string.Empty;
            if (player == null)
            {
                error = "No player.";
                return null;
            }

            if (string.IsNullOrEmpty(who) || who == "self" || who == "me")
            {
                return player;
            }

            if (who == "ally")
            {
                Player ally = Ally();
                if (ally == null)
                {
                    error = "No ally. Type vcalle first.";
                }

                return ally;
            }

            if (who == "pet")
            {
                Character pet = Pet(player);
                if (pet == null)
                {
                    error = "No pet.";
                }

                return pet;
            }

            if (who == "foe")
            {
                Character foe = Look(player);
                if (foe == null)
                {
                    error = "Look at a foe.";
                }

                return foe;
            }

            error = "Unknown target. Use self, ally, pet, or foe.";
            return null;
        }

        /// <summary>
        /// The practice ally spawned by vcalle, or null.
        /// </summary>
        /// <returns>The nearest living practice ally.</returns>
        public static Player Ally()
        {
            PracticeAlly[] marks = UnityEngine.Object.FindObjectsOfType<PracticeAlly>();
            Player best = null;
            float bestDist = 99999f;
            Player local = Player.m_localPlayer;
            for (int i = 0; i < marks.Length; i++)
            {
                if (marks[i] == null)
                {
                    continue;
                }

                Player ally = marks[i].GetComponent<Player>();
                if (ally == null || ally.IsDead())
                {
                    continue;
                }

                float dist = local == null ? 0f : Vector3.Distance(local.transform.position, ally.transform.position);
                if (dist < bestDist)
                {
                    best = ally;
                    bestDist = dist;
                }
            }

            return best;
        }

        private static Character Pet(Player player)
        {
            PetMark[] marks = UnityEngine.Object.FindObjectsOfType<PetMark>();
            long id = player.GetPlayerID();
            Character best = null;
            float bestDist = 99999f;
            for (int i = 0; i < marks.Length; i++)
            {
                PetMark mark = marks[i];
                if (mark == null || mark.OwnerId != id)
                {
                    continue;
                }

                Character pet = mark.GetComponent<Character>();
                if (pet == null)
                {
                    pet = mark.GetComponentInParent<Character>();
                }

                if (pet == null || pet.IsDead())
                {
                    continue;
                }

                float dist = Vector3.Distance(player.transform.position, pet.transform.position);
                if (dist < bestDist)
                {
                    best = pet;
                    bestDist = dist;
                }
            }

            return best;
        }

        private static Character Look(Player player)
        {
            RaycastHit[] hits = Physics.SphereCastAll(player.GetEyePoint(), 0.45f, player.GetLookDir(), 40f);
            Array.Sort(hits, delegate (RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            });
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null || hits[i].collider.isTrigger)
                {
                    continue;
                }

                Character character = hits[i].collider.GetComponentInParent<Character>();
                if (character == null || character == player || character.IsDead() || character is Player)
                {
                    continue;
                }

                return character;
            }

            return null;
        }
    }

    /// <summary>
    /// Marks the player body spawned by vcalle so test commands can find it.
    /// </summary>
    public class PracticeAlly : MonoBehaviour
    {
        /// <summary>Number of live practice allies, so player updates skip the component lookup when none exist.</summary>
        internal static int Live;

        private void OnEnable()
        {
            Live++;
        }

        private void OnDisable()
        {
            Live--;
        }

        private Player player;

        private void FixedUpdate()
        {
            if (player == null)
            {
                player = GetComponent<Player>();
            }

            if (player == null)
            {
                return;
            }

            PracticeAllyBehavior.KeepTargetable(player);
            PracticeAllyBehavior.Drive(player);
        }

        private void OnDestroy()
        {
            DownedBody.RemovePracticeFor(GetComponent<Player>());
        }
    }
}
