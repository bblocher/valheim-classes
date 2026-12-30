using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vcalle console command after the game builds its terminal.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class AllyCommand
    {
        private static bool added;

        /// <summary>
        /// Registers vcalle once. vcalle spawns a practice ally in front of you, vcalle down spawns one that is downed, vcalle follow toggles mirroring, and vcalle clear removes it.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vcalle",
                "Spawn a practice ally. vcalle. vcalle down (spawn a downed ally to test revives). vcalle follow (toggle mirroring your movement, off by default). vcalle clear.",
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

            if (args.Length >= 2 && string.Equals(args[1], "follow", System.StringComparison.OrdinalIgnoreCase))
            {
                PracticeAllyBehavior.Mirroring = !PracticeAllyBehavior.Mirroring;
                PracticeAllyBehavior.StopAll();
                args.Context.AddString(PracticeAllyBehavior.Mirroring
                    ? "Ally mirroring is on: the ally copies your movement."
                    : "Ally mirroring is off: the ally stands still.");
                return;
            }

            if (args.Length >= 2 && string.Equals(args[1], "clear", System.StringComparison.OrdinalIgnoreCase))
            {
                Clear();
                args.Context.AddString("Ally removed.");
                return;
            }

            bool down = args.Length >= 2 && string.Equals(args[1], "down", System.StringComparison.OrdinalIgnoreCase);

            if (ZNetScene.instance == null)
            {
                args.Context.AddString("The world is not ready.");
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab("Player");
            if (prefab == null)
            {
                args.Context.AddString("Player prefab is missing.");
                return;
            }

            Clear();
            Player local = player;
            Vector3 pos = player.transform.position + (player.transform.forward * 2.5f);
            GameObject body = UnityEngine.Object.Instantiate(prefab, pos, player.transform.rotation);
            if (Player.m_localPlayer != local)
            {
                UnityEngine.Object.Destroy(body);
                args.Context.AddString("Ally spawn took over the local player. Removed it.");
                return;
            }

            Player ally = body.GetComponent<Player>();
            if (ally == null)
            {
                UnityEngine.Object.Destroy(body);
                args.Context.AddString("Ally spawn had no player.");
                return;
            }

            ally.m_name = "Ally";
            ZNetView view = ally.GetComponent<ZNetView>();
            if (view != null && view.GetZDO() != null)
            {
                view.GetZDO().Set("playerName", "Ally");
            }
            if (body.GetComponent<PracticeAlly>() == null)
            {
                body.AddComponent<PracticeAlly>();
            }

            PracticeAllyBehavior.Setup(ally, local);
            ally.SetHealth(Mathf.Max(25f, ally.GetMaxHealth()));
            if (down)
            {
                if (DownedBody.BeginPractice(ally, local))
                {
                    args.Context.AddString("Downed ally is in front of you.");
                }
                else
                {
                    Clear();
                    args.Context.AddString("Could not spawn a downed ally.");
                }

                return;
            }

            args.Context.AddString("Ally is in front of you.");
        }

        private static void Clear()
        {
            Player downed = DownedBody.PracticeDowned();
            DownedBody.RemovePractice();
            if (downed != null)
            {
                DestroyAlly(downed.gameObject);
            }

            PracticeAlly[] marks = UnityEngine.Object.FindObjectsOfType<PracticeAlly>();
            for (int i = 0; i < marks.Length; i++)
            {
                if (marks[i] == null || marks[i].gameObject == null)
                {
                    continue;
                }

                if (!ReferenceEquals(downed, null) && marks[i].gameObject == downed.gameObject)
                {
                    continue;
                }

                DestroyAlly(marks[i].gameObject);
            }
        }

        private static void DestroyAlly(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            if (ZNetScene.instance != null)
            {
                ZNetScene.instance.Destroy(go);
            }
            else
            {
                UnityEngine.Object.Destroy(go);
            }
        }
    }
}
