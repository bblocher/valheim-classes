using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Reads unlocked skills and turns their passive rows into numbers.
    /// </summary>
    public static class SkillMath
    {
        private static int builtFrame = -1;
        private static readonly Dictionary<long, Dictionary<string, float>> cache = new Dictionary<long, Dictionary<string, float>>();

        /// <summary>
        /// Class skill multiplier from worn armor. Home weight is 1.
        /// </summary>
        public static float Power(Player player)
        {
            int penalty = ArmorCheck.PenaltyPercent(player);
            if (penalty <= 0)
            {
                return 1f;
            }

            float kept = 1f - (penalty / 100f);
            return kept < 0f ? 0f : kept;
        }

        /// <summary>
        /// How much a flat skill number grows with level. Armor penalty stays separate.
        /// </summary>
        public static float Growth(Player player)
        {
            int level = Progress.GetLevel(player);
            if (level < 1)
            {
                level = 1;
            }

            return 1f + ((level - 1) * 0.03f);
        }

        /// <summary>
        /// A smaller level scale for rates such as block, haste, and song percents.
        /// </summary>
        public static float GrowthMild(Player player)
        {
            int level = Progress.GetLevel(player);
            if (level < 1)
            {
                level = 1;
            }

            return 1f + ((level - 1) * 0.008f);
        }

        /// <summary>
        /// A song's starting length, before levels past that song add time.
        /// </summary>
        public const float SongBaseSeconds = 30f;

        /// <summary>
        /// Seconds this effect lasts.
        /// A maintenance buff or damage shield is 30 seconds when learned and 15 minutes at level 80.
        /// Marks, taunts, and totems add one second per five levels past the skill, up to twelve.
        /// Heals, stuns, roots, feigns, stealth, and short bursts stay at the catalog time.
        /// </summary>
        /// <param name="player">The character using the skill. Null uses the length at the level that teaches it.</param>
        /// <param name="skill">The skill whose catalog seconds are the base, unless it is a long buff.</param>
        /// <returns>How long the effect stays up.</returns>
        public static float Lasting(Player player, SkillDef skill)
        {
            if (skill == null)
            {
                return 0f;
            }

            if (RecklessAttack.Is(skill))
            {
                return RecklessAttack.Duration(player);
            }

            if (skill.ClassId == "paladin" && skill.Button == "guard")
            {
                return 300f;
            }

            if (HolyWeapon.Is(skill))
            {
                return HolyWeapon.Duration(player, skill);
            }

            if (LongBuff(skill))
            {
                float nature = skill.ClassId == "druid" ? NatureSkill.Factor(player) : 1f;
                return LongSeconds(player, skill) * nature;
            }

            float seconds = DurationGrows(skill) ? skill.B + DurationBonus(player, skill) : skill.B;
            return seconds * MonkFists.Duration(player, skill);
        }

        /// <summary>
        /// How long a song stays up. It starts at 30 seconds and uses the same level bump as other lasting skills.
        /// </summary>
        /// <param name="player">The bard. Null leaves the song at 30 seconds.</param>
        /// <param name="song">The song being sung.</param>
        /// <returns>The song length in seconds.</returns>
        public static float SongSeconds(Player player, SkillDef song)
        {
            return BardKit.Seconds(player, song, SongBaseSeconds + DurationBonus(player, song));
        }

        /// <summary>
        /// How long before another song can start. Just under half of that song's base length, and sooner with Quick Refrain and Woven Melodies.
        /// </summary>
        /// <param name="player">The bard.</param>
        /// <param name="song">The song that was just started.</param>
        /// <returns>The wait in seconds.</returns>
        public static float SongWait(Player player, SkillDef song)
        {
            // The wait follows the base length, so longer songs do not slow the next one down.
            float wait = (SongBaseSeconds + DurationBonus(player, song)) * BardKit.WaitShare;
            if (player != null && Stat(player, "reprise") >= 1f)
            {
                wait *= 0.75f;
            }
            else if (player != null && Stat(player, "bardQuick") >= 1f)
            {
                wait *= BardKit.QuickWait;
            }

            if (BardKit.Weaving(player))
            {
                wait *= BardKit.WeaveWait;
            }

            return wait;
        }

        /// <summary>
        /// Extra absorb on Shield Of Faith. It is 1 when the skill is learned and 5 at level 80,
        /// so the ward grows much faster than the shared heal growth.
        /// </summary>
        /// <param name="player">The paladin casting Shield Of Faith. Null leaves the scale at 1.</param>
        /// <param name="skill">The Shield Of Faith row. Other skills return 1.</param>
        /// <returns>The multiplier applied on top of the normal ward amount.</returns>
        public static float FaithAbsorbScale(Player player, SkillDef skill)
        {
            if (skill == null || skill.ClassId != "paladin" || skill.Button != "guard")
            {
                return 1f;
            }

            if (player == null)
            {
                return 1f;
            }

            int level = Progress.GetLevel(player);
            int learned = skill.Level;
            if (learned < 1)
            {
                learned = 1;
            }

            if (level <= learned)
            {
                return 1f;
            }

            if (level >= 80 || learned >= 80)
            {
                return 5f;
            }

            float span = (level - learned) / (float)(80 - learned);
            return 1f + (4f * span);
        }

        private static bool LongBuff(SkillDef skill)
        {
            string op = skill.Op;
            if (op == "shield" || op == "cocoon")
            {
                return true;
            }

            if (op != "buff")
            {
                return false;
            }

            string button = skill.Button ?? string.Empty;
            return button != "evade" && button != "evasion" && button != "yaulp" && button != "flurry" && button != "celestialfists" && button != "haste" && button != "fleet" && button != "poison" && button != "rage";
        }

        /// <summary>
        /// Maintenance buff length. Thirty seconds at the level that teaches it, fifteen minutes at level 80.
        /// Elemental Bond starts at sixty seconds. That start is not shared with other buffs.
        /// </summary>
        /// <param name="player">The character using the skill. Null returns the starting length.</param>
        /// <param name="skill">The buff or shield being measured.</param>
        /// <returns>The duration in seconds.</returns>
        private static float LongSeconds(Player player, SkillDef skill)
        {
            float start = 30f;
            const float end = 900f;
            if (skill != null && skill.Op == "cocoon")
            {
                start = 60f;
            }

            if (player == null || skill == null)
            {
                return start;
            }

            int level = Progress.GetLevel(player);
            int learned = skill.Level;
            if (level >= 80 || learned >= 80)
            {
                return end;
            }

            if (learned < 1)
            {
                learned = 1;
            }

            if (level <= learned)
            {
                return start;
            }

            float span = (level - learned) / (float)(80 - learned);
            return Mathf.Lerp(start, end, span);
        }

        private static bool DurationGrows(SkillDef skill)
        {
            string op = skill.Op;
            if (op == "mark" || op == "totem" || op == "taunt")
            {
                return true;
            }

            if (op != "buff")
            {
                return false;
            }

            string button = skill.Button ?? string.Empty;
            return button == "rage";
        }

        private static float DurationBonus(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return 0f;
            }

            int past = Progress.GetLevel(player) - skill.Level;
            if (past < 5)
            {
                return 0f;
            }

            int steps = past / 5;
            if (steps > 12)
            {
                steps = 12;
            }

            return steps;
        }

        /// <summary>
        /// The number a song should apply right now, including armor, charisma, and level.
        /// A slow song returns remaining speed. A mist song stays a flag.
        /// </summary>
        public static float SongValue(Player player, SkillDef song)
        {
            if (player == null || song == null)
            {
                return 0f;
            }

            if (BardKit.Is(song))
            {
                return SongFull(player, song) * SongRamp(player, song);
            }

            string arg = song.Arg ?? string.Empty;
            if (arg.IndexOf("mist") >= 0)
            {
                return song.A;
            }

            float power = Power(player);
            float cha = 1f + (Progress.AttributePoints(player, "cha") * 0.003f);
            float amount;
            if (arg.IndexOf("slow") >= 0)
            {
                float cut = (1f - song.A) * power * GrowthMild(player);
                if (cut > 0.55f)
                {
                    cut = 0.55f;
                }

                amount = 1f - cut;
            }
            else if (arg.IndexOf("regen") >= 0 || arg.IndexOf("armor") >= 0)
            {
                amount = song.A * power * cha * Growth(player);
            }
            else if (arg.IndexOf("speed") >= 0 && arg.IndexOf("attack") < 0)
            {
                amount = RunSpeed(player, song) * power * cha;
            }
            else
            {
                amount = song.A * power * cha * GrowthMild(player);
            }

            if (Statuses.Has(player, "vc_aria") && arg.IndexOf("slow") >= 0)
            {
                float cut = (1f - amount) * 2f;
                if (cut > 0.55f)
                {
                    cut = 0.55f;
                }

                amount = 1f - cut;
            }
            else if (Statuses.Has(player, "vc_aria"))
            {
                amount *= 2f;
            }

            float ramp = SongRamp(player, song);
            if (arg.IndexOf("slow") >= 0)
            {
                amount = Mathf.Lerp(1f, amount, ramp);
            }
            else
            {
                amount *= ramp;
            }

            return amount;
        }

        /// <summary>
        /// Selo's run bonus. The catalog percent at the level the song is learned, and a full extra run at level 80.
        /// </summary>
        /// <param name="player">The bard.</param>
        /// <param name="song">The run song.</param>
        /// <returns>The move-speed fraction before charisma, armor, and Aria.</returns>
        internal static float SongFull(Player player, SkillDef song)
        {
            return BardKit.Value(player, song, RunSpeed(player, song));
        }

        private static float RunSpeed(Player player, SkillDef song)
        {
            const float end = 1f;
            float start = song.A;
            int level = Progress.GetLevel(player);
            int learned = song.Level;
            if (learned < 1)
            {
                learned = 1;
            }

            if (level <= learned || learned >= 80)
            {
                return start;
            }

            if (level >= 80)
            {
                return end;
            }

            float span = (level - learned) / (float)(80 - learned);
            return Mathf.Lerp(start, end, span);
        }

        private static readonly Dictionary<string, float> songStart = new Dictionary<string, float>();

        /// <summary>
        /// Starts or clears the ramp for one song. Refreshing a song that is already up does not call this.
        /// </summary>
        /// <param name="player">The bard.</param>
        /// <param name="skillId">The song row that is starting or ending.</param>
        /// <param name="starting">True when that song begins. False when it ends.</param>
        public static void NoteSong(Player player, string skillId, bool starting)
        {
            if (player == null || string.IsNullOrEmpty(skillId))
            {
                return;
            }

            string key = RampKey(player, skillId);
            if (!starting)
            {
                songStart.Remove(key);
                return;
            }

            songStart[key] = Time.time;
        }

        /// <summary>
        /// Drops every song ramp for this bard. A class change uses this.
        /// </summary>
        /// <param name="player">The bard whose songs ended.</param>
        public static void ClearSongRamps(Player player)
        {
            if (player == null)
            {
                return;
            }

            string prefix = player.GetPlayerID().ToString(CultureInfo.InvariantCulture) + ":";
            List<string> drop = null;
            foreach (KeyValuePair<string, float> pair in songStart)
            {
                if (!pair.Key.StartsWith(prefix))
                {
                    continue;
                }

                if (drop == null)
                {
                    drop = new List<string>();
                }

                drop.Add(pair.Key);
            }

            if (drop == null)
            {
                return;
            }

            for (int i = 0; i < drop.Count; i++)
            {
                songStart.Remove(drop[i]);
            }
        }

        /// <summary>
        /// How far one song has ramped, from 0 to 1 over three seconds. Reprise and a song with no start time are already full.
        /// </summary>
        /// <param name="player">The bard.</param>
        /// <param name="song">The song being measured.</param>
        /// <returns>1 when the song should apply at full strength.</returns>
        public static float SongRamp(Player player, SkillDef song)
        {
            if (player == null || song == null || Stat(player, "reprise") >= 1f || Stat(player, "bardQuick") >= 1f)
            {
                return 1f;
            }

            float start;
            if (!songStart.TryGetValue(RampKey(player, song.Id), out start))
            {
                return 1f;
            }

            return Mathf.Clamp01((Time.time - start) / 3f);
        }

        private static string RampKey(Player player, string skillId)
        {
            return player.GetPlayerID().ToString(CultureInfo.InvariantCulture) + ":" + skillId;
        }

        public static int Steps(Player player)
        {
            return ArmorCheck.Steps(player);
        }

        public static bool Unlocked(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return false;
            }

            if (ClassSave.GetClassId(player) != skill.ClassId)
            {
                return false;
            }

            return Progress.GetLevel(player) >= skill.Level && LearnedSkills.IsLearned(player, skill);
        }

        /// <summary>
        /// Whether the character knows a Safe Fall passive. With it, the Safe Fall skill removes a flat 1 fall damage per skill level.
        /// </summary>
        /// <param name="player">The character who fell. Null does not know it.</param>
        /// <returns>True when a Safe Fall passive is learned.</returns>
        public static bool HasSafeFall(Player player)
        {
            return player != null && Best(player, "safefall") != null;
        }

        /// <summary>
        /// Highest unlocked row that shares this button.
        /// </summary>
        private sealed class BestEntry
        {
            public string ClassId;
            public int Level;
            public int Learned;
            public readonly Dictionary<string, SkillDef> ByButton = new Dictionary<string, SkillDef>();
        }

        private static readonly Dictionary<long, BestEntry> bestCache = new Dictionary<long, BestEntry>();

        public static SkillDef Best(Player player, string button)
        {
            SkillDef best = null;
            string classId = ClassSave.GetClassId(player);
            if (string.IsNullOrEmpty(classId))
            {
                return null;
            }

            // Performance: the answer only changes with class, level, or learned skills, so reuse it between changes.
            long bestId = player.GetPlayerID();
            int bestLevel = Progress.GetLevel(player);
            BestEntry entry;
            if (!bestCache.TryGetValue(bestId, out entry))
            {
                entry = new BestEntry { Learned = -1 };
                bestCache[bestId] = entry;
            }

            if (entry.ClassId != classId || entry.Level != bestLevel || entry.Learned != LearnedSkills.Revision)
            {
                entry.ClassId = classId;
                entry.Level = bestLevel;
                entry.Learned = LearnedSkills.Revision;
                entry.ByButton.Clear();
            }
            else if (button != null && entry.ByButton.TryGetValue(button, out best))
            {
                return best;
            }

            best = null;

            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId != classId || skill.Button != button || !Unlocked(player, skill))
                {
                    continue;
                }

                if (best == null || skill.Level > best.Level)
                {
                    best = skill;
                }
            }

            if (button != null)
            {
                entry.ByButton[button] = best;
            }

            return best;
        }

        /// <summary>
        /// Skill to draw for a bar slot. Pet and shape buttons keep the row you can place.
        /// </summary>
        /// <param name="classId">The class id.</param>
        /// <param name="level">The character level.</param>
        /// <param name="button">The button id.</param>
        /// <returns>The matching skill row, or null.</returns>
        public static SkillDef Shown(string classId, int level, string button)
        {
            return Shown(null, classId, level, button);
        }

        /// <summary>
        /// Skill to draw for a bar slot for a specific player, requiring learned status when a player is given.
        /// Pet and shape buttons keep the row you can place.
        /// </summary>
        /// <param name="player">The player whose learned skills are checked, or null to check level only.</param>
        /// <param name="classId">The class id.</param>
        /// <param name="level">The character level.</param>
        /// <param name="button">The button id.</param>
        /// <returns>The matching skill row, or null.</returns>
        public static SkillDef Shown(Player player, string classId, int level, string button)
        {
            SkillDef best = null;
            SkillDef root = null;
            bool cycle = false;
            if (string.IsNullOrEmpty(classId) || string.IsNullOrEmpty(button))
            {
                return null;
            }

            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId != classId || skill.Button != button || skill.Level > level)
                {
                    continue;
                }

                if (player != null && !LearnedSkills.IsLearned(player, skill))
                {
                    continue;
                }

                if (skill.Op == "pet" || skill.Op == "shape")
                {
                    cycle = true;
                }

                if (skill.OnBar && (root == null || skill.Level < root.Level))
                {
                    root = skill;
                }

                if (best == null || skill.Level > best.Level)
                {
                    best = skill;
                }
            }

            if (cycle && root != null)
            {
                return root;
            }

            return best;
        }

        /// <summary>
        /// Highest unlocked row with the same button and the same arg as the clicked row.
        /// </summary>
        public static SkillDef Effective(Player player, SkillDef clicked)
        {
            if (clicked == null)
            {
                return null;
            }

            SkillDef best = clicked;
            string classId = ClassSave.GetClassId(player);
            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId != classId || skill.Button != clicked.Button || skill.Arg != clicked.Arg)
                {
                    continue;
                }

                if (Unlocked(player, skill) && skill.Level > best.Level)
                {
                    best = skill;
                }
            }

            return best;
        }

        public static List<SkillDef> Bar(Player player)
        {
            List<SkillDef> list = new List<SkillDef>();
            string classId = ClassSave.GetClassId(player);
            if (string.IsNullOrEmpty(classId))
            {
                return list;
            }

            HashSet<string> seen = new HashSet<string>();
            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId != classId || !skill.OnBar || !Unlocked(player, skill))
                {
                    continue;
                }

                if (seen.Contains(skill.Button))
                {
                    for (int slot = 0; slot < list.Count; slot++)
                    {
                        if (list[slot].Button == skill.Button && skill.Level > list[slot].Level)
                        {
                            list[slot] = skill;
                        }
                    }

                    continue;
                }

                seen.Add(skill.Button);
                list.Add(skill);
                if (list.Count >= 10)
                {
                    break;
                }
            }

            return list;
        }

        public static float Stat(Player player, string key)
        {
            Dictionary<string, float> map = Map(player);
            float value;
            if (map != null && map.TryGetValue(key, out value))
            {
                return value;
            }

            return 0f;
        }

        /// <summary>
        /// Strongest value of this stat among you and nearby players.
        /// </summary>
        public static float Aura(Player player, string key)
        {
            float best = Stat(player, key);
            if (GameRefs.Players == null)
            {
                return best;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (other == null || other == player || GameRefs.IsDummy(other))
                {
                    continue;
                }

                if (Vector3.Distance(other.transform.position, player.transform.position) > 20f)
                {
                    continue;
                }

                best = Mathf.Max(best, Stat(other, key));
            }

            return best;
        }

        /// <summary>
        /// Strongest value of this stat on nearby players, not counting the listener.
        /// </summary>
        /// <param name="player">The player who must not receive their own share.</param>
        /// <param name="key">Stat name, such as eitrAura.</param>
        /// <returns>The strongest nearby value, or 0.</returns>
        public static float OtherAura(Player player, string key)
        {
            float best = 0f;
            if (player == null || GameRefs.Players == null)
            {
                return best;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (other == null || other == player || GameRefs.IsDummy(other))
                {
                    continue;
                }

                if (Vector3.Distance(other.transform.position, player.transform.position) > 20f)
                {
                    continue;
                }

                best = Mathf.Max(best, Stat(other, key));
            }

            return best;
        }

        public static void Invalidate()
        {
            builtFrame = -1;
        }

        private static Dictionary<string, float> Map(Player player)
        {
            if (player == null)
            {
                return null;
            }

            if (builtFrame != Time.frameCount)
            {
                cache.Clear();
                builtFrame = Time.frameCount;
            }

            long id = player.GetPlayerID();
            Dictionary<string, float> map;
            if (cache.TryGetValue(id, out map))
            {
                return map;
            }

            map = Build(player);
            cache[id] = map;
            return map;
        }

        private static Dictionary<string, float> Build(Player player)
        {
            Dictionary<string, float> map = new Dictionary<string, float>();
            string classId = ClassSave.GetClassId(player);
            if (string.IsNullOrEmpty(classId))
            {
                return map;
            }

            Dictionary<string, SkillDef> bestByButton = new Dictionary<string, SkillDef>();
            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId != classId || skill.Op != "stats" || !Unlocked(player, skill))
                {
                    continue;
                }

                SkillDef current;
                if (!bestByButton.TryGetValue(skill.Button, out current) || skill.Level > current.Level)
                {
                    bestByButton[skill.Button] = skill;
                }
            }

            float power = Power(player);
            bool pet = PetService.IsAlive(player);
            foreach (SkillDef skill in bestByButton.Values)
            {
                if (string.IsNullOrEmpty(skill.Arg))
                {
                    continue;
                }

                // Pack grows with every wolf alive, counted from the network record so any client sees it.
                bool pack = skill.ClassId == "beastlord" && skill.Button == "pack";
                int wolves = pack ? PetService.LivingWolves(player.GetPlayerID()) : 0;
                if (skill.Arg.IndexOf("need=pet") >= 0 && !pet && wolves == 0)
                {
                    continue;
                }

                string[] parts = skill.Arg.Split(';');
                for (int i = 0; i < parts.Length; i++)
                {
                    int eq = parts[i].IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }

                    string key = Remap(skill, parts[i].Substring(0, eq));
                    float value;
                    if (!float.TryParse(parts[i].Substring(eq + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    {
                        continue;
                    }

                    value = Scale(player, key, value);
                    value *= MonkFists.Passive(player, skill, key);
                    if (pack && wolves > 1)
                    {
                        value *= 1f + ((Mathf.Min(wolves, 5) - 1) * 0.375f);
                    }

                    float have;
                    map.TryGetValue(key, out have);
                    map[key] = have + value;
                    if (skill.ClassId == "berserker" && skill.Button == "winter" && key == "frost")
                    {
                        map.TryGetValue("coldSta", out have);
                        map["coldSta"] = have + value;
                    }
                }
            }

            Augment(player, map, power);
            return map;
        }

        /// <summary>
        /// This skill's own contribution after armor and level. A raw flag is unchanged.
        /// </summary>
        /// <param name="player">The character the number is for. Null leaves the catalog number.</param>
        /// <param name="key">Stat name from the skill row.</param>
        /// <param name="value">The catalog number.</param>
        /// <returns>The number this row contributes right now.</returns>
        public static float Scale(Player player, string key, float value)
        {
            if (player == null || Raw(key))
            {
                return value;
            }

            // Rogue Bleed is 15% of the hit at level 15 and rises evenly to 25% at level 80.
            if (key == "rogueBleed")
            {
                int bleedLevel = Progress.GetLevel(player);
                float along = Mathf.Clamp01((bleedLevel - 15f) / 65f);
                return Mathf.Lerp(0.15f, 0.25f, along) * Power(player);
            }

            // Monk Still Mind is 15% dodge at level 67 and rises evenly to 25% at level 80.
            if (key == "dodge")
            {
                int dodgeLevel = Progress.GetLevel(player);
                float along = Mathf.Clamp01((dodgeLevel - 67f) / 13f);
                return Mathf.Lerp(0.15f, 0.25f, along) * Power(player);
            }

            float scale = value >= 1f ? Growth(player) : GrowthMild(player);
            // Druid rows also grow with Nature. Class eitr never moves with a skill.
            float nature = key == "eitr" ? 1f : NatureSkill.Factor(player);
            return value * Power(player) * scale * nature;
        }

        /// <summary>
        /// Stores a few catalog keys under the name the rest of the mod actually reads.
        /// The book still shows the catalog words.
        /// </summary>
        private static string Remap(SkillDef skill, string key)
        {
            // Monk Cadence restores only the Monk's own stamina.
            if (skill.ClassId == "monk" && skill.Button == "cadence" && key == "staminaRegen")
            {
                return "mnkCadence";
            }

            if (skill.Button == "winter" && key == "eitrRegen")
            {
                return "coldEitr";
            }

            if (key == "eitrRegen" && skill.Kind == "Aura" && (skill.Arg == null || skill.Arg.IndexOf("eitrAura") < 0))
            {
                return "eitrRegenAura";
            }

            if (skill.Button == "shieldoath" && key == "armorAura")
            {
                return "blockArmor";
            }

            if (key == "ping" && skill.Kind == "Aura")
            {
                return "pingAura";
            }

            return key;
        }

        private static bool Raw(string key)
        {
            return key == "bulwarkArmor" || key == "turtleKing" || key.StartsWith("bard", System.StringComparison.Ordinal) || key == "need" || key == "lowAt" || key == "lowHp" || key == "healthMul" || key == "reprise" || key == "leechTwo" || key == "petSave" || key == "cheatDeath" || key == "mist" || key == "clarityDrain" || key == "assassinate" || key == "safeFall" || key == "wolfAttackSpeed" || key == "bearHealth";
        }

        private static void Augment(Player player, Dictionary<string, float> map, float power)
        {
            float mild = GrowthMild(player);
            if (Has(player, "necromancer", 21))
            {
                Add(map, "poison", 0.3f * power * mild);
            }

            if (Has(player, "necromancer", 50))
            {
                Add(map, "fire", 0.3f * power * mild);
            }

            if (Has(player, "beastlord", 21))
            {
                Add(map, "poison", 0.35f * power * mild);
            }
        }

        private static bool Has(Player player, string classId, int level)
        {
            return ClassSave.GetClassId(player) == classId && Progress.GetLevel(player) >= level;
        }

        private static void Add(Dictionary<string, float> map, string key, float value)
        {
            float have;
            map.TryGetValue(key, out have);
            map[key] = have + value;
        }
    }
}
