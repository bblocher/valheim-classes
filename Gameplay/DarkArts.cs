using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Dark Arts, the Necromancer's level 1 passive (formerly Deathly).
    /// Healing from other classes and health potions is reduced by min(100%, 30% x 80 / level).
    /// Food health regeneration is reduced by min(100%, 10% x 80 / level x 0.8), leaving any resting bonus on top of it.
    /// Natural and resting regeneration are otherwise untouched.
    /// Healing from the Necromancer's own lifestealing abilities is multiplied by 1 + 0.25 x level / 80.
    /// </summary>
    public static class DarkArts
    {
        private static int foodDepth;
        private static int ownDepth;

        private static bool Active(Character character)
        {
            Player player = character as Player;
            return player != null && ClassSave.GetClassId(player) == "necromancer" && Progress.GetLevel(player) >= 1;
        }

        private static float Level(Character character)
        {
            Player player = character as Player;
            return Mathf.Max(1, player != null ? Progress.GetLevel(player) : 1);
        }

        /// <summary>Marks the start of the food regeneration tick.</summary>
        public static void BeginFood()
        {
            foodDepth++;
        }

        /// <summary>Marks the end of the food regeneration tick.</summary>
        public static void EndFood()
        {
            foodDepth = Mathf.Max(0, foodDepth - 1);
        }

        /// <summary>Marks a heal from the Necromancer's own lifesteal, such as Lifetap, Vampiric Touch, Draining Essence, or Infect.</summary>
        public static void BeginOwn()
        {
            ownDepth++;
        }

        /// <summary>Ends a heal from the Necromancer's own lifesteal.</summary>
        public static void EndOwn()
        {
            ownDepth = Mathf.Max(0, ownDepth - 1);
        }

        /// <summary>The bonus a Necromancer gets on healing from their own spells.</summary>
        /// <param name="player">The Necromancer.</param>
        /// <returns>1 plus 25% at class level 80.</returns>
        internal static float OwnHealFactor(Player player)
        {
            return 1f + (0.25f * (Level(player) / 80f));
        }

        /// <summary>Adjusts a heal arriving on a Necromancer.</summary>
        /// <param name="character">The creature being healed.</param>
        /// <param name="hp">The heal amount.</param>
        /// <param name="showText">False for natural regeneration and quiet heals.</param>
        public static void Adjust(Character character, ref float hp, bool showText)
        {
            if (hp <= 0f || !Active(character))
            {
                return;
            }

            float level = Level(character);
            if (ownDepth > 0)
            {
                hp *= OwnHealFactor(character as Player);
                return;
            }

            if (foodDepth > 0)
            {
                float cut = Mathf.Min(1f, 0.10f * (80f / level) * 0.80f);
                float multiplier = 1f;
                if (character.GetSEMan() != null)
                {
                    character.GetSEMan().ModifyHealthRegen(ref multiplier);
                }

                if (multiplier > 1f)
                {
                    float basis = hp / multiplier;
                    hp = (basis * (1f - cut)) + (hp - basis);
                }
                else
                {
                    hp *= 1f - cut;
                }

                return;
            }

            if (!showText)
            {
                return;
            }

            float loss = Mathf.Min(1f, 0.30f * (80f / level));
            hp *= 1f - loss;
        }
    }

    /// <summary>Marks the food regeneration tick so Dark Arts can tell it apart from other heals.</summary>
    [HarmonyPatch(typeof(Player), "UpdateFood")]
    public static class DarkArtsFoodPatch
    {
        /// <summary>Starts the food tick.</summary>
        public static void Prefix()
        {
            DarkArts.BeginFood();
        }

        /// <summary>Ends the food tick.</summary>
        public static void Postfix()
        {
            DarkArts.EndFood();
        }
    }

    /// <summary>Applies Dark Arts to heals on the healed player's own machine.</summary>
    [HarmonyPatch(typeof(Character), "RPC_Heal")]
    public static class DarkArtsHealPatch
    {
        /// <summary>Scales the heal before it is applied.</summary>
        /// <param name="__instance">The creature being healed.</param>
        /// <param name="hp">The heal amount.</param>
        /// <param name="showText">Whether the heal shows a number.</param>
        public static void Prefix(Character __instance, ref float hp, bool showText)
        {
            DarkArts.Adjust(__instance, ref hp, showText);
        }
    }
}
