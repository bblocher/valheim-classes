using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vchit console command after the game builds its terminal.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class HitCommand
    {
        private static bool added;

        /// <summary>
        /// Registers vchit once. vchit frost hits you for 40 frost. vchit frost foe 80 hits the creature you look at.
        /// fall applies Safe Fall and Light Feet, and only hits you.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vchit",
                "Hit. vchit frost. vchit frost foe 40. vchit frost ally. vchit frost pet. Types: blunt slash pierce fire frost lightning poison spirit fall.",
                delegate (Terminal.ConsoleEventArgs args)
                {
                    Run(args);
                },
                true);
        }

        private static void Run(Terminal.ConsoleEventArgs args)
        {
            if (args.Length < 2)
            {
                args.Context.AddString("vchit <type> [self|foe|ally|pet] [amount]. Amount defaults to 40.");
                return;
            }

            Player player = Player.m_localPlayer;
            if (player == null)
            {
                args.Context.AddString("No player.");
                return;
            }

            string type = args[1].ToLowerInvariant();
            string who = "self";
            int amount = 40;
            for (int i = 2; i < args.Length; i++)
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
            Character target = TestTargets.Resolve(player, who, out error);
            if (target == null)
            {
                args.Context.AddString(error);
                return;
            }

            if (target == player && player.InGodMode())
            {
                args.Context.AddString("God mode is on. Type god, then try vchit again.");
                return;
            }

            float dealt = amount;
            HitData hit = new HitData();
            if (type == "fall")
            {
                Player falling = target as Player;
                if (falling == null)
                {
                    args.Context.AddString("Fall only hits a player.");
                    return;
                }

                falling.GetSEMan().ModifyFallDamage(amount, ref dealt);
                HitData.DamageTypes types = hit.m_damage;
                types.m_damage = dealt;
                hit.m_damage = types;
            }
            else if (!ApplyType(hit, type, amount))
            {
                args.Context.AddString("Unknown type. Use blunt, slash, pierce, fire, frost, lightning, poison, spirit, or fall.");
                return;
            }

            // Leave the status hash alone. Hash 4242 skips class resists.
            hit.m_point = target.transform.position + Vector3.up;
            hit.m_dir = Vector3.forward;
            float before = target.GetHealth();
            target.Damage(hit);
            float lost = before - target.GetHealth();
            if (lost < 0f)
            {
                lost = 0f;
            }

            string name = Label(player, target);
            if (type == "fall")
            {
                args.Context.AddString("vchit fall " + amount + ". After fall skills " + dealt.ToString("0.#") + ". Health lost " + lost.ToString("0.#") + ".");
                return;
            }

            args.Context.AddString("vchit " + type + " " + amount + " on " + name + ". Health lost " + lost.ToString("0.#") + ".");
        }

        private static string Label(Player player, Character target)
        {
            if (target == player)
            {
                return "you";
            }

            if (target.GetComponent<PracticeAlly>() != null)
            {
                return "ally";
            }

            string hover = target.GetHoverName();
            return string.IsNullOrEmpty(hover) ? "target" : hover;
        }

        private static bool ApplyType(HitData hit, string type, float amount)
        {
            HitData.DamageTypes types = hit.m_damage;
            switch (type)
            {
                case "blunt":
                    types.m_blunt = amount;
                    break;
                case "slash":
                    types.m_slash = amount;
                    break;
                case "pierce":
                    types.m_pierce = amount;
                    break;
                case "fire":
                    types.m_fire = amount;
                    break;
                case "frost":
                    types.m_frost = amount;
                    break;
                case "lightning":
                    types.m_lightning = amount;
                    break;
                case "poison":
                    types.m_poison = amount;
                    break;
                case "spirit":
                    types.m_spirit = amount;
                    break;
                default:
                    return false;
            }

            hit.m_damage = types;
            return true;
        }
    }
}
