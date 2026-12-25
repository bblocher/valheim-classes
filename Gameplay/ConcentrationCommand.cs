using HarmonyLib;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vcconc console command after the game builds its terminal.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class ConcentrationCommand
    {
        private static bool added;

        /// <summary>
        /// Registers vcconc once. vcconc flat 40 adds flat concentration. vcconc temp 20 adds temporary concentration.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vcconc",
                "Concentration. vcconc flat 40 adds flat concentration. vcconc temp 20 adds temporary concentration.",
                delegate (Terminal.ConsoleEventArgs args)
                {
                    Run(args);
                },
                true);
        }

        private static void Run(Terminal.ConsoleEventArgs args)
        {
            if (args.Length < 3)
            {
                args.Context.AddString("vcconc flat <amount> or vcconc temp <amount>.");
                return;
            }

            Player player = Player.m_localPlayer;
            if (player == null)
            {
                args.Context.AddString("No player.");
                return;
            }

            string kind = args[1].ToLowerInvariant();
            float amount;
            if (!float.TryParse(args[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out amount) || amount <= 0f)
            {
                args.Context.AddString("Amount must be above 0.");
                return;
            }

            if (kind == "flat")
            {
                Concentration.AddFlat(player, amount);
            }
            else if (kind == "temp")
            {
                Concentration.AddTemporary(player, amount);
            }
            else
            {
                args.Context.AddString("Use vcconc flat <amount> or vcconc temp <amount>.");
                return;
            }

            args.Context.AddString("vcconc " + kind + " " + amount.ToString("0.#") + ". Concentration " + Concentration.Meter(player).ToString("0.#") + ".");
        }
    }
}
