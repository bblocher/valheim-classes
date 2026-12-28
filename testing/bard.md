# Bard

Heavy armor. Charisma. Songs do not spend stamina or eitr. Stab, Press, Drive, and Coda spend stamina.

`devcommands` once. F8 and pick Bard. `vcarmor heavy`.

You can keep three songs. A fourth replaces the oldest. A shout does not stop the songs. A new song swells over about three seconds. Reprise skips that swell. If a song says it is not ready, wait and use it again. The bar holds ten skills. A later skill starts in the class book. Drag it onto the bar to use it.

Test in level order. (P) skills stay off the bar.

1. **Voice (P), level 1.** `vclevel 1`. The skill book should list Voice, and its line should show more health. You should have more health than with no class. It should not list a speed bonus. Speed comes from Road Song.
2. **Stab, level 2.** `vclevel 2`. `spawn Greyling`. Use Stab on it. It spends stamina. A pierce hit. It should not kill the greyling in one stab. Use it with no foe in front. It should say there is no target, and it should not spend stamina. Note the hit.
3. **Road Song, level 6.** `vclevel 6`. `vcalle`. Use Road Song. The group should move faster. `vclevel 40` and play it again. The bonus should be larger. Set the level back with `vclevel 6` if you are walking in order.
4. **Verse, level 10.** `vclevel 10`. `vcalle`. Use Verse. The group should regain stamina while it plays.
5. **Hymn, level 14.** `vclevel 14`. `vchp 80`. `vcalle`. `vchp ally 80`. Use Hymn. The group's health should climb a little while it plays.
6. **Shout, level 18.** `vclevel 18`. Use Verse, then `spawn Greyling 3` and use Shout. The foes in front of you should stop short. Verse should keep playing. Note how long they stay stopped.
7. **Shout on a boss, level 18.** `spawn Eikthyr`. Use Shout. The boss should slow, not freeze.
8. **Chant of Battle, level 22.** `vclevel 22`. `spawn Greyling`. Note a Stab, then use Chant of Battle and Stab again. The second stab should hit harder right away, and a little harder still once the chant has swelled. `vcswing` should also hit harder than with the chant down. `vcalle` and `vcswing ally` should hit harder too.
9. **War March, level 26.** `vclevel 26`. `vcalle`. Use War March. Your swing and `vcswing ally` should come out faster while it plays. This is a battle song, so Stab should hit harder too.
10. **Elemental Rhyme, level 30.** `vclevel 30`. Use Elemental Rhyme. `vchit frost 40`, `vchit fire 40`, `vchit poison 40`, and `vchit lightning 40`. Each should hurt less than with the rhyme down. `vchit pierce 40` should not. `vcalle`, then `vchit frost ally 40`. The ally should take less frost too.
11. **Largo, level 34.** `vclevel 34`. Let other songs finish. Use Road Song, then Verse, then Hymn, waiting out each "not ready". Three songs should be up. Use Largo. Road Song should drop, because a fourth song replaces the oldest. `spawn Greyling 3`. Those foes should move slower while Largo plays.
12. **Ease, level 38.** `vclevel 38`. `heal`. Use Stab and note the stamina drop. Use Ease, then Stab again. The drop should be smaller. `vcalle`. The ally is in the song too, so their swings should spend less stamina as well.
13. **Press, level 40.** `vclevel 40`. The stab button should now be Press. There should not be a second pierce button. `spawn Greyling`. Let songs finish. Use Press. It should hit harder than the Stab you noted, and it still spends stamina.
14. **Accent (P), level 42.** `vclevel 41`. Let your songs finish. `spawn Greyling`. Note a Press with no song up. `vclevel 42` and Press again with no song up. It should hit harder. Use Chant of Battle and Press once more. That one should hit harder still. Coda is not learned yet.
15. **Dissonance, level 46.** `vclevel 46`. Shout on the bar is now Dissonance. There should not be a second shout button. Keep a song playing. `spawn Greyling`. Use Dissonance. The foes in front of you should stop for longer than Shout did. The song should keep playing. It should not spend stamina or eitr.
16. **Dissonance on a boss, level 46.** `spawn Eikthyr`. Use Dissonance on it. The boss should slow, not freeze.
17. **Reprise (P), level 52.** `vclevel 51`. Use Road Song and immediately try Verse. It should refuse. Use a swing at once and again a few seconds later. The song should be stronger after it swells. `vclevel 52`. Use Road Song and try the next song sooner than you could at 51. A swing right as the song starts should already be at full strength.
18. **Resilience, level 58.** `vclevel 58`. Drag Resilience onto the bar if it is not there. `vcalle`. Use Resilience. `vchit blunt ally 40`. The ally should take less than with the song down. `vchit blunt 40` should stagger you less.
19. **Plains Rhyme, level 64.** `vclevel 64`. The rhyme button should now be Plains Rhyme. Use it. `vchit frost 40` should still hurt less, and `vchit pierce 40` should hurt less too. With only Elemental Rhyme, pierce did not.
20. **Drive, level 70.** `vclevel 70`. The stab button should now be Drive. `spawn Greyling`. Let songs finish. Use Drive. It should hit harder than Press, and it still spends stamina. Use Chant of Battle and Drive again. It should hit harder while the chant is up.
21. **Coda, level 74.** `vclevel 74`. Drag Coda onto the bar if it is not there. Let songs finish. `spawn Greyling 3`. Use Coda. Pierce on the foes around you, and it spends stamina. One foe takes a little less than Drive. Three foes together take more. Use it with no foe nearby. It should refuse and not spend stamina. Use Chant of Battle and Coda again. The chord should hit harder.
22. **Aria, level 80.** `vclevel 80`. Drag Aria onto the bar if it is not there. Have Chant of Battle and Road Song playing. Use Aria. For a short time both songs should be doubled. Compare `vcswing` during Aria with the same songs and no Aria. Drive during Aria should also hit harder than the same battle song without Aria.
