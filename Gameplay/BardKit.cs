using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    // The Bard's songs. SkillCast keeps the bard's own list of playing songs. This publishes that list on the bard's
    // network record, and every machine applies the songs it hears to the players and creatures it owns.
    internal static class BardKit
    {
        internal const string Speed = "wayfarer";
        internal const string Stamina = "hearthjig";
        internal const string Heal = "mending";
        internal const string Swim = "tideshanty";
        internal const string Calm = "lullaby";
        internal const string Eitr = "runesong";
        internal const string Glide = "skyair";
        internal const string Haste = "warcadence";
        internal const string Dirge = "dirge";
        internal const string Work = "toilchant";
        internal const string Carry = "haulmarch";

        internal static readonly string[] Songs = { Speed, Stamina, Heal, Swim, Calm, Eitr, Glide, Haste, Dirge, Work, Carry };

        internal const float BaseRadius = 20f;
        internal const float FoeRadius = 14f;
        // The description promises half the stamina cost, so this part stays fixed.
        internal const float SwimStaminaCut = 0.5f;
        internal const int DirgeEvery = 3;
        // Caps for the capped songs. Each is reached only at level 80 with Instruments 100, Charisma 100,
        // and Practiced Hands, so every source keeps adding strength all the way up.
        internal const float MaxCarry = 225f;
        internal const float MaxSwim = 1f;
        internal const float MaxEitr = 0.015f;
        internal const float MaxGlide = 0.9f;
        private const float ChaPerPoint = 0.003f;
        private const float FullBoost = (1f + (100f * ChaPerPoint)) * 1.15f * (1f + InstrumentsSkill.StrengthAtMax);
        // Discordant Dirge grows by this much from its level to 80 and has no cap.
        private const float DirgeGrowth = 1.25f;
        // The shared wait as a share of a song's base length. With both passives this holds about 2.6 songs,
        // and Woven Melodies raises that to about 3.5.
        internal const float WaitShare = 0.47f;
        internal const float QuickWait = 0.9f;
        internal const float WeaveWait = 0.75f;
        private const string StateKey = "vc_bard_songs";
        internal const float MaxHaste = 0.3f;
        // Drowsy Lullaby rolls once per creature every CalmEvery seconds.
        internal const float CalmEvery = 4f;
        internal const float MaxCalm = 0.55f;
        private const string SleepKey = "vc_bard_sleep";
        private const string CalmStatus = "vc_bardcalm";
        private const string SlowStatus = "vc_bardslow";

        internal sealed class Heard
        {
            public Player Bard;
            public SkillDef Song;
            public float Value;
            public float Radius;
            public double Ends;
            public int Serial;
            public string Key;
        }

        private sealed class Published
        {
            public string Raw;
            public List<Heard> List = new List<Heard>();
        }

        private static readonly Dictionary<int, Published> cache = new Dictionary<int, Published>();
        private static readonly List<Heard> heard = new List<Heard>();
        private static readonly List<Heard> mine = new List<Heard>();
        private static readonly Dictionary<string, SkillDef> defs = new Dictionary<string, SkillDef>();
        private static readonly List<Character> near = new List<Character>();
        private static readonly List<BardCalm> calmNow = new List<BardCalm>();
        private static float nextScan;
        private static float nextPulse;
        private static float nextCalm;
        private static bool calmHeard;
        private static float trainWait;
        private static int dirgeTick;
        private static bool warned;
        private static Player owner;

        internal static List<Heard> All
        {
            get { return heard; }
        }

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "bard" && skill.Op == "song" && Array.IndexOf(Songs, skill.Button) >= 0;
        }

        internal static bool OnFoes(string id)
        {
            return id == Calm || id == Dirge;
        }

        internal static SkillDef Def(string id)
        {
            SkillDef def;
            if (defs.TryGetValue(id, out def))
            {
                return def;
            }

            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Button == id && Is(all[i]))
                {
                    defs[id] = all[i];
                    return all[i];
                }
            }

            return null;
        }

        // ---- Numbers ----

        internal static float Radius(Player bard)
        {
            return BaseRadius + (bard == null ? 0f : SkillMath.Stat(bard, "bardReach"));
        }

        internal static float Reach(string id, float radius)
        {
            return OnFoes(id) ? radius - (BaseRadius - FoeRadius) : radius;
        }

        // Woven Melodies: a fourth song and a shorter wait between songs.
        internal static bool Weaving(Player bard)
        {
            return bard != null && SkillMath.Stat(bard, "bardWeave") >= 1f;
        }

        internal static int Cap(Player bard, int basis)
        {
            return basis + (Weaving(bard) ? 1 : 0);
        }

        internal static float CarryBonus(Player who)
        {
            if (heard.Count == 0 || who == null)
            {
                return 0f;
            }

            if (who != Player.m_localPlayer && !(who.IsOwner() && who.GetComponent<PracticeAlly>() != null))
            {
                return 0f;
            }

            return Mathf.Round(Mathf.Clamp(Amount(who, Carry), 0f, MaxCarry));
        }

        internal static float Seconds(Player bard, SkillDef song, float basis)
        {
            return basis * (1f + (bard == null ? 0f : SkillMath.Stat(bard, "bardLinger")));
        }

        private static float Limit(string id)
        {
            switch (id)
            {
                case Swim: return MaxSwim;
                case Eitr: return MaxEitr;
                case Glide: return MaxGlide;
                case Work: return BardWork.MaxSpeed;
                case Haste: return MaxHaste;
                case Calm: return MaxCalm;
                case Carry: return MaxCarry;
                default: return 0f;
            }
        }

        // How far a song's value sits between its starting value and its top. The second effects follow this,
        // so they scale on every machine from the one number the bard publishes.
        private static float Along(string id, float v)
        {
            SkillDef def = Def(id);
            if (def == null)
            {
                return 0f;
            }

            float top = id == Dirge ? def.A * DirgeGrowth * FullBoost : Limit(id);
            return Mathf.InverseLerp(def.A, top, v);
        }

        internal static float GlideFallSpeed(float v) { return Mathf.Lerp(7f, 4f, Along(Glide, v)); }
        internal static float DirgeSlow(float v) { return Mathf.Lerp(0.15f, 0.3f, Along(Dirge, v)); }
        internal static float WakeChance(float v) { return Mathf.Lerp(0.18f, 0.1f, Along(Calm, v)); }
        internal static float BossSlow(float v) { return Mathf.Lerp(0.12f, 0.2f, Along(Calm, v)); }

        // Level, Charisma, Practiced Hands, and Instruments all strengthen songs. Length and wait never read them.
        internal static float Value(Player bard, SkillDef song, float speedCurve)
        {
            float power = SkillMath.Power(bard);
            float boost = (1f + (Progress.AttributePoints(bard, "cha") * ChaPerPoint)) * (1f + SkillMath.Stat(bard, "bardMastery")) * InstrumentsSkill.Factor(bard);
            float grown = Mathf.Clamp01((Progress.GetLevel(bard) - song.Level) / Mathf.Max(1f, 80f - song.Level));
            float limit = Limit(song.Button);
            switch (song.Button)
            {
                case Speed: return speedCurve * power * boost;
                case Heal: return song.A * power * boost * SkillMath.Growth(bard);
                case Dirge: return song.A * Mathf.Lerp(1f, DirgeGrowth, grown) * power * boost;
                case Glide:
                    // A damage cut cannot double from a useful start, so the same multipliers grow how much
                    // fall damage the listener can take: 1 / (1 - cut).
                    float tough = Mathf.Lerp(1f / (1f - song.A), 1f / (1f - MaxGlide) / FullBoost, grown) * boost;
                    return Mathf.Min(MaxGlide, 1f - (1f / tough)) * power;
            }

            if (limit <= 0f)
            {
                return song.A * power * boost * SkillMath.GrowthMild(bard);
            }

            float value = Mathf.Min(limit, Mathf.Lerp(song.A, limit / FullBoost, grown) * power * boost);
            return song.Button == Carry ? Mathf.Round(value) : value;
        }

        private static string Num(float v)
        {
            return v.ToString("0.#", CultureInfo.InvariantCulture);
        }

        private static string Pct(float v)
        {
            return (v * 100f).ToString("0.#", CultureInfo.InvariantCulture) + "%";
        }

        internal static void Lines(List<string> lines, string id, float v)
        {
            switch (id)
            {
                case Speed: lines.Add("Speed +" + Pct(v)); break;
                case Stamina: lines.Add("Stamina +" + Num(v) + "/s"); break;
                case Heal: lines.Add("Heal +" + Num(v) + "/s"); break;
                case Swim:
                    lines.Add("Swim speed +" + Pct(v));
                    lines.Add("Swim stamina cost -" + Pct(SwimStaminaCut));
                    break;
                case Work:
                    lines.Add("Work speed +" + Pct(v));
                    lines.Add("Work stamina cost -" + Pct(BardWork.Cut(v)));
                    break;
                case Carry: lines.Add("Carry weight +" + Num(Mathf.Round(v))); break;
                case Calm:
                    lines.Add("Sleep chance " + Pct(v) + " every " + Num(CalmEvery) + "s");
                    lines.Add("Early wake chance " + Pct(WakeChance(v)) + " every " + Num(CalmEvery) + "s");
                    break;
                case Haste: lines.Add("Attack speed +" + Pct(v)); break;
                case Eitr: lines.Add("Eitr +" + (v * 100f).ToString("0.0#", CultureInfo.InvariantCulture) + "% of max/s"); break;
                case Glide:
                    lines.Add("Fall speed limit " + Num(GlideFallSpeed(v)) + " m/s");
                    lines.Add("Fall damage -" + Pct(v));
                    break;
                case Dirge:
                    lines.Add("Damage " + Num(v) + " every " + DirgeEvery + "s");
                    lines.Add("Foe speed " + Pct(1f - DirgeSlow(v)));
                    break;
            }
        }

        internal static void HoverLines(List<string> lines, Player player, SkillDef song)
        {
            Player bard = player != null && ClassSave.GetClassId(player) == "bard" ? player : null;
            Lines(lines, song.Button, bard == null ? song.A : SkillMath.SongFull(bard, song));
            lines.Add("Seconds " + Num(bard == null ? Seconds(null, song, SkillMath.SongBaseSeconds) : SkillMath.SongSeconds(bard, song)));
            lines.Add("Range " + Num(Reach(song.Button, Radius(bard))) + " m");
        }

        internal static bool StatLine(List<string> lines, string key, float v)
        {
            switch (key)
            {
                case "bardLinger": lines.Add("Song duration +" + Pct(v)); return true;
                case "bardReach": lines.Add("Song range +" + Num(v) + " m"); return true;
                case "bardQuick": lines.Add("Wait between songs -" + Pct(1f - QuickWait)); return true;
                case "bardTempo": lines.Add("Stamina cost -" + Pct(v)); return true;
                case "bardMastery": lines.Add("Song strength +" + Pct(v)); return true;
                case "bardWeave":
                    lines.Add("Songs at once 4");
                    lines.Add("Wait between songs -" + Pct(1f - WeaveWait));
                    return true;
                default: return false;
            }
        }

        // ---- Publishing ----

        private static double Now
        {
            get { return ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : Time.time; }
        }

        internal static double Clock
        {
            get { return Now; }
        }

        private static ZDO Zdo(Character c)
        {
            ZNetView view = GameRefs.View(c);
            return view != null && view.IsValid() ? view.GetZDO() : null;
        }

        internal static void BeginPublish()
        {
            mine.Clear();
        }

        internal static void AddPublished(Player bard, SkillDef song, float value, float left, int serial)
        {
            mine.Add(new Heard { Bard = bard, Song = song, Value = value, Radius = Radius(bard), Ends = Now + left, Serial = serial, Key = bard.GetPlayerID() + ":" + serial });
        }

        internal static void EndPublish(Player bard)
        {
            nextScan = 0f;
            ZDO zdo = Zdo(bard);
            if (zdo == null || !bard.IsOwner())
            {
                return;
            }

            StringBuilder text = new StringBuilder();
            for (int i = 0; i < mine.Count; i++)
            {
                Heard h = mine[i];
                if (i > 0)
                {
                    text.Append('|');
                }

                text.Append(h.Song.Button).Append(';')
                    .Append(h.Value.ToString("0.####", CultureInfo.InvariantCulture)).Append(';')
                    .Append(h.Radius.ToString("0.#", CultureInfo.InvariantCulture)).Append(';')
                    .Append(h.Ends.ToString("0.##", CultureInfo.InvariantCulture)).Append(';')
                    .Append(h.Serial.ToString(CultureInfo.InvariantCulture));
            }

            string raw = text.ToString();
            if (zdo.GetString(StateKey, string.Empty) != raw)
            {
                zdo.Set(StateKey, raw);
            }
        }

        private static List<Heard> Read(Player bard)
        {
            if (bard == Player.m_localPlayer)
            {
                return mine;
            }

            ZDO zdo = Zdo(bard);
            if (zdo == null)
            {
                return null;
            }

            string raw = zdo.GetString(StateKey, string.Empty);
            if (string.IsNullOrEmpty(raw))
            {
                return null;
            }

            int id = bard.GetInstanceID();
            Published p;
            if (cache.TryGetValue(id, out p) && p.Raw == raw)
            {
                return p.List;
            }

            p = new Published { Raw = raw };
            foreach (string row in raw.Split('|'))
            {
                string[] f = row.Split(';');
                float value, radius;
                double ends;
                int serial;
                if (f.Length < 5
                    || !float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                    || !float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out radius)
                    || !double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out ends)
                    || !int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out serial))
                {
                    continue;
                }

                SkillDef def = Def(f[0]);
                if (def != null)
                {
                    p.List.Add(new Heard { Bard = bard, Song = def, Value = value, Radius = Mathf.Clamp(radius, 1f, 40f), Ends = ends, Serial = serial, Key = bard.GetPlayerID() + ":" + serial });
                }
            }

            cache[id] = p;
            return p.List;
        }

        private static void Scan()
        {
            heard.Clear();
            double now = Now;
            List<Player> players = GameRefs.Players;
            for (int i = 0; i < players.Count; i++)
            {
                Player bard = players[i];
                if (bard == null || bard.IsDead())
                {
                    continue;
                }

                List<Heard> list = Read(bard);
                if (list == null)
                {
                    continue;
                }

                for (int j = 0; j < list.Count; j++)
                {
                    if (list[j].Bard == bard && list[j].Ends > now)
                    {
                        heard.Add(list[j]);
                    }
                }
            }

            if (cache.Count > 64)
            {
                cache.Clear();
            }
        }

        internal static float Left(Heard h)
        {
            return (float)(h.Ends - Now);
        }

        internal static bool Covers(Heard h, Character who)
        {
            return h.Bard != null && who != null
                && Vector3.Distance(h.Bard.transform.position, who.transform.position) <= Reach(h.Song.Button, h.Radius);
        }

        private static Heard Best(Character who, string id)
        {
            Heard best = null;
            for (int i = 0; i < heard.Count; i++)
            {
                Heard h = heard[i];
                if (h.Song.Button == id && (best == null || h.Value > best.Value || (h.Value == best.Value && h.Ends > best.Ends)) && Covers(h, who))
                {
                    best = h;
                }
            }

            return best;
        }

        internal static float Amount(Player who, string id)
        {
            if (heard.Count == 0 || who == null)
            {
                return 0f;
            }

            Heard h = Best(who, id);
            return h == null ? 0f : h.Value;
        }

        // ---- Upkeep ----

        internal static void Tick()
        {
            try
            {
                if (!ReferenceEquals(Player.m_localPlayer, owner))
                {
                    owner = Player.m_localPlayer;
                    mine.Clear();
                    trainWait = 0f;
                    if (owner != null)
                    {
                        SkillCast.ForgetSongs(owner);
                    }
                }

                if (Time.time >= nextScan)
                {
                    nextScan = Time.time + 0.25f;
                    Scan();
                    TendCalms();
                    BardFx.Sync();
                }

                if (Time.time >= nextPulse)
                {
                    nextPulse = Time.time + 1f;
                    Pulse();
                }

                BardLayers.Tick();
            Train();
            }
            catch (Exception ex)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("Valheim Classes bard songs: " + ex);
                }
            }
        }

        // One Instruments grant per second of playing, for each held song the local bard has up.
        private static void Train()
        {
            Player bard = Player.m_localPlayer;
            if (mine.Count == 0 || bard == null || bard.IsDead() || DownedBody.Active(bard))
            {
                return;
            }

            double now = Now;
            int playing = 0;
            for (int i = 0; i < mine.Count; i++)
            {
                if (mine[i].Bard == bard && mine[i].Ends > now)
                {
                    playing++;
                }
            }

            if (playing == 0)
            {
                return;
            }

            trainWait += Time.deltaTime;
            while (trainWait >= InstrumentsSkill.ExperienceInterval)
            {
                trainWait -= InstrumentsSkill.ExperienceInterval;
                InstrumentsSkill.GrantSecond(bard, playing);
            }
        }

        internal static void Refresh()
        {
            Scan();
            TendCalms();
            BardFx.Sync();
            ApplyAll(false);
        }

        private static void Pulse()
        {
            if (Player.m_localPlayer != null)
            {
                SkillCast.PulseSongs(Player.m_localPlayer);
            }

            Scan();
            ApplyAll(true);
        }

        private static void ApplyAll(bool resources)
        {
            List<Player> players = GameRefs.Players;
            for (int i = 0; i < players.Count; i++)
            {
                Player who = players[i];
                if (who == null || who.IsDead())
                {
                    continue;
                }

                if (who == Player.m_localPlayer || (who.IsOwner() && who.GetComponent<PracticeAlly>() != null))
                {
                    ApplyTo(who, resources);
                }
            }

            if (heard.Count == 0)
            {
                return;
            }

            bool strike = false;
            if (resources)
            {
                strike = dirgeTick % DirgeEvery == 0;
                dirgeTick++;
            }

            for (int i = 0; i < heard.Count; i++)
            {
                Heard h = heard[i];
                if (h.Song.Button != Dirge || h.Bard == null)
                {
                    continue;
                }

                near.Clear();
                Character.GetCharactersInRange(h.Bard.transform.position, Reach(Dirge, h.Radius), near);
                for (int j = 0; j < near.Count; j++)
                {
                    Character foe = near[j];
                    if (!Foe(h.Bard, foe) || !(foe.GetBaseAI() is MonsterAI) || !BaseAI.IsEnemy(h.Bard, foe) || Best(foe, Dirge) != h)
                    {
                        continue;
                    }

                    if (foe.IsOwner())
                    {
                        float cut = DirgeSlow(h.Value) * (Boss(foe) ? 0.5f : 1f);
                        Statuses.FromSkill(foe, SlowStatus, "attr", 1.6f, cut, h.Song, false, delegate (ClassStatus s) { s.SpeedMul = 1f - cut; });
                    }

                    if (strike && h.Bard == Player.m_localPlayer)
                    {
                        HitData hit = new HitData();
                        hit.m_damage.m_damage = h.Value;
                        hit.m_point = foe.GetCenterPoint();
                        hit.m_dir = (foe.transform.position - h.Bard.transform.position).normalized;
                        hit.m_toolTier = 99;
                        hit.m_statusEffectHash = 4242;
                        hit.SetAttacker(h.Bard);
                        foe.Damage(hit);
                    }
                }
            }
        }

        private static void ApplyTo(Player who, bool resources)
        {
            for (int i = 0; i < Songs.Length; i++)
            {
                string id = Songs[i];
                string status = "vc_song_" + id;
                Heard h = heard.Count == 0 ? null : Best(who, id);
                if (h == null || (OnFoes(id) && h.Bard != who))
                {
                    if (Statuses.Has(who, status))
                    {
                        Statuses.Clear(who, status);
                    }

                    continue;
                }

                float v = h.Value;
                Statuses.FromSkill(who, status, "attr", Mathf.Max(0.5f, Left(h)), v, h.Song, true, delegate (ClassStatus s) { s.Power = v; });
                if (!resources)
                {
                    continue;
                }

                if (id == Heal && !DownedBody.BlocksRecovery(who))
                {
                    who.Heal(v, false);
                }
                else if (id == Stamina)
                {
                    who.AddStamina(v);
                }
                else if (id == Eitr && who.GetMaxEitr() > 0f && !DownedBody.BlocksRecovery(who))
                {
                    who.AddEitr(who.GetMaxEitr() * v);
                }
            }
        }

        internal static bool Foe(Player bard, Character c)
        {
            return c != null && !c.IsDead() && !SkillCast.FriendlyTo(bard, c) && c.GetBaseAI() != null
                && !CrowSwarm.IsCrow(c) && c.GetComponent<PetMark>() == null;
        }

        private static bool Boss(Character c)
        {
            return c.IsBoss() || SkillCast.Boss(c);
        }

        // ---- Calm ----

        // The machine that owns a creature rolls for it and writes the end of its sleep on the creature's
        // network record. Every machine then mirrors that record, so all players see the same sleepers.
        private static void TendCalms()
        {
            bool any = false;
            for (int i = 0; i < heard.Count; i++)
            {
                any |= heard[i].Song.Button == Calm;
            }

            if (any && !calmHeard)
            {
                nextCalm = Time.time;
            }

            calmHeard = any;
            bool roll = any && Time.time >= nextCalm;
            if (roll)
            {
                nextCalm = Time.time + CalmEvery;
            }

            double now = Now;
            for (int i = 0; any && i < heard.Count; i++)
            {
                Heard h = heard[i];
                if (h.Song.Button != Calm || h.Bard == null)
                {
                    continue;
                }

                near.Clear();
                Character.GetCharactersInRange(h.Bard.transform.position, Reach(Calm, h.Radius), near);
                for (int j = 0; j < near.Count; j++)
                {
                    Character foe = near[j];
                    if (!Foe(h.Bard, foe) || !(foe.GetBaseAI() is MonsterAI) || !BaseAI.IsEnemy(h.Bard, foe) || Best(foe, Calm) != h)
                    {
                        continue;
                    }

                    if (Boss(foe))
                    {
                        if (roll && foe.IsOwner())
                        {
                            float slow = BossSlow(h.Value);
                            Statuses.FromSkill(foe, SlowStatus, "attr", CalmEvery + 0.5f, slow, h.Song, false, delegate (ClassStatus s) { s.SpeedMul = 1f - slow; });
                        }

                        continue;
                    }

                    ZDO zdo = Zdo(foe);
                    if (zdo == null)
                    {
                        continue;
                    }

                    double ends = zdo.GetLong(SleepKey, 0L) / 10.0;
                    bool asleep = ends > now;
                    if (foe.IsOwner())
                    {
                        if (roll && !asleep && UnityEngine.Random.value < Mathf.Clamp(h.Value, 0f, MaxCalm))
                        {
                            asleep = true;
                        }
                        else if (roll && asleep && UnityEngine.Random.value < WakeChance(h.Value))
                        {
                            asleep = false;
                            zdo.Set(SleepKey, 0L);
                        }

                        if (asleep && Math.Abs(ends - h.Ends) > 0.5)
                        {
                            ends = h.Ends;
                            zdo.Set(SleepKey, (long)(ends * 10.0));
                        }
                    }

                    if (asleep)
                    {
                        Mirror(foe, (float)(ends - now), h.Song);
                    }
                }
            }

            // Sleepers wake when the song ends, when they leave its reach, or when their owner woke them.
            for (int i = calmNow.Count - 1; i >= 0; i--)
            {
                BardCalm calm = calmNow[i];
                Character foe = calm == null ? null : calm.GetComponent<Character>();
                if (foe == null || Time.time >= calm.Until)
                {
                    if (foe != null && foe.IsOwner())
                    {
                        Statuses.Clear(foe, CalmStatus);
                    }

                    calmNow.RemoveAt(i);
                    continue;
                }

                ZDO zdo = Zdo(foe);
                bool covered = any && Best(foe, Calm) != null;
                if (!covered || foe.IsDead() || zdo == null || zdo.GetLong(SleepKey, 0L) / 10.0 <= now)
                {
                    Wake(foe);
                }
            }
        }

        private static void Mirror(Character foe, float left, SkillDef song)
        {
            BardCalm calm = foe.GetComponent<BardCalm>();
            if (calm == null)
            {
                calm = foe.gameObject.AddComponent<BardCalm>();
            }

            // A hit sent from here takes a moment to reach the owner.
            if (!foe.IsOwner() && Time.time < calm.HitUntil)
            {
                return;
            }

            bool fresh = Time.time >= calm.Until || !calmNow.Contains(calm);
            calm.Until = Time.time + Mathf.Max(0.1f, left);
            if (foe.IsOwner() && (fresh || !Statuses.Has(foe, CalmStatus)))
            {
                DivineLightBeam.Clear(foe.GetBaseAI(), true);
                Statuses.FromSkill(foe, CalmStatus, "attr", Mathf.Max(0.5f, left), 1f, song, false, delegate (ClassStatus s) { s.SpeedMul = 0f; });
            }
            else if (foe.IsOwner())
            {
                ClassStatus status = Statuses.Find(foe, CalmStatus);
                if (status != null)
                {
                    status.ResetTime();
                    status.m_ttl = Mathf.Max(0.5f, left);
                }
            }

            if (fresh)
            {
                if (!calmNow.Contains(calm))
                {
                    calmNow.Add(calm);
                }

                BardFx.CalmMark(foe, calm);
            }
        }

        private static bool Calmed(Character c)
        {
            if (calmNow.Count == 0 || c == null)
            {
                return false;
            }

            for (int i = calmNow.Count - 1; i >= 0; i--)
            {
                BardCalm calm = calmNow[i];
                if (calm == null || Time.time >= calm.Until)
                {
                    calmNow.RemoveAt(i);
                    continue;
                }

                if (calm.gameObject == c.gameObject)
                {
                    return true;
                }
            }

            return false;
        }

        private static void Wake(Character c)
        {
            if (!Calmed(c))
            {
                return;
            }

            BardCalm calm = c.GetComponent<BardCalm>();
            calm.Until = 0f;
            if (c.IsOwner())
            {
                ZDO zdo = Zdo(c);
                if (zdo != null && zdo.GetLong(SleepKey, 0L) != 0L)
                {
                    zdo.Set(SleepKey, 0L);
                }

                Statuses.Clear(c, CalmStatus);
            }
            else
            {
                calm.HitUntil = Time.time + 1.5f;
            }
        }

        internal static bool Lost(Character viewer, Character target)
        {
            return calmNow.Count > 0 && viewer != null && viewer != target && Calmed(viewer);
        }

        // ---- Status hooks ----

        internal static bool StatusLines(ClassStatus s, StringBuilder text)
        {
            if (s.name == null || !s.name.StartsWith("vc_song_", StringComparison.Ordinal))
            {
                return false;
            }

            string id = s.name.Substring(8);
            if (Array.IndexOf(Songs, id) < 0)
            {
                return false;
            }

            List<string> lines = new List<string>();
            Lines(lines, id, s.Power);
            for (int i = 0; i < lines.Count; i++)
            {
                if (text.Length > 0)
                {
                    text.Append('\n');
                }

                text.Append(lines[i]);
            }

            return true;
        }

        // ---- Patches ----

        [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
        private static class AttackPatch
        {
            private static void Prefix(Character __instance, HitData hit)
            {
                if (calmNow.Count == 0 || __instance == null || hit == null || hit.GetTotalDamage() <= 0.5f)
                {
                    return;
                }

                Wake(__instance);
            }
        }

        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class HurtPatch
        {
            private static void Prefix(Character __instance, HitData hit)
            {
                if (calmNow.Count == 0 || __instance == null || hit == null || hit.GetTotalDamage() <= 0.5f)
                {
                    return;
                }

                Wake(__instance);
            }
        }

        [HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI))]
        private static class HoldPatch
        {
            private static void Postfix(MonsterAI __instance)
            {
                if (calmNow.Count == 0 || __instance == null)
                {
                    return;
                }

                BardCalm calm = __instance.GetComponent<BardCalm>();
                if (calm != null && Time.time < calm.Until)
                {
                    DivineLightBeam.Clear(__instance, true);
                }
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.UseStamina))]
        private static class StaminaPatch
        {
            private static void Prefix(Player __instance, ref float v)
            {
                if (__instance == null || v <= 0f || heard.Count == 0)
                {
                    return;
                }

                if (__instance.IsSwimming() && Amount(__instance, Swim) > 0f)
                {
                    v *= 1f - SwimStaminaCut;
                }

                float tempo = SkillMath.Stat(__instance, "bardTempo");
                if (tempo > 0f)
                {
                    for (int i = 0; i < heard.Count; i++)
                    {
                        if (heard[i].Bard == __instance)
                        {
                            v *= 1f - tempo;
                            break;
                        }
                    }
                }
            }
        }

        // Vanilla swimming starts from m_swimSpeed and then runs SEMan.ApplyStatusEffectSpeedMods,
        // which calls each status effect's ModifySpeed. The song status is not a reliable place for
        // this bonus, so the swim song scales the finished swim speed here, on the client that moves
        // the swimmer, from the songs that client hears.
        [HarmonyPatch(typeof(SEMan), "ApplyStatusEffectSpeedMods")]
        private static class SwimSpeedPatch
        {
            /// <summary>
            /// Raises a swimming player's speed while Tidewater Shanty covers them.
            /// </summary>
            /// <param name="___m_character">The creature whose speed is being calculated.</param>
            /// <param name="speed">The speed after status effects.</param>
            private static void Postfix(Character ___m_character, ref float speed)
            {
                if (heard.Count == 0 || speed <= 0f)
                {
                    return;
                }

                Player player = ___m_character as Player;
                if (player == null || !player.IsSwimming())
                {
                    return;
                }

                if (player != Player.m_localPlayer && !(player.IsOwner() && player.GetComponent<PracticeAlly>() != null))
                {
                    return;
                }

                float bonus = Amount(player, Swim);
                if (bonus > 0f)
                {
                    speed *= 1f + Mathf.Min(MaxSwim, bonus);
                }
            }
        }

        [HarmonyPatch(typeof(Character), "CustomFixedUpdate")]
        private static class GlidePatch
        {
            private static void Postfix(Character __instance)
            {
                if (heard.Count == 0)
                {
                    return;
                }

                Player p = __instance as Player;
                if (p == null || p != Player.m_localPlayer || p.IsOnGround() || p.IsSwimming() || p.IsAttached() || p.IsTeleporting() || p.IsDead() || p.IsDebugFlying())
                {
                    return;
                }

                float glide = Amount(p, Glide);
                if (glide <= 0f)
                {
                    return;
                }

                Rigidbody body = p.GetComponent<Rigidbody>();
                if (body == null)
                {
                    return;
                }

                Vector3 vel = body.linearVelocity;
                float fall = GlideFallSpeed(glide);
                if (vel.y < -fall)
                {
                    vel.y = -fall;
                    body.linearVelocity = vel;
                }
            }
        }
    }

    internal sealed class BardCalm : MonoBehaviour
    {
        internal float Until;
        internal float HitUntil;
    }
}
