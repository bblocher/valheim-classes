using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Shrinks a wizard's body while the Calling Orb draws them in. The wizard's own machine writes the factor to its
    /// player object, and every machine reads it back and scales that player's visual. Only the look changes.
    /// </summary>
    internal static class SphereShrink
    {
        private const string Key = "VC_SphereShrink";

        private static readonly Dictionary<Player, Vector3> originals = new Dictionary<Player, Vector3>();
        private static readonly List<Player> gone = new List<Player>();

        /// <summary>
        /// Sets the local wizard's size for this frame.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <param name="factor">The part of the normal size, where 1 is normal.</param>
        internal static void Set(Player player, float factor)
        {
            Publish(player, factor);
            Apply(player, factor);
        }

        /// <summary>
        /// Puts a player back to the exact size they had before shrinking.
        /// </summary>
        /// <param name="player">The player to restore. Null is ignored.</param>
        internal static void Release(Player player)
        {
            if (player == null)
            {
                return;
            }

            Publish(player, 1f);
            Apply(player, 1f);
        }

        /// <summary>
        /// Applies every player's published size. A local wizard left shrunk with no pull running is restored.
        /// </summary>
        internal static void Tick()
        {
            List<Player> players = Player.GetAllPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player == null)
                {
                    continue;
                }

                float factor = player.IsDead() ? 1f : Read(player);
                if (factor < 1f && player == Player.m_localPlayer && !SpirePull.Busy)
                {
                    factor = 1f;
                    Publish(player, factor);
                }

                Apply(player, factor);
            }

            // Players who unloaded or left take their bodies with them, so only the bookkeeping is dropped.
            gone.Clear();
            foreach (Player player in originals.Keys)
            {
                if (player == null)
                {
                    gone.Add(player);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                originals.Remove(gone[i]);
            }
        }

        /// <summary>
        /// Restores everyone this machine has shrunk, for when the mod unloads.
        /// </summary>
        internal static void Clear()
        {
            foreach (Player player in new List<Player>(originals.Keys))
            {
                Release(player);
            }

            originals.Clear();
        }

        private static ZDO Data(Player player)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            return view != null && view.IsValid() ? view.GetZDO() : null;
        }

        private static float Read(Player player)
        {
            ZDO zdo = Data(player);
            return zdo != null ? Mathf.Clamp(zdo.GetFloat(Key, 1f), 0.05f, 1f) : 1f;
        }

        private static void Publish(Player player, float factor)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            ZDO zdo = Data(player);
            if (zdo != null && view.IsOwner() && zdo.GetFloat(Key, 1f) != factor)
            {
                zdo.Set(Key, factor);
            }
        }

        private static void Apply(Player player, float factor)
        {
            GameObject visual = player.GetVisual();
            if (visual == null)
            {
                return;
            }

            Vector3 original;
            bool shrunk = originals.TryGetValue(player, out original);
            if (factor >= 1f)
            {
                if (shrunk)
                {
                    visual.transform.localScale = original;
                    originals.Remove(player);
                }

                return;
            }

            if (!shrunk)
            {
                original = visual.transform.localScale;
                originals[player] = original;
            }

            visual.transform.localScale = original * factor;
        }
    }
}
