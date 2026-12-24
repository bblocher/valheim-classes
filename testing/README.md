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

## How to walk a class

Pick one class sheet below. Test the skills you have learned, in level order. A row marked (P) in the skill list is always on. It does not go on the bar. An upgrade that shares a button replaces the older skill on the bar.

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
