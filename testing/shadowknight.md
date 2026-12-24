# Shadow Knight

Heavy armor. Strength. These skills spend stamina.

`devcommands` once. F8 and pick Shadow Knight. `vcarmor heavy`.

Test in level order. (P) skills stay off the bar.

1. **Hate (P), level 1.** `vclevel 1`. `vchp 70`. `spawn Greyling` and hit it. You should have more health. A hit you land should heal you a little.
2. **Strike, level 2.** `vclevel 2`. `spawn Greyling`. Use Strike.
3. **Harm Touch, level 3.** `vclevel 3`. `vchp 60`. `spawn Greyling`. Use Harm Touch. A heavy physical hit that heals you.
4. **Snare, level 11.** `vclevel 11`. `spawn Greyling`. Use Snare. A foe should move slower.
5. **Siphon, level 15.** `vclevel 15`. `vchp 70`. `spawn Greyling`. Use Siphon. A smaller physical hit that also heals you.
6. **Blood Pact (P), level 18.** `vclevel 18`. `vcalle`. `vchp ally 50`. `spawn Greyling`. Use Harm Touch or Siphon. The nearest ally should gain a smaller heal.
7. **Terror, level 22.** `vclevel 22`. `spawn Greyling 3`. Use Terror. Nearby foes should lose you and move slower.
8. **Dark Empowerment, level 26.** `vclevel 26`. Note your health, then use Dark Empowerment. `spawn Greyling` and `vcswing`. You should spend health and deal more damage.
9. **Blood Link, level 34.** `vclevel 34`. `vcalle`. Look at the ally and use Blood Link. `vchit blunt ally 40`. A quarter of that damage should hit you.
10. **Disease, level 38.** `vclevel 38`. `spawn Greyling`. Use Disease. A poison that stays on one foe.
11. **Dread (P), level 42.** `vclevel 42`. `heal`. `vchit blunt 40`. You should have more armor than at `vclevel 41`. `vcstatus Cold`. Freezing should hurt less. `vcstatus clear` after.
12. **Grave Armor (P), level 49.** `vclevel 49`. `heal`. `vchit pierce 40`. Pierce should hurt less than at `vclevel 48`.
13. **Dread Sight, level 54.** `vclevel 54`. `spawn Greyling`. Use Dread Sight, then hit. Physical hits should hurt them more than the hit before the mark.
14. **Unholy Blade (P), level 57.** `vclevel 57`. `spawn Greyling`. Hit it once, then hit it again. Foes you hit should take more physical damage afterward.
15. **Cinder Pact (P), level 65.** `vclevel 65`. `heal`. `vchit fire 40`. Fire should hurt less than at `vclevel 64`.
16. **Death Peace, level 72.** `vclevel 72`. `spawn Greyling`. Use Death Peace. Foes should drop you, and you should lie still.
17. **Innoruuk's Curse, level 80.** `vclevel 80`. This replaces Harm Touch on the bar. `vchp 60`. `vcalle`. `spawn Greyling 3`. Use Innoruuk's Curse. It should hit everything nearby, taunt them, and splash the heal to the ally.
