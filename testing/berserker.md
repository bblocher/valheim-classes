# Berserker

Leather armor. Strength.

`devcommands` once. F8 and pick Berserker. `vcarmor leather`. `spawn AxeIron` and equip it.

Test in level order. (P) skills stay off the bar.

1. **Frenzy (P), level 1.** `vclevel 1`. Swing the axe at full health. `vchp 40` and swing again. Under half health you should swing faster and harder. Axes should hit harder at any health.
2. **Chop, level 2.** `vclevel 2`. `spawn Greyling`. Use Chop. It spends stamina.
3. **Thrown Axe, level 8.** `vclevel 8`. `spawn Greyling`. Use Thrown Axe.
4. **Thick Skin (P), level 14.** `vclevel 14`. `vchit blunt 40`. You should have more armor than at `vclevel 13`, and `vchit blunt 80` should stagger you less.
5. **War Cry, level 18.** `vclevel 18`. `spawn Greyling 3`. Use War Cry. Nearby foes should turn on you.
6. **Roar, level 21.** `vclevel 21`. `spawn Greyling 3`. Use Roar. Nearby foes should slow. Some should be stunned briefly.
7. **Reckless, level 27.** `vclevel 27`. Use Reckless. You should lose armor and gain damage. Compare `vcswing` before and during it. `spawn Greyling` first so the swing has a target.
8. **Bleed, level 31.** `vclevel 31`. `spawn Greyling`. Use Bleed. The slash should keep bleeding after the hit.
9. **Fever (P), level 34.** `vclevel 34`. `heal`. `vchit poison 40`. Poison should hurt less than at `vclevel 33`.
10. **Leap, level 40.** `vclevel 40`. `spawn Greyling`. Stand back and use Leap. You should close the gap and hit in a slash.
11. **Winter Skin (P), level 47.** `vclevel 47`. `vcstatus Cold`. Freezing should drain less stamina than at `vclevel 46`. `vcstatus clear` when you are done.
12. **Stomp, level 50.** `vclevel 50`. `spawn Greyling 3`. Use Stomp.
13. **Thick Hide (P), level 54.** `vclevel 54`. `heal`. `vchit pierce 40`. Pierce should hurt less than at `vclevel 53`.
14. **Cinder Hide (P), level 60.** `vclevel 60`. `heal`. `vchit fire 40`. Fire should hurt less than at `vclevel 59`.
15. **Bloodlust (P), level 67.** `vclevel 67`. `vchp 50`. `spawn Greyling`. Kill it. A kill should heal you a little and give stamina back.
16. **Decapitate (P), level 73.** `vclevel 73`. `spawn Greyling`. `vchp foe 15`. Slash it. Slash should hit harder than the same swing at full health.
17. **Kerasian Rage, level 80.** `vclevel 80`. Use Kerasian Rage. `vchit blunt 40` should not stagger you, axe damage should jump (`vcswing` on a `spawn Greyling`), and you should bleed yourself.
