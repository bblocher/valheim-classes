# Druid

Leather armor. Wisdom.

`devcommands` once. F8 and pick Druid. `vcarmor leather`.

Test in level order. (P) skills stay off the bar. Forms spend stamina. The other actives spend eitr.

1. **Nature's Blessing (P), level 1.** `vclevel 1`. You should regenerate, and you should have no eitr yet. `puke`, then `spawn CookedMeat` and eat it. Food should last longer than it did with no class.
2. **Spike, level 2.** `vclevel 2`. `spawn Greyling`. Use Spike. A short pierce. Your eitr should cover one Spike.
3. **Firefly, level 5.** `vclevel 5`. Use Firefly. A firefly should circle you. Use it again to toggle it off.
4. **Regrowth, level 8.** `vclevel 8`. `vchp 50`. Use Regrowth. `vcalle`, `vchp ally 50`, look at the ally, and use it again. A heal over time on you or an ally.
5. **Creeping Vines, level 11.** `vclevel 11`. `spawn Greyling`. Use Creeping Vines. A poison that stays on one foe.
6. **Entangle, level 14.** `vclevel 14`. `spawn Greyling`. Use Entangle. A normal foe should be rooted. `spawn Eikthyr` and use it again. A boss should slow.
7. **Thorns, level 20.** `vclevel 20`. Use Thorns, then `spawn Greyling` and let it hit you. The attacker should take damage. `vcalle`, put Thorns on the ally, and `vchit blunt ally 40` from a greyling is the live version. The command hit has no attacker, so use the greyling for the thorns check.
8. **Wolf Form, level 26.** `vclevel 26`. Use Wolf Form. You should become a wolf and move faster. Use it again to leave the form.
9. **Ember, level 32.** `vclevel 32`. `spawn Greyling 3`. Use Ember. A fire burst.
10. **Nature Spirit, level 38.** `vclevel 38`. `spawn Greyling`. Use Nature Spirit. It should bleed the creature it is fighting. Use it again. Recast should replace it.
11. **Bear Form, level 44.** `vclevel 44`. Use Bear Form. You should become a bear, with more health and armor. `vchit poison 40` in the form should hurt less. Use it again to leave.
12. **Barkskin, level 48.** `vclevel 48`. Use Barkskin, then `vchit blunt 40`. `vcalle`, put it on the ally, then `vchit blunt ally 40`. A damage shield on you or an ally.
13. **Pack Stride (P), level 50.** `vclevel 50`. Use Wolf Form. `vcalle`. A nearby ally should move faster. `vchit frost ally 40` should hurt the ally less while you are a wolf.
14. **Lox Form, level 56.** `vclevel 56`. Use Lox Form. You should become a lox, with a lot more health, and carry much more. `spawn Wood 20` and pick it up if you want to see the weight.
15. **Stormhide (P), level 62.** `vclevel 62`. Be a wolf so Pack Stride is on you. `vchit blunt 40`. You should have more armor than the same hit out of the form.
16. **Hail, level 74.** `vclevel 74`. Leave the form if you are still in one. `spawn Greyling 3`. Use Hail. A frost burst.
17. **Nature's Avatar, level 80.** `vclevel 80`. Use Nature's Avatar. You should gain every form at once, plus physical damage. `vcalle`, `vchp ally 70`. A group heal over time should tick on the ally.
