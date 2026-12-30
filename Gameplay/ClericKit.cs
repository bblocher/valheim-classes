using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cleric heals. Congregation makes them stronger and washes a share onto everyone beside the friend they landed on.
    /// Divine Intervention already leaves the cleric at 1 health once each rest. This adds the group heal that follows.
    /// </summary>
    public static class ClericKit
    {
        private const float LookReach = 16f;
        private const float WashRadius = 8f;
        private const float SaveRadius = 12f;
        private const float SaveSeconds = 8f;
        private const float WashCap = 0.85f;
        private const string BarrierName = "Barrier";
        private static float wardWait;

        /// <summary>
        /// Heals the friend under the crosshair, or the cleric, then washes a share onto everyone beside them.
        /// </summary>
        /// <param name="player">The cleric casting. Null fails the cast.</param>
        /// <param name="skill">The Mend or Benediction row. Null fails the cast.</param>
        /// <returns>True when the heal landed.</returns>
        [ClassCast("cleheal")]
        public static bool Mend(Player player, SkillDef skill)
        {
            if (!Ready(player, skill))
            {
                return false;
            }

            Player target = Friend(player);
            float amount = Amount(player, skill.A);
            target.Heal(amount, true);
            DivinitySkill.NoteHeal(player, amount);
            if (skill.Button == "greaterheal")
            {
                EffectVisuals.Flash(target.transform.position, "heal", 4.5f);
                EffectVisuals.Flash(target.transform.position, "gold", 3.5f);
                HolyPaladinEffects.Cleanse(target, 4f);
            }
            else
            {
                EffectVisuals.Flash(target.transform.position, "heal", 3f);
            }

            Wash(player, target, amount * Share(player));
            return true;
        }

        /// <summary>
        /// Fully restores health on the friend you are looking at, or on you, and washes a share over allies beside them.
        /// </summary>
        [ClassCast("clefullheal")]
        public static bool CompleteHeal(Player player, SkillDef skill)
        {
            if (!Ready(player, skill))
            {
                return false;
            }

            Player target = Friend(player);
            float maxHp = target.GetMaxHealth();
            float missing = Mathf.Max(0f, maxHp - target.GetHealth());
            float healAmount = missing > 0.5f ? missing : maxHp;
            target.Heal(healAmount, true);
            DivinitySkill.NoteHeal(player, healAmount);
            EffectVisuals.Flash(target.transform.position, "gold", 6.5f);
            EffectVisuals.Flash(target.transform.position, "heal", 5.5f);
            HolyPaladinEffects.ChannelDivinity(target);
            Wash(player, target, maxHp * Share(player) * DivinitySkill.ClericFactor(player));
            return true;
        }

        /// <summary>
        /// Puts a heal over time on the friend under the crosshair, or on the cleric, and a smaller one on everyone beside them.
        /// </summary>
        /// <param name="player">The cleric casting. Null fails the cast.</param>
        /// <param name="skill">The Renewal row. Null fails the cast.</param>
        /// <returns>True when the heal over time landed.</returns>
        [ClassCast("clehot")]
        public static bool Renew(Player player, SkillDef skill)
        {
            if (!Ready(player, skill))
            {
                return false;
            }

            Player target = Friend(player);
            float seconds = skill.B > 0f ? skill.B : 12f;
            float amount = Amount(player, skill.A);
            ApplyHot(target, skill, amount, seconds);
            DivinitySkill.NoteHeal(player, amount);
            EffectVisuals.Flash(target.transform.position, "heal", 3f);
            float share = amount * Share(player);
            EachNear(target.transform.position, WashRadius, target, delegate (Player ally)
            {
                ApplyHot(ally, skill, share, seconds);
                EffectVisuals.Flash(ally.transform.position, "heal", 2.5f);
            });
            return true;
        }

        /// <summary>
        /// Remembers which cleric cast Barrier, so Solace can ignore every other shield.
        /// </summary>
        /// <param name="player">The caster. Null, or anyone who is not a cleric, does nothing.</param>
        /// <param name="skill">The shield row that just landed.</param>
        public static void MarkBarrier(Player player, SkillDef skill)
        {
            if (player == null || skill == null || skill.ClassId != "cleric" || skill.Button != "barrier")
            {
                return;
            }

            if (ClassSave.GetClassId(player) != "cleric")
            {
                return;
            }

            Character looked = SkillCast.LookedCharacter(player, LookReach);
            Player ally = looked as Player;
            Character who = ally != null && ally != player && !ally.IsDead() ? ally : player;
            ClassStatus shield = Statuses.Find(who, "vc_shield");
            if (shield == null || shield.FaithGlow || shield.m_name != BarrierName)
            {
                return;
            }

            shield.CasterId = player.GetPlayerID();
        }

        /// <summary>
        /// Once a second, restores a little health to anyone holding a cleric Barrier while Solace is learned.
        /// </summary>
        public static void TickWard()
        {
            wardWait += Time.deltaTime;
            if (wardWait < 1f)
            {
                return;
            }

            wardWait = 0f;
            if (GameRefs.Players == null)
            {
                return;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                MendShield(GameRefs.Players[i]);
            }
        }

        /// <summary>
        /// Starts the group heal after a killing blow leaves the cleric at 1 health.
        /// </summary>
        /// <param name="player">The cleric who was just saved. Null does nothing.</param>
        public static void WashSave(Player player)
        {
            if (player == null || ClassSave.GetClassId(player) != "cleric")
            {
                return;
            }

            float max = player.GetMaxHealth();
            if (max <= 1f)
            {
                return;
            }

            SkillDef skill = SkillMath.Best(player, "intervention");
            float divinity = DivinitySkill.ClericFactor(player);
            float hot = max * 0.14f * divinity;
            float instant = max * 0.11f * divinity;
            DivinitySkill.NoteClericCast(player);
            EffectVisuals.Flash(player.transform.position, "heal", 4f);
            EachNear(player.transform.position, SaveRadius, player, delegate (Player ally)
            {
                ally.Heal(instant, true);
                ApplyHot(ally, skill, hot, SaveSeconds);
                EffectVisuals.Flash(ally.transform.position, "heal", 3f);
            });
            EffectVisuals.Say(player, "A heal washes over the group.");
        }

        // SkillCast.HealAmount already multiplies by healPower. These casts use cleMend and cleWash instead.
        private static float Amount(Player player, float baseAmount)
        {
            float mend = 1f + Mathf.Max(0f, SkillMath.Stat(player, "cleMend"));
            return baseAmount * SkillMath.Power(player) * SkillMath.Growth(player) * mend * DivinitySkill.ClericFactor(player);
        }

        internal static float HealPreview(Player player, float baseAmount)
        {
            return player == null ? baseAmount : Amount(player, baseAmount);
        }

        internal static float WashShare(Player player)
        {
            return player == null ? 0f : Share(player);
        }

        private static float Share(Player player)
        {
            return Mathf.Clamp(SkillMath.Stat(player, "cleWash"), 0f, WashCap);
        }

        private static bool Ready(Player player, SkillDef skill)
        {
            if (player == null || skill == null || player.IsDead() || ClassSave.GetClassId(player) != "cleric")
            {
                if (player != null)
                {
                    EffectVisuals.Say(player, "The heal does not land.");
                }

                return false;
            }

            return true;
        }

        private static Player Friend(Player player)
        {
            Character looked = SkillCast.LookedCharacter(player, LookReach);
            Player ally = looked as Player;
            if (ally != null && ally != player && !ally.IsDead() && !Rescue.IsDowned(ally) && !GameRefs.IsDummy(ally))
            {
                return ally;
            }

            return player;
        }

        private static void Wash(Player caster, Player target, float amount)
        {
            if (amount <= 0.5f)
            {
                return;
            }

            EachNear(target.transform.position, WashRadius, target, delegate (Player ally)
            {
                ally.Heal(amount, true);
                DivinitySkill.NoteHeal(caster, amount);
                EffectVisuals.Flash(ally.transform.position, "heal", 2.5f);
            });
        }

        private static void ApplyHot(Player who, SkillDef skill, float total, float seconds)
        {
            if (who == null || total <= 0.5f)
            {
                return;
            }

            float per = total / Mathf.Max(1f, seconds);
            Statuses.FromSkill(who, "vc_hot", "heal", seconds, total, skill, true, delegate (ClassStatus status)
            {
                if (per > status.HotPerSecond)
                {
                    status.HotPerSecond = per;
                }
            });
        }

        private static void EachNear(Vector3 pos, float radius, Player except, System.Action<Player> action)
        {
            List<Player> seen = new List<Player>();
            if (GameRefs.Players != null)
            {
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Consider(seen, GameRefs.Players[i], pos, radius, except, action);
                }
            }

            PracticeAlly[] marks = Object.FindObjectsOfType<PracticeAlly>();
            for (int i = 0; i < marks.Length; i++)
            {
                if (marks[i] == null)
                {
                    continue;
                }

                Consider(seen, marks[i].GetComponent<Player>(), pos, radius, except, action);
            }
        }

        private static void MendShield(Player holder)
        {
            if (holder == null || holder.IsDead() || Rescue.IsDowned(holder))
            {
                return;
            }

            ClassStatus shield = Statuses.Find(holder, "vc_shield");
            if (shield == null || shield.FaithGlow || shield.m_name != BarrierName || shield.CasterId == 0L)
            {
                return;
            }

            Player caster = PlayerById(shield.CasterId);
            if (caster == null || ClassSave.GetClassId(caster) != "cleric")
            {
                return;
            }

            float rate = SkillMath.Stat(caster, "cleWard");
            if (rate <= 0f)
            {
                return;
            }

            holder.Heal(rate, false);
            DivinitySkill.NoteHeal(caster, rate);
        }

        private static Player PlayerById(long id)
        {
            if (id == 0L || GameRefs.Players == null)
            {
                return null;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player != null && player.GetPlayerID() == id)
                {
                    return player;
                }
            }

            return null;
        }

        private static void Consider(List<Player> seen, Player ally, Vector3 pos, float radius, Player except, System.Action<Player> action)
        {
            if (ally == null || seen.Contains(ally))
            {
                return;
            }

            seen.Add(ally);
            if (ally == except || ally.IsDead() || Rescue.IsDowned(ally) || GameRefs.IsDummy(ally))
            {
                return;
            }

            if (Vector3.Distance(pos, ally.transform.position) > radius)
            {
                return;
            }

            action(ally);
        }
    }

    /// <summary>
    /// Adds the group heal Rescue does not start. Rescue.TryCheat already leaves the cleric at 1 health and heals them once each rest.
    /// </summary>
    [HarmonyPatch(typeof(Rescue), "TryCheat")]
    public static class ClericSavePatch
    {
        /// <summary>
        /// Starts the group heal when Divine Intervention holds a killing blow on a cleric.
        /// </summary>
        /// <param name="player">The player Rescue just checked. Null does nothing.</param>
        /// <param name="__result">True when this blow was the saved one.</param>
        public static void Postfix(Player player, bool __result)
        {
            if (!__result || player == null || ClassSave.GetClassId(player) != "cleric")
            {
                return;
            }

            ClericKit.WashSave(player);
        }
    }

    /// <summary>
    /// Stamps a cleric Barrier after the shared shield cast. A paladin shield is left unmarked.
    /// </summary>
    [HarmonyPatch(typeof(SkillCast), "Shield")]
    public static class ClericBarrierPatch
    {
        /// <summary>
        /// Records the cleric on the shield they just applied.
        /// </summary>
        /// <param name="player">The caster. Null does nothing.</param>
        /// <param name="skill">The shield skill that landed.</param>
        public static void Postfix(Player player, SkillDef skill)
        {
            if (player == null || ClassSave.GetClassId(player) != "cleric")
            {
                return;
            }

            ClericKit.MarkBarrier(player, skill);
        }
    }

    /// <summary>
    /// Runs the Barrier heal from the shared once-a-frame ticker without editing that ticker.
    /// </summary>
    [HarmonyPatch(typeof(WorldTicker), nameof(WorldTicker.Tick))]
    public static class ClericWardPatch
    {
        /// <summary>
        /// Ticks Solace after the shared upkeep pass.
        /// </summary>
        public static void Postfix()
        {
            Player local = Player.m_localPlayer;
            if (local != null && ClassSave.GetClassId(local) != "cleric" && (ZNet.instance == null || !ZNet.instance.IsServer()))
            {
                return;
            }

            ClericKit.TickWard();
        }
    }
}
