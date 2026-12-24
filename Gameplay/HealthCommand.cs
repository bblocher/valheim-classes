using HarmonyLib;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vchp console command after the game builds its terminal.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class HealthCommand
    {
        private static bool added;

        /// <summary>
        /// Registers vchp once. vchp 25 sets you to 25% health. vchp foe 20 sets the creature you look at.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vchp",
                "Set health percent. vchp 25. vchp foe 20. vchp ally 50. vchp pet 80.",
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

            string who = "self";
            int percent = -1;
            for (int i = 1; i < args.Length; i++)
            {
                int parsed;
                if (args.TryParameterInt(i, out parsed))
                {
                    percent = parsed;
                }
                else
                {
                    who = args[i].ToLowerInvariant();
                }
            }

            if (percent < 1 || percent > 100)
            {
                args.Context.AddString("vchp <self|foe|ally|pet> <1-100>.");
                return;
            }

            string error;
            Character target = TestTargets.Resolve(player, who, out error);
            if (target == null)
            {
                args.Context.AddString(error);
                return;
            }

            float health = target.GetMaxHealth() * (percent / 100f);
            if (health < 1f)
            {
                health = 1f;
            }

            target.SetHealth(health);
            string name = target == player ? "you" : (target.GetComponent<PracticeAlly>() != null ? "ally" : target.GetHoverName());
            args.Context.AddString(name + " at " + percent + "%.");
        }
    }
}
