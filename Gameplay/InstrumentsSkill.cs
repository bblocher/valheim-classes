using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Instruments skill in the vanilla Skills panel. It is saved with the character's other skills.
    /// It grows once per second for every held Bard song the player has playing,
    /// and it makes those songs stronger on top of class level. It does not change how long a song lasts or the wait between songs.
    /// </summary>
    public static class InstrumentsSkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.instruments";

        /// <summary>Instruments experience each second for one playing song. Two songs give twice this, three give three times, and so on.</summary>
        public const float ExperiencePerSong = 0.5f;

        /// <summary>Seconds of playing between Instruments experience grants.</summary>
        public const float ExperienceInterval = 1f;

        /// <summary>The extra song strength at Instruments 100, so 0.5 makes songs half again as strong.</summary>
        public const float StrengthAtMax = 0.5f;

        private static Skills.SkillType type = Skills.SkillType.None;
        private static bool registered;

        /// <summary>The vanilla skill type Jotunn assigned to this custom skill, or None before it is registered.</summary>
        internal static Skills.SkillType SkillType
        {
            get { return type; }
        }

        /// <summary>
        /// Adds the Instruments skill once. Call it when the plugin starts.
        /// </summary>
        public static void Register()
        {
            if (registered)
            {
                return;
            }

            registered = true;
            SkillConfig config = new SkillConfig();
            config.Identifier = Identifier;
            config.Name = "Instruments";
            config.Description = "Playing songs.";
            config.IncreaseStep = 1f;
            Sprite icon = SkillIcons.InstrumentsSprite();
            if (icon != null)
            {
                config.Icon = icon;
            }

            type = SkillManager.Instance.AddSkill(config);
        }

        /// <summary>
        /// The player's Instruments skill level. Song strength is worked out on the bard's own client and sent to everyone else.
        /// </summary>
        /// <param name="player">The player whose skill is read. Null reads as 0.</param>
        /// <returns>The level, from 0 to 100.</returns>
        public static float Level(Player player)
        {
            if (player == null || type == Skills.SkillType.None || player.GetSkills() == null)
            {
                return 0f;
            }

            return Mathf.Clamp(player.GetSkills().GetSkillLevel(type), 0f, 100f);
        }

        /// <summary>
        /// The multiplier Instruments puts on a song's strength: 1 at skill 0 and 1.5 at skill 100.
        /// </summary>
        /// <param name="player">The bard playing the song. Null is 1.</param>
        /// <returns>A multiplier from 1 to 1.5.</returns>
        public static float Factor(Player player)
        {
            return 1f + (StrengthAtMax * Level(player) / 100f);
        }

        /// <summary>
        /// Gives Instruments experience for one second of playing, multiplied by the number of songs playing.
        /// </summary>
        /// <param name="player">The local player playing the songs. Null does nothing.</param>
        /// <param name="songs">How many held songs are playing now. Zero or less does nothing.</param>
        public static void GrantSecond(Player player, int songs)
        {
            if (player == null || songs <= 0 || type == Skills.SkillType.None || player != Player.m_localPlayer || player.IsDead())
            {
                return;
            }

            player.RaiseSkill(type, ExperiencePerSong * songs);
        }
    }
}
