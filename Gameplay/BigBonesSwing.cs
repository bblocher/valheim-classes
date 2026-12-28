using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Replaces Big Bones' vanilla sword swing hit detection with one oriented box in front of him.
    /// The vanilla swing casts rays that stop at the first thing each ray touches, so a shrub or bush on the
    /// floor could eat the swing, and its rays sat at fixed heights. The box is as wide as his sweeping blade,
    /// reaches as far forward as the giant sword, runs from below his feet up through his swing, and hits every
    /// enemy inside it once. Shrubs, terrain, and other objects are ignored, and allies are never hurt.
    /// </summary>
    public static class BigBonesSwing
    {
        // Big Bones stands at 2x and his sword visual is 3.3x again, so the blade sweeps far and wide.
        private const float ForwardReach = 8f;
        private const float BackReach = 0.6f;
        private const float HalfWidth = 4f;
        private const float BelowFeet = 0.6f;
        private const float AboveFeet = 4.5f;

        private static int characterMask;
        internal static readonly AccessTools.FieldRef<Attack, Humanoid> characterRef = AccessTools.FieldRefAccess<Attack, Humanoid>("m_character");
        private static readonly AccessTools.FieldRef<Attack, int> chainLevelRef = AccessTools.FieldRefAccess<Attack, int>("m_currentAttackCainLevel");
        private static readonly MethodInfo levelDamageFactor = AccessTools.Method(typeof(Attack), "GetLevelDamageFactor");


        // Same damage modifiers as the game's own Attack.ModifyDamage.
        private static void ModifyDamage(Attack attack, Character self, HitData hit, float skillFactor)
        {
            if (attack.m_damageMultiplier != 1f)
            {
                hit.m_damage.Modify(attack.m_damageMultiplier);
            }

            if (skillFactor != 1f)
            {
                hit.m_damage.Modify(skillFactor);
            }

            float levelFactor = levelDamageFactor != null ? (float)levelDamageFactor.Invoke(attack, null) : 1f + (Mathf.Max(0, self.GetLevel() - 1) * 0.5f);
            hit.m_damage.Modify(levelFactor);
            if (attack.m_damageMultiplierPerMissingHP > 0f)
            {
                hit.m_damage.Modify(1f + ((self.GetMaxHealth() - self.GetHealth()) * attack.m_damageMultiplierPerMissingHP));
            }

            if (attack.m_damageMultiplierByTotalHealthMissing > 0f)
            {
                hit.m_damage.Modify(1f + ((1f - self.GetHealthPercentage()) * attack.m_damageMultiplierByTotalHealthMissing));
            }
        }

        // Same as the game's own Attack.SpawnOnHit.
        private static void SpawnOnHit(Attack attack, Character self, ItemDrop.ItemData weapon, GameObject target)
        {
            if (attack.m_spawnOnHitChance > 0f && attack.m_spawnOnHit != null && Random.Range(0f, 1f) < attack.m_spawnOnHitChance)
            {
                GameObject spawned = Object.Instantiate(attack.m_spawnOnHit, target.transform.position, target.transform.rotation);
                IProjectile projectile = spawned.GetComponentInChildren<IProjectile>();
                if (projectile != null)
                {
                    projectile.Setup(self, self.transform.forward, -1f, null, weapon, null);
                }
            }
        }

        /// <summary>
        /// Hits every enemy inside Big Bones' swing box once, keeping the vanilla swing's damage, knockback,
        /// stagger, and hit effects.
        /// </summary>
        /// <param name="attack">The attack Big Bones is swinging.</param>
        internal static void Strike(Attack attack)
        {
            Humanoid self = characterRef(attack);
            ItemDrop.ItemData weapon = attack.GetWeapon();
            if (self == null || weapon == null || weapon.m_shared == null)
            {
                return;
            }

            Transform body = self.transform;
            // The swing box sits straight in front of Big Bones, level with the ground.
            Vector3 attackDir = body.forward;
            Vector3 flat = new Vector3(attackDir.x, 0f, attackDir.z);
            if (flat.sqrMagnitude < 0.0001f)
            {
                flat = new Vector3(body.forward.x, 0f, body.forward.z);
            }

            flat.Normalize();
            Quaternion facing = Quaternion.LookRotation(flat, Vector3.up);
            Vector3 swingPoint = body.position + (Vector3.up * 1.5f);
            State.ClassAudio.CreateScaled(weapon.m_shared.m_triggerEffect, swingPoint, facing, null, 1f, -1, State.ClassAudio.IsLocalPlayer(PetService.Owner(self)));
            State.ClassAudio.CreateScaled(attack.m_triggerEffect, swingPoint, facing, null, 1f, -1, State.ClassAudio.IsLocalPlayer(PetService.Owner(self)));

            if (characterMask == 0)
            {
                characterMask = LayerMask.GetMask("character", "character_net", "character_ghost", "hitbox", "character_noenv", "vehicle");
            }

            float feet = body.position.y;
            float bottom = feet - BelowFeet;
            float top = feet + AboveFeet;
            Vector3 center = body.position + (flat * ((ForwardReach - BackReach) * 0.5f));
            center.y = (bottom + top) * 0.5f;
            Vector3 half = new Vector3(HalfWidth, (top - bottom) * 0.5f, (ForwardReach + BackReach) * 0.5f);
            Collider[] hits = Physics.OverlapBox(center, half, facing, characterMask, QueryTriggerInteraction.Collide);

            List<Character> targets = new List<Character>();
            Dictionary<Character, Collider> colliders = new Dictionary<Character, Collider>();
            foreach (Collider collider in hits)
            {
                if (collider == null)
                {
                    continue;
                }

                Character target = collider.GetComponentInParent<Character>();
                if (target == null || target == self || targets.Contains(target) || target.IsDead())
                {
                    continue;
                }

                // Only enemies: never the owner, other players, tamed creatures, or other pets.
                if (!BaseAI.IsEnemy(self, target))
                {
                    continue;
                }

                if (weapon.m_shared.m_dodgeable && target.IsDodgeInvincible())
                {
                    if (target is Player dodging)
                    {
                        dodging.HitWhileDodging();
                    }

                    continue;
                }

                targets.Add(target);
                colliders[target] = collider;
            }

            int hitCount = 0;
            Vector3 hitSum = Vector3.zero;
            foreach (Character target in targets)
            {
                Collider collider = colliders[target];
                Vector3 point = collider.bounds.ClosestPoint(center);
                if (point == center)
                {
                    point = target.transform.position + (Vector3.up * 0.5f);
                }

                hitCount++;
                hitSum += point;
                State.ClassAudio.CreateScaled(weapon.m_shared.m_hitEffect, point, Quaternion.identity, null, 1f, -1, State.ClassAudio.IsLocalPlayer(PetService.Owner(self)));
                State.ClassAudio.CreateScaled(attack.m_hitEffect, point, Quaternion.identity, null, 1f, -1, State.ClassAudio.IsLocalPlayer(PetService.Owner(self)));

                Skills.SkillType skillType = weapon.m_shared.m_skillType;
                float skillFactor = self.GetRandomSkillFactor(skillType);
                HitData hit = new HitData();
                hit.m_toolTier = (short)weapon.m_shared.m_toolTier;
                hit.m_statusEffectHash = weapon.m_shared.m_attackStatusEffect != null && (weapon.m_shared.m_attackStatusEffectChance == 1f || Random.Range(0f, 1f) < weapon.m_shared.m_attackStatusEffectChance) ? weapon.m_shared.m_attackStatusEffect.NameHash() : 0;
                hit.m_skillLevel = self.GetSkillLevel(weapon.m_shared.m_skillType);
                hit.m_itemLevel = (short)weapon.m_quality;
                hit.m_itemWorldLevel = (byte)weapon.m_worldLevel;
                hit.m_pushForce = weapon.m_shared.m_attackForce * skillFactor * attack.m_forceMultiplier;
                hit.m_backstabBonus = weapon.m_shared.m_backstabBonus;
                hit.m_staggerMultiplier = attack.m_staggerMultiplier;
                hit.m_dodgeable = weapon.m_shared.m_dodgeable;
                hit.m_blockable = weapon.m_shared.m_blockable;
                hit.m_skill = skillType;
                hit.m_skillRaiseAmount = attack.m_raiseSkillAmount;
                hit.m_damage = weapon.GetDamage();
                hit.m_point = point;
                Vector3 dir = point - swingPoint;
                dir.y = 0f;
                hit.m_dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : flat;
                hit.m_hitCollider = collider;
                hit.SetAttacker(self);
                hit.m_hitType = HitData.HitType.EnemyHit;
                hit.m_healthReturn = attack.m_attackHealthReturnHit;
                hit.m_eitrAdd = attack.m_attackEitrAdd;
                hit.m_variant = weapon.m_shared.m_hitVariant;
                ModifyDamage(attack, self, hit, skillFactor);
                SpawnOnHit(attack, self, weapon, target.gameObject);
                if (attack.m_attackChainLevels > 1 && chainLevelRef(attack) == attack.m_attackChainLevels - 1)
                {
                    hit.m_damage.Modify(attack.m_lastChainDamageMultiplier);
                    hit.m_pushForce *= 1.2f;
                }

                self.GetSEMan().ModifyAttack(skillType, ref hit);
                target.Damage(hit);
                if (attack.m_attackHealthReturnHit > 0f)
                {
                    self.Heal(attack.m_attackHealthReturnHit);
                }

                if (attack.m_attackEitrAdd > 0f)
                {
                    self.AddEitr(attack.m_attackEitrAdd);
                }
            }

            if (hitCount > 0)
            {
                self.AddNoise(attack.m_attackHitNoise);
                if (weapon.m_shared.m_spawnOnHit != null)
                {
                    Object.Instantiate(weapon.m_shared.m_spawnOnHit, hitSum / hitCount, facing).GetComponent<IProjectile>()?.Setup(self, Vector3.zero, attack.m_attackHitNoise, null, weapon, null);
                }
            }
        }
    }

    /// <summary>Sends Big Bones' sword swings through his own swing box instead of the vanilla melee rays.</summary>
    [HarmonyPatch(typeof(Attack), nameof(Attack.DoMeleeAttack))]
    public static class BigBonesSwingPatch
    {
        /// <summary>
        /// Runs the Big Bones swing box when the attacker is Big Bones, and leaves every other attack alone.
        /// </summary>
        /// <param name="__instance">The attack being resolved.</param>
        /// <returns>False when Big Bones' swing was handled here.</returns>
        public static bool Prefix(Attack __instance)
        {
            Humanoid attacker = __instance != null ? BigBonesSwing.characterRef(__instance) : null;
            if (attacker == null || attacker is Player || !BigBones.Is(attacker))
            {
                return true;
            }

            if (__instance.m_attackType == Attack.AttackType.Projectile || __instance.m_attackType == Attack.AttackType.None)
            {
                return true;
            }

            BigBonesSwing.Strike(__instance);
            return false;
        }
    }
}
