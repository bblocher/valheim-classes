using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Paladin Aegis: when the paladin blocks a hit, every ally within 10 m, including the paladin, is healed for 2% of the blocked attack's damage.
    /// The healing trains Divinity like other holy heals.
    /// </summary>
    internal static class AegisHeal
    {
        private const float Radius = 10f;
        private const float Share = 0.02f;

        /// <summary>
        /// Heals nearby allies after a successful block, if the blocker is a paladin who has learned Aegis.
        /// </summary>
        /// <param name="player">The player who blocked.</param>
        /// <param name="blockedAttack">Damage of the blocked attack before the block reduced it.</param>
        internal static void OnBlocked(Player player, float blockedAttack)
        {
            if (player == null || blockedAttack <= 0f || ClassSave.GetClassId(player) != "paladin" || SkillMath.Best(player, "aegis") == null)
            {
                return;
            }

            float heal = blockedAttack * Share;
            if (heal <= 0f || GameRefs.Players == null)
            {
                return;
            }

            float trained = 0f;
            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player ally = GameRefs.Players[i];
                if (ally == null || ally.IsDead() || Vector3.Distance(ally.transform.position, player.transform.position) > Radius)
                {
                    continue;
                }

                float before = ally.GetHealth();
                ally.Heal(heal, true);
                trained += Mathf.Max(0f, ally.GetHealth() - before);
            }

            if (trained > 0f)
            {
                DivinitySkill.NoteHeal(player, trained);
            }
        }
    }
}
