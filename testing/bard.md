# Bard

Heavy armor. Charisma. Songs cost no stamina or eitr.

`devcommands` once. F8 and pick Bard. `vcarmor heavy`.

You can keep up to three songs playing. A fourth replaces the oldest. Each song lasts 30 seconds, plus a second for every five levels past it (up to 12), and reaches 20 meters. The next song waits about 14 seconds at first, and that wait grows with the song's length. Before Lingering Notes you can keep two songs going. With Lingering Notes and Quick Refrain you can keep two going and a third for part of the time. Woven Melodies raises that to three and a fourth for part of the time. Every song is one instrument in the same piece of music and plays for as long as the song lasts, so several songs sound together. Setting `LayeredMusic` to false under `[Bard]` in the config brings back the older short melodies. The Bard Music Volume slider on the Settings tab of the F8 book (0% to 100%, `MusicVolume` under `[Bard]` in the config) sets how loud you hear Bard music, your own and other Bards'. It changes music that is already playing and leaves other sounds alone. Every song shows its own effect around you. Allies in range show a smaller copy of that effect.

Playing songs trains the Instruments skill, 0.5 experience a second for each song playing, so two songs train twice as fast. Every song grows with your level from the level you learn it up to 80. Instruments makes songs up to 50% stronger at 100. A song with a limit reaches it only at level 80 with Instruments 100, Charisma 100, and Practiced Hands. Drifting Air's bonuses grow how much fall damage you can survive, so its fall damage cut rises by less than those percents. Tidewater Shanty's half stamina cost stays fixed. It does not change how long songs last or the wait between them. Instruments shows in the Skills panel once you have played a song, and the numbers on each song's hover include it.

The bar holds ten songs, so every song fits.

Test in level order. (P) skills stay off the bar.

1. **Deep Breath (P), level 1.** `vclevel 1`. The skill book lists Deep Breath. You recover stamina faster.
2. **Wayfarer's Reel, level 2.** `vclevel 2`. `vcalle`. Play it. You move faster, and golden streaks trail behind you.
3. **Hearthside Jig, level 7.** `vclevel 7`. Spend some stamina, then play it. Stamina comes back faster.
4. **Toil Chant, level 12.** `vclevel 12`. `spawn PickaxeAntler`. `spawn AxeBronze`. `spawn Hammer`. Play it. Mining and chopping trees go faster and cost less stamina. Swinging the axe at a creature does not. Building, hoeing, and planting cost less stamina, and crafting is quicker.
5. **Mending Ballad, level 17.** `vclevel 17`. `vchp 80`. `vchp ally 80`. Play it. Both of you heal slowly.
6. **Lingering Notes (P), level 22.** `vclevel 22`. Wayfarer's Reel now lasts about 37 seconds.
7. **Tidewater Shanty, level 26.** `vclevel 26`. Play it and swim. You swim faster and spend less stamina.
8. **Warband Cadence, level 31.** `vclevel 31`. `spawn SwordIron`. `spawn Bow`. Play it. Your swings and bow draws are faster, and pink slashes cross in front of you. Chopping a tree with an axe does not get faster.
9. **Hauler's March, level 36.** `vclevel 36`. Play it. Your carry limit goes up by at least 75, and your ally gets the song too.
10. **Quick Refrain (P), level 41.** `vclevel 41`. The wait between songs is shorter, and a song is at full strength at once.
11. **Carrying Voice (P), level 46.** `vclevel 46`. The hover shows a range of 28 m.
12. **Easy Tempo (P), level 51.** `vclevel 51`. With a song playing, running and swinging cost less stamina.
13. **Runesong, level 56.** `vclevel 56`. With an eitr pool from food or wisdom, spend some eitr and play it. Eitr comes back faster.
14. **Drifting Air, level 61.** `vclevel 61`. Play it and jump from a height. You fall slowly. `vchit fall 40` hurts less.
15. **Practiced Hands (P), level 65.** `vclevel 65`. The numbers on each song's hover go up.
16. **Drowsy Lullaby, level 70.** `vclevel 70`. `spawn Greydwarf 5`. Let them chase you, then play it. Every 4 seconds some of them fall asleep and stop, and now and then a sleeping one wakes early. Hit a sleeping one and it fights again. They all wake when the song ends. A boss is only slowed.
17. **Discordant Dirge, level 75.** `vclevel 75`. `spawn Greydwarf 3`. Play it. They take a small hit every 3 seconds and move more slowly. Deer are left alone.
18. **Woven Melodies (P), level 80.** `vclevel 80`. Play Wayfarer's Reel, Hearthside Jig, Mending Ballad, and Toil Chant as soon as each is ready. The wait after each is about 13 seconds. All four play together for a few seconds, then the oldest runs out. Playing one again refills only that song.
