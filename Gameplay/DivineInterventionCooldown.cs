using System;
using System.Globalization;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Saved ten-minute cooldown for Divine Intervention, shown as a normal countdown
    /// in the vanilla status icon column. Nothing is shown while the passive is ready.
    /// </summary>
    internal static class DivineInterventionCooldown
    {
        internal const string Key = "ValheimClasses.CheatDeath";
        internal const string Status = "vc_divine_intervention_cooldown";
        internal const float Seconds = 600f;

        private static double Now()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        }

        private static void Save(Player player, double until)
        {
            SaveSync.Write(player, Key, "t:" + until.ToString("0.###", CultureInfo.InvariantCulture));
        }

        internal static void Begin(Player player)
        {
            Save(player, Now() + Seconds);
            if (player == Player.m_localPlayer)
            {
                Show(player, Seconds);
            }
        }

        internal static float Remaining(Player player)
        {
            string saved = SaveSync.Read(player, Key);
            if (string.IsNullOrEmpty(saved) || saved == "0")
            {
                return 0f;
            }

            double now = Now();
            if (saved == "1")
            {
                // Characters saved by the old once-per-rest version start a timed cooldown.
                if (player == Player.m_localPlayer)
                {
                    Save(player, now + Seconds);
                }

                return Seconds;
            }

            double until;
            if (!saved.StartsWith("t:", StringComparison.Ordinal)
                || !double.TryParse(saved.Substring(2), NumberStyles.Float, CultureInfo.InvariantCulture, out until)
                || double.IsNaN(until) || double.IsInfinity(until))
            {
                return 0f;
            }

            double left = until - now;
            if (left <= 0.0)
            {
                return 0f;
            }

            if (left > Seconds)
            {
                // The system clock moved backwards; never extend the cooldown beyond ten minutes.
                if (player == Player.m_localPlayer)
                {
                    Save(player, now + Seconds);
                }

                return Seconds;
            }

            return (float)left;
        }

        internal static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null)
            {
                return;
            }

            float left = Remaining(player);
            if (left <= 0f)
            {
                string saved = SaveSync.Read(player, Key);
                if (!string.IsNullOrEmpty(saved) && saved != "0")
                {
                    SaveSync.Write(player, Key, "0");
                }

                Remove(player);
                return;
            }

            if (player.IsDead() || SkillMath.Stat(player, "cheatDeath") <= 0f)
            {
                Remove(player);
                return;
            }

            ClassStatus status = Statuses.Find(player, Status);
            if (status == null)
            {
                Show(player, left);
            }
            else if (Mathf.Abs(status.GetRemaningTime() - left) > 1f)
            {
                // Keep the displayed countdown aligned after pausing or a long frame.
                status.ResetTime();
                status.m_ttl = left;
            }
        }

        private static void Show(Player player, float seconds)
        {
            SkillDef row = null;
            foreach (SkillDef skill in SkillCatalog.All)
            {
                if (skill.ClassId == "cleric" && skill.Button == "intervention")
                {
                    row = skill;
                    break;
                }
            }

            // Power 0 keeps this indicator from adding a visual glow to the character.
            Statuses.FromSkill(player, Status, "gold", seconds, 0f, row, true, delegate (ClassStatus st)
            {
                st.m_name = "Divine Intervention";
                st.ShowTimer = true;
            });
        }

        private static void Remove(Player player)
        {
            Statuses.ForgetPending(player, Status);
            if (Statuses.Has(player, Status))
            {
                Statuses.Clear(player, Status);
            }
        }
    }
}
