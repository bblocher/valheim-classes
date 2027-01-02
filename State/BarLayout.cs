using System;
using System.Collections.Generic;
using System.Globalization;
using ValheimClasses.Catalog;
using ValheimClasses.Gameplay;

namespace ValheimClasses.State
{
    /// <summary>
    /// Ten skill-bar slots saved per class. Empty slots stay empty.
    /// A skill the player removes is not put back. A skill learned later fills the first empty slot.
    /// </summary>
    public static class BarLayout
    {
        public const int Slots = 10;

        /// <summary>
        /// Bumps when a layout is written so the hotbar can rebuild.
        /// </summary>
        public static int Revision { get; private set; }

        /// <summary>
        /// The class book refreshes after a drag.
        /// </summary>
        public static Action Changed;

        private static Player ensuredPlayer;
        private static string ensuredClass;
        private static string ensuredRaw;
        private static int ensuredLevel = -1;
        private static int ensuredLearned = -1;
        private static int ensuredRevision = -1;

        private static void RememberEnsure(Player player, string classId)
        {
            ensuredPlayer = player;
            ensuredClass = classId;
            ensuredRaw = SaveSync.Read(player, Key(classId)) ?? string.Empty;
            ensuredLevel = Progress.GetLevel(player);
            ensuredLearned = LearnedSkills.Revision;
            ensuredRevision = Revision;
        }

