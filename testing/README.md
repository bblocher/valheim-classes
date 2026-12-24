# Testing Valheim Classes

Use the release zip named `ValheimClasses-<version>.zip`. That zip is the DLL and the images. Do not download the **Source code** links on the release page. Those are added by GitHub and will not run.

Quit the game all the way to the desktop before you replace files. Copy the `ValheimClasses` folder into `BepInEx\plugins`, replacing the old folder. Start the game. Everyone in the same world must be on that same version.

## Where the log is

After you quit, send the log from the session you just played. The game starts a fresh log each launch.

Thunderstore Mod Manager:

`%AppData%\Thunderstore Mod Manager\DataFolder\Valheim\profiles\<your profile name>\BepInEx\LogOutput.log`

r2modman:

`%AppData%\r2modmanPlus-local\Valheim\profiles\<your profile name>\BepInEx\LogOutput.log`

A manual BepInEx install:

`<Valheim folder>\BepInEx\LogOutput.log`

Open that file and find the line `Valheim Classes <version> loaded.` Put that version in your note. If that line is missing, the mod did not load.

## What to send

Open an issue on this repo. One issue per problem. Include:

- The version line from the log
- The class and the skill
- Your level
- What you did
- What happened
- The `LogOutput.log` file from that session

## Console

Press F5. These work in single player, or when you host the world. They do not work on a dedicated server.

Type `devcommands` and press Enter. Type it again to turn cheats off. Then:

- `vclevel` adds one class level. `vclevel 40` sets the class level. `raiseskill` changes a vanilla skill such as swords. It does not change your class level.
- `spawn Greyling` puts one greyling in front of you. `spawn Draugr 1 2` is one draugr with one star. The last number is the creature level: 1 has no stars, 2 has one star, and 3 has two stars. `spawn Skeleton` and `spawn Troll` have pockets. `spawn Boar` does not.
- `vchit frost` hits you for 40 frost. `vchit frost 80` uses 80. Types are blunt, slash, pierce, fire, frost, lightning, poison, spirit, and fall. This is in version 0.2.73 and later. Turn `god` off first, or the hit does nothing. `heal` fills health and stamina before you compare a second hit. Fire, poison, and spirit may keep burning after the number. `vchit fall 40` is a fall, so Safe Fall and Light Feet change it. The hit counts as being struck, so it drops stealth and cancels a cast. A dodge, a ward, or Elemental Bond also changes the number.
- `god` toggles invincible. `ghost` makes enemies ignore you. `fly` lets you fly.
- `killenemies` removes nearby enemies when you are done.

A skill that heals, shields, or raises another player still needs a second person. Spawn cannot make one.

## How to walk a class

Pick one class sheet below. Test the skills you have learned, in level order. When a step needs a creature, use `spawn` from the console section. A row marked (P) in the skill list is always on. It does not go on the bar. An upgrade that shares a button replaces the older skill on the bar.

Wear armor of the weight named on the class sheet. Other weights penalize you, and that can look like a skill is weak.

- [Warrior](warrior.md)
- [Monk](monk.md)
- [Rogue](rogue.md)
- [Berserker](berserker.md)
- [Cleric](cleric.md)
- [Druid](druid.md)
- [Shaman](shaman.md)
- [Wizard](wizard.md)
- [Magician](magician.md)
- [Enchanter](enchanter.md)
- [Necromancer](necromancer.md)
- [Paladin](paladin.md)
- [Shadow Knight](shadowknight.md)
- [Ranger](ranger.md)
- [Bard](bard.md)
- [Beastlord](beastlord.md)
