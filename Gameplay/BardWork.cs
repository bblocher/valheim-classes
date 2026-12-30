using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // Toil Chant, the Bard's work song. Each hook reads the songs this machine hears and changes only the
    // local player's own work. The song value is the speed bonus; the stamina cut follows from it.
    internal static class BardWork
    {
        internal const float MaxSpeed = 0.55f;
        internal const float CutPerSpeed = 1.2f;
        internal const float MaxCut = MaxSpeed * CutPerSpeed;
        private const float HoldRepeat = 0.2f;

        private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
        private static readonly Collider[] hits = new Collider[64];
        private static readonly List<Character> near = new List<Character>();
        private static int mask;
        private static Attack judged;
        private static bool judgedWork;
        private static float reelCut;

        internal static float Cut(float speed)
        {
            return Mathf.Clamp(speed * CutPerSpeed, 0f, MaxCut);
        }

        private static float Speed(Character who)
        {
            if (BardKit.All.Count == 0 || who == null || who != Player.m_localPlayer)
            {
                return 0f;
            }

            return Mathf.Clamp(BardKit.Amount((Player)who, BardKit.Work), 0f, MaxSpeed);
        }

        // ---- Swings ----

        /// <summary>Extra swing speed for the local player's current swing when that swing is work.</summary>
        internal static float SwingBonus(Player player)
        {
            float speed = Speed(player);
            if (speed <= 0f)
            {
                return 0f;
            }

            Attack attack = CurrentAttack(player);
            return attack != null && !attack.IsDone() && WorkSwing(player, attack) ? speed : 0f;
        }

        // ---- Warband Cadence ----

        private static float Haste(Character who)
        {
            if (BardKit.All.Count == 0 || who == null || who != Player.m_localPlayer)
            {
                return 0f;
            }

            return Mathf.Clamp(BardKit.Amount((Player)who, BardKit.Haste), 0f, BardKit.MaxHaste);
        }

        /// <summary>
        /// Extra attack speed from Warband Cadence for the local player's current attack.
        /// Work swings are left to Toil Chant, so the two songs never add together.
        /// </summary>
        /// <param name="player">The local player who is attacking.</param>
        internal static float HasteBonus(Player player)
        {
            float speed = Haste(player);
            if (speed <= 0f)
            {
                return 0f;
            }

            Attack attack = CurrentAttack(player);
            if (attack == null || attack.IsDone())
            {
                return 0f;
            }

            ItemDrop.ItemData weapon = attack.GetWeapon();
            if (weapon != null && weapon.m_shared != null && (weapon.m_shared.m_tamedOnly || weapon.m_shared.m_buildPieces != null))
            {
                return 0f;
            }

            return WorkSwing(player, attack) ? 0f : speed;
        }

        // Bow draw and crossbow reload run on real seconds, so the animator speed alone does not shorten them.
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.GetAttackDrawPercentage))]
        private static class DrawPatch
        {
            private static void Postfix(Humanoid __instance, ref float __result)
            {
                if (__result <= 0f || __result >= 1f)
                {
                    return;
                }

                float speed = Haste(__instance);
                if (speed <= 0f)
                {
                    return;
                }

                ItemDrop.ItemData weapon = __instance.GetCurrentWeapon();
                if (weapon != null && weapon.m_shared != null && weapon.m_shared.m_attack != null && weapon.m_shared.m_attack.m_bowDraw)
                {
                    __result = Mathf.Clamp01(__result * (1f + speed));
                }
            }
        }

        [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetWeaponLoadingTime))]
        private static class ReloadPatch
        {
            private static void Postfix(ItemDrop.ItemData __instance, ref float __result)
            {
                if (__result <= 0f || __instance == null || __instance.m_shared == null || __instance.m_shared.m_attack == null
                    || !__instance.m_shared.m_attack.m_requiresReload || __instance.m_shared.m_skillType != Skills.SkillType.Crossbows)
                {
                    return;
                }

                float speed = Haste(Player.m_localPlayer);
                if (speed > 0f)
                {
                    __result /= 1f + speed;
                }
            }
        }

        private static bool WorkSwing(Player player, Attack attack)
        {
            if (!ReferenceEquals(attack, judged))
            {
                judged = attack;
                judgedWork = Judge(player, attack);
            }

            return judgedWork;
        }

        private static bool Judge(Player player, Attack attack)
        {
            ItemDrop.ItemData weapon = attack.GetWeapon();
            if (weapon == null || weapon.m_shared == null || weapon.m_shared.m_tamedOnly)
            {
                return false;
            }

            if (attack.m_attackType != Attack.AttackType.Horizontal && attack.m_attackType != Attack.AttackType.Vertical && attack.m_attackType != Attack.AttackType.Area)
            {
                return false;
            }

            Skills.SkillType skill = weapon.m_shared.m_skillType;
            if (skill == Skills.SkillType.Pickaxes || skill == Skills.SkillType.WoodCutting || skill == Skills.SkillType.Farming
                || skill == Skills.SkillType.Crafting || attack.m_harvest)
            {
                return true;
            }

            string prefab = weapon.m_dropPrefab != null ? weapon.m_dropPrefab.name : string.Empty;
            if (prefab == "Shovel" || prefab == "Scythe")
            {
                return true;
            }

            // An axe is also a weapon, so its swing counts only when it is aimed at wood with no foe in reach.
            if (attack.m_attackType == Attack.AttackType.Area || weapon.m_shared.m_damages.m_chop <= 0f
                || (skill != Skills.SkillType.Axes && attack.m_specialHitSkill != Skills.SkillType.WoodCutting))
            {
                return false;
            }

            float reach = Mathf.Max(1f, attack.m_attackRange) + Mathf.Max(0f, attack.m_attackRayWidth) + 0.4f;
            return !FoeNear(player, reach + 2f) && WoodAhead(player, reach, attack.m_attackAngle);
        }

        private static bool FoeNear(Player player, float radius)
        {
            near.Clear();
            Character.GetCharactersInRange(player.transform.position, radius, near);
            for (int i = 0; i < near.Count; i++)
            {
                Character c = near[i];
                if (c == null || c == player || c.IsDead() || CrowSwarm.IsCrow(c))
                {
                    continue;
                }

                if (c.IsPlayer())
                {
                    if (player.IsPVPEnabled() && c.IsPVPEnabled())
                    {
                        return true;
                    }

                    continue;
                }

                if (c.IsTamed() || SkillCast.FriendlyTo(player, c))
                {
                    continue;
                }

                if (BaseAI.IsEnemy(player, c))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool WoodAhead(Player player, float reach, float angle)
        {
            if (mask == 0)
            {
                mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "piece_nonsolid");
            }

            Transform body = player.transform;
            Vector3 forward = body.forward;
            forward.y = 0f;
            forward.Normalize();
            // The probe sits in front of the player and reaches down to logs and stumps.
            float half = reach * 0.5f;
            Vector3 center = body.position + (forward * half) + (Vector3.up * 0.6f);
            float radius = half + 0.2f + (Mathf.Clamp(angle, 0f, 120f) / 120f * 0.4f);
            int n = Physics.OverlapSphereNonAlloc(center, radius, hits, mask, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                Collider hit = hits[i];
                hits[i] = null;
                if (!found && hit != null)
                {
                    found = Wood(hit.GetComponentInParent<IDestructible>());
                }
            }

            return found;
        }

        private static bool Wood(IDestructible target)
        {
            if (target == null)
            {
                return false;
            }

            if (target is TreeBase || target is TreeLog)
            {
                return true;
            }

            Destructible d = target as Destructible;
            if (d == null || d.GetComponent<Piece>() != null)
            {
                return false;
            }

            if ((d.m_destructibleType & DestructibleType.Tree) != 0)
            {
                return true;
            }

            // Stumps, small trees, and fallen branches take chop damage best.
            HitData.DamageModifiers m = d.m_damages;
            if (m.m_chop == HitData.DamageModifier.Immune || m.m_chop == HitData.DamageModifier.Ignore)
            {
                return false;
            }

            return Weak(m.m_chop) || (Tough(m.m_slash) && Tough(m.m_blunt) && Tough(m.m_pierce));
        }

        private static bool Weak(HitData.DamageModifier m)
        {
            return m == HitData.DamageModifier.Weak || m == HitData.DamageModifier.VeryWeak || m == HitData.DamageModifier.SlightlyWeak;
        }

        private static bool Tough(HitData.DamageModifier m)
        {
            return m == HitData.DamageModifier.Immune || m == HitData.DamageModifier.Ignore || m == HitData.DamageModifier.VeryResistant || m == HitData.DamageModifier.Resistant;
        }

        [HarmonyPatch(typeof(Attack), "GetAttackStamina")]
        private static class SwingStaminaPatch
        {
            private static void Postfix(Attack __instance, Humanoid ___m_character, ref float __result)
            {
                if (__result <= 0f)
                {
                    return;
                }

                float speed = Speed(___m_character);
                if (speed <= 0f)
                {
                    return;
                }

                ItemDrop.ItemData weapon = __instance.GetWeapon();
                bool cast = weapon != null && weapon.m_shared != null && weapon.m_shared.m_skillType == Skills.SkillType.Fishing;
                if (cast || WorkSwing((Player)___m_character, __instance))
                {
                    __result *= 1f - Cut(speed);
                }
            }
        }

        // ---- Hammer, hoe, cultivator ----

        [HarmonyPatch(typeof(Player), "GetBuildStamina")]
        private static class BuildStaminaPatch
        {
            private static void Postfix(Player __instance, ref float __result)
            {
                float speed = __result > 0f ? Speed(__instance) : 0f;
                if (speed > 0f)
                {
                    __result *= 1f - Cut(speed);
                }
            }
        }

        // The shorter delays exist only while vanilla checks them.
        [HarmonyPatch(typeof(Player), "UpdatePlacement")]
        private static class BuildDelayPatch
        {
            private static void Prefix(Player __instance, out Vector3 __state)
            {
                __state = Vector3.zero;
                float speed = Speed(__instance);
                if (speed <= 0f)
                {
                    return;
                }

                __state = new Vector3(__instance.m_placeDelay, __instance.m_removeDelay, 1f);
                __instance.m_placeDelay /= 1f + speed;
                __instance.m_removeDelay /= 1f + speed;
            }

            private static void Finalizer(Player __instance, Vector3 __state)
            {
                if (__state.z > 0f && __instance != null)
                {
                    __instance.m_placeDelay = __state.x;
                    __instance.m_removeDelay = __state.y;
                }
            }
        }

        // ---- Picking ----

        // A single pick is instant. Holding the use key repeats every 0.2 seconds, and only that wait is shortened.
        [HarmonyPatch(typeof(Player), "Interact")]
        private static class PickPatch
        {
            private static void Prefix(Player __instance, GameObject go, bool hold, ref float ___m_lastHoverInteractTime, out float __state)
            {
                __state = float.NaN;
                if (!hold || go == null)
                {
                    return;
                }

                float speed = Speed(__instance);
                if (speed <= 0f || Time.time - ___m_lastHoverInteractTime >= HoldRepeat)
                {
                    return;
                }

                if (!(go.GetComponentInParent<Interactable>() is Pickable))
                {
                    return;
                }

                __state = ___m_lastHoverInteractTime;
                ___m_lastHoverInteractTime -= HoldRepeat - (HoldRepeat / (1f + speed));
            }

            private static void Finalizer(ref float ___m_lastHoverInteractTime, float __state)
            {
                if (!float.IsNaN(__state) && ___m_lastHoverInteractTime != Time.time)
                {
                    ___m_lastHoverInteractTime = __state;
                }
            }
        }

        // ---- Fishing ----

        [HarmonyPatch(typeof(FishingFloat), "FixedUpdate")]
        private static class ReelPatch
        {
            private static void Prefix(FishingFloat __instance, ZNetView ___m_nview, out Vector3 __state)
            {
                __state = Vector3.zero;
                reelCut = 0f;
                Player player = Player.m_localPlayer;
                float speed = Speed(player);
                if (speed <= 0f || ___m_nview == null || !___m_nview.IsValid() || !___m_nview.IsOwner()
                    || ___m_nview.GetZDO().GetLong(ZDOVars.s_rodOwner, 0L) != player.GetZDOID().UserID)
                {
                    return;
                }

                __state = new Vector3(__instance.m_pullLineSpeed, __instance.m_pullLineSpeedMaxSkill, 1f);
                __instance.m_pullLineSpeed *= 1f + speed;
                __instance.m_pullLineSpeedMaxSkill *= 1f + speed;
                reelCut = Cut(speed);
            }

            private static void Finalizer(FishingFloat __instance, Vector3 __state)
            {
                reelCut = 0f;
                if (__state.z > 0f && __instance != null)
                {
                    __instance.m_pullLineSpeed = __state.x;
                    __instance.m_pullLineSpeedMaxSkill = __state.y;
                }
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.UseStamina))]
        private static class ReelStaminaPatch
        {
            private static void Prefix(Player __instance, ref float v)
            {
                if (reelCut > 0f && v > 0f && __instance == Player.m_localPlayer)
                {
                    v *= 1f - reelCut;
                }
            }
        }

        // ---- Crafting ----

        [HarmonyPatch(typeof(InventoryGui), "UpdateRecipe")]
        private static class CraftPatch
        {
            private static void Prefix(Player player, ref float dt)
            {
                float speed = Speed(player);
                if (speed > 0f)
                {
                    dt *= 1f + speed;
                }
            }
        }
    }
}
