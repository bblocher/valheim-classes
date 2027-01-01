using System.Globalization;

namespace ValheimClasses.Catalog
{
    public static class AttributeCatalog
    {
        public static readonly string[] Ids = { "str", "con", "dex", "agi", "int", "wis", "cha" };

        public static string Name(string id)
        {
            switch (id)
            {
                case "str": return "Strength";
                case "con": return "Constitution";
                case "dex": return "Dexterity";
                case "agi": return "Agility";
                case "int": return "Intelligence";
                case "wis": return "Wisdom";
                case "cha": return "Charisma";
                default: return id;
            }
        }

        /// <summary>
        /// The bonus those bought points already add. Matches the combat and pool patches.
        /// </summary>
        /// <param name="id">Attribute id, such as con.</param>
        /// <param name="points">Bought points, from 0 to 100.</param>
        public static string Bonus(string id, int points)
        {
            switch (id)
            {
                case "str":
                    // Each bought point removes 0.15 percentage points of heavy gear movement speed penalty.
                    return "+" + Num(points * 0.3f) + "% melee, +" + points + " carry, +" + Num2(points * 0.15f) + "% heavy gear speed bonus";
                case "con":
                    return "+" + Num(points * 1.2f) + " health";
                case "dex":
                    // Each point also shortens bow draw time by 0.25 percent.
                    return "+" + Num(points * 0.25f) + "% speed, +" + Num(points * 0.3f) + "% bows, -" + Num2(points * 0.25f) + "% bow draw time";
                case "agi":
                    return "+" + Num(points * 0.2f) + "% move, +" + Num(points * 0.6f) + " stamina";
                case "int":
                    return "+" + Num(points * 0.3f) + "% spells and heals";
                case "wis":
                    return "+" + points + " eitr";
                case "cha":
                    // Songs and other classes' pets gain 0.3 percent per point; taunt and howl reach (threat) gains 0.2 percent per point.
                    return "+" + Num(points * 0.3f) + "% songs and pets, +" + Num(points * 0.2f) + "% threat, +" + Num2(points * 0.25f) + "% mind control chance, +" + Num(points * 0.5f) + "% duration";
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// One line for the attribute hover.
        /// </summary>
        /// <param name="id">Attribute id, such as con.</param>
        public static string Tip(string id)
        {
            switch (id)
            {
                case "str": return "Melee hits harder. You can carry more.";
                case "con": return "Each point adds 1.2 health.";
                case "dex": return "Attacks are faster. Bows, crossbows, and knives hit harder.";
                case "agi": return "You move faster and your stamina pool is larger.";
                case "int": return "Magic damage and healing are stronger.";
                case "wis": return "Each point adds 1 eitr.";
                case "cha": return "Songs, pets, threat, and mind control are stronger.";
                default: return string.Empty;
            }
        }

        private static string Num(float value)
        {
            return value.ToString("0.#", CultureInfo.InvariantCulture);
        }

        private static string Num2(float value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
