using System;
using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.Gameplay;
using ValheimClasses.UI;

namespace ValheimClasses.State
{
    /// <summary>
    /// Tracks which class skills a character has learned from Ancient Books of Knowledge
    /// (or unlocked via the vcskills test command). Persisted per-character and per-class
    /// in Player.m_customData and synced to the network ZDO via SaveSync.
    /// </summary>
    public static class LearnedSkills
    {
        private const string KeyPrefix = "ValheimClasses.Learned.";
        private static readonly string[] Numerals = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII" };

        private sealed class CacheEntry
        {
            public string Raw;
            public HashSet<string> Ids;
        }

        private static readonly Dictionary<string, CacheEntry> cache = new Dictionary<string, CacheEntry>();

        /// <summary>
        /// Incremented whenever any learned-skill set changes so the hotbar and class book refresh.
        /// </summary>
        public static int Revision { get; private set; }

        /// <summary>
        /// Maps a skill's unlock level to its Ancient Book of Knowledge volume (1 through 8).
        /// Volume I covers 1-10, Volume II covers 11-20, ..., Volume VIII covers 71-80+.
        /// </summary>
        /// <param name="level">The skill's catalog level.</param>
        /// <returns>Volume number from 1 to 8.</returns>
        public static int VolumeForLevel(int level)
        {
            if (level <= 10)
            {
                return 1;
            }

            if (level > 70)
            {
                return 8;
            }

            return ((level - 1) / 10) + 1;
        }

        /// <summary>
        /// Returns the Roman numeral (I through VIII) for a volume number.
        /// </summary>
        /// <param name="volume">Volume number from 1 to 8.</param>
        /// <returns>Roman numeral string.</returns>
        public static string VolumeRoman(int volume)
        {
            int idx = Mathf.Clamp(volume, 1, Numerals.Length) - 1;
            return Numerals[idx];
        }

        /// <summary>
        /// Returns true when the player has learned the given skill row.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <param name="skill">The catalog skill row to check.</param>
        /// <returns>True when the skill has been learned for its class.</returns>
        public static bool IsLearned(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return false;
            }

            return IsLearned(player, skill.ClassId, skill.Id);
        }

        /// <summary>
        /// Returns true when the player has learned the specified skill id for the given class.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <param name="classId">The class id that owns the skill.</param>
        /// <param name="skillId">The catalog skill id.</param>
        /// <returns>True when the skill id is recorded as learned.</returns>
        public static bool IsLearned(Player player, string classId, string skillId)
        {
            if (player == null || string.IsNullOrEmpty(classId) || string.IsNullOrEmpty(skillId))
            {
                return false;
            }

            HashSet<string> learned = ReadSet(player, classId);
            return learned.Contains(skillId);
        }

        /// <summary>
        /// Returns all skills for a class that belong to the given Ancient Book of Knowledge volume,
        /// sorted by level ascending and then name.
        /// </summary>
        /// <param name="classId">The class id to query.</param>
        /// <param name="volume">Volume number from 1 to 8.</param>
        /// <returns>Ordered list of skill rows in that volume's level band.</returns>
        public static List<SkillDef> SkillsForVolume(string classId, int volume)
        {
            List<SkillDef> list = new List<SkillDef>();
            if (string.IsNullOrEmpty(classId) || volume < 1 || volume > 8)
            {
                return list;
            }

            List<SkillDef> all = SkillCatalog.ForClass(classId);
            for (int i = 0; i < all.Count; i++)
            {
                if (VolumeForLevel(all[i].Level) == volume)
                {
                    list.Add(all[i]);
                }
            }

            SortSkills(list);
            return list;
        }

        /// <summary>
        /// Teaches the player every unlearned skill in the given volume whose level requirement
        /// the player currently meets, persists the change, and refreshes passives and UI.
        /// </summary>
        /// <param name="player">The player studying the book.</param>
        /// <param name="classId">The player's current class id.</param>
        /// <param name="volume">Volume number from 1 to 8.</param>
        /// <param name="remainingFutureCount">Outputs how many unlearned skills remain in this volume above the player's current level.</param>
        /// <returns>The list of skills newly learned from this interaction.</returns>
        public static List<SkillDef> LearnAvailableFromVolume(Player player, string classId, int volume, out int remainingFutureCount)
        {
            remainingFutureCount = 0;
            List<SkillDef> learnedNow = new List<SkillDef>();
            if (player == null || string.IsNullOrEmpty(classId) || volume < 1 || volume > 8)
            {
                return learnedNow;
            }

            int level = Progress.GetLevel(player);
            HashSet<string> learned = new HashSet<string>(ReadSet(player, classId), StringComparer.Ordinal);
            List<SkillDef> volumeSkills = SkillsForVolume(classId, volume);

            for (int i = 0; i < volumeSkills.Count; i++)
            {
                SkillDef skill = volumeSkills[i];
                if (learned.Contains(skill.Id))
                {
                    continue;
                }

                if (skill.Level <= level)
                {
                    learned.Add(skill.Id);
                    learnedNow.Add(skill);
                }
                else
                {
                    remainingFutureCount++;
                }
            }

            if (learnedNow.Count > 0)
            {
                WriteSet(player, classId, learned);
                BarLayout.PlaceNewlyLearned(player, classId, learnedNow);
                RefreshAll(player);
            }

            return learnedNow;
        }

