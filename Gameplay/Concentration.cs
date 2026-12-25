using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Concentration spells a player currently has cast, and that player's concentration meter.
    /// The meter starts at 0, caps at 100, and ends every concentration spell when it reaches 100.
    /// </summary>
    public static class Concentration
    {
        /// <summary>Highest value the concentration meter can hold.</summary>
        public const float MeterMax = 100f;

        private static readonly Dictionary<long, List<Entry>> active = new Dictionary<long, List<Entry>>();
        private static readonly Dictionary<long, float> meter = new Dictionary<long, float>();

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
            Remember(player, statusName, end, 0f);
        }

        /// <summary>
        /// Records a concentration spell this player has cast and adds that spell's flat value to the concentration meter.
        /// </summary>
        /// <param name="player">The player who cast the concentration spell.</param>
        /// <param name="statusName">Status effect name to remove when concentration breaks. Empty when the spell has no status.</param>
        /// <param name="end">Optional cleanup to run when concentration breaks. Null when removing the status is enough.</param>
        /// <param name="meterAdd">Flat concentration points this spell adds. Zero adds nothing.</param>
        public static void Remember(Player player, string statusName, System.Action end, float meterAdd)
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
            if (!meter.ContainsKey(id))
            {
                meter[id] = 0f;
            }

            Add(player, meterAdd);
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
        /// Current concentration meter, from 0 to 100.
        /// </summary>
        /// <param name="player">The player whose meter is read.</param>
        /// <returns>The meter value, or 0 when the player is missing or not concentrating.</returns>
        public static float Meter(Player player)
        {
            if (player == null || !Any(player))
            {
                return 0f;
            }

            float value;
            if (!meter.TryGetValue(player.GetPlayerID(), out value))
            {
                return 0f;
            }

            return Mathf.Clamp(value, 0f, MeterMax);
        }

        /// <summary>
        /// Adds concentration from a hit. The gain is three times the percent of max health that the hit dealt.
        /// Hits while the player is not concentrating do nothing.
        /// </summary>
        /// <param name="player">The player who was hit.</param>
        /// <param name="damage">Health the hit actually removed.</param>
        public static void OnHit(Player player, float damage)
        {
            if (player == null || damage <= 0f || !Any(player))
            {
                return;
            }

            float max = player.GetMaxHealth();
            if (max <= 0.01f)
            {
                return;
            }

            float percent = (damage / max) * 100f;
            Add(player, 3f * percent);
        }

        /// <summary>
        /// Ends every concentration spell this player has cast and clears the concentration meter.
        /// </summary>
        /// <param name="player">The player whose concentration spells should end.</param>
        public static void EndAll(Player player)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            meter[id] = 0f;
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

        private static void Add(Player player, float amount)
        {
            if (player == null || amount <= 0f || !Any(player))
            {
                return;
            }

            long id = player.GetPlayerID();
            float value;
            meter.TryGetValue(id, out value);
            value += amount;
            if (value >= MeterMax)
            {
                meter[id] = MeterMax;
                EndAll(player);
                return;
            }

            meter[id] = value;
        }
    }
}
