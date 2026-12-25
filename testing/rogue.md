# Rogue

Medium armor. Dexterity.

`devcommands` once. F8 and pick Rogue. `vcarmor medium`. `spawn KnifeFlint` and equip it.

Test in level order. (P) skills stay off the bar.

1. **Cunning (P), level 1.** `vclevel 1`. The skill book should list Cunning. A hit from behind should not be harder yet, because Backstab is level 10.
2. **Shiv, level 2.** `vclevel 2`. `spawn Greyling`. Use Shiv. It spends stamina.
3. **Poison Blade, level 5.** `vclevel 5`. `spawn Greyling`. Use Poison Blade, then hit. The foe should take poison for a short time.
4. **Sneakcraft (P), level 8.** `vclevel 8`. `spawn Greyling`. Crouch toward it. Sneak should be faster, and it should notice you later than it did at `vclevel 1`.
5. **Backstab (P), level 10.** `vclevel 10`. `spawn Greyling`. `ghost`, walk behind it, `ghost` again, then hit. A hit from behind should be much harder than the same hit from the front.
6. **Expose, level 15.** `vclevel 15`. `spawn Greyling`. Use Expose, then hit with blunt, slash, and pierce. Those should hurt that foe more. `spawn Club` and `spawn KnifeFlint` if you need the other weapons.
7. **Smoke, level 20.** `vclevel 20`. `spawn Greyling 3`. Use Smoke. Nearby foes should lose you and move slower.
8. **Safe Fall (P), level 24.** `vclevel 24`. `vchit fall 80`. Fall damage should be lower than with no class. `vclevel 80`, then `vchit fall 80` again. That fall should not hurt you. Set the level back with `vclevel 24` before the next step.
9. **Ambush (P), level 29.** `vclevel 29`. `spawn Greyling`. Crouch, then land the first hit. It should be a heavy crit and apply Expose.
10. **Pick Pocket, level 32.** `vclevel 32`. `spawn Skeleton` and use Pick Pocket. You should take one small thing, then that pocket is empty. `spawn Boar` and use it again. A beast should refuse. The success chance is low at 32, so a miss is normal. Use Cloak first when you test a miss while hidden: the miss should drop the cloak. A miss in a fight can make them turn on you. A hit that is too heavy or too bulky should not come out of the pocket.
11. **Mire Step (P), level 34.** `vclevel 34`. `heal`. `vchit poison 40`. Poison should hurt you less than at `vclevel 33`.
12. **Fan of Knives, level 38.** `vclevel 38`. `spawn Greyling 3`. Use Fan of Knives. A slash burst in an arc in front of you.
13. **Cloak, level 40.** `vclevel 40`. Use Cloak before a fight. `spawn Greyling`. Nearby foes should lose sight of you, and you should move faster. `spawn Greyling` and use Cloak while it is hitting you. Using it in combat should fail.
14. **Shadow (P), level 43.** `vclevel 43`. Crouch near `spawn Greyling`. You should be harder to detect. `heal`, then `vchit frost 40`. Frost should hurt the same as at `vclevel 42`.
15. **Snare Trap, level 52.** `vclevel 52`. Use Snare Trap, then `spawn Greyling` onto it. A normal foe should be rooted. `spawn Eikthyr` onto a second trap. A boss should slow instead.
16. **Ragebringer, level 55.** `vclevel 55`. `spawn Greyling 3`. Use Ragebringer, then hit. Your next hit should mark the foes in front of you.
17. **Opportunist (P), level 57.** `vclevel 57`. `spawn Greyling`. Mark it with Ragebringer, then hit it again. You should deal more to a foe that is already marked.
18. **Cutthroat (P), level 61.** `vclevel 61`. `spawn Greyling`. Mark it, `ghost` behind it, `ghost` again, and hit. A hit from behind on a marked foe should hit even harder.
19. **Killing Blow, level 66.** `vclevel 66`. `spawn Greyling`. Mark it, then use Killing Blow. A heavy slash on a marked foe.
20. **Assassinate (P), level 80.** `vclevel 80`. `spawn Greyling`. `ghost` behind a weak one, `ghost` again, and hit. A strike from behind can kill it. `spawn Draugr 1 2` and do the same from behind. A starred foe should take less of that hit. This is not a bar skill.
