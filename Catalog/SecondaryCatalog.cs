using System.Globalization;

namespace ValheimClasses.Catalog
{
    public static class SecondaryCatalog
    {
        public static readonly string[] Ids =
        {
            "camp", "cook", "survivor", "forager", "farmer", "woodsman", "prospector",
            "mason", "smith", "sailor", "angler", "handler", "packer", "athlete"
        };

        public static string Name(string id)
        {
            switch (id)
            {
                case "camp": return "Camp";
                case "cook": return "Cook";
                case "survivor": return "Survivor";
                case "forager": return "Forager";
                case "farmer": return "Farmer";
                case "woodsman": return "Woodsman";
                case "prospector": return "Prospector";
                case "mason": return "Mason";
                case "smith": return "Smith";
                case "sailor": return "Sailor";
                case "angler": return "Angler";
                case "handler": return "Handler";
                case "packer": return "Packer";
                case "athlete": return "Athlete";
                default: return id;
            }
        }

        public static string Effect(string id)
        {
            switch (id)
            {
                case "camp": return "Rested lasts 5% longer per rank.";
                case "cook": return "Food gives 2% more health, stamina, and eitr per rank.";
                case "survivor": return "Food lasts 5% longer per rank.";
                case "forager": return "Berries and mushrooms can yield one extra. Every fifth rank makes one extra certain.";
                case "farmer": return "Harvests can yield one extra. Every fifth rank makes one extra certain.";
                case "woodsman": return "Chopping hits 3% harder per rank and returns 0.4 stamina per hit.";
                case "prospector": return "Mining hits 3% harder per rank and returns 0.4 stamina per hit.";
                case "mason": return "Hammer, hoe, and cultivator cost 4% less stamina per rank.";
                case "smith": return "Upgrades refund 4% of the materials per rank. Nearby smelters and kilns gain 4% throughput per rank.";
                case "sailor": return "Swimming costs 3% less stamina per rank. Ships push harder as the rank rises.";
                case "angler": return "Bites are 8% more likely per rank. Fishing costs 4% less stamina per rank.";
                case "handler": return "Taming and breeding are 5% sooner per rank. Mounts are 3% faster per rank.";
                case "packer": return "Overweight speed moves 4% closer to normal per rank. Carts are 3.5% lighter per rank.";
                case "athlete": return "Running costs 2.5% less stamina per rank. Jumping costs 2.5% less stamina per rank.";
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Short number for the current rank. Rank 0 shows the amount one rank adds.
        /// </summary>
        /// <param name="id">Secondary id, such as athlete.</param>
        /// <param name="rank">Bought rank, from 0 to 10.</param>
        /// <returns>The current bonus, or the per-rank amount when none is bought.</returns>
        public static string Bonus(string id, int rank)
        {
            if (rank < 0)
            {
                rank = 0;
            }

            switch (id)
            {
                case "camp":
                    return Signed(rank, 5f, "% rested");
                case "cook":
                    return Signed(rank, 2f, "% food");
                case "survivor":
                    return Signed(rank, 5f, "% food time");
                case "forager":
                case "farmer":
                    return Yield(rank);
                case "woodsman":
                    return Work(rank, "chop");
                case "prospector":
                    return Work(rank, "mine");
                case "mason":
                    return Cut(rank, 4f, "% tools");
                case "smith":
                    return rank <= 0 ? "4% refund" : Num(rank * 4f) + "% refund, " + Num(1f + (rank * 0.04f)) + "x smelt";
                case "sailor":
                    return Cut(rank, 3f, "% swim");
                case "angler":
                    return rank <= 0 ? "+8% bites, -4% stam" : "+" + Num(rank * 8f) + "% bites, -" + Num(rank * 4f) + "% stam";
                case "handler":
                    return rank <= 0 ? "5% sooner, +3% mount" : Num(1f + (rank * 0.05f)) + "x tame, +" + Num(rank * 3f) + "% mount";
                case "packer":
                    return rank <= 0 ? "4% less slow" : Num(rank * 4f) + "% less slow, cart -" + Num(rank * 3.5f) + "%";
                case "athlete":
                    return Cut(rank, 2.5f, "% run/jump");
                default:
                    return string.Empty;
            }
        }

        private static string Signed(int rank, float each, string tail)
        {
            float amount = (rank <= 0 ? 1 : rank) * each;
            return "+" + Num(amount) + tail + (rank <= 0 ? " each" : string.Empty);
        }

        private static string Cut(int rank, float each, string tail)
        {
            float amount = (rank <= 0 ? 1 : rank) * each;
            return "-" + Num(amount) + tail + (rank <= 0 ? " each" : string.Empty);
        }

        private static string Work(int rank, string word)
        {
            if (rank <= 0)
            {
                return "+3% " + word + ", +0.4 stam";
            }

            return "+" + Num(rank * 3f) + "% " + word + ", +" + Num(rank * 0.4f) + " stam";
        }

        private static string Yield(int rank)
        {
            if (rank <= 0)
            {
                return "20% +1";
            }

            int sure = rank / 5;
            int chance = (rank % 5) * 20;
            if (sure > 0 && chance > 0)
            {
                return "+" + sure.ToString(CultureInfo.InvariantCulture) + ", " + chance.ToString(CultureInfo.InvariantCulture) + "% +1";
            }

            if (sure > 0)
            {
                return "+" + sure.ToString(CultureInfo.InvariantCulture);
            }

            return chance.ToString(CultureInfo.InvariantCulture) + "% +1";
        }

        private static string Num(float value)
        {
            return value.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
