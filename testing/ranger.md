# Ranger

Medium armor. Dexterity. These skills spend stamina. Have a bow for the shot skills. The animal is a boar, not a wolf.

`devcommands` once. F8 and pick Ranger. `vcarmor medium` (ranger armor is medium). `spawn Bow` and `spawn ArrowWood 40`. Equip the bow.

Test in level order. (P) skills stay off the bar. A shot skill says "The next shot is ready." Then fire the bow. Without the bow in hand, a shot skill says "You need a bow in hand."

1. **Trail Sense (P), level 1.** `vclevel 1`. The skill book should list Trail Sense, a bow bonus, and a short ping. `spawn Deer` nearby. It should ping on the map. Shoot it. The bow hit is harder than the same bow with no class.
2. **Aimed Shot, level 2.** `vclevel 2`. `spawn Greydwarf`. Use Aimed Shot, then shoot your target. The damage number is higher than a plain bow shot. One arrow should not be the whole fight. Note that number.
3. **Poison Arrow, level 5.** `vclevel 5`. `spawn Greyling`. Use Poison Arrow, then shoot. Your target should take poison.
4. **Snare, level 9.** `vclevel 9`. `spawn Greyling` and stand close. Use Snare. Your target should slow to a walk. This is not a bow shot.
5. **Bind Shot, level 14.** `vclevel 14`. `spawn Greyling`. Use Bind Shot, then shoot. Your target should be rooted. `spawn Eikthyr` and shoot it with Bind Shot again. The boss should slow, not freeze.
6. **Volley, level 18.** `vclevel 18`. `spawn Greyling 3` so they stand together. Use Volley and shoot one. The foe you shot should lose more health than the Aimed Shot you noted, and pierce should also hit the foes beside it.
7. **Quick Step, level 22.** `vclevel 22`. Use Quick Step. You should move faster for a few seconds. There is no speed passive under it.
8. **Boar Companion, level 26.** `vclevel 26`. `spawn Greyling` close. Use Boar Companion. A boar appears, not a wolf. It should run to that greyling and bite. Note the bite number. Use Boar Companion again. The new boar replaces the old one.
9. **Hunter's Mark, level 30.** `vclevel 30`. `spawn Greyling`. Shoot it once, then use Hunter's Mark and shoot again. The marked shot should hit harder. The boar should leave whatever it was biting and stay on that quarry, and the next bite should be higher than the unmarked bite.
10. **Field Dress, level 34.** `vclevel 34`. `vchp 60`. `vcstatus Poison`. Use Field Dress. You should heal over a few seconds, and the poison should drop. `vcstatus clear` after. `vcalle`, `vchp ally 60`, look at the ally, use it, and the ally should get the heal.
11. **Dead Draw (P), level 38.** `vclevel 38`. `spawn Greyling`. Use Aimed Shot, stand still, and shoot. That number should be higher than Volley on the same kind of foe. Use Aimed Shot again and loose it while you are running. The running arrow should be lower than the still one. A plain bow shot, with no Aimed Shot, should not get that extra pierce.
12. **Mend Companion, level 42.** `vclevel 42`. `vchp pet 50`. Use Mend Companion. It should heal your boar. Kill it with `vchit blunt pet 500`, then try Mend Companion. It should refuse.
13. **Winter Hide (P), level 46.** `vclevel 46`. `vcstatus Cold`. `vchit frost 40`. Freezing should hurt less than the same hit at `vclevel 45`. `vcstatus clear` after.
14. **Concuss, level 50.** `vclevel 50`. `spawn Greyling`. Use Concuss, then shoot. Your target should stagger. `spawn Eikthyr` and shoot it with Concuss. The boss should slow, not freeze.
15. **Trueshot, level 56.** `vclevel 56`. `spawn Greyling`. Use Trueshot, then shoot your target. The arrow should be a heavy crit and leave a mark. A later arrow, and the boar's bite, should hit that marked foe harder.
16. **Camouflage, level 64.** `vclevel 64`. `spawn Greyling`. Stand still and use Camouflage. Nearby foes should lose sight of you. Take a step. You should see "You moved." and the hide should drop. Use it again while you are already walking. It should say "Be still." and not hide you.
17. **Track (P), level 72.** `vclevel 72`. `vcalle` beside you. `spawn Deer` far enough that Trail Sense's short ping would miss it. You and the nearby ally should see through the mist, and the deer should ping from farther away than it did at level 1.
18. **Shared Quarry, level 80.** `vclevel 80`. This replaces Trueshot on the bar. Let the boar bite an unmarked greyling and note the number. Place three greylings in a line away from you, not in one pile. Use Shared Quarry and shoot the nearest one. You should see "The line is marked." The foe you hit and the foes behind it along the shot should all be marked, including ones the arrow did not stick in. The boar should leave any unmarked foe and bite down that quarry. Marked bites should be higher than the unmarked bite. `vcalle` and `vcswing ally` on a marked foe. That hit should be harder too. The crit should be heavier than Trueshot was.
