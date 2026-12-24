# Shaman

Medium armor. Wisdom. Actives spend eitr unless the sheet says otherwise.

`devcommands` once. F8 and pick Shaman. `vcarmor medium`.

Test in level order. (P) skills stay off the bar.

1. **Spirit Watch (P), level 1.** `vclevel 1`. `vcalle`. `vcswing ally` on a `spawn Greyling`. Nearby allies should deal a little more damage than `vcswing ally` with no shaman nearby, and the ally should have a little more health. You should have no eitr yet.
2. **Shock, level 2.** `vclevel 2`. `spawn Greyling`. Use Shock. A short spirit bolt. Your eitr should cover one Shock.
3. **Spirit Flame, level 5.** `vclevel 5`. Use Spirit Flame. A spirit flame should circle you. Use it again to toggle it off.
4. **Malaise, level 7.** `vclevel 7`. `spawn Greyling`. Use Malaise. One foe should move slower.
5. **Heal, level 12.** `vclevel 12`. `vchp 50`. Use Heal.
6. **Haste (P), level 20.** `vclevel 20`. `vcalle`. You and the ally should swing faster. Compare a weapon swing with `vclevel 19`.
7. **Venom, level 24.** `vclevel 24`. `spawn Greyling`. Use Venom. A poison over time.
8. **Cannibalize, level 29.** `vclevel 29`. `heal`. Use Cannibalize. It spends health and restores eitr. It does not spend eitr.
9. **Fleet Spirit, level 34.** `vclevel 34`. `vcalle`. Use Fleet Spirit. You and nearby allies should move faster for a short time.
10. **Poison Ward (P), level 38.** `vclevel 38`. `vcalle`. `vchit poison 40` and `vchit poison ally 40`. The group should take less poison than at `vclevel 37`.
11. **Disease, level 46.** `vclevel 46`. `spawn Greyling`. Use Disease. A damage over time that also slows.
12. **Cure, level 50.** `vclevel 50`. `vcstatus Poison`. Use Cure. The poison should clear. `vcstatus clear` if it does not.
13. **Totem, level 54.** `vclevel 54`. `spawn Greyling 3`. Use Totem. A totem should pulse. Check both a slow pulse and a heal pulse if the skill offers a choice. If it does not, write down which pulse you got.
14. **Ancestral Guard, level 63.** `vclevel 63`. `vcalle`. Use Ancestral Guard, then `vchit frost 40` and `vchit frost ally 40`. The group should resist more for a while.
15. **Glacier, level 68.** `vclevel 68`. `spawn Greyling`. Use Glacier. A frost bolt.
16. **Elemental Weapon (P), level 72.** `vclevel 72`. `vcalle`. `spawn Greyling`. `vcswing ally`. Ally weapons should gain frost or lightning. Note the damage type on the foe.
17. **Torpor, level 80.** `vclevel 80`. This replaces Malaise on the bar. `spawn Greyling 3`. Use Torpor. The slow should last longer and also cut attack speed, and it should hit an area.
