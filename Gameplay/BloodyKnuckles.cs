using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Berserker Bloody Knuckles, the passive that replaced Frenzy on the frenzy button.
    /// For every 1% of max health missing, the berserker deals 1.5% * level/80 more damage.
    /// </summary>
    public static class BloodyKnuckles
    {
        /// <summary>
        /// Extra damage fraction from missing health.
        /// </summary>
        /// <param name="player">The attacker.</param>
        /// <returns>The bonus as a fraction, 0 when Bloody Knuckles is not learned or health is full.</returns>
        public static float Bonus(Player player)
        {
            if (player == null || ClassSave.GetClassId(player) != "berserker")
            {
                return 0f;
            }

            SkillDef skill = SkillMath.Best(player, "frenzy");
            if (skill == null || skill.Name != "Bloody Knuckles")
            {
                return 0f;
            }

            float max = player.GetMaxHealth();
            if (max <= 0f)
            {
                return 0f;
            }

            float missing = Mathf.Clamp01((max - player.GetHealth()) / max);
            int level = Mathf.Clamp(Progress.GetLevel(player), 0, 80);
            return missing * 1.5f * (level / 80f);
        }
    }
}
