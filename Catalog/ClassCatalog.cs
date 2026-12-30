using System.Collections.Generic;
using System.Linq;

namespace ValheimClasses.Catalog
{
    public static class ClassCatalog
    {
        private static readonly GameClass[] Classes =
        {
            New("warrior", "Sentinel", ArmorWeight.Heavy, "Strength", "You were made for the hour the line fails. Steel answers when you call it, the ground takes your weight, and every foe learns that the way forward runs through you."),
            New("monk", "Monk", ArmorWeight.Leather, "Dexterity", "Breath and bone keep a secret the armed world has forgotten. Stillness gathers until it breaks, and the strike that follows was already finished in the quiet."),
            New("rogue", "Rogue", ArmorWeight.Medium, "Dexterity", "You walk where lanterns fail and names are not spoken. The night holds your shape, and by the time the pain finds its owner, only a rumor remains."),
            New("berserker", "Berserker", ArmorWeight.Leather, "Strength", "A drum under the ribs does not know the word stop. When it takes you, wounds become a hymn, and whatever stands before the rage is already coming apart."),
            New("cleric", "Cleric", ArmorWeight.Heavy, "Wisdom", "A dawn can be carried in the hands. Set it down among the hurt and the frightened, and the light remembers them, even when the grave has opened its mouth."),
            New("druid", "Druid", ArmorWeight.Leather, "Wisdom", "The old green world still speaks, and it speaks to you. Leaf, weather, and the deep quiet of the trees draw near, vast and living, because you asked."),
            New("shaman", "Shaman", ArmorWeight.Medium, "Wisdom", "The unseen press close when you breathe. You bargain with spirits that grant nothing freely, and the world grows strange wherever that bargain is kept."),
            New("wizard", "Wizard", ArmorWeight.Leather, "Intelligence", "You have stood in the argument between stone, storm, flame, and winter, and you did not blink. What you decide, the sky is willing to become."),
            New("magician", "Magician", ArmorWeight.Leather, "Intelligence", "The elements are not tools. They are great powers waiting for a shape, and when you speak, one of them steps out of the raw world to walk at your side."),
            New("enchanter", "Enchanter", ArmorWeight.Leather, "Intelligence", "A sentence can be sweeter than sleep and heavier than iron. You offer a glimmer, a word, a dream, and other minds lay their will down inside it."),
            New("necromancer", "Necromancer", ArmorWeight.Leather, "Intelligence", "Death is a door you refuse to close. Beyond it the dark keeps its dead like coins in a purse, and you know which of them will answer."),
            New("paladin", "Paladin", ArmorWeight.Heavy, "Strength", "Some vows burn hotter than any forge. Yours is a light people can stand inside, and while it holds, the night does not get to take them."),
            New("shadowknight", "Shadow Knight", ArmorWeight.Heavy, "Strength", "Where no star reaches, you offered your name, and something older accepted. What followed you home is devoted, ravenous, and never quite clean."),
            New("ranger", "Ranger", ArmorWeight.Medium, "Dexterity", "Before the leaves move, you already know. The land confides its paths and its hidden lives, and the hunt unfolds as if the wild had chosen your side."),
            New("bard", "Bard", ArmorWeight.Heavy, "Charisma", "Song is older than speech, and it has not left the world. Draw it up through your voice, and courage finds the timid while even the dark stops to listen."),
            New("beastlord", "Beastlord", ArmorWeight.Medium, "Strength", "You were born with a second pulse running just out of sight. Fierce and faithful, it hunts when you hunt, and the pack that answers is a kingdom of teeth and trust.")
        };

        public static IReadOnlyList<GameClass> All
        {
            get { return Classes; }
        }

        public static GameClass Find(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            return Classes.FirstOrDefault(item => item.Id == id);
        }

        private static GameClass New(string id, string name, ArmorWeight armor, string primary, string summary)
        {
            return new GameClass
            {
                Id = id,
                DisplayName = name,
                Armor = armor,
                PrimaryAttribute = primary,
                Summary = summary
            };
        }
    }
}
