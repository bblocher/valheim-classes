using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
    public static class KillXpPatch
    {
        public static void Postfix(Character __instance)
        {
            if (__instance == null || __instance.IsPlayer() || ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            HitData lastHit = GameRefs.LastHit(__instance);
            if (lastHit == null)
            {
                return;
            }

            Character attacker = lastHit.GetAttacker();
            Player player = attacker as Player;
            if (player == null)
            {
                player = PetService.Owner(attacker);
            }

            if (player == null)
            {
                return;
            }

            int gained = Experience.ForKill(player, __instance);
            if (gained > 0)
            {
                Progress.AddKillXp(player, gained);
            }
            float killHeal = SkillMath.Stat(player, "killHeal");
            if (killHeal > 0f)
            {
                player.Heal(killHeal, true);
            }

            float killSta = SkillMath.Stat(player, "killSta");
            if (killSta > 0f)
            {
                player.AddStamina(killSta);
            }

            float killEitr = SkillMath.Stat(player, "killEitr");
            if (killEitr > 0f)
            {
                player.AddEitr(killEitr);
            }
            ZNetView view = GameRefs.View(player);
            if (gained > 0 && player != Player.m_localPlayer && view != null && view.GetZDO() != null && ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(view.GetZDO().GetOwner(), "VC_XP", gained);
            }
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.GetMaxHealth))]
    public static class HealthPatch
    {
        /// <summary>
        /// Flat class health for bard and beastlord, whose level 1 skills are not passive stat rows.
        /// </summary>
        /// <param name="player">The player whose max health is being read.</param>
        /// <returns>The class health bonus after level growth and armor penalty, or 0.</returns>
        private static float MissingPassiveHealth(Player player)
        {
            string classId = ClassSave.GetClassId(player);
            float basis = 0f;
            if (classId == "bard")
            {
                basis = 10f;
            }
            else if (classId == "beastlord")
            {
                basis = 15f;
            }

            if (basis <= 0f)
            {
                return 0f;
            }

            return basis * SkillMath.Power(player) * SkillMath.Growth(player);
        }

        public static void Postfix(Character __instance, ref float __result)
        {
            Player player = __instance as Player;
            if (player == null)
            {
                ClassStatus petPack = Statuses.Find(__instance, PackStrength.Status);
                if (petPack != null)
                {
                    __result += petPack.HealthAdd;
                }

                return;
            }

            if (GameRefs.IsDummy(player))
            {
                return;
            }

            __result += Progress.AttributePoints(player, "con") * 1.2f;
            __result += SkillMath.Stat(player, "health");
            __result += MissingPassiveHealth(player);
            __result += SkillMath.Aura(player, "healthAura");
            ClassStatus shape = Statuses.Find(player, "vc_shape");
            if (shape != null)
            {
                __result += shape.HealthAdd;
            }

            ClassStatus pack = Statuses.Find(player, PackStrength.Status);
            if (pack != null)
            {
                __result += pack.HealthAdd;
            }
            float mul = SkillMath.Stat(player, "healthMul");
            if (mul > 0f)
            {
                __result *= mul;
            }
        }
    }

    /// <summary>
    /// Moves the live pool to match a point that was just spent or removed.
    /// </summary>
    public static class AttributeSpend
    {
        /// <summary>
        /// Raises current health, stamina, or eitr when those points are bought, and clamps health when constitution is removed.
        /// </summary>
        /// <param name="player">The local player who spent the point.</param>
        /// <param name="id">Attribute id, such as con.</param>
        /// <param name="delta">Points just added. Negative when a point is removed.</param>
        public static void Apply(Player player, string id, int delta)
        {
            if (player == null || delta == 0)
            {
                return;
            }

            if (id == "con")
            {
                float health = player.GetHealth();
                if (delta > 0)
                {
                    health += delta * 1.2f;
                }

                float max = player.GetMaxHealth();
                if (health > max)
                {
                    health = max;
                }

                if (health < 1f)
                {
                    health = 1f;
                }

                player.SetHealth(health);
            }
            else if (id == "agi" && delta > 0)
            {
                player.AddStamina(delta * 0.6f);
                RefreshStamina(player, delta * 0.6f);
            }
            else if (id == "wis" && delta > 0)
            {
                player.AddEitr(delta);
                RefreshEitr(player, delta);
            }
        }

        private static void RefreshStamina(Player player, float added)
        {
            float bonus = MaxStaminaPatch.Bonus(player);
            float food = player.GetMaxStamina() - bonus + added;
            player.SetMaxStamina(Mathf.Max(0f, food), false);
        }

        private static readonly MethodInfo setMaxEitr = AccessTools.Method(typeof(Player), "SetMaxEitr", new[] { typeof(float), typeof(bool) });

        /// <summary>
        /// Rewrites the stored eitr max so the wisdom point is included.
        /// SetMaxEitr is private in the live game, so a direct call throws and the attribute sheet never redraws.
        /// </summary>
        /// <param name="player">The player whose eitr max is refreshing.</param>
        /// <param name="added">Eitr just granted by the new points.</param>
        private static void RefreshEitr(Player player, float added)
        {
            float bonus = MaxEitrPatch.Bonus(player);
            float food = player.GetMaxEitr() - bonus + added;
            if (setMaxEitr != null)
            {
                setMaxEitr.Invoke(player, new object[] { Mathf.Max(0f, food), false });
            }
        }
    }

    /// <summary>
    /// Vanilla writes the food total into max health, then cuts current health down to that number.
    /// Class health lives on top of the food total, so that cut deleted heals and constitution.
    /// </summary>
    [HarmonyPatch(typeof(Character), nameof(Character.SetMaxHealth))]
    public static class MaxHealthClampPatch
    {
        /// <summary>
        /// Stores the food total, then clamps current health to the full max instead of the food total.
        /// </summary>
        /// <param name="__instance">The character whose max health is being refreshed.</param>
        /// <param name="health">Food plus base health, without class or constitution bonus.</param>
        /// <returns>False for players, so the vanilla clamp does not run.</returns>
        public static bool Prefix(Character __instance, float health)
        {
            Player player = __instance as Player;
            if (player == null)
            {
                return true;
            }

            ZNetView view = GameRefs.View(player);
            if (view != null && view.GetZDO() != null)
            {
                view.GetZDO().Set(ZDOVars.s_maxHealth, health);
            }

            float cap = player.GetMaxHealth();
            if (player.GetHealth() > cap)
            {
                player.SetHealth(cap);
            }

            return false;
        }
    }

    /// <summary>
    /// Folds agility and stamina auras into the stored max so the food tick cannot clamp them off.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.SetMaxStamina))]
    public static class MaxStaminaPatch
    {
        /// <summary>
        /// Adds agility and aura stamina to the food total before it is stored.
        /// </summary>
        /// <param name="__instance">The player whose stamina max is refreshing.</param>
        /// <param name="stamina">Food plus base stamina.</param>
        public static void Prefix(Player __instance, ref float stamina)
        {
            if (__instance == null || GameRefs.IsDummy(__instance))
            {
                return;
            }

            stamina += Bonus(__instance);
        }

        /// <summary>
        /// Stamina added on top of food: 0.6 per agility, plus any stamina aura.
        /// </summary>
        /// <param name="player">The player to measure.</param>
        /// <returns>Bonus stamina that should sit in the stored max.</returns>
        internal static float Bonus(Player player)
        {
            return (Progress.AttributePoints(player, "agi") * 0.6f) + SkillMath.Aura(player, "staminaAuraPool");
        }
    }

    /// <summary>
    /// Folds wisdom and the class eitr portion into the stored max.
    /// Without this, the food tick clamps eitr back to food and it counts up again.
    /// The class portion is a flat 15 for Wizard, Magician, Enchanter, and Necromancer, and a flat 10 for Cleric, Druid, Shaman, and Paladin. Food and wisdom still add.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.SetMaxEitr))]
    public static class MaxEitrPatch
    {
        /// <summary>
        /// Adds wisdom and the class eitr portion to the food total before it is stored.
        /// </summary>
        /// <param name="__instance">The player whose eitr max is refreshing.</param>
        /// <param name="eitr">Eitr from food only.</param>
        public static void Prefix(Player __instance, ref float eitr)
        {
            if (__instance == null || GameRefs.IsDummy(__instance))
            {
                return;
            }

            eitr += Bonus(__instance);
        }

        /// <summary>
        /// Eitr added on top of food: 1 per wisdom, plus the class portion.
        /// A class with an eitr spell gets a flat innate amount: 15 for Wizard, Magician, Enchanter, and Necromancer, 10 for the others.
        /// Class stats and eitr auras cannot raise or lower it.
        /// A class with no eitr spell keeps its stat and aura.
        /// </summary>
        /// <param name="player">The player to measure.</param>
        /// <returns>Bonus eitr that should sit in the stored max.</returns>
        internal static float Bonus(Player player)
        {
            string classId = ClassSave.GetClassId(player);
            float fromClass = SkillCast.CastsWithEitr(classId)
                ? SkillCast.InnateClassEitr(classId)
                : SkillMath.Stat(player, "eitr") + SkillMath.Aura(player, "eitrAuraPool");
            // Sacred Flame costs 10 eitr at level 2, so Paladin base eitr is at least 10 through level 18.
            // From level 19 the innate class eitr curve applies unchanged.
            if (classId == "paladin" && Progress.GetLevel(player) <= 18)
            {
                fromClass = Mathf.Max(SkillCast.MinorInnateEitr, fromClass);
            }

            return Progress.AttributePoints(player, "wis") + fromClass;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetMaxCarryWeight))]
    public static class CarryPatch
    {
        public static void Postfix(Player __instance, ref float __result)
        {
            __result += Progress.AttributePoints(__instance, "str") * 1f;
            ClassStatus shape = Statuses.Find(__instance, "vc_shape");
            if (shape != null)
            {
                __result += shape.CarryAdd;
            }

            __result += BeastCompanions.CarryBonus(__instance);
            __result += SkillMath.Stat(__instance, "bardCarry");
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetJogSpeedFactor))]
    public static class JogSpeedPatch
    {
        public static void Postfix(Player __instance, ref float __result)
        {
            MoveMath.ApplySpeed(__instance, ref __result);
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetRunSpeedFactor))]
    public static class RunSpeedPatch
    {
        public static void Postfix(Player __instance, ref float __result)
        {
            MoveMath.ApplySpeed(__instance, ref __result);
        }
    }

    internal static class MoveMath
    {
        public static void ApplySpeed(Player player, ref float result)
        {
            if (player == null)
            {
                return;
            }

            float extra = SkillMath.Stat(player, "speed") + SongSpeed(player);
            if (player.IsCrouching() || player.IsSneaking())
            {
                extra += SkillMath.Stat(player, "sneak");
            }

            result *= 1f + (Progress.AttributePoints(player, "agi") * 0.002f) + extra;
            if (player.IsRiding())
            {
                result *= 1f + (Progress.SecondaryRank(player, "handler") * 0.03f);
            }

            EaseEncumber(player, ref result);
        }

        public static float SongSpeed(Player player)
        {
            return DamagePatch.SongAmount(player, "speed");
        }

        public static void EaseEncumber(Player player, ref float result)
        {
            int rank = Progress.SecondaryRank(player, "packer");
            if (rank <= 0 || player.GetInventory() == null)
            {
                return;
            }

            if (player.GetInventory().GetTotalWeight() > player.GetMaxCarryWeight())
            {
                result = Mathf.Lerp(result, 1f, rank * 0.04f);
            }
        }
    }

    /// <summary>
    /// Mounts move with the creature's run speed, not the rider's, so Handler scales the ridden creature.
    /// </summary>
    [HarmonyPatch(typeof(Character), "GetRunSpeedFactor")]
    public static class MountSpeedPatch
    {
        /// <summary>Speeds a mount ridden by a Handler.</summary>
        /// <param name="__instance">The creature whose run speed is being calculated.</param>
        /// <param name="__result">The run speed factor.</param>
        public static void Postfix(Character __instance, ref float __result)
        {
            if (__instance == null || __instance is Player || !__instance.HaveRider() || GameRefs.Players == null)
            {
                return;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player == null || !player.IsRiding())
                {
                    continue;
                }

                IDoodadController doodad = player.GetDoodadController();
                if (doodad == null || doodad.GetControlledComponent() != __instance)
                {
                    continue;
                }

                int rank = Progress.SecondaryRank(player, "handler");
                if (rank > 0)
                {
                    __result *= 1f + (rank * 0.03f);
                }

                return;
            }
        }
    }

    /// <summary>
    /// Encumbered movement replaces the jog speed with crouch speed, so Packer scales movement after that replacement.
    /// </summary>
    [HarmonyPatch(typeof(Humanoid), "GetAttackSpeedFactorMovement")]
    public static class PackerEncumberedPatch
    {
        /// <summary>Moves overweight speed toward normal speed.</summary>
        /// <param name="__instance">The character whose movement speed is being calculated.</param>
        /// <param name="__result">The movement speed factor.</param>
        public static void Postfix(Character __instance, ref float __result)
        {
            Player player = __instance as Player;
            if (player == null || !player.IsEncumbered() || !player.IsOnGround() || player.m_crouchSpeed <= 0f)
            {
                return;
            }

            int rank = Progress.SecondaryRank(player, "packer");
            if (rank <= 0)
            {
                return;
            }

            float normal = player.m_speed * (1f + player.GetEquipmentMovementModifier());
            float desired = Mathf.Lerp(player.m_crouchSpeed, normal, Mathf.Clamp01(rank * 0.04f));
            __result *= desired / player.m_crouchSpeed;
        }
    }

    /// <summary>
    /// Strength eases the movement speed lost to heavy armor and weapons while jogging.
    /// </summary>
    [HarmonyPatch(typeof(Player), "GetJogSpeedFactor")]
    public static class StrengthJogPenaltyPatch
    {
        /// <summary>
        /// Replaces the jog speed's equipment penalty with the penalty Strength leaves.
        /// </summary>
        /// <param name="__instance">The player whose jog speed is being calculated.</param>
        /// <param name="__result">The jog speed factor.</param>
        public static void Postfix(Player __instance, ref float __result)
        {
            StrengthArmor.Ease(__instance, ref __result, 1f);
        }
    }

    /// <summary>
    /// Strength eases the movement speed lost to heavy armor and weapons while running.
    /// </summary>
    [HarmonyPatch(typeof(Player), "GetRunSpeedFactor")]
    public static class StrengthRunPenaltyPatch
    {
        /// <summary>
        /// Replaces the run speed's equipment penalty with the penalty Strength leaves. Running applies the penalty 1.5 times.
        /// </summary>
        /// <param name="__instance">The player whose run speed is being calculated.</param>
        /// <param name="__result">The run speed factor.</param>
        public static void Postfix(Player __instance, ref float __result)
        {
            StrengthArmor.Ease(__instance, ref __result, 1.5f);
        }
    }

    /// <summary>
    /// Each point of Strength removes 0.15 percentage points of the movement speed penalty from equipped armor and weapons.
    /// The penalty only shrinks toward zero: it never becomes a speed bonus, and a positive equipment modifier is left alone.
    /// Only jog and run speed change, so the stamina costs that also read the equipment movement modifier stay as they are.
    /// </summary>
    internal static class StrengthArmor
    {
        private const float ReliefPerStrength = 0.0015f;

        /// <summary>
        /// Scales a speed factor from the vanilla equipment penalty to the penalty left after Strength.
        /// </summary>
        /// <param name="player">The player whose speed is being calculated.</param>
        /// <param name="result">The speed factor to adjust.</param>
        /// <param name="weight">How many times the speed formula applies the equipment penalty: 1 for jogging, 1.5 for running.</param>
        public static void Ease(Player player, ref float result, float weight)
        {
            if (player == null)
            {
                return;
            }

            float penalty = player.GetEquipmentMovementModifier();
            if (penalty >= 0f)
            {
                return;
            }

            int strength = Progress.AttributePoints(player, "str");
            if (strength <= 0)
            {
                return;
            }

            float eased = Eased(player, penalty);
            float before = 1f + (penalty * weight);
            float after = 1f + (eased * weight);
            if (before <= 0.01f)
            {
                return;
            }

            result *= after / before;
        }

        /// <summary>
        /// Returns the equipment movement modifier left after Strength eases a negative penalty toward zero.
        /// </summary>
        /// <param name="player">The player whose Strength is counted.</param>
        /// <param name="modifier">The equipment movement modifier, where a negative value is a speed penalty.</param>
        /// <returns>The modifier after Strength, never above zero when it started negative.</returns>
        public static float Eased(Player player, float modifier)
        {
            if (player == null || modifier >= 0f)
            {
                return modifier;
            }

            int strength = Progress.AttributePoints(player, "str");
            if (strength <= 0)
            {
                return modifier;
            }

            return Mathf.Min(0f, modifier + (strength * ReliefPerStrength));
        }
    }

    /// <summary>
    /// The item tooltip's "(Total: ...%)" for movement speed reads the summed equipment modifier directly,
    /// not GetEquipmentMovementModifier, so it shows the total left after Strength eases the penalty.
    /// </summary>
    [HarmonyPatch(typeof(Player), "GetEquipmentModifierPlusSE")]
    public static class StrengthTooltipPatch
    {
        /// <summary>
        /// Eases the movement speed total (modifier index 0) shown in item tooltips by the player's Strength.
        /// </summary>
        /// <param name="__instance">The player viewing the tooltip.</param>
        /// <param name="index">The equipment modifier index; 0 is the movement speed modifier.</param>
        /// <param name="__result">The total modifier shown as the tooltip total.</param>
        public static void Postfix(Player __instance, int index, ref float __result)
        {
            if (index == 0)
            {
                __result = StrengthArmor.Eased(__instance, __result);
            }
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetEquipmentSwimStaminaModifier))]
    public static class SwimStaminaPatch
    {
        public static void Postfix(Player __instance, ref float __result)
        {
            __result -= Progress.SecondaryRank(__instance, "sailor") * 0.03f;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetEquipmentRunStaminaModifier))]
    public static class RunStaminaPatch
    {
        public static void Postfix(Player __instance, ref float __result)
        {
            __result -= Progress.SecondaryRank(__instance, "athlete") * 0.025f;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetEquipmentJumpStaminaModifier))]
    public static class JumpStaminaPatch
    {
        public static void Postfix(Player __instance, ref float __result)
        {
            __result -= Progress.SecondaryRank(__instance, "athlete") * 0.025f;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.EatFood))]
    public static class EatFoodPatch
    {
        public static void Postfix(Player __instance, ItemDrop.ItemData item, bool __result)
        {
            List<Player.Food> foods = __instance.GetFoods();
            if (!__result || foods == null || foods.Count == 0 || item == null || item.m_shared == null)
            {
                return;
            }

            CookBonus.RememberEaten(__instance, item);
            FoodScale.Apply(__instance);
            Player.Food food = null;
            for (int i = 0; i < foods.Count; i++)
            {
                Player.Food candidate = foods[i];
                if (candidate != null && candidate.m_item != null && candidate.m_item.m_shared != null && candidate.m_item.m_shared.m_name == item.m_shared.m_name)
                {
                    food = candidate;
                    break;
                }
            }

            if (food == null || food.m_item == null || food.m_item.m_shared == null)
            {
                return;
            }

            float life = 1f + (Progress.SecondaryRank(__instance, "survivor") * 0.05f) + SkillMath.Stat(__instance, "food");
            food.m_time = food.m_item.m_shared.m_foodBurnTime * life;
        }
    }

    /// <summary>
    /// UpdateFood rewrites each food's health, stamina, and eitr from the item every second, so the stamped Cook bonus is reapplied afterwards, keeping the food's decay.
    /// </summary>
    [HarmonyPatch(typeof(Player), "UpdateFood")]
    public static class CookFoodTickPatch
    {
        /// <summary>Reapplies the Cook bonus stamped on each eaten food.</summary>
        /// <param name="__instance">The player whose food was updated.</param>
        public static void Postfix(Player __instance)
        {
            FoodScale.Apply(__instance);
            FoodScale.RefreshMax(__instance);
        }
    }

    /// <summary>
    /// Camp extends Rested. The first Rested application goes through Setup, which calls UpdateTTL and never calls ResetTime.
    /// </summary>
    [HarmonyPatch(typeof(SE_Rested), "UpdateTTL")]
    public static class RestedPatch
    {
        /// <summary>Records the remaining rested time before the comfort duration is refreshed.</summary>
        /// <param name="__instance">The rested effect.</param>
        /// <param name="__state">The time to live before the refresh.</param>
        public static void Prefix(SE_Rested __instance, out float __state)
        {
            __state = __instance != null ? __instance.m_ttl : 0f;
        }

        /// <summary>Extends rested time only when the refresh actually set a new duration, so the bonus does not compound.</summary>
        /// <param name="__instance">The rested effect.</param>
        /// <param name="__state">The time to live before the refresh.</param>
        public static void Postfix(SE_Rested __instance, float __state)
        {
            if (__instance == null || __instance.m_ttl == __state)
            {
                return;
            }

            Player player = Player.m_localPlayer;
            if (player == null || __instance.m_character != player)
            {
                return;
            }

            float extra = Progress.SecondaryRank(player, "camp") * 0.05f;
            __instance.m_ttl *= 1f + extra;
        }
    }

    public static class FoodScale
    {
        private static readonly System.Reflection.MethodInfo setMaxEitr = HarmonyLib.AccessTools.Method(typeof(Player), "SetMaxEitr", new[] { typeof(float), typeof(bool) });

        /// <summary>
        /// Writes max health, stamina, and eitr from the scaled food values.
        /// </summary>
        /// <param name="player">The player whose food was scaled.</param>
        public static void RefreshMax(Player player)
        {
            if (player == null)
            {
                return;
            }

            List<Player.Food> foods = player.GetFoods();
            if (foods == null)
            {
                return;
            }

            float hp = player.GetBaseFoodHP();
            float stamina = player.m_baseStamina;
            float eitr = 0f;
            foreach (Player.Food food in foods)
            {
                if (food == null)
                {
                    continue;
                }

                hp += food.m_health;
                stamina += food.m_stamina;
                eitr += food.m_eitr;
            }

            player.SetMaxHealth(hp, false);
            player.SetMaxStamina(stamina, false);
            if (setMaxEitr != null)
            {
                setMaxEitr.Invoke(player, new object[] { eitr, false });
            }
        }

        public static void Apply(Player player)
        {
            if (player == null)
            {
                return;
            }

            List<Player.Food> foods = player.GetFoods();
            if (foods == null)
            {
                return;
            }

            foreach (Player.Food food in foods)
            {
                if (food.m_item == null || food.m_item.m_shared == null)
                {
                    continue;
                }

                float cook = 1f + (CookBonus.EatenRank(player, food) * 0.02f);
                ItemDrop.ItemData.SharedData shared = food.m_item.m_shared;
                // Keep the game's own decay over the food's life. Writing the full value back undid that decay,
                // so the once-a-second food tick set the max from the decayed food and clamped current eitr down,
                // and the restored full max then left eitr below max until it regenerated.
                float burn = shared.m_foodBurnTime;
                float decay = burn > 0f ? Mathf.Pow(Mathf.Clamp01(food.m_time / burn), 0.3f) : 1f;
                food.m_health = shared.m_food * decay * cook;
                food.m_stamina = shared.m_foodStamina * decay * cook;
                food.m_eitr = shared.m_foodEitr * decay * cook;
            }
        }
    }
}
