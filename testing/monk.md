# Monk

Leather armor. Dexterity.

`devcommands` once. F8 and pick Monk. `vcarmor leather`.

Test in level order. (P) skills stay off the bar. Stamina skills spend stamina, not eitr. Punch animations keep their own speed. A bonus only multiplies that speed.

1. **Martial Discipline (P), level 1.** `vclevel 1`. The skill book should list Martial Discipline. Swing unarmed. The punch should hit harder than the same swing with no class, and you should move a little faster. The punch animation should not be faster than it is with no class. `spawn Club`, equip it, and swing. That club hit should also be harder.
2. **Jab, level 2.** `vclevel 2`. `spawn Greyling`. Use Jab with empty hands. Your fist cracks your target in the chest, and it spends stamina. It should not kill a greyling in one cast. Equip the club and use Jab again. That hit should be harder than the empty-hand Jab, because the club uses the same discipline.
3. **Feign Death, level 8.** `vclevel 8`. `spawn Greyling`. Use Feign Death while it is hitting you. It should drop you and lose you, and you should lie still. After a moment, press a key or move to stand. You should see "You rise swinging." and your punches should come out faster for a few seconds. That speed is its own effect, so Stone Stance can stay up at the same time once you have it.
4. **Mend, level 14.** `vclevel 14`. `vchp 50`. Use Mend while looking at the ground. It should heal you and spend stamina. `vcalle`, `vchp ally 50`, look at the ally, and use Mend. The ally should be healed instead.
5. **Stone Stance, level 18.** `vclevel 18`. Use Stone Stance. Your armor should rise and stay up. `vchit blunt 40` during it should hurt less than the same hit after it ends.
6. **Flurry, level 21.** `vclevel 21`. Use Flurry. Your unarmed punches should come out faster for a few seconds. The clip should still be the punch clip, only quicker. This is not yet Celestial Fists: a second greyling beside the one you punch should not take that punch.
7. **Open Hand (P), level 27.** `vclevel 26`. `spawn Greyling`. Use Jab and note the hit. `vclevel 27`. Use Jab on the same kind of foe. It should hit harder than it did at 26. Palm and Kick pick up the same extra when you learn them.
8. **Cadence (P), level 30.** `vclevel 30`. `vcalle`. You and a nearby ally should regain stamina faster than at `vclevel 29`.
9. **Kick, level 34.** `vclevel 34`. `spawn Greyling`. Use Kick. Your target should be stunned, and the kick should also deal a blunt hit. `spawn Eikthyr` and use Kick. The boss should slow, not freeze.
10. **Light Feet (P), level 40.** `vclevel 40`. `vcalle`. `vchit fall 80` and `vchit fall ally 80`. You and a nearby ally should take less fall damage than at `vclevel 39`. `vchit frost 40` should hurt the same as it did at `vclevel 39`. This is not a frost resist.
11. **Flying Kick, level 44.** `vclevel 44`. `spawn Greyling`. Stand back and use Flying Kick. You should dash in, stun your target, and deal a blunt hit. `spawn Eikthyr` and use it again. The boss should slow, not freeze.
12. **Inner Focus, level 48.** `vclevel 48`. Use Inner Focus. The next stamina skill should cost less than it did at `vclevel 47`. `vchit blunt 40` during it should not stagger you. Let it end before the next step, or Stone Stance and Evade will fight it for the same buff.
13. **Evade, level 54.** `vclevel 54`. Use Evade. You should sprint faster for a few seconds. This does not speed up the punch animation.
14. **Rising Spirit (P), level 60.** `vclevel 59`. `spawn Greyling`. Use Feign Death, then stand. The fast fists should be the short stand-up burst. `vclevel 60`. Use Stone Stance, then Feign and stand again. The armor buff should still be up, and your punches should also come out faster for longer than they did at 59. You should see "You rise swinging." Punch the same foe twice. The first punch should hit harder than the second.
15. **Wholeness, level 64.** `vclevel 64`. `vchp 50`. Look at the ground and use Wholeness. It spends stamina, and your health should climb for a few seconds.
16. **Still Mind (P), level 67.** `vclevel 67`. `spawn Greyling` and let it hit you several times. Some of those hits should miss. It will not miss every hit.
17. **Palm, level 73.** `vclevel 73`. `spawn Greyling 3`. Stand in the middle and use Palm. Every nearby foe should take a heavy blunt hit. It spends stamina. These greylings should drop.
18. **Celestial Fists, level 80.** `vclevel 80`. This replaces Flurry on the same button. Use Celestial Fists. `spawn Greyling 2` so they stand together, and punch one with empty hands. The other greyling should take a blunt hit. `spawn Draugr` until one is wearing a helmet, or `spawn StoneGolem`. Punch it during the buff, wait until the buff ends, and punch it again. The buffed unarmed punch should take off more health, because part of the armor is ignored. Equip `spawn Club` and swing it at two greylings while the buff is up. The club should not hit the second foe. A greyling with no armor will not show the armor part. That is expected.
