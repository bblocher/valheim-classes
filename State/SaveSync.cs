using System.Collections.Generic;

namespace ValheimClasses.State
{
    /// <summary>
    /// Writes class data to the player and to the network ZDO so a server can read it.
    /// </summary>
    public static class SaveSync
    {
        public static string Read(Player player, string key)
        {
            if (player == null || string.IsNullOrEmpty(key))
            {
                return null;
            }

            string value;
            if (player.m_customData != null && player.m_customData.TryGetValue(key, out value) && !string.IsNullOrEmpty(value))
            {
                return value;
            }

            ZNetView view = GameRefs.View(player);
            if (view != null && view.GetZDO() != null)
            {
                value = view.GetZDO().GetString(key);
                if (!string.IsNullOrEmpty(value))
                {
                    return value;
                }
            }

            return null;
        }

        public static void Write(Player player, string key, string value)
        {
            if (player == null || string.IsNullOrEmpty(key))
            {
                return;
            }

            if (player.m_customData == null)
            {
                player.m_customData = new Dictionary<string, string>();
            }

            player.m_customData[key] = value;
            ZNetView view = GameRefs.View(player);
            if (view != null && view.GetZDO() != null)
            {
                view.GetZDO().Set(key, value);
            }
        }

        /// <summary>
        /// Pushes every class key from the owning client so the server copy stays current.
        /// </summary>
        public static void PushAll(Player player)
        {
            if (player == null || player.m_customData == null)
            {
                return;
            }

            ZNetView view = GameRefs.View(player);
            if (view == null || view.GetZDO() == null)
            {
                return;
            }

            foreach (KeyValuePair<string, string> pair in player.m_customData)
            {
                if (pair.Key.StartsWith("ValheimClasses."))
                {
                    view.GetZDO().Set(pair.Key, pair.Value);
                }
            }
        }
    }
}
