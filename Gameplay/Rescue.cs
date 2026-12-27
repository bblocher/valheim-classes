using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Holds a lethal hit when a cleric or paladin is close enough to raise, and the cleric's once-per-rest save.
    /// </summary>
    public static class Rescue
    {
        private static readonly Dictionary<long, float> downedUntil = new Dictionary<long, float>();
        private static long channelCaster;
        private static long channelTarget;
        private static string channelName = string.Empty;
        private static float channelStart;
        private static float channelEnd;
        private static float channelHeal;
        private static bool allowDeath;

        public static bool AllowDeath
        {
            get { return allowDeath; }
        }

        public static bool IsDowned(Player player)
        {
            if (player == null)
            {
                return false;
            }

            float until;
            return downedUntil.TryGetValue(player.GetPlayerID(), out until) && until > Time.time;
        }

        /// <summary>
        /// Returns true when this death should be skipped.
        /// </summary>
        public static bool TryIntercept(Player player)
        {
            if (player == null || allowDeath)
            {
                return false;
            }

            if (IsDowned(player))
            {
                return false;
            }

            if (TrySacrifice(player))
            {
                Concentration.FinishRitesBreak(player);
                return true;
            }

            if (TryCheat(player))
            {
                Concentration.FinishRitesBreak(player);
                return true;
            }

            if (!AllyCanRaise(player))
            {
                return false;
            }

            Concentration.FinishRitesBreak(player);
            player.SetHealth(Mathf.Max(1f, player.GetMaxHealth() * 0.15f));
            downedUntil[player.GetPlayerID()] = Time.time + 60f;
            ClassStatus status = Statuses.Apply(player, "vc_down", "slow", 60f, 1f);
            if (status != null)
            {
                status.SpeedMul = 0.05f;
            }

            EffectVisuals.Say(player, "Downed. An ally can raise you.");
            return true;
        }

        public static bool BeginRaise(Player caster, SkillDef skill)
        {
            Player target = NearestDowned(caster, 5f);
            if (target == null)
            {
                EffectVisuals.Say(caster, "No fallen ally here.");
                return false;
            }

            channelCaster = caster.GetPlayerID();
            channelTarget = target.GetPlayerID();
            channelName = skill != null && !string.IsNullOrEmpty(skill.Name) ? skill.Name : "Resurrection";
            channelStart = Time.time;
            channelEnd = channelStart + Mathf.Max(1f, skill.B);
            channelHeal = skill.A;
            EffectVisuals.Say(caster, "Raising " + target.GetPlayerName() + ".");
            return true;
        }

        /// <summary>
        /// The resurrection channel still running for this player, for the cast bar.
        /// </summary>
        /// <param name="player">The player who started the raise. Null is nobody.</param>
        /// <param name="name">The skill name printed on the bar.</param>
        /// <param name="fraction">How far the channel has come, from 0 at the start to 1 at the end.</param>
        /// <param name="left">Seconds still left.</param>
        /// <returns>False when that player is not raising anyone.</returns>
        public static bool Channel(Player player, out string name, out float fraction, out float left)
        {
            name = string.Empty;
            fraction = 0f;
            left = 0f;
            if (player == null || channelEnd <= Time.time || player.GetPlayerID() != channelCaster)
            {
                return false;
            }

            float span = channelEnd - channelStart;
            left = Mathf.Max(0f, channelEnd - Time.time);
            fraction = span <= 0.05f ? 1f : Mathf.Clamp01(1f - (left / span));
            name = string.IsNullOrEmpty(channelName) ? "Resurrection" : channelName;
            return true;
        }

        public static void Tick()
        {
            if (channelEnd > 0f && Time.time >= channelEnd)
            {
                FinishChannel();
            }

            if (GameRefs.Players == null)
            {
                return;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player == null)
                {
                    continue;
                }

                float until;
                if (!downedUntil.TryGetValue(player.GetPlayerID(), out until))
                {
                    continue;
                }

                if (until > Time.time)
                {
                    if (player.GetHealth() < 1f)
                    {
                        player.SetHealth(1f);
                    }

                    continue;
                }

                downedUntil.Remove(player.GetPlayerID());
                Statuses.Clear(player, "vc_down");
                allowDeath = true;
                player.SetHealth(0f);
                allowDeath = false;
            }
        }

        public static void ClearCheat(Player player)
        {
            if (player == null || player.m_customData == null)
            {
                return;
            }

            player.m_customData.Remove("ValheimClasses.CheatDeath");
            SaveSync.Write(player, "ValheimClasses.CheatDeath", "0");
        }

        private static void FinishChannel()
        {
            channelEnd = 0f;
            channelCaster = 0L;
            Player target = Find(channelTarget);
            if (target == null)
            {
                return;
            }

            downedUntil.Remove(target.GetPlayerID());
            Statuses.Clear(target, "vc_down");
            float health = Mathf.Max(10f, target.GetMaxHealth() * channelHeal);
            target.Heal(health, true);
            EffectVisuals.Flash(target.transform.position, "gold", 6f);
            EffectVisuals.Say(target, "You are raised.");
        }


        private static bool TrySacrifice(Player player)
        {
            if (SkillMath.Stat(player, "sacrifice") <= 0f)
            {
                return false;
            }

            float leftover;
            if (!BloodTether.SacrificeLowest(player, out leftover))
            {
                return false;
            }

            float heal = Mathf.Min(leftover, player.GetMaxHealth() * 0.75f);
            player.SetHealth(Mathf.Max(1f, heal));
            EffectVisuals.Flash(player.transform.position, "blood", 5f);
            EffectVisuals.Say(player, "Sacrificial Rites.");
            return true;
        }

        private static bool TryCheat(Player player)
        {
            if (SkillMath.Stat(player, "cheatDeath") <= 0f)
            {
                return false;
            }

            if (SaveSync.Read(player, "ValheimClasses.CheatDeath") == "1")
            {
                return false;
            }

            SaveSync.Write(player, "ValheimClasses.CheatDeath", "1");
            player.SetHealth(1f);
            player.Heal(player.GetMaxHealth() * 0.35f, true);
            EffectVisuals.Say(player, "Divine Intervention.");
            EffectVisuals.Flash(player.transform.position, "gold", 7f);
            return true;
        }

        private static bool AllyCanRaise(Player fallen)
        {
            if (GameRefs.Players == null)
            {
                return false;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (other == null || other == fallen || other.IsDead())
                {
                    continue;
                }

                if (Vector3.Distance(other.transform.position, fallen.transform.position) > 40f)
                {
                    continue;
                }

                string classId = ClassSave.GetClassId(other);
                int level = Progress.GetLevel(other);
                if ((classId == "cleric" && level >= 60) || (classId == "paladin" && level >= 70))
                {
                    return true;
                }
            }

            return false;
        }

        private static Player NearestDowned(Player caster, float range)
        {
            Player best = null;
            float bestDist = range;
            if (GameRefs.Players == null)
            {
                return null;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (other == null || !IsDowned(other))
                {
                    continue;
                }

                float dist = Vector3.Distance(caster.transform.position, other.transform.position);
                if (dist < bestDist)
                {
                    best = other;
                    bestDist = dist;
                }
            }

            return best;
        }

        private static Player Find(long id)
        {
            if (GameRefs.Players == null)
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
    }
}
