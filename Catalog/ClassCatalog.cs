using System.Collections.Generic;
using System.Linq;

namespace ValheimClasses.Catalog
{
    public static class ClassCatalog
    {
        private static readonly GameClass[] Classes =
        {
            New("warrior", "Warrior", ArmorWeight.Heavy, "Strength", "Enemies turn on you because you made them. Your shield drinks the blows, the people behind you hit harder, and if someone falls you are already crossing the ground to stand in front of them."),
            New("monk", "Monk", ArmorWeight.Leather, "Dexterity", "The fight never quite catches you. A kick stuns, a burst of speed lets you strike twice, and when enemies close in you drop as if dead, then rise already swinging."),
            New("rogue", "Rogue", ArmorWeight.Medium, "Dexterity", "The cut from behind is the one that counts, and the poison keeps working after you are gone. Open a gap in a foe's guard, vanish, and leave enemies slow and lost while you line up the next one."),
            New("berserker", "Berserker", ArmorWeight.Leather, "Strength", "You swing faster as you bleed, and a thrown axe splits into a fan before you leap in after it. Shed your guard for a rush of damage, roar enemies off their feet, and finish whatever is already dying."),
            New("cleric", "Cleric", ArmorWeight.Heavy, "Wisdom", "A heal lands on one friend and washes over everyone beside them. You armor the group, scour poison from the whole party, break the dead, and pull a fallen ally back with most of their strength."),
            New("druid", "Druid", ArmorWeight.Leather, "Wisdom", "A slow heal knits whoever you touch, roots pin a foe in place, and thorns bite anything that strikes your friends. Wear a wolf, a bear, or a lox, keep a bleeding spirit beside you, and answer with fire or frost."),
            New("shaman", "Shaman", ArmorWeight.Medium, "Wisdom", "You drag enemies down until their blows turn weak, then plant a totem that keeps pulsing. Friends swing faster near you, sickness jumps from one body to the next, and you can burn your own health when the magic runs out."),
            New("wizard", "Wizard", ArmorWeight.Leather, "Intelligence", "Frost, fire, and lightning leave your hands, and one cast can throw all three. Brand a foe so the next spells cut deeper, step through a blink, and drop a storm or a falling star on whatever is still standing."),
            New("magician", "Magician", ArmorWeight.Leather, "Intelligence", "A creature of wind, water, flame, or stone fights for you, and you decide which. Strike it and it detonates, then comes back. Strike you and the blow snaps back onto the attacker and your friends."),
            New("enchanter", "Enchanter", ArmorWeight.Leather, "Intelligence", "A word drops one foe into sleep, and a gesture slows the rest until their arms feel heavy. You speed your friends, lace their weapons, leave a double to draw the hits, and turn an enemy into something that fights for you."),
            New("necromancer", "Necromancer", ArmorWeight.Leather, "Intelligence", "You drink a life to fill your own, and the rot you set walks on after the body drops. The dead stay with you, and you can shove a friend's wound onto another soul or burst every festering tick at once."),
            New("paladin", "Paladin", ArmorWeight.Heavy, "Strength", "You stun what is in front of you and mend what is behind. Armor, frost, fire, and arrows slide off the people in your light, the dead break under your swings, and a fallen friend can be set back on their feet."),
            New("shadowknight", "Shadow Knight", ArmorWeight.Heavy, "Strength", "Every hit you land feeds you, and a share of that stolen life spills to a friend. You haul the fight onto your own body, spend blood for a heavier blow, and take the wound that was aimed at someone else."),
            New("ranger", "Ranger", ArmorWeight.Medium, "Dexterity", "An arrow can root a runner, single out a quarry, or catch every foe along its path, and an animal is already on that quarry. You sense creatures before they clear the trees, and a stitch closes the wound and pulls the poison with it."),
            New("bard", "Bard", ArmorWeight.Heavy, "Charisma", "Two songs can hold the group, and a third only for a moment: quicker on the road, harder in the hit, or quietly knitting shut. Foes in earshot drag their feet, a shout stuns without dropping the tune, and for a breath those songs hit twice as hard."),
            New("beastlord", "Beastlord", ArmorWeight.Medium, "Strength", "You and a wolf share the same prey, the same bleeding wounds, and a heal split down the middle. While the wolf lives your friends hit harder. If it dies, you surge. If you are the one falling, it throws itself in front of you.")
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
