using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vcswing console command after the game builds its terminal.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class SwingCommand
    {
        private static bool added;

        /// <summary>
        /// Registers vcswing once. vcswing hits the foe you look at as you. vcswing ally hits as the practice ally.
        /// The hit is a plain slash so attack buffs on that person apply.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vcswing",
                "Slash the foe you look at. vcswing. vcswing ally. vcswing ally 80.",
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
            int amount = 40;
            for (int i = 1; i < args.Length; i++)
            {
                int parsed;
                if (args.TryParameterInt(i, out parsed))
                {
                    amount = parsed;
                }
                else
                {
                    who = args[i].ToLowerInvariant();
                }
            }

            if (amount <= 0)
            {
                args.Context.AddString("Amount must be above 0.");
                return;
            }

            string error;
            Character attacker = TestTargets.Resolve(player, who == "self" || who == "me" ? "self" : who, out error);
            if (attacker == null)
            {
                args.Context.AddString(error);
                return;
            }

            Character foe = null;
            RaycastHit[] hits = Physics.SphereCastAll(player.GetEyePoint(), 0.45f, player.GetLookDir(), 40f);
            System.Array.Sort(hits, delegate (RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            });
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null || hits[i].collider.isTrigger)
                {
                    continue;
                }

                Character character = hits[i].collider.GetComponentInParent<Character>();
                if (character == null || character == attacker || character.IsDead() || character is Player)
                {
                    continue;
                }

                foe = character;
                break;
            }

            if (foe == null)
            {
                args.Context.AddString("Look at a foe.");
                return;
            }

            HitData hit = new HitData();
            HitData.DamageTypes types = hit.m_damage;
            types.m_slash = amount;
            hit.m_damage = types;
            hit.SetAttacker(attacker);
            hit.m_point = foe.transform.position + Vector3.up;
            Vector3 dir = foe.transform.position - attacker.transform.position;
            hit.m_dir = dir.sqrMagnitude < 0.01f ? Vector3.forward : dir.normalized;
            float before = foe.GetHealth();
            foe.Damage(hit);
            float lost = before - foe.GetHealth();
            if (lost < 0f)
            {
                lost = 0f;
            }

            string name = attacker == player ? "you" : attacker.GetHoverName();
            args.Context.AddString(name + " swung " + amount + ". " + foe.GetHoverName() + " lost " + lost.ToString("0.#") + ".");
        }
    }
}
