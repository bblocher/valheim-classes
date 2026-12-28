using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vcskills console command for unlocking or resetting Ancient Book of Knowledge skills during testing.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class SkillsCommand
    {
        private static bool added;

        /// <summary>
        /// Registers vcskills once. Supports volume numbers 1-8, all, or reset.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vcskills",
                "Unlock class skills for testing. Usage: vcskills <1-8 | all | reset>",
                delegate (Terminal.ConsoleEventArgs args)
                {
                    Run(args);
                },
                true);
        }

        private static void Run(Terminal.ConsoleEventArgs args)
        {
            Player player = Player.m_localPlayer;
            if (player == null)
            {
                args.Context.AddString("No player.");
                return;
            }

            if (args.Length < 2)
            {
                args.Context.AddString("Usage: vcskills <1-8 | all | reset>");
                return;
            }

            string classId = ClassSave.GetClassId(player);
            if (string.IsNullOrEmpty(classId))
            {
                args.Context.AddString("Pick a class first (F8).");
                return;
            }

            GameClass gc = ClassCatalog.Find(classId);
            string className = gc != null ? gc.DisplayName : classId;
            string arg = args[1].Trim().ToLowerInvariant();
            int playerLevel = Progress.GetLevel(player);

            if (arg == "reset")
            {
                int cleared = LearnedSkills.Reset(player, classId);
                // Also hand back every spent Attribute and Secondary point and make the next refund on each tab free again.
                Progress.RefundAttributes(player);
                Progress.RefundSecondaries(player);
                Progress.ResetRefundCounts(player);
                FoodScale.Apply(player);
                if (ClassBook.Instance != null)
                {
                    ClassBook.Instance.ClearStagedPoints();
                }

                string message = "Cleared " + cleared.ToString(CultureInfo.InvariantCulture) + " learned skill(s) for " + className
                    + ". Reset Attributes and Secondary Skills, and reset both refund counts so the next refund is free.";
                args.Context.AddString(message);
                player.Message(MessageHud.MessageType.TopLeft, "Reset learned skills, Attributes, and Secondary Skills for " + className + ".");
                return;
            }

            if (arg == "all")
            {
                List<SkillDef> newlyLearned;
                List<SkillDef> all = LearnedSkills.UnlockAllForTesting(player, classId, out newlyLearned);
                int needHigher = 0;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].Level > playerLevel)
                    {
                        needHigher++;
                    }
                }

                string suffix = needHigher > 0
                    ? " (" + needHigher.ToString(CultureInfo.InvariantCulture) + " still require a higher level than " + playerLevel.ToString(CultureInfo.InvariantCulture) + " to use)"
                    : string.Empty;
                args.Context.AddString(
                    "Unlocked all Volumes I-VIII for " + className + ": "
                    + all.Count.ToString(CultureInfo.InvariantCulture) + " total skills ("
                    + newlyLearned.Count.ToString(CultureInfo.InvariantCulture) + " newly learned)" + suffix + ".");
                player.Message(MessageHud.MessageType.TopLeft, "Unlocked all skills for " + className + ".");
                return;
            }

            int volume;
            if (!int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out volume) || volume < 1 || volume > 8)
            {
                args.Context.AddString("Usage: vcskills <1-8 | all | reset>");
                return;
            }

            List<SkillDef> learnedNow;
            List<SkillDef> volumeSkills = LearnedSkills.UnlockVolumeForTesting(player, classId, volume, out learnedNow);
            string roman = LearnedSkills.VolumeRoman(volume);
            if (volumeSkills.Count == 0)
            {
                args.Context.AddString(className + " has no skills in Volume " + roman + ".");
                return;
            }

            args.Context.AddString(
                "Unlocked Volume " + roman + " for " + className + " ("
                + learnedNow.Count.ToString(CultureInfo.InvariantCulture) + " newly learned, "
                + volumeSkills.Count.ToString(CultureInfo.InvariantCulture) + " total in volume):");
            for (int i = 0; i < volumeSkills.Count; i++)
            {
                SkillDef skill = volumeSkills[i];
                string note = skill.Level > playerLevel
                    ? " [requires Lv. " + skill.Level.ToString(CultureInfo.InvariantCulture) + " to use]"
                    : string.Empty;
                args.Context.AddString("  - " + skill.Name + " (Lv. " + skill.Level.ToString(CultureInfo.InvariantCulture) + ")" + note);
            }

            player.Message(MessageHud.MessageType.TopLeft, "Unlocked Volume " + roman + " skills for " + className + ".");
        }
    }
}
