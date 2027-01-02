using System;
using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds a class status to the vanilla icon row. A stronger copy of the same name wins.
    /// </summary>
    public static class Statuses
    {
        private static readonly List<Pending> pending = new List<Pending>();

        private struct Pending
        {
            public Character Character;
            public string Name;
            public string Token;
            public float Seconds;
            public float Power;
            public Sprite Icon;
            public string Label;
            public bool ShowTimer;
            public Action<ClassStatus> Bind;
        }

        /// <summary>
        /// Puts back a status whose icon changed on the previous frame.
        /// Valheim rebuilds the icon row only when the status count changes, so the old row is removed first and this adds the new picture a frame later.
        /// </summary>
        public static void Flush()
        {
            for (int i = 0; i < pending.Count; i++)
            {
                Pending item = pending[i];
                if (item.Character == null || item.Character.GetSEMan() == null)
                {
                    continue;
                }

                Create(item.Character, item.Name, item.Token, item.Seconds, item.Power, item.Icon, item.Label, item.ShowTimer, item.Bind);
                if (item.Name == "vc_sleep")
                {
                    EnchanterKit.SleepFlushed(item.Character);
                }
            }

            pending.Clear();
        }

        /// <summary>
        /// Adds a status that shows the skill's painted medallion and the skill's name.
        /// </summary>
        /// <param name="character">The character who receives the status.</param>
        /// <param name="name">Stable status id, such as vc_shield.</param>
        /// <param name="token">Color and fallback icon token. Gameplay still reads this.</param>
        /// <param name="seconds">How long the row lasts before it is refreshed.</param>
        /// <param name="power">Strength. A weaker copy does not replace a stronger one.</param>
        /// <param name="skill">The skill that caused the row. Null keeps the generic label.</param>
        /// <param name="showTimer">False when the number is a refresh or a sentinel, not a countdown.</param>
        /// <param name="bind">Sets gameplay fields on the row, including when the picture waits one frame.</param>
        /// <returns>The live status, or null when the picture change waits one frame.</returns>
        public static ClassStatus FromSkill(Character character, string name, string token, float seconds, float power, SkillDef skill, bool showTimer, Action<ClassStatus> bind = null)
        {
            Sprite icon = null;
            string label = null;
            if (skill != null)
            {
                icon = SkillIcons.StatusSprite(skill);
                label = skill.Name;
            }

            return Apply(character, name, token, seconds, power, icon, label, showTimer, bind);
        }

        /// <summary>
        /// Adds a class status to the vanilla icon row. A stronger copy of the same name wins.
        /// </summary>
        /// <param name="character">The character who receives the status.</param>
        /// <param name="name">Stable status id, such as vc_light.</param>
        /// <param name="token">Color and fallback icon token.</param>
        /// <param name="seconds">How long the row lasts before it is refreshed.</param>
        /// <param name="power">Strength. A weaker copy does not replace a stronger one.</param>
        /// <param name="icon">Painted picture for the row. Null keeps the fallback ring.</param>
        /// <param name="label">Name drawn above the icon. Null keeps the generic label.</param>
        /// <param name="showTimer">False when the number is a refresh or a sentinel, not a countdown.</param>
        /// <param name="bind">Sets gameplay fields on the row, including when the picture waits one frame.</param>
        /// <returns>The live status, or null when the picture change waits one frame.</returns>
        public static ClassStatus Apply(Character character, string name, string token, float seconds, float power, Sprite icon = null, string label = null, bool showTimer = true, Action<ClassStatus> bind = null)
        {
            if (character == null || character.GetSEMan() == null)
            {
                return null;
            }

            SEMan seman = character.GetSEMan();
            int hash = name.GetStableHashCode();
            StatusEffect current = seman.GetStatusEffect(hash);
            ClassStatus existing = current as ClassStatus;
            if (existing != null && power > 0f && existing.Power > power)
            {
                existing.ResetTime();
                existing.m_ttl = seconds;
                if (bind != null)
                {
                    bind(existing);
                }

                return Report(character, existing);
            }

            if (existing != null && VisualChanged(existing, icon, label))
            {
                pending.Add(new Pending
                {
                    Character = character,
                    Name = name,
                    Token = token,
                    Seconds = seconds,
                    Power = power,
                    Icon = icon,
                    Label = label,
                    ShowTimer = showTimer,
                    Bind = bind
                });
                seman.RemoveStatusEffect(hash, true);
                return null;
            }

            if (existing != null)
            {
                existing.ResetTime();
                existing.m_ttl = seconds;
                existing.ShowTimer = showTimer;
                if (icon != null)
                {
                    existing.m_icon = icon;
                }

                if (!string.IsNullOrEmpty(label))
                {
                    existing.m_name = label;
                    existing.m_tooltip = label;
                }

                if (bind != null)
                {
                    bind(existing);
                }

                return Report(character, existing);
            }

            if (current != null)
            {
                seman.RemoveStatusEffect(hash, true);
            }

            return Create(character, name, token, seconds, power, icon, label, showTimer, bind);
        }

        private static bool VisualChanged(ClassStatus existing, Sprite icon, string label)
        {
            if (icon != null && existing.m_icon != icon)
            {
                return true;
            }

            return !string.IsNullOrEmpty(label) && existing.m_name != label;
        }

        private static ClassStatus Create(Character character, string name, string token, float seconds, float power, Sprite icon, string label, bool showTimer, Action<ClassStatus> bind)
        {
            SEMan seman = character.GetSEMan();
            ClassStatus created = ScriptableObject.CreateInstance<ClassStatus>();
            created.name = name;
            created.m_name = string.IsNullOrEmpty(label) ? Display(name) : label;
            created.m_tooltip = created.m_name;
            created.Token = token;
            created.Power = power;
            created.m_ttl = seconds;
            created.m_icon = icon != null ? icon : EffectVisuals.Icon(token);
            created.m_cooldownIcon = false;
            created.ShowTimer = showTimer;
            if (bind != null)
            {
                bind(created);
            }

            seman.AddStatusEffect(created, true, 0, 0f, 0);
            return Report(character, created);
        }

        private static ClassStatus Report(Character character, ClassStatus status)
        {
            SkillAudit.Status(character, status);
            return status;
        }

        public static ClassStatus Find(Character character, string name)
        {
            if (character == null || character.GetSEMan() == null)
            {
                return null;
            }

            return character.GetSEMan().GetStatusEffect(name.GetStableHashCode()) as ClassStatus;
        }

        public static bool Has(Character character, string name)
        {
            return Find(character, name) != null;
        }

        internal static bool IsPending(Character character, string name)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].Character == character && pending[i].Name == name)
                {
                    return true;
                }
            }

            return false;
        }

        internal static void ForgetPending(Character character, string name)
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].Character == character && pending[i].Name == name)
                {
                    pending.RemoveAt(i);
                }
            }
        }

        public static void Clear(Character character, string name)
        {
            if (character == null || character.GetSEMan() == null)
            {
                return;
            }

            character.GetSEMan().RemoveStatusEffect(name.GetStableHashCode(), true);
        }

        /// <summary>
        /// Removes every class status on this character. Downed stays, and vanilla effects such as Rested stay.
        /// </summary>
        /// <param name="character">The character who changed class.</param>
        public static void ClearClass(Character character)
        {
            if (character == null)
            {
                return;
            }

            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].Character == character)
                {
                    pending.RemoveAt(i);
                }
            }

            SEMan seman = character.GetSEMan();
            if (seman == null)
            {
                return;
            }

            List<StatusEffect> current = seman.GetStatusEffects();
            if (current == null)
            {
                return;
            }

            List<int> drop = new List<int>();
            for (int i = 0; i < current.Count; i++)
            {
                StatusEffect effect = current[i];
                if (!(effect is ClassStatus) || effect.name == "vc_down")
                {
                    continue;
                }

                drop.Add(effect.name.GetStableHashCode());
            }

            for (int i = 0; i < drop.Count; i++)
            {
                seman.RemoveStatusEffect(drop[i], true);
            }
        }

        private static string Display(string name)
        {
            switch (name)
            {
                case "vc_slow": return "Slowed";
                case "vc_haste": return "Haste";
                case "vc_hot": return "Regrowth";
                case "vc_shield": return "Ward";
                case "vc_bond": return "Elemental Bond";
                case "vc_song": return "Song";
                case "vc_shape": return "Shape";
                case "vc_mark": return "Marked";
                case "vc_dot": return "Blight";
                case "vc_swarm": return "Stinging Swarm";
                case "vc_buff": return "Buff";
                case "vc_sleep": return "Sleep";
                case "vc_stealth": return "Hidden";
                case "vc_feign": return "Feign";
                case "vc_forget": return "Lost";
                case "vc_challenge": return "Challenge";
                case "vc_orb": return "Orb of Mastery";
                case "vc_elite": return "Elite";
                case "vc_fusion": return "Pack Fusion";
                case "vc_fusion_weak": return "Weakened Pack";
                case "vc_cast": return "Casting";
                case "vc_down": return "Downed";
                case "vc_nock": return "Next shot";
                default: return "Class effect";
            }
        }
    }
}