        /// <summary>
        /// Marks all skills in the given volume as learned for the player's class (for testing via vcskills).
        /// Skills above the player's current level still require reaching their level to use.
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <param name="classId">The player's current class id.</param>
        /// <param name="volume">Volume number from 1 to 8.</param>
        /// <param name="newlyLearned">Outputs the subset of skills that were not previously learned.</param>
        /// <returns>All skills belonging to the volume, sorted by level then name.</returns>
        public static List<SkillDef> UnlockVolumeForTesting(Player player, string classId, int volume, out List<SkillDef> newlyLearned)
        {
            newlyLearned = new List<SkillDef>();
            List<SkillDef> volumeSkills = SkillsForVolume(classId, volume);
            if (player == null || string.IsNullOrEmpty(classId) || volumeSkills.Count == 0)
            {
                return volumeSkills;
            }

            HashSet<string> learned = new HashSet<string>(ReadSet(player, classId), StringComparer.Ordinal);
            for (int i = 0; i < volumeSkills.Count; i++)
            {
                SkillDef skill = volumeSkills[i];
                if (learned.Add(skill.Id))
                {
                    newlyLearned.Add(skill);
                }
            }

            if (newlyLearned.Count > 0)
            {
                WriteSet(player, classId, learned);
                BarLayout.PlaceNewlyLearned(player, classId, newlyLearned);
                RefreshAll(player);
            }

            return volumeSkills;
        }

        /// <summary>
        /// Marks all skills across Volumes I through VIII as learned for the player's class (for testing via vcskills all).
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <param name="classId">The player's current class id.</param>
        /// <param name="newlyLearned">Outputs the subset of skills that were not previously learned.</param>
        /// <returns>All skills belonging to the class, sorted by level then name.</returns>
        public static List<SkillDef> UnlockAllForTesting(Player player, string classId, out List<SkillDef> newlyLearned)
        {
            newlyLearned = new List<SkillDef>();
            if (player == null || string.IsNullOrEmpty(classId))
            {
                return new List<SkillDef>();
            }

            List<SkillDef> all = SkillCatalog.ForClass(classId);
            SortSkills(all);
            HashSet<string> learned = new HashSet<string>(ReadSet(player, classId), StringComparer.Ordinal);
            for (int i = 0; i < all.Count; i++)
            {
                if (learned.Add(all[i].Id))
                {
                    newlyLearned.Add(all[i]);
                }
            }

            if (newlyLearned.Count > 0)
            {
                WriteSet(player, classId, learned);
                BarLayout.PlaceNewlyLearned(player, classId, newlyLearned);
                RefreshAll(player);
            }

            return all;
        }

        /// <summary>
        /// Clears all learned skills for the given class so books can be tested again.
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <param name="classId">The class id whose learned skills should be cleared.</param>
        /// <returns>The number of learned skills that were removed.</returns>
        public static int Reset(Player player, string classId)
        {
            if (player == null || string.IsNullOrEmpty(classId))
            {
                return 0;
            }

            int count = ReadSet(player, classId).Count;
            WriteSet(player, classId, new HashSet<string>(StringComparer.Ordinal));
            SkillCast.DropClassEffects(player);
            RefreshAll(player);
            return count;
        }

        private static string Key(string classId)
        {
            return KeyPrefix + classId;
        }

