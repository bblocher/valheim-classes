using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Numbers for the Beastlord's Asksvin, Lox, snow leopard, crocodile, and Primal Menagerie.
    /// </summary>
    public static class BeastCompanions
    {
        internal const string Look = "beast";
        internal const string Key = "vc_beast";
        internal const string AsksvinPrefab = "Asksvin";
        internal const string LoxPrefab = "Lox";
        internal const int LoxSlot = 10;
        internal const int CrocodileSlot = 18;
        internal const string CrocodilePrefab = "Neck";
        internal static readonly int[] AsksvinSlots = { 7, 8, 9 };
        internal static readonly int[] Slots =
        {
            7, 8, 9, LoxSlot, Menagerie.LeopardSlot, Menagerie.WolfSlot, Menagerie.BearSlot,
            Menagerie.SpottedSlot, Menagerie.LoxSlot, Menagerie.AsksvinSlot, Menagerie.FusedSlot, CrocodileSlot
        };

        private const int ReptileLevel = 66;
        private const int LoxLevel = 50;
        private const int LeopardLevel = 40;
        private const int CrocodileLevel = 28;
        private const int MenagerieLevel = 75;
        private const float CarryRange = 30f;

        private static float carry;
        private static float carryUntil;
        private static long carryOwner;

        /// <summary>Most Asksvin alive at once.</summary>
        /// <param name="level">The Beastlord's level.</param>
        /// <returns>1, then 2 at level 73, then 3 at level 80.</returns>
        public static int MaxAsksvin(int level)
        {
            return level >= 80 ? 3 : level >= 73 ? 2 : 1;
        }

        /// <summary>Extra carry weight while the Lox is alive and near.</summary>
        /// <param name="level">The Beastlord's level.</param>
        /// <returns>300 at level 50, rising to 600 at level 80.</returns>
        public static float Carry(int level)
        {
            return Grow(level, LoxLevel, 300f, 600f);
        }

        /// <summary>Max health of a companion.</summary>
        /// <param name="slot">The pet slot.</param>
        /// <param name="level">The Beastlord's level.</param>
        /// <returns>The health.</returns>
        public static float Health(int slot, int level)
        {
            switch (slot)
            {
                case LoxSlot:
                case Menagerie.LoxSlot:
                    return Grow(level, LoxLevel, 600f, 1500f);
                case Menagerie.LeopardSlot:
                case Menagerie.SpottedSlot:
                    return Grow(level, LeopardLevel, 250f, 550f);
                case CrocodileSlot:
                    return Grow(level, CrocodileLevel, 150f, 400f);
                case Menagerie.WolfSlot:
                    return Grow(level, MenagerieLevel, 250f, 300f);
                case Menagerie.BearSlot:
                    return Grow(level, MenagerieLevel, 800f, 1000f);
                case Menagerie.FusedSlot:
                    return Combined(Menagerie.MemberSlots, level, Health);
                default:
                    return Grow(level, ReptileLevel, 300f, 600f);
            }
        }

        /// <summary>Damage of one hit from a snow leopard, crocodile, or menagerie beast; 0 for Reptile Master and Shaggy.</summary>
        /// <param name="slot">The pet slot.</param>
        /// <param name="level">The Beastlord's level.</param>
        /// <returns>The damage.</returns>
        public static float HitDamage(int slot, int level)
        {
            switch (slot)
            {
                case Menagerie.LeopardSlot:
                case Menagerie.SpottedSlot:
                    return Grow(level, LeopardLevel, 45f, 95f);
                case CrocodileSlot:
                    return Grow(level, CrocodileLevel, 50f, 90f);
                case Menagerie.WolfSlot:
                    return Grow(level, MenagerieLevel, 75f, 85f);
                case Menagerie.BearSlot:
                    return Grow(level, MenagerieLevel, 110f, 130f);
                case Menagerie.LoxSlot:
                    return Grow(level, LoxLevel, 90f, 130f);
                case Menagerie.AsksvinSlot:
                    return Grow(level, ReptileLevel, 65f, 100f);
                case Menagerie.FusedSlot:
                    return Combined(Menagerie.MemberSlots, level, HitDamage);
                default:
                    return 0f;
            }
        }

        private static float Combined(int[] slots, int level, System.Func<int, int, float> stat)
        {
            float total = 0f;
            for (int i = 0; i < slots.Length; i++)
            {
                total += stat(slots[i], level);
            }

            return total;
        }

        /// <summary>The multiplier on a companion's hit.</summary>
        /// <param name="slot">The pet slot.</param>
        /// <param name="level">The Beastlord's level.</param>
        /// <param name="attacker">The companion that swung.</param>
        /// <returns>The multiplier.</returns>
        public static float Scale(int slot, int level, Character attacker)
        {
            float wanted = HitDamage(slot, level);
            if (wanted <= 0f)
            {
                return DamageFactor(slot, level);
            }

            Humanoid human = attacker as Humanoid;
            ItemDrop.ItemData weapon = human != null ? human.GetCurrentWeapon() : null;
            if (weapon == null)
            {
                return 1f;
            }

            HitData.DamageTypes damage = weapon.GetDamage();
            damage.m_chop = 0f;
            damage.m_pickaxe = 0f;
            float basis = damage.GetTotalDamage();
            return basis > 1f ? wanted / basis : 1f;
        }

        /// <summary>Share of the creature's own Valheim attack a companion deals.</summary>
        /// <param name="slot">The pet slot.</param>
        /// <param name="level">The Beastlord's level.</param>
        /// <returns>The damage multiplier.</returns>
        public static float DamageFactor(int slot, int level)
        {
            return slot == LoxSlot ? Grow(level, LoxLevel, 0.7f, 1f) : Grow(level, ReptileLevel, 0.5f, 0.75f);
        }

        /// <summary>True for a Beastlord's Asksvin or Lox.</summary>
        /// <param name="mark">The pet mark.</param>
        /// <returns>True for either companion.</returns>
        public static bool IsBeast(PetMark mark)
        {
            return mark != null && mark.Look == Look;
        }

        /// <summary>
        /// The carry weight this player gets from a living Lox of theirs nearby. Read from the network record, so it works on any client.
        /// </summary>
        /// <param name="player">The player being weighed.</param>
        /// <returns>The bonus, or 0.</returns>
        public static float CarryBonus(Player player)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return 0f;
            }

            long id = player.GetPlayerID();
            if (id == carryOwner && Time.time < carryUntil)
            {
                return carry;
            }

            carryOwner = id;
            carryUntil = Time.time + 0.5f;
            carry = 0f;
            int level = Progress.GetLevel(player);
            if (level < LoxLevel || ClassSave.GetClassId(player) != "beastlord")
            {
                return carry;
            }

            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character beast = all[i];
                if (beast == null || beast.IsDead() || Vector3.Distance(beast.transform.position, player.transform.position) > CarryRange)
                {
                    continue;
                }

                ZNetView view = beast.GetComponent<ZNetView>();
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                if (zdo != null && zdo.GetString(Key, string.Empty) == LoxPrefab && zdo.GetLong(PetService.OwnerKey, 0L) == id)
                {
                    carry = Carry(level);
                    break;
                }
            }

            return carry;
        }

        private static float Grow(int level, int from, float start, float end)
        {
            return Mathf.Lerp(start, end, Mathf.Clamp01((level - from) / (float)(80 - from)));
        }
    }

    /// <summary>
    /// A summoned Beastlord companion, including its wolves, leaves no meat, hide, or other loot behind.
    /// </summary>
    [HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList))]
    public static class BeastDropPatch
    {
        /// <summary>Empties the loot of a summoned companion.</summary>
        /// <param name="__instance">The loot table being rolled.</param>
        /// <param name="__result">The rolled loot.</param>
        public static void Postfix(CharacterDrop __instance, List<KeyValuePair<GameObject, int>> __result)
        {
            ZNetView view = __instance != null ? __instance.GetComponent<ZNetView>() : null;
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (__result != null && zdo != null && zdo.GetString(BeastCompanions.Key, string.Empty).Length > 0)
            {
                __result.Clear();
            }
        }
    }
}
