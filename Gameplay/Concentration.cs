using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Concentration spells a player currently has cast.
    /// The concentration bar ends every one of them when that bar fills completely.
    /// </summary>
    public static class Concentration
    {
        private static readonly Dictionary<long, List<Entry>> active = new Dictionary<long, List<Entry>>();

        private struct Entry
        {
            public string StatusName;
            public System.Action End;
        }

        /// <summary>
        /// Records a concentration spell this player has cast.
        /// </summary>
        /// <param name="player">The player who cast the concentration spell.</param>
        /// <param name="statusName">Status effect name to remove when concentration breaks. Empty when the spell has no status.</param>
        /// <param name="end">Optional cleanup to run when concentration breaks. Null when removing the status is enough.</param>
        public static void Remember(Player player, string statusName, System.Action end)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            List<Entry> list;
            if (!active.TryGetValue(id, out list))
            {
                list = new List<Entry>();
                active[id] = list;
            }

            list.Add(new Entry { StatusName = statusName ?? string.Empty, End = end });
        }

        /// <summary>
        /// True when this player currently has at least one concentration spell recorded.
        /// </summary>
        /// <param name="player">The player to check.</param>
        public static bool Any(Player player)
        {
            if (player == null)
            {
                return false;
            }

            List<Entry> list;
            return active.TryGetValue(player.GetPlayerID(), out list) && list.Count > 0;
        }

        /// <summary>
        /// Ends every concentration spell this player has cast.
        /// </summary>
        /// <param name="player">The player whose concentration spells should end.</param>
        public static void EndAll(Player player)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            List<Entry> list;
            if (!active.TryGetValue(id, out list) || list.Count == 0)
            {
                return;
            }

            Entry[] ending = list.ToArray();
            list.Clear();
            for (int i = 0; i < ending.Length; i++)
            {
                if (!string.IsNullOrEmpty(ending[i].StatusName))
                {
                    Statuses.Clear(player, ending[i].StatusName);
                }

                if (ending[i].End != null)
                {
                    ending[i].End();
                }
            }
        }
    }
}
