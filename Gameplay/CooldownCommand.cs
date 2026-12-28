using HarmonyLib;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vcresetcooldowns console command after the game builds its terminal.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class CooldownCommand
    {
        private static bool added;

        /// <summary>
        /// Registers vcresetcooldowns once. It clears every skill cooldown for the local player.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vcresetcooldowns",
                "Reset all skill cooldowns for you.",
                delegate (Terminal.ConsoleEventArgs args)
                {
                    Player player = Player.m_localPlayer;
                    if (player == null)
                    {
                        args.Context.AddString("No player.");
                        return;
                    }

                    int cleared = SkillCast.ResetCooldowns(player);
                    args.Context.AddString("Skill cooldowns reset (" + cleared.ToString(System.Globalization.CultureInfo.InvariantCulture) + " cleared).");
                },
                true);
        }
    }
}
