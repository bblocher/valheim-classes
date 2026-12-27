# Necromancer

Leather. Intelligence. Most actives spend eitr. Feign Death and Harm Touch spend stamina.

`devcommands` once. F8 and pick Necromancer. `vcarmor leather`.

Bones and Possession each have their own button; drag them from the class book. Grave Army is a second button and adds one more undead.

Test in level order. (P) skills stay off the bar.

1. **Deathly (P), level 1.** `vclevel 1`. You should have more health and stronger drains and damage over time, and no eitr yet.
2. **Lifetap, level 2.** `vclevel 2`. `vchp 70`. `spawn Greyling`. Use Lifetap. It should damage a foe and heal you for part of that hit. Your eitr should cover one Lifetap.
3. **Grave Candle, level 5.** `vclevel 5`. Use Grave Candle. A grave candle should circle you. Use it again to toggle it off.
4. **Plague, level 11.** `vclevel 11`. `spawn Greyling`. Use Plague. A poison over time.
5. **Curse, level 16.** `vclevel 16`. `spawn Greyling`. Put Plague on it, then use Curse. The ticks should hit harder.
6. **Feign Death, level 20.** `vclevel 20`. `spawn Greyling`. Use Feign Death. Foes should drop you, and you should lie still. It spends stamina.
7. **Bones, level 25.** `vclevel 25`. `spawn Greyling`. Use Bones and wait out the cast. A permanent skeleton with one sword and an iron helmet. Use it again. Recast should replace it.
8. **Possession, level 30.** `vclevel 30`. `spawn Greyling` and hurt it. Aim at it and press the Possession button (drag it from the class book if it is not on your bar), then stand still for 3 seconds. You lose health, a purple chomping skull circles it, and you hold 20 concentration. Kill it: it should get back up on your side, drop nothing, and rot away in 100 seconds.
9. **Pain Distribution, level 34.** `vclevel 34`. Summon Bones, look at it, and use Pain Distribution. A violet chain should join you. `vchit blunt` on yourself: you should lose less and Bones should take 50% x level / 80 of it.
10. **Cold Bone (P), level 43.** `vclevel 43`. `vcstatus Cold`. Freezing should hurt you less than at `vclevel 42`. `vcstatus clear` after. `heal`, then `vchit frost 40` if you also want the frost number.
11. **Convert Undead (P), level 48.** `vclevel 48`, raise Blood Magic. Hurt a wild skeleton below the tooltip's HP threshold inside its range. It should join you, lose 1% of its max health each second, and fall on its own.
12. **Harm Touch, level 57.** `vclevel 57`. `vchp 70`. `spawn Greyling`. Use Harm Touch. One heavy physical hit that also heals you. It spends stamina.
13. **Bone Golem, level 62.** `vclevel 62`. Ready Bone Golem on the shared button and cast it. A heavy blunt undead.
14. **Cremation, level 66.** `vclevel 66`. Hurt nothing: look at one of your tames or minions near enemies and cast. It should erupt in flames, vanish, burn the enemies around it, and leave ash for about 30 seconds (with the helmet on top for Bones, the crown for Big Bones). Looking at no tame should cost nothing.
15. **Grave Army, level 75.** `vclevel 75`. Have one undead already out. Use Grave Army. A second permanent undead. Its own bar button.
16. **Shadowed Soul, level 80.** `vclevel 80`. `spawn Greyling`. Put a damage over time on it. The ticks should be twice as fast as at `vclevel 79`, and both undead should stay stronger until they die.
