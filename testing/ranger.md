# Ranger

Medium armor. Dexterity. These skills spend stamina. Have a bow for the shot skills.

`devcommands` once. F8 and pick Ranger. `vcarmor medium`. `spawn Bow` and `spawn ArrowWood 40`. Equip the bow.

Test in level order. (P) skills stay off the bar.

1. **Hunt (P), level 1.** `vclevel 1`. `spawn Deer`. Shoot it. Bow hits should be harder than with no class. Nearby creatures should ping at a short range.
2. **Shot, level 2.** `vclevel 2`. `spawn Greyling`. Use Shot.
3. **Poison Arrow, level 5.** `vclevel 5`. `spawn Greyling`. Use Poison Arrow. The shot should poison.
4. **Snare, level 9.** `vclevel 9`. `spawn Greyling`. Use Snare. A foe should move slower.
5. **Bind Shot, level 17.** `vclevel 17`. `spawn Greyling`. Use Bind Shot. A bow hit should root briefly. `spawn Eikthyr` and use it again. A boss should slow.
6. **Volley, level 21.** `vclevel 21`. `spawn Greyling 3` so they stand together. Use Volley. The shot should also hit foes beside the target.
7. **Hunter's Mark, level 25.** `vclevel 25`. `spawn Greyling`. Use Hunter's Mark, then shoot it. Bow hits should hurt it more than the shot before the mark.
8. **Field Heal, level 33.** `vclevel 33`. `vchp 60`. Use Field Heal. `vcalle`, `vchp ally 60`, look at the ally, and use it again. A small heal over time on you or an ally.
9. **Animal Companion, level 40.** `vclevel 40`. `spawn Greyling`. Use Animal Companion. Mark the greyling. The animal should focus your mark. Use the skill again. Recast should replace it.
10. **Mend Companion, level 44.** `vclevel 44`. `vchp pet 50`. Use Mend Companion. It should heal your animal. Kill the animal with `vchit blunt pet 500`, then try Mend. It should refuse.
11. **Winter Cloak (P), level 48.** `vclevel 48`. `vcstatus Cold`. Freezing should hurt less than at `vclevel 47`. `vcstatus clear` after.
12. **Jolt, level 52.** `vclevel 52`. `spawn Greyling`. Use Jolt. A shot that stuns briefly.
13. **Trueshot, level 56.** `vclevel 56`. `spawn Greyling`. Use Trueshot, then shoot. The next shot should be a heavy crit and apply Hunter's Mark.
14. **Camouflage, level 64.** `vclevel 64`. `spawn Greyling`. Use Camouflage and stand still. Nearby foes should lose sight of you. Take a step. Moving should break it.
15. **Track (P), level 72.** `vclevel 72`. `vcalle`. `spawn Deer` far enough that Hunt's short ping would miss it. You and nearby allies should see creatures through the mist, at a longer ping than Hunt.
16. **Evasion, level 76.** `vclevel 76`. Use Evasion. A short burst of speed.
17. **Earthcaller, level 80.** `vclevel 80`. This replaces Trueshot on the bar. `spawn Greyling 3` in a line. Use Earthcaller and shoot through them. The next shot should mark every foe it passes. `vcalle`. `vcswing ally` on a marked foe. Your animal and allied bows should hit those foes harder. The ally swing is a slash, so also shoot the mark yourself and have the animal attack it.
