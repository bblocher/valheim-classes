using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The one formula for everything that fights for a Necromancer: summons and Grim Possesion allies.
    /// With no Blood Magic at class level 1 it has 50% of the creature's own health and 75% of its damage.
    /// With Blood Magic 100 at class level 80 it has 150% health and 125% damage. Each counts for half of the growth.
    /// Only change this when a request is about Necromancers.
    /// </summary>
    public static class NecroFormula
    {
        private const string BloodKey = "vc_blood";
        private const float FrostShare = 0.15f;

        /// <summary>True when this player's allies use the formula.</summary>
        /// <param name="owner">The player to check.</param>
        /// <returns>True for a Necromancer.</returns>
        public static bool Owns(Player owner)
        {
            return owner != null && ClassSave.GetClassId(owner) == "necromancer";
        }

        /// <summary>Health as a share of the creature's own.</summary>
        /// <param name="owner">The Necromancer.</param>
        /// <returns>0.5 to 1.5.</returns>
        public static float HealthScale(Player owner)
        {
            return 0.5f + Growth(owner);
        }

        /// <summary>Damage as a share of the creature's own.</summary>
        /// <param name="owner">The Necromancer.</param>
        /// <returns>0.75 to 1.25.</returns>
        public static float DamageScale(Player owner)
        {
            return 0.75f + (Growth(owner) * 0.5f);
        }

        /// <summary>
        /// Writes the local player's Blood Magic where the host can read it, since skills only exist on their owner's client.
        /// </summary>
        /// <param name="player">The local player, or null before one exists.</param>
        public static void Publish(Player player)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }

            ZNetView view = GameRefs.View(player);
            ZDO zdo = view != null && view.IsValid() && view.IsOwner() ? view.GetZDO() : null;
            if (zdo == null)
            {
                return;
            }

            float blood = GrimPossession.BloodMagic(player);
            if (Mathf.Abs(zdo.GetFloat(BloodKey, -1f) - blood) > 0.0001f)
            {
                zdo.Set(BloodKey, blood);
            }
        }

        /// <summary>
        /// Scales a summon's own hit. A Draugr turns a part of it to frost, so it still chills without hitting harder.
        /// </summary>
        /// <param name="hit">The hit about to land.</param>
        /// <param name="mark">The attacking pet.</param>
        /// <param name="owner">The Necromancer.</param>
        /// <param name="extra">Other bonuses on top of the formula, such as an elite buff.</param>
        public static void Strike(HitData hit, PetMark mark, Player owner, float extra)
        {
            hit.ApplyModifier(DamageScale(owner) * extra);
            if (mark.Element != "frost")
            {
                return;
            }

            float physical = hit.m_damage.m_damage + hit.m_damage.m_blunt + hit.m_damage.m_slash + hit.m_damage.m_pierce;
            hit.m_damage.m_damage *= 1f - FrostShare;
            hit.m_damage.m_blunt *= 1f - FrostShare;
            hit.m_damage.m_slash *= 1f - FrostShare;
            hit.m_damage.m_pierce *= 1f - FrostShare;
            hit.m_damage.m_frost += physical * FrostShare;
        }

        private static float Growth(Player owner)
        {
            if (owner == null)
            {
                return 0f;
            }

            float blood = 0f;
            if (owner == Player.m_localPlayer)
            {
                blood = GrimPossession.BloodMagic(owner);
            }
            else
            {
                ZNetView view = GameRefs.View(owner);
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                blood = zdo == null ? 0f : zdo.GetFloat(BloodKey, 0f);
            }

            float level = Mathf.Clamp01((Progress.GetLevel(owner) - 1) / 79f);
            return (Mathf.Clamp01(blood) + level) * 0.5f;
        }
    }
}
