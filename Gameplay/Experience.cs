using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Kill experience by biome. A creature from a biome you have left still pays, at a lower rate.
    /// </summary>
    public static class Experience
    {
        private struct Row
        {
            public int Tier;
            public int Xp;
        }

        private static readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();
        private static readonly HashSet<string> unknown = new HashSet<string>();

        static Experience()
        {
            // Meadows, levels 1–10. Base 10.
            Add("Boar", 1, 10);
            Add("Boar_piggy", 1, 10);
            Add("Neck", 1, 10);
            Add("Greyling", 1, 10);
            Add("Deer", 1, 5);
            Add("Crow", 1, 4);
            Add("Seagal", 1, 4);
            Add("Chicken", 1, 5);
            Add("Hen", 1, 5);
            Add("Eikthyr", 1, 100);

            // Black Forest, levels 11–20. Base 30.
            Add("Greydwarf", 2, 30);
            Add("Greydwarf_Elite", 2, 60);
            Add("Greydwarf_Shaman", 2, 60);
            Add("Skeleton", 2, 30);
            Add("Skeleton_Poison", 2, 30);
            Add("Ghost", 2, 30);
            Add("Troll", 2, 120);
            Add("Bjorn", 2, 120);
            Add("Skeleton_Hildir", 2, 120);
            Add("gd_king", 2, 300);

            // Swamp, levels 21–30. Base 90.
            Add("Draugr", 3, 90);
            Add("Draugr_Ranged", 3, 90);
            Add("Draugr_Elite", 3, 180);
            Add("Blob", 3, 90);
            Add("BlobElite", 3, 180);
            Add("Leech", 3, 90);
            Add("Wraith", 3, 180);
            Add("Surtling", 3, 90);
            Add("Bat_Swamp", 3, 90);
            Add("Abomination", 3, 360);
            Add("Bonemass", 3, 900);

            // Mountain, levels 31–40. Base 280. Serpents count here, then stop.
            Add("Wolf", 4, 280);
            Add("Ulv", 4, 280);
            Add("Hatchling", 4, 280);
            Add("Bat", 4, 140);
            Add("Fenring", 4, 560);
            Add("Fenring_Cultist", 4, 560);
            Add("BlobFrost", 4, 280);
            Add("Fenring_Cultist_Hildir", 4, 1120);
            Add("StoneGolem", 4, 1120);
            Add("Serpent", 4, 1120);
            Add("Dragon", 4, 2800);

            // Plains, levels 41–50. Base 840.
            Add("Deathsquito", 5, 840);
            Add("Goblin", 5, 840);
            Add("GoblinShaman", 5, 1680);
            Add("Lox", 5, 1680);
            Add("Lox_Calf", 5, 840);
            Add("BlobTar", 5, 840);
            Add("GoblinBrute", 5, 3360);
            Add("Unbjorn", 5, 3360);
            Add("GoblinBruteBros", 5, 3360);
            Add("GoblinKing", 5, 8400);

            // Mistlands, levels 51–60. Base 2500.
            Add("Seeker", 6, 2500);
            Add("SeekerBrood", 6, 625);
            Add("Tick", 6, 625);
            Add("Hare", 6, 1250);
            Add("Dverger", 6, 2500);
            Add("DvergerMage", 6, 5000);
            Add("DvergerMageFire", 6, 5000);
            Add("DvergerMageIce", 6, 5000);
            Add("DvergerMageSupport", 6, 5000);
            Add("SeekerBrute", 6, 10000);
            Add("Gjall", 6, 10000);
            Add("Kvastur", 6, 10000);
            Add("SeekerQueen", 6, 25000);

            // Ashlands, levels 61–70. Base 7500.
            Add("Charred_Twitcher", 7, 7500);
            Add("Charred_Archer", 7, 7500);
            Add("Volture", 7, 7500);
            Add("BlobLava", 7, 7500);
            Add("Asksvin_hatchling", 7, 3750);
            Add("Charred_Melee", 7, 15000);
            Add("Charred_Mage", 7, 15000);
            Add("Asksvin", 7, 15000);
            Add("BonemawSerpent", 7, 30000);
            Add("FallenValkyrie", 7, 30000);
            Add("Morgen", 7, 30000);
            Add("Morgen_NonSleeping", 7, 30000);
            Add("Charred_Melee_Dyrnwyn", 7, 30000);
            Add("Fader", 7, 75000);

            // Deep North, levels 71–80. Base 22000.
            Add("Elaking", 8, 22000);
            Add("ElakingLantern", 8, 22000);
            Add("FallenWarrior", 8, 22000);
            Add("Frysling", 8, 22000);
            Add("FrostWisp", 8, 22000);
            Add("ShadowPerson", 8, 22000);
            Add("Skeleton_DeepNorth", 8, 22000);
            Add("GoblinDeepNorth", 8, 22000);
            Add("DvergerDeepNorth", 8, 22000);
            Add("Greydwarf_Frozen", 8, 22000);
            Add("Greydwarf_Shaman_Frozen", 8, 22000);
            Add("Ghost_Void", 8, 22000);
            Add("JotunWarrior", 8, 22000);
            Add("ElakingMole", 8, 44000);
            Add("JotunWarriorDualWield", 8, 44000);
            Add("JotunWitch", 8, 44000);
            Add("BlobMork", 8, 44000);
            Add("BlobMorkMini", 8, 11000);
            Add("Moose", 8, 11000);
            Add("Moose_calf", 8, 5500);
            Add("Seal", 8, 11000);
            Add("Seal_Pup", 8, 5500);
            Add("Deer_White", 8, 11000);
            Add("Writhan", 8, 11000);
            Add("Barka", 8, 88000);
            Add("Gammeltroll", 8, 88000);
            Add("Aspect_Eikthyr", 8, 22000);
            Add("Aspect_Elder", 8, 22000);
            Add("Aspect_Bonemass", 8, 22000);
            Add("Aspect_Moder", 8, 22000);
            Add("Aspect_Yagluth", 8, 22000);
            Add("Aspect_SeekerQueen", 8, 22000);
            Add("Aspect_Fader", 8, 22000);
            Add("Aspect_TentaRoot", 8, 22000);
            Add("FrozenKing", 8, 220000);
            Add("FrozenKing_p2", 8, 220000);
            Add("FrozenKing_p3", 8, 220000);
        }

        /// <summary>
        /// The 0-star fodder value of a biome tier. Tier 1 is the Meadows.
        /// </summary>
        /// <param name="tier">Biome tier from 1 through 8.</param>
        /// <returns>Experience for one ordinary creature of that biome.</returns>
        /// <summary>
        /// Biome tier of a creature, from 1 through 8. An unknown creature counts as the Meadows.
        /// </summary>
        /// <param name="creature">The creature being measured.</param>
        /// <returns>The biome tier.</returns>
        /// <summary>
        /// Biome tier when this creature is in the experience table.
        /// </summary>
        /// <param name="creature">The creature.</param>
        /// <param name="tier">The biome tier, from 1 through 8.</param>
        /// <returns>False when the creature is not in the table.</returns>
        public static bool TryTier(Character creature, out int tier)
        {
            tier = 0;
            if (creature == null)
            {
                return false;
            }

            Row row;
            if (!TryRow(PrefabName(creature), out row) || row.Tier < 1)
            {
                return false;
            }

            tier = row.Tier > 8 ? 8 : row.Tier;
            return true;
        }

        public static int TierOf(Character creature)
        {
            int tier;
            return TryTier(creature, out tier) ? tier : 1;
        }

        public static int BiomeBase(int tier)
        {
            switch (tier)
            {
                case 1:
                    return 10;
                case 2:
                    return 30;
                case 3:
                    return 90;
                case 4:
                    return 280;
                case 5:
                    return 840;
                case 6:
                    return 2500;
                case 7:
                    return 7500;
                default:
                    return 22000;
            }
        }

        /// <summary>
        /// Experience for this kill. A tame or a class pet gives nothing.
        /// One biome behind pays half, then 25%, 12%, and 5%. The 5% rate still pays 1 when the cut would round away.
        /// A creature two or more biomes ahead can finish the current level and no further.
        /// </summary>
        /// <param name="player">The player who earned the kill.</param>
        /// <param name="creature">The creature that died.</param>
        /// <returns>Experience to add, or zero when the kill does not count.</returns>
        public static int ForKill(Player player, Character creature)
        {
            if (player == null || creature == null || creature.IsPlayer())
            {
                return 0;
            }

            int level = Progress.GetLevel(player);
            if (level >= 80)
            {
                return 0;
            }

            if (creature.IsTamed() || creature.GetComponent<PetMark>() != null || creature.GetComponentInParent<PetMark>() != null)
            {
                return 0;
            }

            Row row;
            string name = PrefabName(creature);
            if (!TryRow(name, out row))
            {
                Note(name);
                return 0;
            }

            int playerTier = ((level - 1) / 10) + 1;
            int stars = creature.GetLevel();
            if (stars < 1)
            {
                stars = 1;
            }

            if (stars > 3)
            {
                stars = 3;
            }

            int raw = row.Xp * (stars + 1) / 2;
            int ahead = row.Tier - playerTier;
            int behind = playerTier - row.Tier;
            if (ahead >= 3)
            {
                raw = raw * 15 / 100;
            }
            else if (ahead == 2)
            {
                raw = raw * 40 / 100;
            }
            else if (behind > 0)
            {
                raw = raw * BehindPercent(behind) / 100;
                if (raw < 1)
                {
                    raw = 1;
                }
            }

            if (raw < 1)
            {
                return 0;
            }

            if (ahead >= 2)
            {
                int room = Room(player, level);
                if (raw > room)
                {
                    raw = room;
                }
            }

            return raw;
        }

        /// <summary>
        /// Percent of full experience paid for a creature this many biomes behind the player.
        /// </summary>
        /// <param name="behind">How many biome bands the creature sits behind. At least 1.</param>
        /// <returns>50, 25, 12, or 5.</returns>
        private static int BehindPercent(int behind)
        {
            if (behind <= 1)
            {
                return 50;
            }

            if (behind == 2)
            {
                return 25;
            }

            if (behind == 3)
            {
                return 12;
            }

            return 5;
        }

        private static int Room(Player player, int level)
        {
            int room = Progress.XpForNextLevel(level) - Progress.GetXp(player);
            return room < 1 ? 1 : room;
        }

        private static void Add(string name, int tier, int xp)
        {
            rows[name] = new Row { Tier = tier, Xp = xp };
        }

        private static bool TryRow(string name, out Row row)
        {
            if (rows.TryGetValue(name, out row))
            {
                return true;
            }

            string cut = Cut(name);
            if (!string.Equals(cut, name) && rows.TryGetValue(cut, out row))
            {
                return true;
            }

            row = default(Row);
            return false;
        }

        private static string Cut(string name)
        {
            if (name.EndsWith("_sleeping"))
            {
                return name.Substring(0, name.Length - 9);
            }

            if (name.EndsWith("_spiritcaller"))
            {
                return name.Substring(0, name.Length - 13);
            }

            if (name.EndsWith("_summoned"))
            {
                return name.Substring(0, name.Length - 9);
            }

            if (name.EndsWith("_NonSleeping"))
            {
                return name.Substring(0, name.Length - 12);
            }

            return name;
        }

        private static string PrefabName(Character creature)
        {
            string name = creature.gameObject.name;
            while (name.EndsWith("(Clone)"))
            {
                name = name.Substring(0, name.Length - 7);
            }

            return name;
        }

        private static void Note(string name)
        {
            if (string.IsNullOrEmpty(name) || !unknown.Add(name))
            {
                return;
            }

            Debug.Log("Valheim Classes has no experience row for " + name);
        }
    }
}
