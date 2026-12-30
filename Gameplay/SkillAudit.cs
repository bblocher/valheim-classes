using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BepInEx.Logging;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Writes the numbers a skill actually applied. Filter LogOutput.log for "VC ".
    /// </summary>
    public static class SkillAudit
    {
        public static bool Enabled = true;

        private static ManualLogSource log;

        internal static void Flurry(string text)
        {
            if (log != null)
            {
                log.LogInfo(text);
            }
        }
        private static bool open;
        private static string said = string.Empty;
        private static readonly List<string> lines = new List<string>();
        private static readonly Stack<Frame> frames = new Stack<Frame>();

        private struct Frame
        {
            public bool Active;
            public Player Attacker;
            public Character Pet;
            public float Health;
            public float Enter;
        }

        /// <summary>
        /// Receives the BepInEx log from the plugin.
        /// </summary>
        /// <param name="source">The plugin logger. Null skips output.</param>
        public static void Bind(ManualLogSource source)
        {
            log = source;
        }

        /// <summary>
        /// True while a skill button is resolving and details should attach to that cast.
        /// </summary>
        public static bool IsOpen
        {
            get { return Enabled && open; }
        }

        /// <summary>
        /// Starts a block for the skill that is about to resolve.
        /// </summary>
        public static void Open()
        {
            if (!Enabled)
            {
                return;
            }

            open = true;
            said = string.Empty;
            lines.Clear();
        }

        /// <summary>
        /// Remembers a center message from this attempt. A failed cast prints the last one.
        /// </summary>
        /// <param name="text">The message shown to the player.</param>
        public static void Heard(string text)
        {
            if (IsOpen && !string.IsNullOrEmpty(text))
            {
                said = text;
            }
        }

        /// <summary>
        /// Adds one applied fact to the open cast. Ignored when no cast is open.
        /// </summary>
        /// <param name="text">The numbers that were just applied.</param>
        public static void Detail(string text)
        {
            if (!IsOpen || string.IsNullOrEmpty(text))
            {
                return;
            }

            lines.Add(text);
        }

        /// <summary>
        /// Prints the cast block. A cast with no recorded effect is called out.
        /// </summary>
        /// <param name="player">The player who used the skill.</param>
        /// <param name="skill">The skill that resolved.</param>
        /// <param name="ok">True when the skill accepted.</param>
        /// <param name="stamina">Stamina actually removed.</param>
        /// <param name="eitr">Eitr actually removed.</param>
        /// <param name="cooldown">Cooldown armed, in seconds.</param>
        public static void Close(Player player, SkillDef skill, bool ok, float stamina, float eitr, float cooldown)
        {
            open = false;
            if (!Enabled || skill == null)
            {
                lines.Clear();
                return;
            }

            if (!ok)
            {
                string why = string.IsNullOrEmpty(said) ? "not accepted" : said;
                Write(Head(player, skill) + " failed: " + why);
                lines.Clear();
                return;
            }

            string cost = "cost 0";
            if (stamina > 0.05f)
            {
                cost = "stamina -" + Num(stamina);
            }
            else if (eitr > 0.05f)
            {
                cost = "eitr -" + Num(eitr);
            }

            Write(Head(player, skill) + " " + cost + " cd " + Num(cooldown) + "s");
            if (lines.Count == 0)
            {
                Write("VC   no effect recorded");
            }

            for (int i = 0; i < lines.Count; i++)
            {
                Write("VC   " + lines[i]);
            }

            lines.Clear();
        }

        /// <summary>
        /// Prints a cast that is waiting out its channel, before the effect lands.
        /// </summary>
        /// <param name="player">The caster.</param>
        /// <param name="skill">The spell being channeled.</param>
        /// <param name="seconds">How long they must stand still.</param>
        public static void Channel(Player player, SkillDef skill, float seconds)
        {
            if (!Enabled || skill == null)
            {
                return;
            }

            Write(Head(player, skill) + " channel " + Num(seconds) + "s");
        }

        /// <summary>
        /// Prints a refusal that happens before the skill resolves.
        /// </summary>
        /// <param name="player">The player who pressed the skill.</param>
        /// <param name="skill">The skill that did not run.</param>
        /// <param name="why">Why it did not run.</param>
        public static void Fail(Player player, SkillDef skill, string why)
        {
            if (!Enabled || skill == null || open)
            {
                return;
            }

            Write(Head(player, skill) + " failed: " + why);
        }

        /// <summary>
        /// Records a status row that was just written, including the fields that are not left at their defaults.
        /// </summary>
        /// <param name="who">The character who received the row.</param>
        /// <param name="status">The row after its gameplay fields were set.</param>
        public static void Status(Character who, ClassStatus status)
        {
            if (!IsOpen || who == null || status == null)
            {
                return;
            }

            StringBuilder text = new StringBuilder();
            text.Append(NameOf(who));
            text.Append(' ');
            text.Append(string.IsNullOrEmpty(status.m_name) ? status.name : status.m_name);
            text.Append(" [");
            text.Append(status.name);
            text.Append(']');
            Field(text, "token", status.Token);
            Field(text, "power", status.Power);
            Field(text, "seconds", status.m_ttl);
            if (Mathf.Abs(status.SpeedMul - 1f) > 0.001f)
            {
                Field(text, "speed", status.SpeedMul);
            }

            Field(text, "armor", status.ArmorAdd);
            if (Mathf.Abs(status.StaggerMul - 1f) > 0.001f)
            {
                Field(text, "stagger", status.StaggerMul);
            }

            if (Mathf.Abs(status.NoiseMul - 1f) > 0.001f)
            {
                Field(text, "noise", status.NoiseMul);
            }

            if (Mathf.Abs(status.FallMul - 1f) > 0.001f)
            {
                Field(text, "fall", status.FallMul);
            }

            if (!string.IsNullOrEmpty(status.DotElement))
            {
                text.Append(" dot ");
                text.Append(status.DotElement);
            }

            Field(text, "dps", status.DotDps);
            Field(text, "absorb", status.Absorb);
            Field(text, "thorns", status.Thorns);
            Field(text, "damageCut", status.DamageCut);
            Field(text, "hot", status.HotPerSecond);
            Field(text, "cleave", status.Cleave);
            Field(text, "pierceArmor", status.ArmorPierce);
            if (Mathf.Abs(status.StaminaMul - 1f) > 0.001f)
            {
                Field(text, "staminaMul", status.StaminaMul);
            }

            Field(text, "block", status.BlockAdd);
            if (status.RuneHits > 0)
            {
                text.Append(" runes ");
                text.Append(status.RuneHits.ToString(CultureInfo.InvariantCulture));
                text.Append(" x ");
                text.Append(Num(status.RuneDamage));
            }

            Field(text, "resist", status.ResistAdd);
            Field(text, "poisonCut", status.PoisonCut);
            Field(text, "hitMul", status.HitMul);
            Field(text, "health", status.HealthAdd);
            Field(text, "carry", status.CarryAdd);
            Field(text, "bonusHit", status.BonusHit);
            if (Mathf.Abs(status.CostMul - 1f) > 0.001f)
            {
                Field(text, "costMul", status.CostMul);
            }

            if (status.ForgetId != 0)
            {
                text.Append(" lost");
            }

            if (status.DoubleDots)
            {
                text.Append(" doubleDots");
            }

            Detail(text.ToString());
        }

        /// <summary>
        /// Opens one hit frame. Every Damage call pushes a frame, including ones this mod ignores.
        /// </summary>
        /// <param name="victim">The character about to take the hit.</param>
        /// <param name="hit">The hit before this mod changes it.</param>
        public static void BeginDamage(Character victim, HitData hit)
        {
            Frame frame = new Frame();
            frame.Active = Enabled && victim != null && hit != null && ZNet.instance != null && ZNet.instance.IsServer();
            if (frame.Active)
            {
                frame.Health = victim.GetHealth();
                frame.Enter = hit.GetTotalDamage();
            }

            frames.Push(frame);
        }

        /// <summary>
        /// Marks the current hit as coming from a player.
        /// </summary>
        /// <param name="player">The attacking player.</param>
        public static void TagAttacker(Player player)
        {
            if (player == null || frames.Count == 0)
            {
                return;
            }

            Frame frame = frames.Pop();
            frame.Attacker = player;
            frames.Push(frame);
        }

        /// <summary>
        /// Marks the current hit as coming from a class pet.
        /// </summary>
        /// <param name="pet">The pet that swung.</param>
        public static void TagPet(Character pet)
        {
            if (pet == null || frames.Count == 0)
            {
                return;
            }

            Frame frame = frames.Pop();
            frame.Pet = pet;
            frames.Push(frame);
        }

        /// <summary>
        /// Closes the current hit frame and prints it once vanilla has applied the hit.
        /// </summary>
        /// <param name="victim">The character that was hit.</param>
        /// <param name="hit">The hit after this mod's changes. Vanilla armor has also been applied to health.</param>
        public static void EndDamage(Character victim, HitData hit)
        {
            if (frames.Count == 0)
            {
                return;
            }

            Frame frame = frames.Pop();
            if (!frame.Active || victim == null || hit == null)
            {
                return;
            }

            if (frame.Attacker == null && frame.Pet == null)
            {
                return;
            }

            float lost = frame.Health - victim.GetHealth();
            if (lost < 0f)
            {
                lost = 0f;
            }

            float after = hit.GetTotalDamage();
            if (!open && lost < 0.5f && after < 0.5f)
            {
                return;
            }

            StringBuilder text = new StringBuilder();
            if (frame.Attacker != null)
            {
                text.Append(NameOf(frame.Attacker));
            }
            else
            {
                text.Append("pet ");
                text.Append(NameOf(frame.Pet));
            }

            text.Append(" -> ");
            text.Append(NameOf(victim));
            text.Append(" | ");
            text.Append(Types(hit.m_damage));
            text.Append(" | in ");
            text.Append(Num(frame.Enter));
            text.Append(" out ");
            text.Append(Num(after));
            text.Append(" hpLost ");
            text.Append(Num(lost));
            if (frame.Attacker != null)
            {
                AppendContext(text, frame.Attacker, victim);
            }

            string line = text.ToString();
            if (open)
            {
                Detail(line);
                return;
            }

            Write("VC hit " + line);
        }

        private static void AppendContext(StringBuilder text, Player attacker, Character victim)
        {
            ClassStatus mark = Statuses.Find(victim, "vc_mark");
            if (mark != null)
            {
                text.Append(" | mark ");
                text.Append(mark.Token);
                text.Append(' ');
                text.Append(Num(mark.Power));
            }

            ClassStatus buff = Statuses.Find(attacker, "vc_buff");
            if (buff != null && buff.Power > 0.001f)
            {
                text.Append(" | buff ");
                text.Append(buff.Token);
                text.Append(' ');
                text.Append(Num(buff.Power));
            }

            string stats = Stats(attacker);
            if (stats.Length > 0)
            {
                text.Append(" | ");
                text.Append(stats);
            }
        }

        private static string Stats(Player player)
        {
            StringBuilder text = new StringBuilder();
            Stat(text, player, "backstab");
            Stat(text, player, "blunt");
            Stat(text, player, "slash");
            Stat(text, player, "pierce");
            Stat(text, player, "axe");
            Stat(text, player, "bow");
            Stat(text, player, "unarmed");
            Stat(text, player, "clubs");
            Stat(text, player, "markDamage");
            Stat(text, player, "execute");
            Stat(text, player, "undead");
            Stat(text, player, "spell");
            Stat(text, player, "focus");
            Stat(text, player, "lowHp");
            return text.ToString();
        }

        private static void Stat(StringBuilder text, Player player, string key)
        {
            float value = SkillMath.Stat(player, key);
            if (value <= 0.001f)
            {
                return;
            }

            if (text.Length > 0)
            {
                text.Append(' ');
            }

            text.Append(key);
            text.Append(' ');
            text.Append(Num(value));
        }

        private static string Types(HitData.DamageTypes damage)
        {
            StringBuilder text = new StringBuilder();
            Type(text, "damage", damage.m_damage);
            Type(text, "blunt", damage.m_blunt);
            Type(text, "slash", damage.m_slash);
            Type(text, "pierce", damage.m_pierce);
            Type(text, "chop", damage.m_chop);
            Type(text, "fire", damage.m_fire);
            Type(text, "frost", damage.m_frost);
            Type(text, "lightning", damage.m_lightning);
            Type(text, "poison", damage.m_poison);
            Type(text, "spirit", damage.m_spirit);
            if (text.Length == 0)
            {
                return "none";
            }

            return text.ToString();
        }

        private static void Type(StringBuilder text, string name, float value)
        {
            if (value <= 0.05f)
            {
                return;
            }

            if (text.Length > 0)
            {
                text.Append(' ');
            }

            text.Append(name);
            text.Append(' ');
            text.Append(Num(value));
        }

        private static void Field(StringBuilder text, string name, float value)
        {
            if (Mathf.Abs(value) <= 0.001f)
            {
                return;
            }

            text.Append(' ');
            text.Append(name);
            text.Append(' ');
            text.Append(Num(value));
        }

        private static void Field(StringBuilder text, string name, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            text.Append(' ');
            text.Append(name);
            text.Append(' ');
            text.Append(value);
        }

        private static string Head(Player player, SkillDef skill)
        {
            string classId = player == null ? "?" : ClassSave.GetClassId(player);
            int level = player == null ? 0 : Progress.GetLevel(player);
            string arg = skill.Arg ?? string.Empty;
            return "VC " + classId + " L" + level.ToString(CultureInfo.InvariantCulture) + " " + skill.Name
                + " [" + skill.Op + " " + skill.Button + " A" + Num(skill.A) + " B" + Num(skill.B) + " C" + Num(skill.C)
                + (arg.Length == 0 ? string.Empty : " " + arg) + "]";
        }

        private static string NameOf(Character character)
        {
            if (character == null)
            {
                return "?";
            }

            Player player = character as Player;
            if (player != null)
            {
                return player.GetPlayerName();
            }

            string name = character.gameObject.name;
            const string clone = "(Clone)";
            int cut = name.IndexOf(clone);
            if (cut >= 0)
            {
                name = name.Substring(0, cut);
            }

            return name;
        }

        private static string Num(float value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static void Write(string text)
        {
            if (log != null)
            {
                log.LogInfo(text);
            }
        }
    }
}
