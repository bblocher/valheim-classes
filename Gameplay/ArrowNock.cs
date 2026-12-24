using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Bakes a primed arrow into the bow projectile when it is fired.
    /// </summary>
    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
    public static class ArrowSetupPatch
    {
        /// <summary>
        /// Adds the primed damage to the hit that the projectile copies.
        /// </summary>
        /// <param name="owner">The character that fired. Ignored unless it is a player.</param>
        /// <param name="hitData">The hit copied onto the projectile. Bonuses are written here.</param>
        /// <param name="item">The weapon that fired. Only bows consume a primed shot.</param>
        public static void Prefix(Character owner, HitData hitData, ItemDrop.ItemData item)
        {
            SkillCast.BakeArrow(owner as Player, item, hitData);
        }

        /// <summary>
        /// Remembers root, stun, splash, and mark on this projectile until it lands.
        /// </summary>
        /// <param name="__instance">The arrow that was just set up.</param>
        public static void Postfix(Projectile __instance)
        {
            SkillCast.TagArrow(__instance);
        }
    }

    /// <summary>
    /// Applies the non-damage part of a primed arrow when that arrow hits.
    /// </summary>
    [HarmonyPatch(typeof(Projectile), nameof(Projectile.OnHit))]
    public static class ArrowHitPatch
    {
        /// <summary>
        /// Roots, stuns, splashes, or marks from the arrow that just hit.
        /// </summary>
        /// <param name="__instance">The arrow that hit.</param>
        /// <param name="collider">The collider that was hit. Terrain has no character.</param>
        /// <param name="hitPoint">The world point of the hit, used for a line of marks.</param>
        public static void Postfix(Projectile __instance, Collider collider, Vector3 hitPoint)
        {
            SkillCast.DeliverArrow(__instance, collider, hitPoint);
        }
    }
}
