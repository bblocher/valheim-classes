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
        /// True when this player is in wolf form or wearing the avatar, which includes the wolf.
        /// </summary>
        /// <param name="player">The player whose form is checked.</param>
        /// <returns>True for wolf and avatar. Bear and lox do not count.</returns>
        public static bool InWolf(Player player)
        {
            ClassStatus shape = Statuses.Find(player, "vc_shape");
            return shape != null && (shape.DotElement == "wolf" || shape.DotElement == "avatar");
        }

        /// <summary>
        /// True when this player is in a wolf form or a wolf-form druid is close.
        /// </summary>
        /// <param name="player">The player who might receive the wolf's aura.</param>
        /// <returns>True when a wolf or avatar is within the stride radius, including this player.</returns>
        public static bool NearWolf(Player player)
        {
            if (player == null)
            {
                return false;
            }

            if (InWolf(player))
            {
                return true;
            }

            if (GameRefs.Players == null)
            {
                return false;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (other == null || other == player || GameRefs.IsDummy(other))
                {
                    continue;
                }

                if (Vector3.Distance(other.transform.position, player.transform.position) > 12f)
                {
                    continue;
                }

                if (InWolf(other))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Highest form stat on wolf-form druids near this player. The listener's own stat is optional.
        /// </summary>
        /// <param name="listener">The player receiving the aura.</param>
        /// <param name="key">Stat stored on the druid, such as formSpeed or formFrost.</param>
        /// <param name="includeSelf">False when the druid must not receive their own ally bonus.</param>
        /// <returns>The strongest matching stat, or 0 when no wolf is in range.</returns>
        public static float WolfAura(Player listener, string key, bool includeSelf)
        {
            float best = 0f;
            if (listener == null || GameRefs.Players == null)
            {
                return best;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (other == null || GameRefs.IsDummy(other) || !InWolf(other))
                {
                    continue;
                }

                if (!includeSelf && other == listener)
                {
                    continue;
                }

                if (Vector3.Distance(other.transform.position, listener.transform.position) > 12f)
                {
                    continue;
                }

                best = Mathf.Max(best, SkillMath.Stat(other, key));
            }

            return best;
        }

        private static float nextPetStride;

        /// <summary>
        /// Gives pets and tamed creatures near a wolf-form druid with Pack Stride that druid's speed bonus.
        /// The bonus is a short status that is refreshed while they stay near, and it ends soon after they leave.
        /// </summary>
        public static void PetStride()
        {
            if (Time.time < nextPetStride || GameRefs.Players == null)
            {
                return;
            }

            nextPetStride = Time.time + 0.5f;
            Character[] all = UnityEngine.Object.FindObjectsOfType<Character>();
            for (int i = 0; i < all.Length; i++)
            {
                Character creature = all[i];
                if (creature == null || creature is Player || creature.IsDead())
                {
                    continue;
                }

                if (creature.GetComponent<PetMark>() == null && !creature.IsTamed())
                {
                    continue;
                }

                float best = 0f;
                for (int j = 0; j < GameRefs.Players.Count; j++)
                {
                    Player druid = GameRefs.Players[j];
                    if (druid == null || GameRefs.IsDummy(druid) || !InWolf(druid))
                    {
                        continue;
                    }

                    if (Vector3.Distance(druid.transform.position, creature.transform.position) > 12f)
                    {
                        continue;
                    }

                    best = Mathf.Max(best, SkillMath.Stat(druid, "formSpeed"));
                }

                if (best > 0f)
                {
                    Statuses.Apply(creature, "vc_stride", "speed", 1.5f, best, null, "Pack Stride", false, delegate (ClassStatus status)
                    {
                        status.SpeedMul = 1f + best;
                    });
                }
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

                staminaMultiplier *= 1f + SkillMath.Aura(player, "staminaRegen");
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

                damage *= SkillMath.FallTaken(player);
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
                if (__instance == null || player == null || __instance.m_elements == null)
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
                int count = list.Count < __instance.m_elements.Count ? list.Count : __instance.m_elements.Count;
                for (int i = 0; i < count; i++)
                {
                    Skills.Skill skill = list[i];
                    if (skill == null || skill.m_info == null || skill.m_info.m_skill != Skills.SkillType.Sneak)
                    {
                        continue;
                    }

                    GameObject row = __instance.m_elements[i];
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
