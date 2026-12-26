# Necromancer

Leather. Intelligence. Most actives spend eitr. Feign Death and Harm Touch spend stamina.

`devcommands` once. F8 and pick Necromancer. `vcarmor leather`.

Bones and Possession share one bar button: aim at a wild foe and it casts Possession, otherwise it raises Bones. Ghoul and Revenant each have their own button; drag them from the class book. Grave Army is a second button and adds one more undead.

Test in level order. (P) skills stay off the bar.

1. **Deathly (P), level 1.** `vclevel 1`. You should have more health and stronger drains and damage over time, and no eitr yet.
2. **Lifetap, level 2.** `vclevel 2`. `vchp 70`. `spawn Greyling`. Use Lifetap. It should damage a foe and heal you for part of that hit. Your eitr should cover one Lifetap.
3. **Grave Candle, level 5.** `vclevel 5`. Use Grave Candle. A grave candle should circle you. Use it again to toggle it off.
4. **Plague, level 11.** `vclevel 11`. `spawn Greyling`. Use Plague. A poison over time.
5. **Curse, level 16.** `vclevel 16`. `spawn Greyling`. Put Plague on it, then use Curse. The ticks should hit harder.
6. **Feign Death, level 20.** `vclevel 20`. `spawn Greyling`. Use Feign Death. Foes should drop you, and you should lie still. It spends stamina.
7. **Bones, level 25.** `vclevel 25`. `spawn Greyling`. Use Bones and wait out the cast. A permanent skeleton with one sword and an iron helmet. Use it again. Recast should replace it.
8. **Possession, level 30.** `vclevel 30`. `spawn Greyling` and hurt it. Aim at it and press the shared summon button (dragging Possession from the class book places that button), then stand still for 3 seconds. You lose health, a purple chomping skull circles it, and you hold 20 concentration. Kill it: it should get back up on your side, drop nothing, and rot away in 100 seconds.
9. **Invoke Death, level 34.** `vclevel 34`. `spawn Greyling`. Put Plague on it, then use Invoke Death. `spawn Wraith` and do the same. A foe that is immune to poison should take the burst as frost.
10. **Soul Bond, level 39.** `vclevel 39`. `vcalle`. Look at the ally and use Soul Bond. `vchit blunt ally 40`. A quarter of the damage they take should hit the ally you choose. Confirm you picked who takes the share.
11. **Cold Bone (P), level 43.** `vclevel 43`. `vcstatus Cold`. Freezing should hurt you less than at `vclevel 42`. `vcstatus clear` after. `heal`, then `vchit frost 40` if you also want the frost number.
12. **Grave Armor (P), level 48.** `vclevel 48`. `heal`. `vchit pierce 40`. Pierce should hurt you less than at `vclevel 47`.
13. **Ghoul, level 52.** `vclevel 52`. Drag Ghoul to the bar and cast it. A permanent ghoul. It should leap and bleed. `spawn Greyling` so it has something to fight.
14. **Harm Touch, level 57.** `vclevel 57`. `vchp 70`. `spawn Greyling`. Use Harm Touch. One heavy physical hit that also heals you. It spends stamina.
15. **Bone Golem, level 62.** `vclevel 62`. Ready Bone Golem on the shared button and cast it. A heavy blunt undead.
16. **Ash Bone (P), level 66.** `vclevel 66`. `heal`. `vchit fire 40`. Fire should hurt you less than at `vclevel 65`.
17. **Revenant, level 71.** `vclevel 71`. Drag Revenant to the bar and cast it. A fast undead that splashes. `spawn Greyling 3`.
18. **Grave Army, level 75.** `vclevel 75`. Have one undead already out. Use Grave Army. A second permanent undead, of a different type from the one already out. Its own bar button.
19. **Shadowed Soul, level 80.** `vclevel 80`. `spawn Greyling`. Put a damage over time on it. The ticks should be twice as fast as at `vclevel 79`, and both undead should stay stronger until they die.
