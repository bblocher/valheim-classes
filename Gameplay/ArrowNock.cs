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
        /// <param name="ammo">The arrow item that was fired.</param>
        public static void Prefix(Character owner, HitData hitData, ItemDrop.ItemData item, ItemDrop.ItemData ammo)
        {
            RangerShots.CaptureFiringAmmo(owner as Player, item, ammo);
            try
            {
                SkillCast.BakeArrow(owner as Player, item, hitData);
            }
            finally
            {
                RangerShots.ClearFiringAmmo();
            }
        }

        /// <summary>
        /// Remembers root, stun, splash, mark, and Volley follow-up arrows on this projectile until it lands.
        /// </summary>
        /// <param name="__instance">The arrow that was just set up.</param>
        /// <param name="owner">The character that fired.</param>
        /// <param name="velocity">The initial velocity of the fired arrow.</param>
        /// <param name="hitNoise">The noise generated on impact.</param>
        /// <param name="hitData">The hit copied onto the projectile.</param>
        /// <param name="item">The bow that fired.</param>
        /// <param name="ammo">The arrow item that was fired.</param>
        public static void Postfix(Projectile __instance, Character owner, Vector3 velocity, float hitNoise, HitData hitData, ItemDrop.ItemData item, ItemDrop.ItemData ammo)
        {
            SkillCast.TagArrow(__instance, owner as Player, velocity, hitNoise, hitData, item, ammo);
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
