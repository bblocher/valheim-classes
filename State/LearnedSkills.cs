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

        private static readonly Dictionary<long, Dictionary<string, CacheEntry>> cache = new Dictionary<long, Dictionary<string, CacheEntry>>();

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
            // Performance: key by player id then class id, so a lookup builds no string.
            long playerId = player.GetPlayerID();
            Dictionary<string, CacheEntry> byClass;
            if (!cache.TryGetValue(playerId, out byClass))
            {
                byClass = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
                cache[playerId] = byClass;
            }

            CacheEntry entry;
            if (byClass.TryGetValue(classId, out entry) && string.Equals(entry.Raw, raw, StringComparison.Ordinal))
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

            if (classId == "monk")
            {
                // Safe Fall moved from level 15 to level 3. A Monk who learned it keeps it.
                if (ids.Remove("monk.15.safefall"))
                {
                    ids.Add("monk.3.safefall");
                }

                // Flying Kick moved from level 34 to level 49, Intimidation from 46 to 41, and Inner Focus from 48 to 43.
                // A Monk who learned any of them keeps it.
                MoveMonkSkill(ids, "monk.34.flykick", "monk.49.flykick");
                MoveMonkSkill(ids, "monk.46.intimidate", "monk.41.intimidate");
                MoveMonkSkill(ids, "monk.48.focus", "monk.43.focus");

                // Celestial Fists became its own skill. Flurry (monk.21.flurry) stays as it was saved.
                MoveMonkSkill(ids, "monk.80.flurry", "monk.80.celestialfists");

                // Tiger Claw, formerly Cross, no longer replaces Jab. Jab (monk.2.jab) stays as it was saved.
                MoveMonkSkill(ids, "monk.52.jab", "monk.52.tigerclaw");

                // Kick and Round Kick swapped levels. A Monk who learned either keeps it.
                MoveMonkSkill(ids, "monk.27.kick", "monk.15.kick");
                MoveMonkSkill(ids, "monk.15.roundkick", "monk.27.roundkick");

                // Wholeness and Light Feet were removed. A Monk loses them without losing any other skill.
                List<string> removed = null;
                foreach (string id in ids)
                {
                    if (IsRetiredMonkSkill(id))
                    {
                        if (removed == null)
                        {
                            removed = new List<string>();
                        }

                        removed.Add(id);
                    }
                }

                if (removed != null)
                {
                    for (int i = 0; i < removed.Count; i++)
                    {
                        ids.Remove(removed[i]);
                    }
                }
            }

            if (classId == "enchanter")
            {
                // Lull, Befuddle, and Feedback were removed as duplicates.
                ids.Remove("enchanter.12.lull");
                ids.Remove("enchanter.34.befuddle");
                ids.Remove("enchanter.46.feedback");
            }

            if (classId == "cleric")
            {
                // Mercy moved from level 8 to level 30 as a single passive.
                MoveMonkSkill(ids, "cleric.8.mercy", "cleric.30.mercy");
                // Renewal (L32) was replaced by Greater Healing (L32), and Benediction (L70) by Complete Healing (L70).
                MoveMonkSkill(ids, "cleric.32.renewal", "cleric.32.greaterheal");
                MoveMonkSkill(ids, "cleric.70.heal", "cleric.70.completeheal");
                // Sanctuary (L56) and Solace (L66) were removed.
                ids.Remove("cleric.56.sanctuary");
                ids.Remove("cleric.66.solace");
                // The level 2 Wrath became Smite, its own skill. Level 62 Wrath keeps cleric.62.wrath.
                MoveMonkSkill(ids, "cleric.2.wrath", "cleric.2.smite");
                // Blessed Hammer (level 24) was added in Volume III; Clerics who already learned L26 or L30 get it too.
                if (ids.Contains("cleric.20.revive") || ids.Contains("cleric.20.blessing"))
                {
                    ids.Add("cleric.18.senseundead");
                }
                if (ids.Contains("cleric.26.turn") || ids.Contains("cleric.30.mercy"))
                {
                    ids.Add("cleric.24.blessedhammer");
                }
                if (ids.Contains("cleric.38.bane") || ids.Contains("cleric.44.barrier") || ids.Contains("cleric.56.hammerwrath") || ids.Contains("cleric.62.wrath") || ids.Contains("cleric.70.completeheal"))
                {
                    ids.Add("cleric.35.turnundead");
                }
                if (ids.Contains("cleric.62.wrath") || ids.Contains("cleric.70.completeheal"))
                {
                    ids.Add("cleric.56.hammerwrath");
                }
                if (ids.Contains("cleric.70.completeheal") || ids.Contains("cleric.80.intervention"))
                {
                    ids.Add("cleric.66.celestialknight");
                }
            }

            if (classId == "bard")
            {
                ShiftBard(ids);
                MigrateBard(ids);

                // Toil Chant was added after the kit, and since the level swap it comes before Mending Ballad.
                // A Bard who knows Mending Ballad or Lingering Notes gets it too.
                if (ids.Contains("bard.17.mending") || ids.Contains("bard.22.lingernotes"))
                {
                    ids.Add("bard.12.toilchant");
                }
            }

            byClass[classId] = new CacheEntry { Raw = raw, Ids = ids };
            return ids;
        }

        private static bool IsRetiredMonkSkill(string id)
        {
            string[] parts = id.Split('.');
            return parts.Length == 3 && parts[0] == "monk" && (parts[2] == "whole" || parts[2] == "lightfeet");
        }

        // Moves one learned Monk skill id to its new level, keeping it learned.
        private static void MoveMonkSkill(HashSet<string> ids, string from, string to)
        {
            if (ids.Remove(from))
            {
                ids.Add(to);
            }
        }

        // Saves the Enchanter's learned skills without the removed duplicate spells.
        internal static void PersistEnchanterMigration(Player player)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }

            string raw = SaveSync.Read(player, Key("enchanter"));
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }

            string[] parts = raw.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == "enchanter.12.lull" || parts[i] == "enchanter.34.befuddle" || parts[i] == "enchanter.46.feedback")
                {
                    WriteSet(player, "enchanter", new HashSet<string>(ReadSet(player, "enchanter"), StringComparer.Ordinal));
                    return;
                }
            }
        }

        // Saves the migrated Cleric skills for the owning player, so moved and retired ids update cleanly.
        internal static void PersistClericMigration(Player player)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }

            string raw = SaveSync.Read(player, Key("cleric"));
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }

            string[] parts = raw.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == "cleric.8.mercy" || parts[i] == "cleric.32.renewal" || parts[i] == "cleric.70.heal" || parts[i] == "cleric.56.sanctuary" || parts[i] == "cleric.66.solace" || parts[i] == "cleric.2.wrath")
                {
                    WriteSet(player, "cleric", new HashSet<string>(ReadSet(player, "cleric"), StringComparer.Ordinal));
                    return;
                }
            }
        }

        // Saves the migrated Monk skills for the owning player, so retired skills leave the saved data.
        internal static void PersistMonkMigration(Player player)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }

            string raw = SaveSync.Read(player, Key("monk"));
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }

            string[] parts = raw.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == "monk.15.safefall" || parts[i] == "monk.34.flykick" || parts[i] == "monk.46.intimidate" || parts[i] == "monk.48.focus" || parts[i] == "monk.80.flurry" || parts[i] == "monk.52.jab" || parts[i] == "monk.27.kick" || parts[i] == "monk.15.roundkick" || IsRetiredMonkSkill(parts[i]))
                {
                    WriteSet(player, "monk", new HashSet<string>(ReadSet(player, "monk"), StringComparer.Ordinal));
                    return;
                }
            }
        }

        // The Bard levels used from 0.3.316 to 0.3.318, before the kit was spread evenly over levels 1 to 80.
        private static readonly string[] ShiftedBardIds =
        {
            "bard.1.deepbreath", "bard.2.wayfarer", "bard.6.hearthjig", "bard.8.toilchant", "bard.10.mending", "bard.13.lingernotes", "bard.17.tideshanty",
            "bard.21.farvoice", "bard.25.lullaby", "bard.29.quickrefrain", "bard.33.seasons", "bard.37.easytempo", "bard.42.runesong", "bard.47.mastery",
            "bard.52.skyair", "bard.58.weave", "bard.63.vanish", "bard.69.skaldpack", "bard.75.dirge"
        };

        // The Bard levels used in 0.3.319, before Seasons' Round was removed.
        private static readonly string[] SpreadBardIds =
        {
            "bard.1.deepbreath", "bard.2.wayfarer", "bard.7.hearthjig", "bard.11.mending", "bard.16.toilchant", "bard.20.lingernotes", "bard.25.tideshanty",
            "bard.30.lullaby", "bard.34.farvoice", "bard.39.seasons", "bard.43.quickrefrain", "bard.48.haulmarch", "bard.52.easytempo",
            "bard.57.runesong", "bard.62.skyair", "bard.66.mastery", "bard.71.vanish", "bard.75.dirge", "bard.80.weave"
        };

        // The Bard levels used in 0.3.320 and 0.3.321, before Mending Ballad swapped with Toil Chant
        // and Carrying Voice swapped with Hauler's March.
        private static readonly string[] EvenBardIds =
        {
            "bard.1.deepbreath", "bard.2.wayfarer", "bard.7.hearthjig", "bard.12.mending", "bard.17.toilchant", "bard.22.lingernotes", "bard.26.tideshanty",
            "bard.31.lullaby", "bard.36.farvoice", "bard.41.quickrefrain", "bard.46.haulmarch", "bard.51.easytempo",
            "bard.56.runesong", "bard.61.skyair", "bard.65.mastery", "bard.70.vanish", "bard.75.dirge", "bard.80.weave"
        };

        // The Bard levels used in 0.3.322, before Warband Cadence took level 31, Drowsy Lullaby moved to 70,
        // and Vanishing Verse was removed.
        private static readonly string[] SwappedBardIds =
        {
            "bard.1.deepbreath", "bard.2.wayfarer", "bard.7.hearthjig", "bard.12.toilchant", "bard.17.mending", "bard.22.lingernotes", "bard.26.tideshanty",
            "bard.31.lullaby", "bard.36.haulmarch", "bard.41.quickrefrain", "bard.46.farvoice", "bard.51.easytempo",
            "bard.56.runesong", "bard.61.skyair", "bard.65.mastery", "bard.70.vanish", "bard.75.dirge", "bard.80.weave"
        };

        private static bool HasShifted(HashSet<string> ids, string[] layout)
        {
            for (int i = 0; i < layout.Length; i++)
            {
                if (ids.Contains(layout[i]) && SkillCatalog.Find(layout[i]) == null)
                {
                    return true;
                }
            }

            return false;
        }

        // Each skill learned at an old level stays learned at its new level, even when that level is still ahead.
        // Skald's Pack becomes Hauler's March, and Seasons' Round and Vanishing Verse are dropped. The book-volume rule then fills in
        // anything new in a studied volume.
        private static void ShiftBard(HashSet<string> ids)
        {
            string[] layout;
            bool beforeToil;
            if (HasShifted(ids, ShiftedBardIds))
            {
                layout = ShiftedBardIds;
                beforeToil = true;
            }
            else if (HasShifted(ids, SpreadBardIds))
            {
                layout = SpreadBardIds;
                beforeToil = false;
            }
            // The 0.3.322 layout shares its two retired ids with the one before, so it is checked first.
            else if ((ids.Contains("bard.12.toilchant") || ids.Contains("bard.17.mending") || ids.Contains("bard.36.haulmarch") || ids.Contains("bard.46.farvoice")) && HasShifted(ids, SwappedBardIds))
            {
                layout = SwappedBardIds;
                beforeToil = false;
            }
            else if (HasShifted(ids, EvenBardIds))
            {
                layout = EvenBardIds;
                beforeToil = false;
            }
            else
            {
                return;
            }

            List<SkillDef> all = SkillCatalog.ForClass("bard");
            Dictionary<string, SkillDef> now = new Dictionary<string, SkillDef>(StringComparer.Ordinal);
            for (int i = 0; i < all.Count; i++)
            {
                now[all[i].Button] = all[i];
            }

            int[] reached = new int[9];
            int[] had = new int[9];
            int[] total = new int[9];
            for (int i = 0; i < layout.Length; i++)
            {
                string old = layout[i];
                string[] parts = old.Split('.');
                int level = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                string button = parts[2];
                int volume = VolumeForLevel(level);
                // Toil Chant came later, so a volume studied before it still counts as complete.
                bool counted = !beforeToil || button != BardKit.Work;
                if (counted)
                {
                    total[volume]++;
                }

                if (!ids.Remove(old))
                {
                    continue;
                }

                reached[volume] = Mathf.Max(reached[volume], level);
                if (counted)
                {
                    had[volume]++;
                }

                SkillDef moved;
                if (now.TryGetValue(button == "skaldpack" ? BardKit.Carry : button, out moved))
                {
                    ids.Add(moved.Id);
                }

                if (old == "bard.10.mending" && now.TryGetValue(BardKit.Work, out moved))
                {
                    ids.Add(moved.Id);
                }
            }

            for (int i = 0; i < all.Count; i++)
            {
                int volume = VolumeForLevel(all[i].Level);
                if (reached[volume] > 0 && (all[i].Level <= reached[volume] || had[volume] >= total[volume]))
                {
                    ids.Add(all[i].Id);
                }
            }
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
            long playerId = player.GetPlayerID();
            Dictionary<string, CacheEntry> byClass;
            if (!cache.TryGetValue(playerId, out byClass))
            {
                byClass = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
                cache[playerId] = byClass;
            }

            byClass[classId] = new CacheEntry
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
