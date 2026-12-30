using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Drake Form's attack. It has no melee swing: the attack keys spit a weak volley of the drake's frost shards.
    /// </summary>
    public static class DrakeBreath
    {
        internal static void CollectDownedTimer(System.Collections.Generic.Dictionary<string, float> timers)
        {
            if (readyAt > 0f)
            {
                timers["@drake"] = readyAt;
            }
        }

        internal static void WriteDownedTimer(float value)
        {
            readyAt = value;
        }

        private const float Cooldown = 2f;
        private const int Shards = 3;
        private const float BaseDamage = 10f;
        private const float Spread = 2f;
        private static float readyAt;

        /// <summary>
        /// The frost damage of one whole volley. It grows gently with level.
        /// </summary>
        /// <param name="player">The druid, or null for the base number.</param>
        /// <returns>The total damage if every shard hits.</returns>
        public static float Damage(Player player)
        {
            return player == null ? BaseDamage : BaseDamage * SkillMath.Power(player) * SkillMath.GrowthMild(player) * NatureSkill.Factor(player);
        }

        /// <summary>Clears the drake breath volley cooldown so the next attack can spit right away.</summary>
        public static void ResetCooldown()
        {
            readyAt = 0f;
            DownedCooldowns.Sync();
        }

        private static void Spit(Player player)
        {
            if (Time.time < readyAt || ZNetScene.instance == null || player.IsDead() || player.InDodge() || player.IsStaggering() || player.IsKnockedBack())
            {
                return;
            }

            Attack attack = FrostAttack();
            GameObject prefab = attack != null ? attack.m_attackProjectile : ZNetScene.instance.GetPrefab("staff_iceshard_projectile");
            if (prefab == null || prefab.GetComponent<Projectile>() == null)
            {
                return;
            }

            readyAt = Time.time + Cooldown;
            player.FaceLookDirection();
            Vector3 aim = player.GetLookDir().normalized;
            Vector3 from = player.GetEyePoint() + (aim * 1.2f);
            float speed = attack != null && attack.m_projectileVel > 1f ? attack.m_projectileVel : 25f;
            if (attack != null)
            {
                State.ClassAudio.CreateScaled(attack.m_startEffect, from, Quaternion.LookRotation(aim), null, 1f, -1, State.ClassAudio.IsLocalPlayer(player));
                State.ClassAudio.CreateScaled(attack.m_triggerEffect, from, Quaternion.LookRotation(aim), null, 1f, -1, State.ClassAudio.IsLocalPlayer(player));
                State.ClassAudio.CreateScaled(attack.m_burstEffect, from, Quaternion.LookRotation(aim), null, 1f, -1, State.ClassAudio.IsLocalPlayer(player));
            }

            float each = Damage(player) / Shards;
            for (int i = 0; i < Shards; i++)
            {
                Vector3 way = Quaternion.Euler(Random.Range(-Spread, Spread), Random.Range(-Spread, Spread), 0f) * aim;
                GameObject shard = Object.Instantiate(prefab, from, Quaternion.LookRotation(way));
                HitData hit = new HitData();
                hit.m_damage.m_frost = each;
                hit.m_pushForce = 5f;
                hit.m_backstabBonus = 1f;
                hit.m_blockable = true;
                hit.m_dodgeable = true;
                hit.m_ranged = true;
                hit.m_skill = Skills.SkillType.None;
                hit.m_hitType = HitData.HitType.PlayerHit;
                hit.SetAttacker(player);
                shard.GetComponent<Projectile>().Setup(player, way * speed, -1f, hit, null, null);
            }

            ShapeBody.Bite(player);
        }

        // The drake's own ranged attack, read from the game so its projectile and sounds match.
        internal static Attack FrostAttack()
        {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Hatchling") : null;
            Humanoid drake = prefab != null ? prefab.GetComponent<Humanoid>() : null;
            if (drake == null)
            {
                return null;
            }

            Attack found = Shooting(drake.m_defaultItems) ?? Shooting(drake.m_randomWeapon);
            if (found == null && drake.m_unarmedWeapon != null)
            {
                found = Shooting(new GameObject[] { drake.m_unarmedWeapon.gameObject });
            }

            return found;
        }

        private static Attack Shooting(GameObject[] items)
        {
            if (items == null)
            {
                return null;
            }

            for (int i = 0; i < items.Length; i++)
            {
                ItemDrop item = items[i] != null ? items[i].GetComponent<ItemDrop>() : null;
                Attack attack = item != null ? item.m_itemData.m_shared.m_attack : null;
                if (attack != null && attack.m_attackProjectile != null && attack.m_attackProjectile.GetComponent<Projectile>() != null)
                {
                    return attack;
                }
            }

            return null;
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
        private static class AttackPatch
        {
            /// <summary>
            /// Replaces every swing in Drake Form with the frost spit.
            /// </summary>
            /// <param name="__instance">The character trying to attack.</param>
            /// <param name="__result">False in Drake Form, since no weapon attack starts.</param>
            /// <returns>False in Drake Form, so the game starts no swing.</returns>
            private static bool Prefix(Humanoid __instance, ref bool __result)
            {
                Player player = __instance as Player;
                if (player == null || player != Player.m_localPlayer || !DrakeControls.IsDrake(player))
                {
                    return true;
                }

                Spit(player);
                __result = false;
                return false;
            }
        }
    }
}