        private static HashSet<string> ReadSet(Player player, string classId)
        {
            string raw = SaveSync.Read(player, Key(classId)) ?? string.Empty;
            string cacheKey = player.GetPlayerID().ToString() + ":" + classId;
            CacheEntry entry;
            if (cache.TryGetValue(cacheKey, out entry) && string.Equals(entry.Raw, raw, StringComparison.Ordinal))
            {
                return entry.Ids;
            }

            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(raw))
            {
                string[] parts = raw.Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (!string.IsNullOrEmpty(parts[i]))
                    {
                        ids.Add(parts[i]);
                    }
                }
            }

            if (classId == "ranger" && ids.Contains("ranger.80.true"))
            {
                ids.Add("ranger.80.quarry");
            }

            // Track moved from level 72 to level 3, so a Ranger who learned it at 72 keeps it.
            if (classId == "ranger" && ids.Contains("ranger.72.track"))
            {
                ids.Add("ranger.3.track");
            }

            // Cleric Resurrection moved from level 74 to level 50, so a Cleric who learned it at 74 keeps it.
            if (classId == "cleric" && ids.Contains("cleric.74.raise"))
            {
                ids.Add("cleric.50.raise");
            }

            // Poison Arrow moved from level 5 to level 11, so a Ranger who learned it at 5 keeps it.
            if (classId == "ranger" && ids.Contains("ranger.5.poison"))
            {
                ids.Add("ranger.11.poison");
            }

            if (classId == "bard")
            {
                MigrateBard(ids);

                // Toil Chant was added at level 8. A Bard who already knows the later skill of that volume studied it past 8.
                if (ids.Contains("bard.10.mending"))
                {
                    ids.Add("bard.8.toilchant");
                }
            }

            cache[cacheKey] = new CacheEntry { Raw = raw, Ids = ids };
            return ids;
        }

        // The Bard kit was replaced. Each retired skill a Bard had learned grants the new skills in the same
        // book volume up to that skill's level. A fully learned volume grants the whole new volume.
        private static readonly int[] RetiredBardLevels = { 1, 2, 6, 10, 14, 18, 22, 26, 30, 34, 38, 40, 42, 46, 52, 58, 64, 70, 74, 80 };

        private static void MigrateBard(HashSet<string> ids)
        {
            if (ids.Count == 0)
            {
                return;
            }

            List<string> retired = null;
            int[] reached = new int[9];
            int[] had = new int[9];
            foreach (string id in ids)
            {
                if (SkillCatalog.Find(id) != null)
                {
                    continue;
                }

                string[] parts = id.Split('.');
                int level;
                if (parts.Length != 3 || parts[0] != "bard" || !int.TryParse(parts[1], out level))
                {
                    continue;
                }

                if (retired == null)
                {
                    retired = new List<string>();
                }

                retired.Add(id);
                int volume = VolumeForLevel(level);
                reached[volume] = Mathf.Max(reached[volume], level);
                had[volume]++;
            }

            if (retired == null)
            {
                return;
            }

            int[] total = new int[9];
            for (int i = 0; i < RetiredBardLevels.Length; i++)
            {
                total[VolumeForLevel(RetiredBardLevels[i])]++;
            }

            for (int i = 0; i < retired.Count; i++)
            {
                ids.Remove(retired[i]);
            }

            List<SkillDef> all = SkillCatalog.ForClass("bard");
            for (int i = 0; i < all.Count; i++)
            {
                int volume = VolumeForLevel(all[i].Level);
                if (had[volume] > 0 && (all[i].Level <= reached[volume] || had[volume] >= total[volume]))
                {
                    ids.Add(all[i].Id);
                }
            }
        }

        private static void WriteSet(Player player, string classId, HashSet<string> ids)
        {
            string raw = string.Empty;
            if (ids != null && ids.Count > 0)
            {
                List<string> sorted = new List<string>(ids);
                sorted.Sort(StringComparer.Ordinal);
                raw = string.Join("|", sorted.ToArray());
            }

            SaveSync.Write(player, Key(classId), raw);
            string cacheKey = player.GetPlayerID().ToString() + ":" + classId;
            cache[cacheKey] = new CacheEntry
            {
                Raw = raw,
                Ids = new HashSet<string>(ids ?? new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal)
            };
            Revision++;
        }

        private static void RefreshAll(Player player)
        {
            SkillMath.Invalidate();
            FoodScale.Apply(player);
            Action changed = BarLayout.Changed;
            if (changed != null)
            {
                changed();
            }

            if (ClassBook.Instance != null)
            {
                ClassBook.Instance.RefreshIfOpen();
            }
        }

        private static void SortSkills(List<SkillDef> list)
        {
            list.Sort(delegate (SkillDef a, SkillDef b)
            {
                int byLevel = a.Level.CompareTo(b.Level);
                if (byLevel != 0)
                {
                    return byLevel;
                }

                return string.CompareOrdinal(a.Name, b.Name);
            });
        }
    }
}
