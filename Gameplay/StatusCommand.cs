using HarmonyLib;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vcstatus console command after the game builds its terminal.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class StatusCommand
    {
        private static readonly string[] Names = { "Poison", "Cold", "Freezing", "Frost", "Burning", "Wet" };

        private static bool added;

        /// <summary>
        /// Registers vcstatus once. vcstatus Poison applies that status. vcstatus clear removes the test statuses.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vcstatus",
                "Apply a status. vcstatus Poison. vcstatus Cold. vcstatus clear.",
                delegate (Terminal.ConsoleEventArgs args)
                {
                    Run(args);
                },
                true);
        }

        private static void Run(Terminal.ConsoleEventArgs args)
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.GetSEMan() == null)
            {
                args.Context.AddString("No player.");
                return;
            }

            if (args.Length < 2)
            {
                args.Context.AddString("vcstatus Poison, Cold, Freezing, Frost, Burning, Wet, or clear.");
                return;
            }

            if (string.Equals(args[1], "clear", System.StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < Names.Length; i++)
                {
                    player.GetSEMan().RemoveStatusEffect(Names[i].GetStableHashCode(), true);
                }

                args.Context.AddString("Cleared test statuses.");
                return;
            }

            string name = Match(args[1]);
            if (name == null || ObjectDB.instance == null)
            {
                args.Context.AddString("Use Poison, Cold, Freezing, Frost, Burning, Wet, or clear.");
                return;
            }

            StatusEffect effect = ObjectDB.instance.GetStatusEffect(name.GetStableHashCode());
            if (effect == null)
            {
                args.Context.AddString("No status named " + name + ".");
                return;
            }

            player.GetSEMan().AddStatusEffect(effect);
            args.Context.AddString(name + " applied.");
        }

        private static string Match(string typed)
        {
            for (int i = 0; i < Names.Length; i++)
            {
                if (string.Equals(Names[i], typed, System.StringComparison.OrdinalIgnoreCase))
                {
                    return Names[i];
                }
            }

            return null;
        }
    }
}
