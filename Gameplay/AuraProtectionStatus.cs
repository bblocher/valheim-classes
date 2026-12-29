using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Shows Paladin Aura of Protection as a passive status icon while it is learned, so it appears with the player's other passive effects.
    /// </summary>
    internal static class AuraProtectionStatus
    {
        private const string Status = "vc_aura_protection";

        /// <summary>
        /// Keeps the Aura of Protection status on the local paladin while the aura is learned, and removes it otherwise.
        /// </summary>
        internal static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null)
            {
                return;
            }

            SkillDef aura = null;
            if (!player.IsDead() && ClassSave.GetClassId(player) == "paladin")
            {
                aura = SkillMath.Best(player, "aura");
                if (aura != null && aura.ClassId != "paladin")
                {
                    aura = null;
                }
            }

            if (aura == null)
            {
                if (Statuses.Has(player, Status))
                {
                    Statuses.Clear(player, Status);
                }

                return;
            }

            if (!Statuses.Has(player, Status))
            {
                Statuses.FromSkill(player, Status, "armor", 4f, SkillMath.Aura(player, "armorAura"), aura, false);
            }
            else
            {
                Statuses.FromSkill(player, Status, "armor", 4f, SkillMath.Aura(player, "armorAura"), aura, false);
            }
        }
    }
}
