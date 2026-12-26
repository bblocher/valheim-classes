using System.Globalization;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The wizard's tether to one Grounding Stone in each world. It is not a spawn point.
    /// </summary>
    internal static class Grounding
    {
        private static string Key()
        {
            return ZNet.instance != null ? "vc_ground_" + ZNet.instance.GetWorldUID().ToString(CultureInfo.InvariantCulture) : null;
        }

        /// <summary>
        /// Ties the wizard to a stone, remembering the spot beside it where the wizard will arrive.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <param name="stone">Where the stone stands.</param>
        internal static void Bind(Player player, Vector3 stone)
        {
            string key = Key();
            if (player == null || key == null)
            {
                return;
            }

            Vector3 out_ = player.transform.position - stone;
            out_.y = 0f;
            out_ = out_.sqrMagnitude > 0.01f ? out_.normalized : Vector3.forward;
            Vector3 stand = stone + (out_ * 1.35f);
            stand.y = Mathf.Max(stone.y, player.transform.position.y) + 0.2f;
            SaveSync.Write(player, key, string.Format(CultureInfo.InvariantCulture, "{0};{1};{2}", stand.x, stand.y, stand.z));
        }

        /// <summary>
        /// The arrival spot beside the stone this wizard is grounded to in this world.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <param name="spot">The arrival spot.</param>
        /// <returns>False when the wizard is not grounded here.</returns>
        internal static bool TryGet(Player player, out Vector3 spot)
        {
            spot = Vector3.zero;
            string key = Key();
            string value = key != null ? SaveSync.Read(player, key) : null;
            string[] parts = string.IsNullOrEmpty(value) ? null : value.Split(';');
            float x;
            float y;
            float z;
            if (parts == null || parts.Length != 3
                || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
            {
                return false;
            }

            spot = new Vector3(x, y, z);
            return true;
        }
    }
}