        public static void Ensure(Player player, string classId)
        {
            if (player == null || string.IsNullOrEmpty(classId))
            {
                return;
            }

            // Performance: the skill bar calls this every frame. Nothing below can change the bar unless the
            // saved bar, level, learned skills, layout revision, or class changed since the last full pass.
            string ensureRaw = SaveSync.Read(player, Key(classId)) ?? string.Empty;
            int ensureLevel = Progress.GetLevel(player);
            if (ensuredPlayer == player && ensuredClass == classId && ensuredRaw == ensureRaw
                && ensuredLevel == ensureLevel && ensuredLearned == LearnedSkills.Revision && ensuredRevision == Revision)
            {
                return;
            }

            LearnedSkills.PersistMonkMigration(player);
            LearnedSkills.PersistClericMigration(player);
            LearnedSkills.PersistEnchanterMigration(player);
            int level = Progress.GetLevel(player);
            string raw = SaveSync.Read(player, Key(classId));
            if (string.IsNullOrEmpty(raw))
            {
                string[] fresh = Empty();
                Fill(player, classId, fresh, 0, level, false);
                Write(player, classId, level, fresh);
                SaveSync.Write(player, GenKey(classId), "1");
                SaveSync.Write(player, BeastKey, "1");
                SaveSync.Write(player, BeastKey2, "1");
                SaveSync.Write(player, BeastKey3, "1");
                SaveSync.Write(player, NecroKey, "1");
                SaveSync.Write(player, CasterKey + "." + classId, "1");
                SaveSync.Write(player, SpiritKey, "1");
                SaveSync.Write(player, TreeKey, "1");
                SaveSync.Write(player, ArcaneKey, "1");
                if (classId == "monk" && player == Player.m_localPlayer)
                {
                    SaveSync.Write(player, CelestialKey, "1");
                    SaveSync.Write(player, TigerKey, "1");
                }
                if (classId == "bard")
                {
                    SaveSync.Write(player, BardKey, "1");
                    SaveSync.Write(player, ToilKey, "1");
                    SaveSync.Write(player, HaulKey, "1");
                    SaveSync.Write(player, SpreadKey, "1");
                    SaveSync.Write(player, SwapKey, "1");
                    SaveSync.Write(player, CadenceKey, "1");
                }
                RememberEnsure(player, classId);
                return;
            }

            int seen;
            string[] slots = Parse(raw, out seen);
            if (slots == null)
            {
                slots = Empty();
                Fill(player, classId, slots, 0, level, false);
                Write(player, classId, level, slots);
                SaveSync.Write(player, GenKey(classId), "1");
                SaveSync.Write(player, BeastKey, "1");
                SaveSync.Write(player, BeastKey2, "1");
                SaveSync.Write(player, BeastKey3, "1");
                SaveSync.Write(player, NecroKey, "1");
                SaveSync.Write(player, CasterKey + "." + classId, "1");
                SaveSync.Write(player, SpiritKey, "1");
                SaveSync.Write(player, TreeKey, "1");
                SaveSync.Write(player, ArcaneKey, "1");
                if (classId == "monk" && player == Player.m_localPlayer)
                {
                    SaveSync.Write(player, CelestialKey, "1");
                    SaveSync.Write(player, TigerKey, "1");
                }
                if (classId == "bard")
                {
                    SaveSync.Write(player, BardKey, "1");
                    SaveSync.Write(player, ToilKey, "1");
                    SaveSync.Write(player, HaulKey, "1");
                    SaveSync.Write(player, SpreadKey, "1");
                    SaveSync.Write(player, SwapKey, "1");
                    SaveSync.Write(player, CadenceKey, "1");
                }
                RememberEnsure(player, classId);
                return;
            }

            bool dirty = false;
            // Lull, Befuddle, and Feedback were removed. Clear only their saved hotbar slots.
            if (classId == "enchanter")
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == "lull" || slots[i] == "befuddle" || slots[i] == "feedback")
                    {
                        slots[i] = string.Empty;
                        dirty = true;
                    }
                }
            }

            // Wholeness was removed. Free its slot before any other skill is placed.
            if (classId == "monk" && DropMissing(classId, slots))
            {
                dirty = true;
            }

            // Celestial Fists left Flurry's button. Keep the button the player had, and place Flurry beside it once.
            if (classId == "monk" && player == Player.m_localPlayer && SaveSync.Read(player, CelestialKey) != "1")
            {
                if (LearnedSkills.IsLearned(player, "monk", "monk.80.celestialfists"))
                {
                    bool moved = false;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i] == "flurry")
                        {
                            slots[i] = Holds(slots, "celestialfists") ? string.Empty : "celestialfists";
                            moved = true;
                            dirty = true;
                        }
                    }

                    if (moved)
                    {
                        Fill(player, classId, slots, "flurry", level);
                    }
                }

                SaveSync.Write(player, CelestialKey, "1");
            }

            // Tiger Claw left Jab's button. The saved jab slot shows Jab again, and Tiger Claw takes a free slot once.
            if (classId == "monk" && player == Player.m_localPlayer && SaveSync.Read(player, TigerKey) != "1")
            {
                bool learnedTiger = LearnedSkills.IsLearned(player, "monk", "monk.52.tigerclaw");
                if (learnedTiger && Known(player, classId, "tigerclaw", level))
                {
                    Fill(player, classId, slots, "tigerclaw", level);
                    dirty = true;
                }

                // A character below Tiger Claw's level waits until the skill is usable again.
                if (!learnedTiger || level >= 52)
                {
                    SaveSync.Write(player, TigerKey, "1");
                }
            }

            // Shaggy Companion replaced a passive, so a Beastlord already past it gets it once.
            if (classId == "beastlord" && SaveSync.Read(player, BeastKey) != "1")
            {
                Fill(player, classId, slots, "peel", level);
                SaveSync.Write(player, BeastKey, "1");
                dirty = true;
            }

            // Snow Leopard, Primal Menagerie, and Shaggy's move to 50 reach Beastlords already past those levels once.
            if (classId == "beastlord" && SaveSync.Read(player, BeastKey2) != "1")
            {
                if (seen < 58)
                {
                    Fill(player, classId, slots, "peel", level);
                }

                Fill(player, classId, slots, "leopard", level);
                Fill(player, classId, slots, "menagerie", level);
                SaveSync.Write(player, BeastKey2, "1");
                dirty = true;
            }

            // The crocodile is new at 28, so a Beastlord already past it gets it once.
            if (classId == "beastlord" && SaveSync.Read(player, BeastKey3) != "1")
            {
                Fill(player, classId, slots, "crocodile", level);
                SaveSync.Write(player, BeastKey3, "1");
                dirty = true;
            }

            // Possession moved off the Bones button, so a Necromancer already past 30 gets its new button once.
            if (classId == "necromancer" && SaveSync.Read(player, NecroKey) != "1")
            {
                Fill(player, classId, slots, "possess", level);
                SaveSync.Write(player, NecroKey, "1");
                dirty = true;
            }

            // Snare, Root, and the level 10 Meditate reach casters already past those levels once.
            if (IsCaster(classId) && SaveSync.Read(player, CasterKey + "." + classId) != "1")
            {
                AddCasterButtons(player, classId, slots, seen, level);
                SaveSync.Write(player, CasterKey + "." + classId, "1");
                dirty = true;
            }

            // Nature Spirit moved from 38 to 7, so a Druid already at 7 or above gets it once.
            // A Druid whose saved bar had already reached 38 has had it, so a removed one stays removed.
            if (classId == "druid" && SaveSync.Read(player, SpiritKey) != "1")
            {
                if (seen < 38)
                {
                    Fill(player, classId, slots, "spirit", level);
                }

                SaveSync.Write(player, SpiritKey, "1");
                dirty = true;
            }

            // Tree Form is new at 38 and Arcane Shield at 24, so a Druid or Wizard already past them gets the button once.
            if (classId == "druid" && SaveSync.Read(player, TreeKey) != "1")
            {
                Fill(player, classId, slots, "tree", level);
                SaveSync.Write(player, TreeKey, "1");
                dirty = true;
            }

            if (classId == "wizard" && SaveSync.Read(player, ArcaneKey) != "1")
            {
                Fill(player, classId, slots, "arcaneshield", level);
                SaveSync.Write(player, ArcaneKey, "1");
                dirty = true;
            }

            // Crashing Leap replaced the Thick Skin passive at 14, so a Berserker who already learned Volume II gets the button once.
            if (classId == "berserker" && SaveSync.Read(player, CrashKey) != "1")
            {
                Fill(player, classId, slots, "skin", level);
                SaveSync.Write(player, CrashKey, "1");
                dirty = true;
            }

            // The level 66 to 76 spells reach Druids already past those levels once.
            if (classId == "druid" && SaveSync.Read(player, WildKey) != "1")
            {
                Fill(player, classId, slots, WildSpells.Solar, level);
                Fill(player, classId, slots, WildSpells.Cyclone, level);
                Fill(player, classId, slots, WildSpells.Tranquility, level);
                Fill(player, classId, slots, WildSpells.Quake, level);
                Fill(player, classId, slots, WildSpells.Stampede, level);
                SaveSync.Write(player, WildKey, "1");
                dirty = true;
            }

            // Seasons' Round and Vanishing Verse were removed. Their slots are freed before any other song is placed.
            if (classId == "bard" && DropMissing(classId, slots))
            {
                dirty = true;
            }

            // The Bard kit was replaced, so an old Bard bar is cleared and filled once with the new songs.
            if (classId == "bard" && SaveSync.Read(player, BardKey) != "1")
            {
                slots = Empty();
                Fill(player, classId, slots, 0, level, false);
                SaveSync.Write(player, BardKey, "1");
                SaveSync.Write(player, GenKey(classId), "1");
                dirty = true;
            }

            // Toil Chant is new, so a Bard already past it gets it once when a slot is free.
            if (classId == "bard" && SaveSync.Read(player, ToilKey) != "1")
            {
                Fill(player, classId, slots, BardKit.Work, level);
                SaveSync.Write(player, ToilKey, "1");
                dirty = true;
            }

            // Hauler's March replaced the Skald's Pack passive, so a Bard already past it gets the button once.
            if (classId == "bard" && SaveSync.Read(player, HaulKey) != "1")
            {
                Fill(player, classId, slots, BardKit.Carry, level);
                SaveSync.Write(player, HaulKey, "1");
                dirty = true;
            }

            // Bard levels were spread again. Songs that moved down past this bar, and the song that waited off a full bar, are placed once.
            if (classId == "bard" && SaveSync.Read(player, SpreadKey) != "1")
            {
                if (seen >= 70)
                {
                    Fill(player, classId, slots, 0, level, false);
                }
                else
                {
                    if (seen >= 46 && seen < 48) Fill(player, classId, slots, BardKit.Carry, level);
                    if (seen == 56) Fill(player, classId, slots, BardKit.Eitr, level);
                    if (seen == 61) Fill(player, classId, slots, BardKit.Glide, level);
                }

                SaveSync.Write(player, SpreadKey, "1");
                dirty = true;
            }

            // Toil Chant and Hauler's March moved down a few levels. A Bard who already passed the new level and learned the song gets it on the bar once.
            if (classId == "bard" && SaveSync.Read(player, SwapKey) != "1")
            {
                Fill(player, classId, slots, BardKit.Work, level);
                Fill(player, classId, slots, BardKit.Carry, level);
                SaveSync.Write(player, SwapKey, "1");
                dirty = true;
            }

            // Warband Cadence is new at 31. Drowsy Lullaby moved to 70, so below that it leaves the bar
            // and comes back when the Bard reaches 70.
            if (classId == "bard" && SaveSync.Read(player, CadenceKey) != "1")
            {
                if (level < 70)
                {
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i] == BardKit.Calm)
                        {
                            slots[i] = string.Empty;
                        }
                    }
                }

                Fill(player, classId, slots, BardKit.Haste, level);
                SaveSync.Write(player, CadenceKey, "1");
                dirty = true;
            }

            if (SaveSync.Read(player, GenKey(classId)) != "1")
            {
                PlaceFirst(player, classId, slots, level);
                SaveSync.Write(player, GenKey(classId), "1");
                dirty = true;
            }

            if (level > seen)
            {
                Fill(player, classId, slots, seen, level, true);
                dirty = true;
            }

            if (classId == "druid" && RewriteShape(slots))
            {
                dirty = true;
            }

            // Smite (level 2) left Wrath's button. A saved wrath slot stays Wrath once level 62 Wrath is learned,
            // and Smite takes a free slot. Otherwise the slot becomes Smite.
            if (classId == "cleric" && player == Player.m_localPlayer && SaveSync.Read(player, SmiteKey) != "1")
            {
                bool learnedWrath = LearnedSkills.IsLearned(player, "cleric", "cleric.62.wrath");
                bool hadWrath = Holds(slots, "wrath");
                if (learnedWrath)
                {
                    if (hadWrath)
                    {
                        Fill(player, classId, slots, "smite", level);
                        dirty = true;
                    }
                }
                else if (hadWrath)
                {
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i] == "wrath")
                        {
                            slots[i] = Holds(slots, "smite") ? string.Empty : "smite";
                            dirty = true;
                        }
                    }
                }

                // A Cleric below level 62 waits, so a later Wrath still keeps its slot.
                if (learnedWrath || level >= 62 || !hadWrath)
                {
                    SaveSync.Write(player, SmiteKey, "1");
                }
            }

            if (classId == "cleric" && player == Player.m_localPlayer && SaveSync.Read(player, BlessedHammerKey) != "1")
            {
                if (LearnedSkills.IsLearned(player, "cleric", "cleric.24.blessedhammer"))
                {
                    if (!Holds(slots, "blessedhammer"))
                    {
                        Fill(player, classId, slots, "blessedhammer", level);
                        dirty = true;
                    }

                    SaveSync.Write(player, BlessedHammerKey, "1");
                }
            }

            if (classId == "cleric" && player == Player.m_localPlayer && SaveSync.Read(player, ClericNewSpellsKey) != "1")
            {
                string[] ids = { "cleric.18.senseundead", "cleric.56.hammerwrath", "cleric.66.celestialknight" };
                string[] btns = { "senseundead", "hammerwrath", "celestialknight" };
                bool anyLearned = false;
                for (int i = 0; i < ids.Length; i++)
                {
                    if (LearnedSkills.IsLearned(player, "cleric", ids[i]))
                    {
                        anyLearned = true;
                        if (!Holds(slots, btns[i]))
                        {
                            Fill(player, classId, slots, btns[i], level);
                            dirty = true;
                        }
                    }
                }

                if (anyLearned || level >= 66)
                {
                    SaveSync.Write(player, ClericNewSpellsKey, "1");
                }
            }

            if (classId == "cleric" && player == Player.m_localPlayer && SaveSync.Read(player, ClericTurnUndeadKey) != "1")
            {
                if (LearnedSkills.IsLearned(player, "cleric", "cleric.35.turnundead"))
                {
                    if (!Holds(slots, "turnundead"))
                    {
                        Fill(player, classId, slots, "turnundead", level);
                        dirty = true;
                    }

                    SaveSync.Write(player, ClericTurnUndeadKey, "1");
                }
            }

            if (DropMissing(classId, slots))
            {
                dirty = true;
            }

            if (dirty)
            {
                Write(player, classId, level > seen ? level : seen, slots);
            }
            RememberEnsure(player, classId);
        }

        private const string BeastKey = "ValheimClasses.BarBeasts";
        private const string BeastKey2 = "ValheimClasses.BarBeasts2";
        private const string BeastKey3 = "ValheimClasses.BarBeasts3";
        private const string NecroKey = "ValheimClasses.BarPossess";
        private const string CasterKey = "ValheimClasses.BarCasters";
        private const string WildKey = "ValheimClasses.BarWild";
        private const string SpiritKey = "ValheimClasses.BarNatureSpirit";
        private const string TreeKey = "ValheimClasses.BarTree";
        private const string ArcaneKey = "ValheimClasses.BarArcaneShield";
        private const string BardKey = "ValheimClasses.BarBardSongs";
        private const string ToilKey = "ValheimClasses.BarToilChant";
        private const string HaulKey = "ValheimClasses.BarHaulMarch";
        private const string SpreadKey = "ValheimClasses.BarBardSpread";
        private const string SwapKey = "ValheimClasses.BarBardSwap";
        private const string CadenceKey = "ValheimClasses.BarWarbandCadence";
        private const string CrashKey = "ValheimClasses.BarCrashingLeap";
        private const string CelestialKey = "ValheimClasses.BarCelestialFists";
        private const string SmiteKey = "ValheimClasses.BarClericSmite";
        private const string BlessedHammerKey = "ValheimClasses.BarClericBlessedHammer";
        private const string ClericTurnUndeadKey = "vc_cleric_turnundead_v1";
        private const string ClericNewSpellsKey = "ValheimClasses.BarClericNewSpells366";
        private const string TigerKey = "ValheimClasses.BarTigerClaw";

        private static bool IsCaster(string classId)
        {
            return classId == "wizard" || classId == "magician" || classId == "cleric"
                || classId == "druid" || classId == "shaman" || classId == "enchanter";
        }

        /// <summary>
        /// Places newly learned bar-eligible skills into the first empty slots when not already on the bar.
        /// </summary>
        /// <param name="player">The player who learned the skills.</param>
        /// <param name="classId">The class whose bar is updated.</param>
        /// <param name="newlyLearned">The skills that were just learned.</param>
        public static void PlaceNewlyLearned(Player player, string classId, IReadOnlyList<SkillDef> newlyLearned)
        {
            if (player == null || string.IsNullOrEmpty(classId) || newlyLearned == null || newlyLearned.Count == 0)
            {
                return;
            }

            Ensure(player, classId);
            string[] slots = Read(player, classId);
            int level = Progress.GetLevel(player);
            bool dirty = false;

            for (int i = 0; i < newlyLearned.Count; i++)
            {
                SkillDef skill = newlyLearned[i];
                if (skill == null || skill.ClassId != classId || !skill.OnBar || skill.Level > level)
                {
                    continue;
                }

                if (Holds(slots, skill.Button))
                {
                    continue;
                }

                int empty = FirstEmpty(slots);
                if (empty < 0)
                {
                    break;
                }

                slots[empty] = skill.Button;
                dirty = true;
            }

            if (dirty)
            {
                Write(player, classId, level, slots);
            }
        }

        // Snare and Root take the slots of the area spells that moved above this level. Meditate takes an empty slot.
        private static void AddCasterButtons(Player player, string classId, string[] slots, int seen, int level)
        {
            if (classId == "druid")
            {
                Replace(player, classId, slots, "creep", "snare", level);
                Replace(player, classId, slots, "entangle", "root", level);
            }

            // A Wizard already past the old level 22 has had Meditate, so a removed one stays removed.
            if (classId != "wizard" || seen < 22)
            {
                Fill(player, classId, slots, "meditate", level);
            }
        }

        private static void Replace(Player player, string classId, string[] slots, string moved, string added, int level)
        {
            if (!Known(player, classId, added, level) || Holds(slots, added))
            {
                return;
            }

            if (!Known(player, classId, moved, level))
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == moved)
                    {
                        slots[i] = added;
                        return;
                    }
                }
            }

            Fill(player, classId, slots, added, level);
        }

        private static void Fill(Player player, string classId, string[] slots, string button, int level)
        {
            if (!Known(player, classId, button, level) || Holds(slots, button))
            {
                return;
            }

            int empty = FirstEmpty(slots);
            if (empty >= 0)
            {
                slots[empty] = button;
            }
        }

        public static string[] Read(Player player, string classId)
        {
            string[] slots = Empty();
            if (player == null || string.IsNullOrEmpty(classId))
            {
                return slots;
            }

            string raw = SaveSync.Read(player, Key(classId));
            int seen;
            string[] parsed = Parse(raw, out seen);
            if (parsed == null)
            {
                return slots;
            }

            return parsed;
        }

        /// <summary>
        /// Puts a button in one slot and clears it from any other slot.
        /// </summary>
        /// <param name="player">The local player who owns the layout.</param>
        /// <param name="classId">The class whose bar is being edited. This can be a class the book is only showing.</param>
        /// <param name="slot">Slot index from 0 to 9. Key 1 is 0 and key 0 is 9.</param>
        /// <param name="buttonId">The skill button to place. Passives are refused.</param>
        public static void Place(Player player, string classId, int slot, string buttonId)
        {
            if (!Known(player, classId, buttonId, Progress.GetLevel(player)) || slot < 0 || slot >= Slots)
            {
                return;
            }

            Ensure(player, classId);
            string[] slots = Read(player, classId);
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == buttonId)
                {
                    slots[i] = string.Empty;
                }
            }

            slots[slot] = buttonId;
            Write(player, classId, Progress.GetLevel(player), slots);
            Notify();
        }

        public static void Swap(Player player, string classId, int from, int to)
        {
            if (from == to || from < 0 || to < 0 || from >= Slots || to >= Slots)
            {
                return;
            }

            Ensure(player, classId);
            string[] slots = Read(player, classId);
            string held = slots[from];
            slots[from] = slots[to];
            slots[to] = held;
            Write(player, classId, Progress.GetLevel(player), slots);
            Notify();
        }

        public static void Clear(Player player, string classId, int slot)
        {
            if (slot < 0 || slot >= Slots)
            {
                return;
            }

            Ensure(player, classId);
            string[] slots = Read(player, classId);
            if (string.IsNullOrEmpty(slots[slot]))
            {
                return;
            }

            slots[slot] = string.Empty;
            Write(player, classId, Progress.GetLevel(player), slots);
            Notify();
        }

        private static void Notify()
        {
            Revision++;
            Action changed = Changed;
            if (changed != null)
            {
                changed();
            }
        }

        private static void Write(Player player, string classId, int seen, string[] slots)
        {
            string[] parts = new string[Slots + 1];
            parts[0] = seen.ToString(CultureInfo.InvariantCulture);
            for (int i = 0; i < Slots; i++)
            {
                parts[i + 1] = string.IsNullOrEmpty(slots[i]) ? "-" : slots[i];
            }

            SaveSync.Write(player, Key(classId), string.Join("|", parts));
            Revision++;
        }

        private static string Key(string classId)
        {
            return "ValheimClasses.Bar." + classId;
        }

        private static string GenKey(string classId)
        {
            return "ValheimClasses.BarGen." + classId;
        }

        /// <summary>
        /// Puts the earliest unlocked bar skill in slot 0 when a saved bar skipped it.
        /// A skill the player removes after this pass stays removed.
        /// </summary>
        /// <param name="classId">The class whose bar is being repaired.</param>
        /// <param name="slots">The ten saved buttons. Slot 0 is hotkey 1.</param>
        /// <param name="level">The character level. Skills above this stay off the bar.</param>
        private static void PlaceFirst(Player player, string classId, string[] slots, int level)
        {
            string first = string.Empty;
            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId == classId && skill.OnBar && skill.Level <= level && LearnedSkills.IsLearned(player, skill))
                {
                    first = skill.Button;
                    break;
                }
            }

            if (string.IsNullOrEmpty(first) || slots[0] == first)
            {
                return;
            }

            int at = -1;
            for (int i = 1; i < slots.Length; i++)
            {
                if (slots[i] == first)
                {
                    at = i;
                    break;
                }
            }

            if (at >= 0)
            {
                slots[at] = slots[0];
                slots[0] = first;
                return;
            }

            for (int i = slots.Length - 1; i > 0; i--)
            {
                slots[i] = slots[i - 1];
            }

            slots[0] = first;
        }

        private static string[] Empty()
        {
            string[] slots = new string[Slots];
            for (int i = 0; i < Slots; i++)
            {
                slots[i] = string.Empty;
            }

            return slots;
        }

        private static string[] Parse(string raw, out int seen)
        {
            seen = 0;
            if (string.IsNullOrEmpty(raw))
            {
                return null;
            }

            string[] parts = raw.Split('|');
            if (parts.Length < Slots + 1)
            {
                return null;
            }

            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out seen))
            {
                seen = 0;
            }

            string[] slots = Empty();
            for (int i = 0; i < Slots; i++)
            {
                slots[i] = parts[i + 1] == "-" ? string.Empty : parts[i + 1];
            }

            return slots;
        }

        private static void Fill(Player player, string classId, string[] slots, int seen, int level, bool onlyNew)
        {
            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId != classId || !skill.OnBar || skill.Level > level || !LearnedSkills.IsLearned(player, skill))
                {
                    continue;
                }

                if (onlyNew && skill.Level <= seen)
                {
                    continue;
                }

                if (Holds(slots, skill.Button))
                {
                    continue;
                }

                int empty = FirstEmpty(slots);
                if (empty < 0)
                {
                    return;
                }

                slots[empty] = skill.Button;
            }
        }

        private static bool RewriteShape(string[] slots)
        {
            bool changed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != "shape")
                {
                    continue;
                }

                slots[i] = Holds(slots, "wolf") ? string.Empty : "wolf";
                changed = true;
            }

            return changed;
        }

        private static bool DropMissing(string classId, string[] slots)
        {
            bool dropped = false;
            for (int i = 0; i < slots.Length; i++)
            {
                if (string.IsNullOrEmpty(slots[i]) || Exists(classId, slots[i]))
                {
                    continue;
                }

                slots[i] = string.Empty;
                dropped = true;
            }

            return dropped;
        }

        private static bool Exists(string classId, string buttonId)
        {
            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId == classId && skill.Button == buttonId && skill.OnBar)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Known(Player player, string classId, string buttonId, int level)
        {
            if (string.IsNullOrEmpty(classId) || string.IsNullOrEmpty(buttonId))
            {
                return false;
            }

            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId == classId && skill.Button == buttonId && skill.OnBar && skill.Level <= level && LearnedSkills.IsLearned(player, skill))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Holds(string[] slots, string buttonId)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == buttonId)
                {
                    return true;
                }
            }

            return false;
        }

        private static int FirstEmpty(string[] slots)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (string.IsNullOrEmpty(slots[i]))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
