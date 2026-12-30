using System.Globalization;
using BepInEx.Logging;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    internal static partial class MonkFists
    {
        internal const string FlurryStatus = "vc_mnk_flurry";
        internal const float RapidSpeed = 3f;

        private static readonly int PunchOne = Animator.StringToHash("Base Layer.Unarmed punch 1");
        private static readonly int PunchTwo = Animator.StringToHash("Base Layer.Unarmed punch 2");
        private static readonly int Kick = Animator.StringToHash("Base Layer.Unarmed kick");
        private static readonly int Tiger = Animator.StringToHash("Base Layer.dual knives slash 1");
        private static readonly int Dragon = Animator.StringToHash("Base Layer.swing_sword 2");

        /// <summary>The higher of the Monk's Flurry and Celestial Fists bonuses. They never add together.</summary>
        internal static float FastBonus(Player player)
        {
            if (player == null || ClassSave.GetClassId(player) != "monk")
            {
                return 0f;
            }
            float best = PowerOf(Statuses.Find(player, FlurryStatus));
            best = Mathf.Max(best, PowerOf(Statuses.Find(player, CelestialStatus)));
            best = Mathf.Max(best, PowerOf(Statuses.Find(player, "vc_buff")));
            return best;
        }

        private static float PowerOf(ClassStatus status)
        {
            return status != null && status.Token == "haste" ? Mathf.Max(0f, status.Power) : 0f;
        }

        // Rapid Punch's custom swing already triples the clip speed. The returned factor goes on top of that.
        // Add the fast-fist bonus once instead of multiplying two large speeds.
        internal static float EffectiveSpeed(float normalMultiplier, bool rapid)
        {
            return rapid ? (RapidSpeed + Mathf.Max(0f, normalMultiplier - 1f)) / RapidSpeed : normalMultiplier;
        }

        internal static bool IsMonkAnimation(int state)
        {
            return state == PunchOne || state == PunchTwo || state == Kick || state == Tiger
                || (state == Dragon && PaladinSwing.LastMonkState == Dragon);
        }

        internal static int RapidCount(float fists)
        {
            float f = Mathf.Clamp(fists, 0f, 100f);
            return 3 + Mathf.FloorToInt((4f * f / 100f) + 0.5f);
        }

        // Three punches match the old two-punch total. Each additional punch adds half of one old punch.
        internal static float RapidDamageFactor(int count)
        {
            return (2f + (0.5f * (count - 3))) / count;
        }

        internal static void LogStart(Player player, string skill, float bonus)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }
            SkillAudit.Flurry(string.Format(CultureInfo.InvariantCulture,
                "VC {0} started: applied attack speed multiplier {1:0.0000}x (+{2:0.###}%).",
                skill, 1f + bonus, bonus * 100f));
        }
    }
}
