using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Passives that read a stat the damage hook does not. Regen, fall, noise, and skill loss stay off the HUD.
    /// </summary>
    public static class PassiveHooks
    {
        internal static void CollectDownedTimer(long id, Dictionary<string, float> timers)
        {
            float value;
            if (tauntAt.TryGetValue(id, out value))
            {
                timers["@taunt"] = value;
            }
        }

        internal static void WriteDownedTimer(long id, float value)
        {
            tauntAt[id] = value;
        }

        private static readonly Dictionary<long, bool> ambushArmed = new Dictionary<long, bool>();
        private static readonly Dictionary<long, FocusNote> focus = new Dictionary<long, FocusNote>();
        private static readonly Dictionary<long, float> tauntAt = new Dictionary<long, float>();

        private struct FocusNote
        {
            public int Victim;
            public float Time;
        }

        /// <summary>
        /// Arms ambush for anyone who is standing in the open. The server calls this every frame.
        /// </summary>
        public static void RearmAll()
        {
            if (GameRefs.Players == null)
            {
                return;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                RearmAmbush(GameRefs.Players[i]);
            }
        }

        /// <summary>
        /// Arms the opening strike once the player is neither crouched nor cloaked.
        /// </summary>
        /// <param name="player">The player whose sneak state just changed.</param>
        public static void RearmAmbush(Player player)
        {
            if (player == null || SkillMath.Stat(player, "ambush") <= 0f)
            {
                return;
            }

            if (player.IsCrouching() || Statuses.Has(player, "vc_stealth"))
            {
                return;
            }

            ambushArmed[player.GetPlayerID()] = true;
        }

        /// <summary>
        /// Spends one armed ambush on a hit made while crouched or cloaked, and drops the cloak.
        /// </summary>
        /// <param name="player">The player landing the hit.</param>
        /// <returns>True when this hit is the opening ambush.</returns>
        public static bool ConsumeAmbush(Player player)
        {
            if (player == null || SkillMath.Stat(player, "ambush") <= 0f)
            {
                return false;
            }

            if (!player.IsCrouching() && !Statuses.Has(player, "vc_stealth"))
            {
                return false;
            }

            bool armed;
            if (!ambushArmed.TryGetValue(player.GetPlayerID(), out armed) || !armed)
            {
                return false;
            }

            ambushArmed[player.GetPlayerID()] = false;
            Statuses.Clear(player, "vc_stealth");
            return true;
        }

        /// <summary>
        /// Remembers the creature this player just struck, for the warder's matching hit.
        /// </summary>
        /// <param name="player">The player who landed the hit.</param>
        /// <param name="victim">The creature that was hit.</param>
        public static void NoteFocus(Player player, Character victim)
        {
            if (player == null || victim == null || SkillMath.Stat(player, "focus") <= 0f)
            {
                return;
            }

            focus[player.GetPlayerID()] = new FocusNote
            {
                Victim = victim.GetInstanceID(),
                Time = Time.time
            };
        }

        /// <summary>
        /// True when the warder is hitting the creature its owner struck in the last few seconds.
        /// </summary>
        /// <param name="player">The warder's owner.</param>
        /// <param name="victim">The creature the warder is hitting.</param>
        /// <returns>True when the owner's recent hit matches this creature.</returns>
        public static bool RecentFocus(Player player, Character victim)
        {
            if (player == null || victim == null)
            {
                return false;
            }

            FocusNote note;
            if (!focus.TryGetValue(player.GetPlayerID(), out note))
            {
                return false;
            }

            return note.Victim == victim.GetInstanceID() && Time.time - note.Time < 5f;
        }

        /// <summary>
        /// True when Spirit Bond may taunt again. The flash does not repeat every second.
        /// </summary>
        /// <param name="player">The beastlord who is low on health.</param>
        /// <returns>True when eight seconds have passed since the last taunt.</returns>
        public static bool TauntDue(Player player)
        {
            if (player == null)
            {
                return false;
            }

            float at;
            if (!tauntAt.TryGetValue(player.GetPlayerID(), out at))
            {
                return true;
            }

            return Time.time >= at;
        }

        /// <summary>
        /// Holds the next Spirit Bond taunt for eight seconds.
        /// </summary>
        /// <param name="player">The beastlord who just taunted.</param>
        public static void MarkTaunt(Player player)
        {
            if (player == null)
            {
                return;
            }

            tauntAt[player.GetPlayerID()] = Time.time + 8f;
        }

        /// <summary>
        /// Posts the warrior's war cry on nearby allies, including the warrior, for a short time.
        /// </summary>
        /// <param name="player">The warrior who just blocked.</param>
        public static void Warcry(Player player)
        {
            float power = SkillMath.Stat(player, "warcry");
            if (player == null || power <= 0f || GameRefs.Players == null)
            {
                return;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player ally = GameRefs.Players[i];
                if (ally == null || ally.IsDead() || GameRefs.IsDummy(ally))
                {
                    continue;
                }

                if (Vector3.Distance(ally.transform.position, player.transform.position) > 12f)
                {
                    continue;
                }

                Statuses.FromSkill(ally, "vc_warcry", "damage", 8f, power, SkillMath.Best(player, "warcry"), true);
            }
        }

        /// <summary>
        /// The player who owns this status manager. The character field on it is private.
        /// </summary>
        /// <param name="seman">The status manager the game is modifying.</param>
        /// <returns>The matching player, or null.</returns>
        public static Player PlayerOf(SEMan seman)
        {
            if (seman == null || GameRefs.Players == null)
            {
                return null;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player != null && player.GetSEMan() == seman)
                {
                    return player;
                }
            }

            return null;
        }

        private static bool Cold(SEMan seman)
        {
            if (seman == null)
            {
                return false;
            }

            if (SEMan.s_statusEffectCold != 0 && seman.HaveStatusEffect(SEMan.s_statusEffectCold))
            {
                return true;
            }

            if (SEMan.s_statusEffectFreezing != 0 && seman.HaveStatusEffect(SEMan.s_statusEffectFreezing))
            {
                return true;
            }

            return SEMan.s_statusEffectFrost != 0 && seman.HaveStatusEffect(SEMan.s_statusEffectFrost);
        }

        [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyStaminaRegen))]
        public static class StaminaRegenPatch
        {
            public static void Postfix(SEMan __instance, ref float staminaMultiplier)
            {
                Player player = PlayerOf(__instance);
                if (player == null)
                {
                    return;
                }

                staminaMultiplier *= 1f + Mathf.Max(SkillMath.Aura(player, "staminaRegen"), SkillMath.Stat(player, "mnkCadence"));
                if (Cold(__instance))
                {
                    staminaMultiplier *= 1f + SkillMath.Stat(player, "coldSta");
                }
            }
        }

        [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyEitrRegen))]
        public static class EitrRegenPatch
        {
            public static void Postfix(SEMan __instance, ref float eitrMultiplier)
            {
                Player player = PlayerOf(__instance);
                if (player == null)
                {
                    return;
                }

                eitrMultiplier *= 1f + SkillMath.Stat(player, "eitrRegen") + SkillMath.Aura(player, "eitrRegenAura") + SkillMath.OtherAura(player, "eitrAura");
                if (Cold(__instance))
                {
                    eitrMultiplier *= 1f + SkillMath.Stat(player, "coldEitr");
                }
            }
        }

        /// <summary>
        /// Scales a player's eitr regeneration by class and concentration.
        /// Wizards, Magicians, Clerics, Druids, Shamans, and Enchanters regenerate a quarter as much on their own.
        /// The share of regeneration kept is 1 minus the concentration meter divided by 100, so 0 concentration keeps all of it,
        /// 50 keeps half, 90 keeps a tenth, and 100 keeps none.
        /// The game adds the status-effect multiplier, which the class eitr regeneration bonuses already scale, to the equipment modifier
        /// before it adds the regenerated eitr, so the finished gain of one stats update is scaled here instead of the multiplier alone.
        /// That covers the base regeneration, status effects, equipment, and the class bonuses together.
        /// </summary>
        [HarmonyPatch(typeof(Player), "UpdateStats", new System.Type[] { typeof(float) })]
        public static class ConcentrationEitrRegenPatch
        {
            /// <summary>
            /// Remembers the player's eitr before the stats update regenerates it.
            /// </summary>
            /// <param name="__instance">The player whose stats are updating.</param>
            /// <param name="__state">The eitr before the update.</param>
            public static void Prefix(Player __instance, out float __state)
            {
                __state = __instance != null ? __instance.GetEitr() : 0f;
            }

            /// <summary>
            /// Takes back the share of the eitr regenerated by this update that the class and concentration remove.
            /// </summary>
            /// <param name="__instance">The player whose stats were updated.</param>
            /// <param name="__state">The eitr before the update.</param>
            public static void Postfix(Player __instance, float __state)
            {
                if (__instance == null)
                {
                    return;
                }

                float gained = __instance.GetEitr() - __state;
                if (gained <= 0f)
                {
                    return;
                }

                float keep = Mathf.Clamp01(1f - (Concentration.Meter(__instance) / Concentration.MeterMax));
                keep *= NaturalEitrShare(__instance);
                if (keep >= 1f)
                {
                    return;
                }

                // AddEitr with a negative amount lowers eitr without restarting the regeneration delay, unlike UseEitr.
                __instance.AddEitr(-gained * (1f - keep));
            }
        }

        // The six full eitr casters keep a quarter of their natural regeneration. Meditate adds eitr outside the stats update.
        private static float NaturalEitrShare(Player player)
        {
            switch (ClassSave.GetClassId(player))
            {
                case "wizard":
                case "magician":
                case "cleric":
                case "druid":
                case "shaman":
                case "enchanter":
                    return 0.25f;
                default:
                    return 1f;
            }
        }

        [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyFallDamage))]
        public static class FallPatch
        {
            public static void Postfix(SEMan __instance, ref float damage)
            {
                Player player = PlayerOf(__instance);
                if (player == null)
                {
                    return;
                }

                if (SkillMath.HasSafeFall(player))
                {
                    damage = Mathf.Max(0f, damage - SafeFallSkill.FlatReduction(player));
                }
                damage *= 1f - Mathf.Clamp(BardKit.Amount(player, BardKit.Glide), 0f, BardKit.MaxGlide);
                float fall = SkillMath.Aura(player, "fall");
                if (fall > 0f)
                {
                    damage *= 1f - Mathf.Clamp(fall, 0f, 0.75f);
                }
            }
        }

        [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyStagger))]
        public static class StaggerPatch
        {
            public static void Postfix(SEMan __instance, ref float use)
            {
                Player player = PlayerOf(__instance);
                if (player == null)
                {
                    return;
                }

                float stagger = SkillMath.Stat(player, "stagger");
                if (stagger > 0f)
                {
                    use *= 1f - Mathf.Clamp(stagger, 0f, 0.75f);
                }
            }
        }

        [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyNoise))]
        public static class NoisePatch
        {
            public static void Postfix(SEMan __instance, ref float noise)
            {
                Player player = PlayerOf(__instance);
                if (player == null)
                {
                    return;
                }

                float sneak = SkillMath.Stat(player, "sneak");
                if (sneak > 0f)
                {
                    noise *= 1f - Mathf.Clamp(sneak, 0f, 0.75f);
                }
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.GetStealthFactor))]
        public static class StealthFactorPatch
        {
            public static void Postfix(Player __instance, ref float __result)
            {
                Player player = __instance;
                if (player == null)
                {
                    return;
                }

                if (Statuses.Has(player, "vc_stealth"))
                {
                    __result = 0.02f;
                    return;
                }

                float sneak = SkillMath.Stat(player, "sneak");
                if (sneak > 0f)
                {
                    __result *= 1f - Mathf.Clamp(sneak, 0f, 0.75f);
                }
            }
        }

        [HarmonyPatch(typeof(Skills), nameof(Skills.LowerAllSkills))]
        public static class SkillKeepPatch
        {
            public static void Prefix(Skills __instance, ref float factor)
            {
                Player player = __instance != null ? __instance.GetComponent<Player>() : null;
                if (player == null)
                {
                    return;
                }

                float keep = SkillMath.Aura(player, "skillKeep");
                if (keep > 0f)
                {
                    factor *= 1f - Mathf.Clamp(keep, 0f, 0.75f);
                }
            }
        }

        /// <summary>
        /// Shows the class sneak passive on the vanilla skills page Sneak row.
        /// The vanilla Sneak level stays as trained. This only adds the class percent.
        /// </summary>
        [HarmonyPatch(typeof(SkillsDialog), nameof(SkillsDialog.Setup))]
        public static class SneakPagePatch
        {
            /// <summary>
            /// Appends the class notice and sneak-speed percents to the Sneak row.
            /// </summary>
            /// <param name="__instance">The skills dialog that just rebuilt its rows.</param>
            /// <param name="player">The player whose skills are on screen.</param>
            public static void Postfix(SkillsDialog __instance, Player player)
            {
                List<GameObject> rows = __instance == null ? null : Traverse.Create(__instance).Field("m_elements").GetValue<List<GameObject>>();
                if (__instance == null || player == null || rows == null)
                {
                    return;
                }

                float sneak = SkillMath.Stat(player, "sneak");
                if (sneak <= 0f)
                {
                    return;
                }

                Skills skills = player.GetSkills();
                if (skills == null)
                {
                    return;
                }

                List<Skills.Skill> list = skills.GetSkillList();
                int count = list.Count < rows.Count ? list.Count : rows.Count;
                for (int i = 0; i < count; i++)
                {
                    Skills.Skill skill = list[i];
                    if (skill == null || skill.m_info == null || skill.m_info.m_skill != Skills.SkillType.Sneak)
                    {
                        continue;
                    }

                    GameObject row = rows[i];
                    if (row == null)
                    {
                        return;
                    }

                    string line = Note(sneak, SkillMath.Stat(player, "speed"));
                    MarkName(row, sneak);
                    MarkTip(row, line);
                    return;
                }
            }

            private static void MarkName(GameObject row, float sneak)
            {
                Transform name = Utils.FindChild(row.transform, "name", Utils.IterativeSearchType.DepthFirst);
                if (name == null)
                {
                    return;
                }

                TMP_Text text = name.GetComponent<TMP_Text>();
                if (text == null || text.text.IndexOf('%') >= 0)
                {
                    return;
                }

                float notice = Mathf.Clamp(sneak, 0f, 0.75f);
                text.text = text.text + "  " + Percent(notice);
            }

            private static void MarkTip(GameObject row, string line)
            {
                UITooltip tip = row.GetComponentInChildren<UITooltip>();
                if (tip == null || string.IsNullOrEmpty(line) || (tip.m_text != null && tip.m_text.IndexOf("harder to notice") >= 0))
                {
                    return;
                }

                if (string.IsNullOrEmpty(tip.m_text))
                {
                    tip.m_text = line;
                    return;
                }

                tip.m_text = tip.m_text + "\n" + line;
            }

            private static string Note(float sneak, float speed)
            {
                float notice = Mathf.Clamp(sneak, 0f, 0.75f);
                float faster = sneak + speed;
                return Percent(notice) + " harder to notice. " + Percent(faster) + " faster while sneaking.";
            }

            private static string Percent(float fraction)
            {
                return Mathf.RoundToInt(fraction * 100f).ToString() + "%";
            }
        }
    }
}
