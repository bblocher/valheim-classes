# Enchanter

Robes. Intelligence. Actives spend eitr.

`devcommands` once. F8 and pick Enchanter. `vcarmor robes`.

Test in level order. (P) skills stay off the bar.

1. **Beguile (P), level 1.** `vclevel 1`. Your eitr should regenerate. `vcalle`. Nearby allies should get a little of that, and you should have no eitr yet.
2. **Spike, level 2.** `vclevel 2`. `spawn Greyling`. Use Spike. A short spirit hit. Your eitr should cover one Spike.
3. **Glimmer, level 5.** `vclevel 5`. Use Glimmer. A glimmer should circle you. Use it again to toggle it off.
4. **Mesmerize, level 8.** `vclevel 8`. `spawn Greyling`. Use Mesmerize. One foe should sleep until hurt. `spawn Eikthyr` and use it again. A boss should slow for a moment instead of sleeping.
5. **Languid, level 11.** `vclevel 11`. `spawn Greyling`. Use Languid. One foe should move slower.
6. **Clarity (P), level 14.** `vclevel 14`. `vcalle`. The group should regain eitr and stamina.
7. **Rune, level 20.** `vclevel 20`. `spawn Club` and equip it. `spawn Greyling`. Use Rune, then hit. Your next several weapon hits should deal bonus physical damage. Compare `vcswing` before and after Rune.
8. **Haste (P), level 26.** `vclevel 26`. `vcalle`. The group should swing faster than at `vclevel 25`.
9. **Color Flux, level 32.** `vclevel 32`. `spawn Greyling`. Use Color Flux. A foe should move slower and swing slower.
10. **Mire Mind (P), level 38.** `vclevel 38`. `heal`. `vchit poison 40`. Poison should hurt you less than at `vclevel 37`.
11. **Boon, level 41.** `vclevel 41`. `vchp 50`. Use Boon. `vcalle`, `vchp ally 50`, look at the ally, and use it again. A heal over time on you or an ally.
12. **Crowd, level 44.** `vclevel 44`. `spawn Greyling 3`. Use Crowd. Nearby foes should move and attack slower.
13. **Winter Mind (P), level 50.** `vclevel 50`. `heal`. `vchit frost 40`. You should take less frost than at `vclevel 49`. `vcstatus Cold`. Being cold should cut your eitr regen less. `vcstatus clear` after.
14. **Brilliance (P), level 56.** `vclevel 56`. `vcalle`. Nearby allies should have a larger stamina pool than at `vclevel 55`. A magic class's eitr from class skills stays at one cast of the most expensive spell it already has. Food and intelligence still add.
15. **Veil (P), level 62.** `vclevel 62`. `heal`. `vchit pierce 40`, then `heal` and `vchit fire 40`. You should take less pierce and less fire than at `vclevel 61`.
16. **Decoy, level 68.** `vclevel 68`. `spawn Greyling 3`. Use Decoy. A copy of you should taunt, then pop.
17. **Entrance, level 74.** `vclevel 74`. `spawn Greyling`. Use Entrance. A normal foe should be rooted and a friendly copy should fight for you. `spawn Eikthyr` and use it again. A boss should be slowed.
18. **Grand Entrance, level 80.** `vclevel 80`. This replaces Entrance on the bar. `spawn Eikthyr`. Use Grand Entrance. The boss slow should last longer.
