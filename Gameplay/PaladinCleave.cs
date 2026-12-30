using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Paladin Cleave, the level 8 melee swing that replaced Yaulp on button id yaulp.
    /// It swings the equipped weapon in a 180 degree arc in front of the paladin and hits every enemy within weapon reach plus a small margin,
    /// dealing the equipped weapon's own damage. A one-handed sword plays the level vanilla sword sweep through CleaveSweep.
    /// Other one-handed weapons play the vanilla one-handed axe combo's second hit (swing_axe1), and two-handed weapons the battleaxe primary (battleaxe_attack0).
    /// </summary>
    internal static class PaladinCleave
    {
        /// <summary>Extra meters added to the equipped weapon's reach.</summary>
        internal const float ReachMargin = 0.5f;

        /// <summary>Seconds the one-handed sweep (swing_axe1) plays, including a little margin.</summary>
        private const float OneHandSeconds = 1.1f;

        /// <summary>Seconds the two-handed sweep (battleaxe_attack0) plays, including a little margin.</summary>
        private const float TwoHandSeconds = 2.4f;

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "paladin" && skill.Button == "yaulp";
        }

        /// <summary>
        /// Reach of the cleave: the equipped weapon's melee reach plus a small margin.
        /// </summary>
        /// <param name="player">The paladin. Null uses a mace's reach.</param>
        /// <returns>Reach in meters.</returns>
        internal static float Reach(Player player)
        {
            return SkillCast.CleaveReach(player) + ReachMargin;
        }

        /// <summary>
        /// Stamina cost of the cleave: the equipped weapon's secondary attack stamina, or its primary attack stamina when it has no secondary.
        /// </summary>
        /// <param name="player">The paladin. Null uses 12.</param>
        /// <returns>Stamina spent.</returns>
        internal static float StaminaCost(Player player)
        {
            ItemDrop.ItemData weapon = Weapon(player);
            if (weapon == null || weapon.m_shared == null)
            {
                return 12f;
            }

            Attack secondary = weapon.m_shared.m_secondaryAttack;
            if (secondary != null && secondary.m_attackStamina > 0f && !string.IsNullOrEmpty(secondary.m_attackAnimation))
            {
                return secondary.m_attackStamina;
            }

            Attack primary = weapon.m_shared.m_attack;
            if (primary != null && primary.m_attackStamina > 0f)
            {
                return primary.m_attackStamina;
            }

            return 12f;
        }

        private static ItemDrop.ItemData Weapon(Player player)
        {
            if (player == null)
            {
                return null;
            }

            ItemDrop.ItemData weapon = player.RightItem;
            if (weapon == null || weapon.m_shared == null
                || (player.m_unarmedWeapon != null && weapon == player.m_unarmedWeapon.m_itemData)
                || !DivineSmiteStrike.IsMeleeWeapon(weapon))
            {
                return null;
            }

            return weapon;
        }

        internal static ItemDrop.ItemData RequiredWeapon(Player player)
        {
            return Weapon(player);
        }

        /// <summary>
        /// Plays the wide swing and damages each enemy in the frontal 180 degree arc within reach as the weapon sweeps past it.
        /// </summary>
        /// <param name="player">The paladin using Cleave.</param>
        /// <param name="skill">The Cleave skill row.</param>
        internal static void Cast(Player player, SkillDef skill)
        {
            if (player == null || Weapon(player) == null)
            {
                return;
            }

            player.transform.rotation = player.GetLookYaw();
            ZSyncAnimation anim = player.GetZAnim();
            ItemDrop.ItemData weapon = Weapon(player);
            bool sword = weapon != null && weapon.m_shared != null
                && weapon.m_shared.m_itemType == ItemDrop.ItemData.ItemType.OneHandedWeapon
                && weapon.m_shared.m_skillType == Skills.SkillType.Swords;
            bool two = weapon != null && weapon.m_shared != null && DivineSmiteStrike.IsTwoHanded(weapon);
            Vector3 forward = player.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = Vector3.forward;
            }

            forward.Normalize();
            CleaveTracker.Cancel(player);
            if (sword)
            {
                CleaveSweep visual = CleaveSweep.Play(player);
                CleaveTracker.Begin(player, CleaveTracker.Kind.Sword, weapon, forward,
                    delegate (float along, float direction, HashSet<Character> struck)
                    {
                        if (visual != null)
                        {
                            visual.Follow(along, false);
                        }

                        Sweep(player, weapon, forward, along, direction, struck);
                    },
                    delegate (HashSet<Character> struck)
                    {
                        if (visual != null)
                        {
                            visual.Follow(0f, true);
                        }
                    });
            }
            else
            {
                CleaveTracker.Begin(player, two ? CleaveTracker.Kind.Battleaxe : CleaveTracker.Kind.Axe, weapon, forward,
                    delegate (float along, float direction, HashSet<Character> struck)
                    {
                        Sweep(player, weapon, forward, along, direction, struck);
                    },
                    delegate (HashSet<Character> struck)
                    {
                        if (player != null)
                        {
                            SkillAudit.Detail("cleave hit " + struck.Count + " within " + Reach(player).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " m");
                        }
                    });
                if (anim != null)
                {
                    // Both clips are sideways sweeps. Their Hit events would also run the player's last vanilla attack,
                    // so that attack is marked to skip its hit while this swing plays.
                    CleaveSwingGuard.Begin(player, two ? TwoHandSeconds : OneHandSeconds);
                    anim.SetTrigger(two ? "battleaxe_attack0" : "swing_axe1");
                }
            }

            SkillCast.AcceptCleave();
        }

        // Hits each enemy in the frontal 180 degree arc once, when the weapon has swept past it.
        private static void Sweep(Player player, ItemDrop.ItemData weapon, Vector3 forward, float angle, float direction, HashSet<Character> struck)
        {
            float reach = Reach(player);
            Vector3 origin = player.transform.position;
            List<Character> all = new List<Character>(Character.GetAllCharacters());
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == player || foe.IsDead() || foe is Player || foe.IsTamed() || struck.Contains(foe))
                {
                    continue;
                }

                Vector3 to = foe.GetCenterPoint() - origin;
                float vertical = Mathf.Abs(to.y);
                to.y = 0f;
                float distance = to.magnitude;
                if (distance > reach + foe.GetRadius() || vertical > 4f)
                {
                    continue;
                }

                if (distance > 0.3f && Vector3.Dot(to / distance, forward) < 0f)
                {
                    continue;
                }

                float bearing = Vector3.SignedAngle(forward, to, Vector3.up) * direction;
                if (bearing > angle && angle < 90f)
                {
                    continue;
                }

                if (!BaseAI.IsEnemy(player, foe) && (foe.GetBaseAI() == null || !foe.GetBaseAI().IsAggravatable()))
                {
                    continue;
                }

                struck.Add(foe);
                HitData hit = WeaponHit(player, weapon, foe);
                HolyWeapon.ApplyCleave(player, hit);
                Vector3 point = hit.m_point;
                foe.Damage(hit);
                CleaveHitEffect.Play(player, weapon, point);
            }
        }

        private static HitData WeaponHit(Player player, ItemDrop.ItemData weapon, Character foe)
        {
            HitData hit = new HitData();
            if (weapon != null && weapon.m_shared != null)
            {
                hit.m_damage = weapon.GetDamage();
                hit.m_toolTier = (short)weapon.m_shared.m_toolTier;
                hit.m_pushForce = weapon.m_shared.m_attackForce;
                hit.m_blockable = weapon.m_shared.m_blockable;
                hit.m_dodgeable = weapon.m_shared.m_dodgeable;
                hit.m_skill = weapon.m_shared.m_skillType;
                hit.m_skillLevel = player.GetSkills() != null ? player.GetSkills().GetSkillLevel(weapon.m_shared.m_skillType) : 0f;
                Attack attack = weapon.m_shared.m_attack;
                if (attack != null && attack.m_damageMultiplier != 1f)
                {
                    hit.m_damage.Modify(attack.m_damageMultiplier);
                }

                float factor = player.GetRandomSkillFactor(weapon.m_shared.m_skillType);
                if (factor != 1f)
                {
                    hit.m_damage.Modify(factor);
                }

                player.GetSEMan().ModifyAttack(weapon.m_shared.m_skillType, ref hit);
            }

            hit.m_point = foe.GetCenterPoint();
            Vector3 dir = foe.transform.position - player.transform.position;
            hit.m_dir = dir.sqrMagnitude < 0.01f ? player.transform.forward : dir.normalized;
            hit.SetAttacker(player);
            hit.m_hitType = HitData.HitType.PlayerHit;
            return hit;
        }

        /// <summary>
        /// Weapon damage Cleave deals to one target, before the target's resistances, for the hover lines.
        /// </summary>
        /// <param name="player">The paladin. Null returns 0.</param>
        /// <returns>Total weapon damage.</returns>
        internal static float WeaponDamage(Player player)
        {
            ItemDrop.ItemData weapon = Weapon(player);
            if (weapon == null || weapon.m_shared == null)
            {
                return 0f;
            }

            float damage = weapon.GetDamage().GetTotalDamage();
            Attack attack = weapon.m_shared.m_attack;
            if (attack != null && attack.m_damageMultiplier > 0f)
            {
                damage *= attack.m_damageMultiplier;
            }

            return damage;
        }
    }
}
