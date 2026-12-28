# Shadow Knight

Heavy armor. Strength. These skills spend stamina.

`devcommands` once. F8 and pick Shadow Knight. `vcarmor heavy`.

Test in level order. (P) skills stay off the bar.

1. **Hate (P), level 1.** `vclevel 1`. `heal`. You should have more health than with no class. `vchp 60`. `spawn Greyling` and `vcswing`. The swing should give you a little life back.
2. **Strike, level 2.** `vclevel 2`. `spawn Greyling`. Use Strike. It spends stamina. One slash should not kill a full greyling.
3. **Harm Touch, level 3.** `vclevel 3`. `vchp 50`. `spawn Greyling`. Use Harm Touch. A heavier blunt hit than Strike, and you should heal. A full greyling should still be standing if nothing else has hit it.
4. **Siphon, level 8.** `vclevel 8`. `vchp 50`. `spawn Greyling`. Use Harm Touch and note the heal, then `spawn Greyling` and use Siphon. Siphon should spend stamina and heal you for less.
5. **Shackle, level 12.** `vclevel 12`. `spawn Greyling`. Use Shackle. The greyling should be pinned and barely able to move.
6. **Shackle on a boss, level 12.** `spawn Eikthyr`. Use Shackle. Eikthyr should slow, not freeze.
7. **Blood Pact (P), level 16.** `vclevel 16`. `vcalle`. `vchp ally 40`. `vchp 50`. `spawn Greyling`. Use Harm Touch. The ally should gain a smaller heal than you did. `vcswing` the greyling. The ally should gain a little life from that swing too.
8. **Challenge, level 20.** `vclevel 20`. `spawn Greyling 3`. Use Challenge. They should turn toward you and come for you.
9. **Terror, level 24.** `vclevel 24`. `spawn Greyling 3`. Use Terror. They should keep coming, but move slower, and their hits should land lighter.
10. **Blood Price, level 28.** `vclevel 28`. Note your health, then use Blood Price. You should spend health. `spawn Draugr` and use Harm Touch. `spawn Draugr` and use Harm Touch again without Blood Price. The first draugr should lose more health than the second, and the first heal should be larger.
11. **Blood Link, level 34.** `vclevel 34`. `vcalle`. Look at the ally and use Blood Link. `vchit blunt ally 40`. You should lose about a quarter of that 40. The ally should lose less than a full 40. Walk more than 16 meters away and `vchit blunt ally 40` again. That hit should stay on the ally.
12. **Unholy Strike, level 38.** `vclevel 38`. `spawn Draugr`. Use Unholy Strike. A heavy slash, heavier than Strike, and it spends stamina.
13. **Disease, level 42.** `vclevel 42`. Do not use Blood Price. `spawn Draugr`. Use Disease. Poison should cling to it. Use Harm Touch. `spawn Draugr` and use Harm Touch with no Disease. The diseased draugr should lose more health.
14. **Dread (P), level 48.** `vclevel 47`. `heal`. `vchit blunt 40` and `vchit frost 40`. Note both. `vclevel 48`. `heal`. `vchit blunt 40` and `vchit frost 40`. Blunt should hurt less because your armor is thicker, and frost should hurt less than it did at 47. `vcstatus clear` if a cold icon is left up.
15. **Hungry Edge (P), level 54.** `vclevel 53`. `vchp 40`. `spawn Draugr`. Use Harm Touch and note the heal. `vclevel 54`. `vchp 40`. `spawn Draugr`. Use Harm Touch. The heal should be clearly larger than at 53.
16. **Thirst (P), level 58.** `vclevel 57`. `vchp 30`. `spawn Greyling`. `vcswing` and note the life you gain. `vclevel 58`. `vchp 30`. `vcswing` a greyling. That swing should feed you more than the one at 57.
17. **Execute (P), level 64.** `vclevel 64`. Do not use Blood Price or Disease. `spawn Troll`. Use Harm Touch and note how much health it loses. `vchp foe 30`. Use Harm Touch again. The hurt troll should lose more health than the first hit took.
18. **Martyr (P), level 68.** `vclevel 68`. `vcalle`. Look at the ally and use Blood Link. `vchit blunt ally 40`. You should lose more than the quarter you lost at level 34.
19. **Death Peace, level 72.** `vclevel 72`. `spawn Greyling`. Use Death Peace. You should drop still, and the greyling should lose you. Use Death Peace again to stand.
20. **Innoruuk's Curse, level 80.** `vclevel 80`. Harm Touch on the bar is now Innoruuk's Curse. `vchp 50`. `vcalle`. `vchp ally 40`. `spawn Troll` and `spawn Draugr 2`. Stand among them and use it. It spends stamina. Each nearby foe should be hit. The troll should turn on you. You should heal, and the ally should gain life.
