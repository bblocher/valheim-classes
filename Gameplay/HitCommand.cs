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
        /// Registers vchit once. vchit frost hits for 40 frost. vchit frost 80 uses 80.
        /// fall applies Safe Fall and Light Feet before the hit lands.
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
                "Hit yourself. vchit frost. vchit frost 40. Types: blunt slash pierce fire frost lightning poison spirit fall.",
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
                args.Context.AddString("vchit <type> [amount]. Types: blunt, slash, pierce, fire, frost, lightning, poison, spirit, fall. Amount defaults to 40.");
                return;
            }

            Player player = Player.m_localPlayer;
            if (player == null)
            {
                args.Context.AddString("No player.");
                return;
            }

            if (player.InGodMode())
            {
                args.Context.AddString("God mode is on. Type god, then try vchit again.");
                return;
            }

            string type = args[1].ToLowerInvariant();
            int amount = 40;
            if (args.Length >= 3 && !args.TryParameterInt(2, out amount))
            {
                args.Context.AddString("Amount must be a whole number.");
                return;
            }

            if (amount <= 0)
            {
                args.Context.AddString("Amount must be above 0.");
                return;
            }

            float dealt = amount;
            if (type == "fall")
            {
                player.GetSEMan().ModifyFallDamage(amount, ref dealt);
            }

            HitData hit = new HitData();
            if (type == "fall")
            {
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
            hit.m_point = player.transform.position + Vector3.up;
            hit.m_dir = Vector3.forward;
            float before = player.GetHealth();
            player.Damage(hit);
            float lost = before - player.GetHealth();
            if (lost < 0f)
            {
                lost = 0f;
            }

            if (type == "fall")
            {
                args.Context.AddString("vchit fall " + amount + ". After fall skills " + dealt.ToString("0.#") + ". Health lost " + lost.ToString("0.#") + ".");
                return;
            }

            args.Context.AddString("vchit " + type + " " + amount + ". Health lost " + lost.ToString("0.#") + ".");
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
