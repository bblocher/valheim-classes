# Monk

Leather armor. Dexterity.

`devcommands` once. F8 and pick Monk. `vcarmor leather`.

Test in level order. (P) skills stay off the bar.

1. **Martial Discipline (P), level 1.** `vclevel 1`. Swing unarmed, then `spawn Club`, equip it, and swing again. Unarmed and club hits should be harder, and you should move a little faster. The punches themselves should be as fast as they are with no class.
2. **Jab, level 2.** `vclevel 2`. `spawn Greyling`. Use Jab. It spends stamina.
3. **Feign Death, level 8.** `vclevel 8`. `spawn Greyling`. Use Feign Death in combat. Foes should drop you, and you should lie still, then get up.
4. **Mend, level 14.** `vclevel 14`. `vchp 50`. Use Mend. It should heal you and spend stamina.
5. **Stone Stance, level 18.** `vclevel 18`. Use Stone Stance. Your armor should rise for a while. `vchit blunt 40` during it should hurt less than the same hit after it ends.
6. **Flurry, level 21.** `vclevel 21`. Use Flurry. You should swing faster for a short time.
7. **Cadence (P), level 27.** `vclevel 27`. `vcalle`. A nearby ally should regain stamina faster.
8. **Kick, level 34.** `vclevel 34`. `spawn Greyling`. Use Kick. The foe in front of you should be stunned briefly.
9. **Light Feet (P), level 40.** `vclevel 40`. `vcalle`. `vchit fall 80` and `vchit fall ally 80`. `vchit frost 40` and `vchit frost ally 40`. You and a nearby ally should take less fall damage and less frost than at `vclevel 39`.
10. **Flying Kick, level 44.** `vclevel 44`. `spawn Greyling`. Stand back and use Flying Kick. You should dash in and stun.
11. **Inner Focus, level 47.** `vclevel 47`. Use Inner Focus. Stamina skills should cost less, and `vchit blunt 40` should not stagger you.
12. **Evade, level 54.** `vclevel 54`. Use Evade. A short burst of speed.
13. **Cinder Skin (P), level 60.** `vclevel 60`. `heal`. `vchit fire 40`. A fire hit should hurt less than at `vclevel 59`.
14. **Wholeness, level 64.** `vclevel 64`. `vchp 50`. Use Wholeness. A heal over time on yourself.
15. **Still Mind (P), level 67.** `vclevel 67`. `spawn Greyling` and let it hit you several times. Some hits should miss you.
16. **Palm, level 73.** `vclevel 73`. `spawn Greyling 3`. Use Palm. A physical burst around you.
17. **Celestial Fists, level 80.** `vclevel 80`. This replaces Flurry on the bar. `spawn Greyling 3`. The faster swings should ignore some armor and reach a second foe.
