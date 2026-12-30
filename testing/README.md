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

Post in the Valheim Classes Test Server on Discord. Use the channel named for the class you played: `sentinel`, `monk`, `rogue`, `berserker`, `cleric`, `druid`, `shaman`, `wizard`, `magician`, `enchanter`, `necromancer`, `paladin`, `shadowknight`, `ranger`, `bard`, or `beastlord`. Install problems that are not about one class go in `general`. One note per problem. Include:

- The version line from the log
- The class and the skill
- Your level
- What you did
- What happened
- The `LogOutput.log` file from that session

A free Discord account can attach a file up to 20 MB. If the log is larger than that, say so in the note. A reply in that channel means the note was seen. That reply may also ask for something that was missing. When a fix is ready, a later reply has the release link and the zip name `ValheimClasses-<version>.zip`.

## Casting

A spell that takes time shows a wide bar in the lower middle of the screen, with the spell name and the seconds left. The bar fills until the spell finishes. Moving or taking a hit clears it. It is not a status icon. Every class uses the same bar.

## Console

Press F5. These work in single player, or when you host the world. They do not work on a dedicated server.

Type `devcommands` and press Enter. Type it again to turn cheats off. The class sheets repeat the commands for each step. Those commands need version 0.2.74 or later.

- `vclevel 40` sets your class level. `vclevel` adds one. `raiseskill` changes a vanilla skill such as swords. It does not change your class level.
- `vcarmor heavy` equips padded armor. The other words are `robes`, `leather`, and `medium`.
- `spawn Greyling` puts one greyling in front of you. `spawn Greyling 3` is three. `spawn Draugr 1 2` is one draugr with one star. The last number is the creature level: 1 has no stars, 2 has one star, and 3 has two stars. `spawn Skeleton` and `spawn Troll` have pockets. `spawn Boar` does not. `spawn Eikthyr` is a boss.
- `vcalle` spawns a practice ally in front of you. `vcalle clear` removes it.
- `vchit frost` hits you for 40 frost. `vchit frost 80` uses 80. `vchit frost foe`, `vchit frost ally`, and `vchit frost pet` hit that target. Types are blunt, slash, pierce, fire, frost, lightning, poison, spirit, and fall. Turn `god` off before a hit on yourself. `vchit fall` and `vchit fall ally` are falls, so Safe Fall and Light Feet change the number. Fire, poison, and spirit may keep burning after the number. The hit counts as being struck, so it drops stealth and cancels a cast.
- `vchp 25` sets you to 25% health. `vchp foe 20`, `vchp ally 50`, and `vchp pet 80` set that target.
- `vcswing` slashes the foe you are looking at, as you. `vcswing ally` swings as the practice ally, so a buff on the ally shows up in the number.
- `vcstatus Poison` and `vcstatus Cold` apply that status. `vcstatus clear` removes the test statuses.
- `heal` fills health and stamina. `god` toggles invincible. `ghost` makes enemies ignore you. `fly` lets you fly. `killenemies` removes nearby enemies. `puke` empties your stomach.

Open the class book with F8 and pick the class before the first step.

## How to walk a class

Pick one class sheet below. Test the skills in level order. Run the commands on that step, then do what the sentence says. A row marked (P) in the skill list is always on. It does not go on the bar. An upgrade that shares a button replaces the older skill on the bar.

Wear armor of the weight named on the class sheet. Other weights penalize you, and that can look like a skill is weak.

- [Sentinel](warrior.md)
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
