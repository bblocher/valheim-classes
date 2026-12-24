using HarmonyLib;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vclevel console command after the game builds its terminal.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class LevelCommand
    {
        private static bool added;

        /// <summary>
        /// Registers vclevel once. vclevel adds one level. vclevel 40 sets the level.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vclevel",
                "Class level. vclevel adds one. vclevel 40 sets it.",
                delegate (Terminal.ConsoleEventArgs args)
                {
                    Player player = Player.m_localPlayer;
                    if (player == null)
                    {
                        return;
                    }

                    int level = Progress.GetLevel(player) + 1;
                    int parsed;
                    if (args.Length >= 2 && args.TryParameterInt(1, out parsed))
                    {
                        level = parsed;
                    }

                    Progress.SetLevel(player, level);
                },
                true);
        }
    }
}
