# Enchanter

Leather armor. Intelligence.

`devcommands` once. F8 and pick Enchanter. `vcarmor leather`.

Test in level order. (P) skills stay off the bar. A step during a cast cancels it and spends nothing. Stand still when you cast. Meditate fills eitr if a later spell costs more than the small class pool.

1. **Beguile (P), level 1.** `vclevel 1`. The skill book should list Beguile. You should have a small eitr pool, and it should come back faster than with no class. `vcalle`. A nearby ally who uses eitr should get a little of that return.
2. **Spike, level 2.** `vclevel 2`. `spawn Greyling`. Use Spike. A violet spike hits your target and spends eitr. One Spike should fit in the class pool. It should take a few Spikes to kill the greyling. Note the hit.
3. **Glimmer, level 5.** `vclevel 5`. Use Glimmer. A violet glimmer should circle you. Use it again and the light should go out.
4. **Mesmerize, level 8.** `vclevel 8`. `spawn Greyling`. Use Mesmerize. Your target should sleep and not move until it is hurt. `spawn Eikthyr` and use it again. A boss should slow for a moment, not sleep.
5. **Meditate, level 10.** `vclevel 10`. Spend your eitr with Spike, then use Meditate. You sit, the screen goes dark except health, eitr, and the bar, sound stops, and eitr fills faster the longer you sit. Move, or use Meditate again. The view and sound come back.
6. **Weight, level 16.** `vclevel 16`. `spawn Greyling 3`. Use Weight. Nearby foes should move slower and swing slower. `spawn Eikthyr` and use it again. A boss should slow, not freeze, and should still swing. It spends more eitr than Mesmerize.
7. **Clarity (P), level 18.** `vclevel 18`. `vcalle`. You and the ally should recover stamina faster than at `vclevel 17`.
8. **Rune, level 22.** `vclevel 22`. `spawn Club` and equip it. `spawn Greyling`. Use Rune, then `vcswing`. The next four weapon hits should deal extra blunt damage. `vcalle`, look at the foe, and `vcswing ally`. The ally's next weapon hits should get the same bonus.
9. **Haste (P), level 28.** `vclevel 28`. `vcalle`. You and the ally should swing faster than at `vclevel 27`, and a haste icon should show.
10. **Gloss (P), level 34.** `vclevel 34`. Use Rune again. The Rune icon should show six hits, not four. `spawn Greyling` and `vcswing`. Each of those hits should also deal spirit, so the foe loses more than the same swing did at `vclevel 33`.
11. **Decoy, level 40.** `vclevel 40`. `spawn Greyling 3`. Use Decoy. A skeleton should step in, foes should turn on it, and then it should pop.
12. **Boon, level 46.** `vclevel 46`. `vchp 50`. Use Boon. Green light should mend you over about eight seconds, for more than a token. `vcalle`, `vchp ally 50`, look at the ally, and use it again. The ally should mend instead.
13. **Linger (P), level 48.** `vclevel 48`. `spawn Greyling`. Use Mesmerize. The sleep should last about four seconds longer than it did at `vclevel 47`. `spawn Eikthyr` and use Mesmerize again. A boss should still only slow for a moment.
14. **Echo, level 52.** `vclevel 52`. `spawn Draugr`. Use Echo. A spirit hit on your target, heavier than the Spike you noted at level 2. `spawn Draugr`, Mesmerize it, then Echo. The slept foe should take a heavier hit than one that was not asleep. `spawn Greyling`, use Weight, then Echo the slowed one. That hit should be heavier too.
15. **Entrance, level 56.** `vclevel 56`. `spawn Greyling`. Use Entrance. Your target should be held in place and a copy of it should fight for you for about eight seconds. `spawn Wolf` and use it again. The wolf should be held still, and no wolf should be spawned. `spawn Eikthyr` and use it again. A boss should slow for about four seconds, not freeze, and no copy should appear.
16. **Unclouded (P), level 58.** `vclevel 58`. `heal`. `vchit poison 40`. Poison should hurt you less than at `vclevel 57`. `heal`, then `vchit frost 40`. Frost should hurt the same as at `vclevel 57`.
17. **Brilliance (P), level 62.** `vclevel 62`. `vcalle`. You and the ally should have a larger stamina pool than at `vclevel 61`. A magic class's eitr from class skills stays the flat class pool. Food and wisdom still add.
18. **Lance, level 68.** `vclevel 68`. Spike on the bar is now Lance. There should not be a second spike button. `spawn Draugr`. Use Lance. It should hit harder than Spike, and harder than Echo on a foe that is not asleep or slowed. `spawn Draugr`, Mesmerize it, then use Echo. That slept Echo should still hit harder than Lance. Lance spends more eitr than Echo.
19. **Grand Entrance, level 80.** `vclevel 80`. This replaces Entrance on the bar. `spawn Eikthyr`. Use Grand Entrance. The boss slow should last about eight seconds, not four. `spawn Greyling`. The hold and the copy should last about fourteen seconds, not eight. It spends more eitr than Entrance.
