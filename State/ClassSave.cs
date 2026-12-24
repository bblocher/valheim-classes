namespace ValheimClasses.State
{
    public static class ClassSave
    {
        public const string Key = "ValheimClasses.Class";

        public static string GetClassId()
        {
            return GetClassId(Player.m_localPlayer);
        }

        /// <summary>
        /// Reads the class id stored on this player.
        /// </summary>
        public static string GetClassId(Player player)
        {
            return SaveSync.Read(player, Key);
        }

        public static bool TrySetClass(string id)
        {
            Player player = Player.m_localPlayer;
            if (player == null || string.IsNullOrEmpty(id))
            {
                return false;
            }

            if (SaveSync.Read(player, Key) != null)
            {
                return false;
            }

            SaveSync.Write(player, Key, id);
            return true;
        }

        /// <summary>
        /// Writes the class id, replacing one already saved. Level and points stay.
        /// </summary>
        /// <param name="id">Class id from the catalog.</param>
        public static void SetClass(string id)
        {
            Player player = Player.m_localPlayer;
            if (player == null || string.IsNullOrEmpty(id))
            {
                return;
            }

            string previous = SaveSync.Read(player, Key);
            SaveSync.Write(player, Key, id);
            ValheimClasses.Gameplay.SkillMath.Invalidate();
            if (previous != id)
            {
                ValheimClasses.Gameplay.SkillCast.DropClassEffects(player);
                ValheimClasses.Gameplay.PetService.Dismiss(player);
            }
        }
    }
}
