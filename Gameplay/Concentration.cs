using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Concentration spells a player currently has cast, and that player's concentration meter.
    /// The meter is the sum of active concentration spell values plus temporary concentration from damage, movement, and dodging.
    /// It starts at 0, caps at 100, and ends every concentration spell when it reaches 100.
    /// Temporary concentration falls by one point each second after 3 seconds without taking damage,
    /// and never falls below the sum of the active concentration spells.
    /// </summary>
    public static class Concentration
    {
        /// <summary>Highest value the concentration meter can hold.</summary>
        public const float MeterMax = 100f;

        private const float DecayDelay = 3f;
        private const float DecayTick = 1f;
        private const float WalkPerSecond = 1f;
        private const float SprintPerSecond = 3f;
        private const float DodgeAmount = 10f;
        private const float MovingSpeed = 0.3f;

        private const float JumpAmount = 5f;

        private static bool wasDodging;
        private static bool jumpPending;

        private static readonly Dictionary<long, List<Entry>> active = new Dictionary<long, List<Entry>>();
        private static readonly Dictionary<long, float> spellFloor = new Dictionary<long, float>();
        private static readonly Dictionary<long, float> temporary = new Dictionary<long, float>();
        private static readonly Dictionary<long, float> nextDrop = new Dictionary<long, float>();

        // Players whose lethal hit filled the meter while Sacrificial Rites still has to spend a tether.
        private static readonly HashSet<long> ritesBreak = new HashSet<long>();

        private struct Entry
        {
            public string StatusName;
            public System.Action End;
            public float MeterAdd;
            public bool Damaging;
        }


        // Leaving the world ends every concentration spell, so nothing carries into the next session.
        [HarmonyPatch(typeof(Game), nameof(Game.Logout))]
        private static class LogoutEnd
        {
            private static void Prefix()
            {
                EndAll(Player.m_localPlayer);
            }
        }

        [HarmonyPatch(typeof(Character), "Jump")]
        private static class JumpStart
        {
            private static void Prefix(Character __instance)
            {
                jumpPending = __instance is Player && __instance == Player.m_localPlayer;
            }

            private static void Postfix()
            {
                jumpPending = false;
            }
        }

        [HarmonyPatch(typeof(Character), "ForceJump")]
        private static class JumpLaunch
        {
            private static void Postfix(Character __instance)
            {
                if (!jumpPending || !(__instance is Player))
                {
                    return;
                }

                jumpPending = false;
                Player player = (Player)__instance;
                if (player != Player.m_localPlayer || player.IsDead() || !Any(player))
                {
                    return;
                }

                AddTemporary(player, JumpAmount);
            }
        }

        /// <summary>
        /// Adds temporary concentration while a player holding a concentration spell walks, sprints, or dodges.
        /// Call once a frame for the local player.
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <param name="dt">Seconds since the last frame.</param>
        public static void TickMovement(Player player, float dt)
        {
            if (player == null)
            {
                return;
            }

            bool dodging = player.InDodge();
            bool started = dodging && !wasDodging;
            wasDodging = dodging;
            if (player.IsDead() || !Any(player))
            {
                return;
            }

            if (started)
            {
                AddTemporary(player, DodgeAmount);
                return;
            }

            if (dodging || dt <= 0f || player.IsAttached() || player.IsRiding() || player.IsSwimming())
            {
                return;
            }

            // Both the movement input and real travel are needed, so a moving ship or a wall does not count.
            Vector3 velocity = player.GetVelocity();
            velocity.y = 0f;
            if (player.GetMoveDir().sqrMagnitude < 0.01f || velocity.magnitude < MovingSpeed)
            {
                return;
            }

            AddTemporary(player, (player.IsRunning() ? SprintPerSecond : WalkPerSecond) * dt);
        }

        /// <summary>
        /// Changes the meter value of one running concentration spell, such as a storm that grows heavier.
        /// The meter reaching its cap ends every concentration spell.
        /// </summary>
        /// <param name="player">The player holding the spell.</param>
        /// <param name="end">The cleanup the spell was recorded with.</param>
        /// <param name="meterAdd">Concentration points the spell now holds.</param>
        public static void SetMeter(Player player, System.Action end, float meterAdd)
        {
            if (player == null || end == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            List<Entry> list;
            if (!active.TryGetValue(id, out list))
            {
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].End != end)
                {
                    continue;
                }

                Entry entry = list[i];
                float next = meterAdd > 0f ? meterAdd : 0f;
                float floor;
                spellFloor.TryGetValue(id, out floor);
                spellFloor[id] = Mathf.Max(0f, floor + next - entry.MeterAdd);
                entry.MeterAdd = next;
                list[i] = entry;
                BreakIfFull(player);
                return;
            }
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
            Remember(player, statusName, end, meterAdd, false);
        }

        /// <summary>
        /// Records a concentration spell this player has cast, adds that spell's flat value to the concentration meter,
        /// and notes whether the spell deals damage.
        /// </summary>
        /// <param name="player">The player who cast the concentration spell.</param>
        /// <param name="statusName">Status effect name to remove when concentration breaks. Empty when the spell has no status.</param>
        /// <param name="end">Optional cleanup to run when concentration breaks. Null when removing the status is enough.</param>
        /// <param name="meterAdd">Flat concentration points this spell adds. Zero adds nothing.</param>
        /// <param name="damaging">True when this concentration spell deals damage, so a feign ragdoll ends it.</param>
        public static void Remember(Player player, string statusName, System.Action end, float meterAdd, bool damaging)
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

            float add = meterAdd > 0f ? meterAdd : 0f;
            list.Add(new Entry { StatusName = statusName ?? string.Empty, End = end, MeterAdd = add, Damaging = damaging });
            AddFloor(id, add);
            BreakIfFull(player);
        }

        /// <summary>
        /// True when this player still has the named concentration spell recorded.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <param name="statusName">Status name recorded with the concentration spell.</param>
        /// <returns>True when that concentration spell is still active.</returns>
        public static bool Holding(Player player, string statusName)
        {
            if (player == null || string.IsNullOrEmpty(statusName))
            {
                return false;
            }

            List<Entry> list;
            if (!active.TryGetValue(player.GetPlayerID(), out list))
            {
                return false;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].StatusName == statusName)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// True when this player currently has at least one concentration spell recorded.
        /// </summary>
        /// <param name="player">The player to check.</param>
        internal static float Reserved(Player player, string statusName)
        {
            if (player == null)
            {
                return 0f;
            }

            List<Entry> list;
            if (!active.TryGetValue(player.GetPlayerID(), out list))
            {
                return 0f;
            }

            float total = 0f;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].StatusName == statusName)
                {
                    total += list[i].MeterAdd;
                }
            }

            return total;
        }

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
        /// The value is the sum of active concentration spell values plus temporary concentration.
        /// </summary>
        /// <param name="player">The player whose meter is read.</param>
        /// <returns>The meter value, or 0 when the player is missing or has no concentration.</returns>
        public static float Meter(Player player)
        {
            if (player == null)
            {
                return 0f;
            }

            return Mathf.Clamp(Total(player.GetPlayerID()), 0f, MeterMax);
        }

        /// <summary>
        /// Adds concentration from a hit. The gain is three times the percent of max health that the hit dealt.
        /// The gain is temporary and starts falling after 3 seconds without taking damage.
        /// Hits while the player has no concentration do nothing.
        /// </summary>
        /// <param name="player">The player who was hit.</param>
        /// <param name="damage">Health the hit actually removed.</param>
        public static void OnHit(Player player, float damage)
        {
            if (player == null || damage <= 0f || Meter(player) <= 0f)
            {
                return;
            }

            float max = player.GetMaxHealth();
            if (max <= 0.01f)
            {
                return;
            }

            float percent = (damage / max) * 100f;
            AddTemporary(player, 3f * percent);
        }

        /// <summary>
        /// Adds a flat amount of concentration the same way a concentration spell does.
        /// The amount stays on the meter and does not fall over time.
        /// </summary>
        /// <param name="player">The player whose meter gains the flat amount.</param>
        /// <param name="amount">Flat concentration points to add.</param>
        public static void AddFlat(Player player, float amount)
        {
            if (player == null || amount <= 0f)
            {
                return;
            }

            AddFloor(player.GetPlayerID(), amount);
            BreakIfFull(player);
        }

        /// <summary>
        /// Adds temporary concentration the same way damage does.
        /// The amount starts falling after 3 seconds without taking damage.
        /// </summary>
        /// <param name="player">The player whose meter gains the temporary amount.</param>
        /// <param name="amount">Temporary concentration points to add.</param>
        public static void AddTemporary(Player player, float amount)
        {
            if (player == null || amount <= 0f)
            {
                return;
            }

            long id = player.GetPlayerID();
            float value;
            temporary.TryGetValue(id, out value);
            temporary[id] = value + amount;
            nextDrop[id] = Time.time + DecayDelay;
            BreakIfFull(player);
        }

        /// <summary>
        /// Lowers temporary concentration by one point for each second after 3 seconds without taking damage.
        /// The meter does not fall below the sum of the active concentration spells.
        /// </summary>
        /// <param name="player">The local player whose temporary concentration may fall.</param>
        public static void Tick(Player player)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            if (ritesBreak.Contains(id) && player.GetHealth() > 0f)
            {
                FinishRitesBreak(player);
            }

            float temp;
            if (!temporary.TryGetValue(id, out temp) || temp <= 0f)
            {
                return;
            }

            float dropAt;
            if (!nextDrop.TryGetValue(id, out dropAt))
            {
                return;
            }

            while (temp > 0f && Time.time >= dropAt)
            {
                temp -= 1f;
                dropAt += DecayTick;
            }

            if (temp < 0f)
            {
                temp = 0f;
            }

            temporary[id] = temp;
            nextDrop[id] = dropAt;
        }


        /// <summary>
        /// Removes one recorded concentration spell, identified by the cleanup it registered, and subtracts that spell's flat concentration.
        /// </summary>
        /// <param name="player">The player who cast the concentration spell.</param>
        /// <param name="end">The cleanup registered with that concentration spell.</param>
        /// <returns>True when that spell was still recorded and was removed.</returns>
        public static bool Release(Player player, System.Action end)
        {
            if (player == null || end == null)
            {
                return false;
            }

            long id = player.GetPlayerID();
            List<Entry> list;
            if (!active.TryGetValue(id, out list))
            {
                return false;
            }

            int found = -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].End == end)
                {
                    found = i;
                    break;
                }
            }

            if (found < 0)
            {
                return false;
            }

            Entry entry = list[found];
            list.RemoveAt(found);
            float floor;
            spellFloor.TryGetValue(id, out floor);
            floor -= entry.MeterAdd;
            if (floor < 0f)
            {
                floor = 0f;
            }

            spellFloor[id] = floor;
            bool stillNamed = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].StatusName == entry.StatusName)
                {
                    stillNamed = true;
                    break;
                }
            }

            if (!stillNamed && !string.IsNullOrEmpty(entry.StatusName))
            {
                Statuses.Clear(player, entry.StatusName);
            }

            if (entry.End != null)
            {
                entry.End();
            }

            return true;
        }

        /// <summary>
        /// Ends every damaging concentration spell this player has cast and releases those spells' flat concentration.
        /// Concentration spells that do not deal damage stay up, and temporary concentration is left as it is.
        /// </summary>
        /// <param name="player">The player whose damaging concentration spells should end.</param>
        public static void EndDamaging(Player player)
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

            List<Entry> ending = new List<Entry>();
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].Damaging)
                {
                    ending.Add(list[i]);
                    list.RemoveAt(i);
                }
            }

            if (ending.Count == 0)
            {
                return;
            }

            float floor;
            spellFloor.TryGetValue(id, out floor);
            for (int i = 0; i < ending.Count; i++)
            {
                floor -= ending[i].MeterAdd;
            }

            if (floor < 0f)
            {
                floor = 0f;
            }

            spellFloor[id] = floor;
            for (int i = 0; i < ending.Count; i++)
            {
                Entry entry = ending[i];
                bool stillNamed = false;
                for (int j = 0; j < list.Count; j++)
                {
                    if (list[j].StatusName == entry.StatusName)
                    {
                        stillNamed = true;
                        break;
                    }
                }

                if (!stillNamed && !string.IsNullOrEmpty(entry.StatusName))
                {
                    Statuses.Clear(player, entry.StatusName);
                }

                if (entry.End != null)
                {
                    entry.End();
                }
            }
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
            ritesBreak.Remove(id);
            spellFloor[id] = 0f;
            temporary[id] = 0f;
            nextDrop.Remove(id);
            List<Entry> list;
            if (!active.TryGetValue(id, out list) || list.Count == 0)
            {
                return;
            }

            Entry[] ending = list.ToArray();
            list.Clear();
            for (int i = 0; i < ending.Length; i++)
            {
                Finish(player, ending[i]);
            }
        }

        /// <summary>
        /// Ends whatever a lethal hit left up for Sacrificial Rites, once the Rites or another death save has resolved.
        /// Does nothing when no lethal hit broke concentration.
        /// </summary>
        /// <param name="player">The player who survived or is dying.</param>
        public static void FinishRitesBreak(Player player)
        {
            if (player != null && ritesBreak.Contains(player.GetPlayerID()))
            {
                EndAll(player);
            }
        }

        // One failing cleanup must not leave the spells after it running.
        private static void Finish(Player player, Entry entry)
        {
            try
            {
                if (!string.IsNullOrEmpty(entry.StatusName))
                {
                    Statuses.Clear(player, entry.StatusName);
                }

                if (entry.End != null)
                {
                    entry.End();
                }
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
            }
        }

        private static bool HoldsForRites(string statusName)
        {
            return statusName == BloodTether.StatusName || statusName == PainDistribution.StatusName;
        }

        private static void EndAllButTethers(Player player, List<Entry> list, float kept)
        {
            long id = player.GetPlayerID();
            spellFloor[id] = kept;
            temporary[id] = 0f;
            nextDrop.Remove(id);
            List<Entry> ending = list.FindAll(entry => !HoldsForRites(entry.StatusName));
            list.RemoveAll(entry => !HoldsForRites(entry.StatusName));
            for (int i = 0; i < ending.Count; i++)
            {
                Finish(player, ending[i]);
            }
        }

        private static void AddFloor(long id, float amount)
        {
            if (amount <= 0f)
            {
                return;
            }

            float value;
            spellFloor.TryGetValue(id, out value);
            spellFloor[id] = value + amount;
        }

        private static float Total(long id)
        {
            float floor;
            spellFloor.TryGetValue(id, out floor);
            float temp;
            temporary.TryGetValue(id, out temp);
            return floor + temp;
        }

        private static void BreakIfFull(Player player)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            if (Total(id) < MeterMax)
            {
                return;
            }

            // A lethal hit always fills the meter first, so Sacrificial Rites needs Blood Tether and Pain Distribution
            // to hold until the death check. Only that hit holds them; every other break ends them here.
            List<Entry> list;
            if (player.GetHealth() <= 0f && SkillMath.Stat(player, "sacrifice") > 0f && active.TryGetValue(id, out list))
            {
                float kept = 0f;
                int tethers = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    if (HoldsForRites(list[i].StatusName))
                    {
                        kept += list[i].MeterAdd;
                        tethers++;
                    }
                }

                if (tethers > 0 && kept < MeterMax)
                {
                    EndAllButTethers(player, list, kept);
                    ritesBreak.Add(id);
                    return;
                }
            }

            EndAll(player);
        }
    }
}
