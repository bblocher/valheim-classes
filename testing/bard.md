# Bard

Heavy armor. Charisma. Songs do not spend eitr. Stab spends stamina.

`devcommands` once. F8 and pick Bard. `vcarmor heavy`.

You can hold two songs. A third holds only for a moment. Starting another song drops the oldest. A shout does not stop the song.

Test in level order. (P) skills stay off the bar.

1. **Selo's, level 1.** `vclevel 1`. `vcalle`. Use Selo's. The group should move faster. `vclevel 40` and play it again. The bonus should be larger. Set the level back with `vclevel 1` if you are walking in order, or leave it and skip ahead.
2. **Stab, level 2.** `vclevel 2`. `spawn Greyling`. Use Stab. It spends stamina.
3. **Verse, level 4.** `vclevel 4`. `vcalle`. Use Verse. The group should regain stamina while it plays.
4. **Hymn, level 8.** `vclevel 8`. `vchp 80`. `vcalle`. `vchp ally 80`. Use Hymn. A small group regeneration while it plays.
5. **Sonic, level 12.** `vclevel 12`. Start Verse, then `spawn Greyling 3` and use Sonic. A short stun in an arc. Verse should keep playing.
6. **Chant of Battle, level 15.** `vclevel 15`. `spawn Greyling`. Use Chant of Battle, then `vcswing`. The swing should be harder than `vcswing` with the song down. `vcalle` and `vcswing ally` should be harder too.
7. **War March, level 19.** `vclevel 19`. `vcalle`. Use War March. The group should swing faster while it plays.
8. **Elemental Rhyme, level 23.** `vclevel 23`. Use Elemental Rhyme. `vchit frost 40`, `vchit fire 40`, and `vchit poison 40`. A small resist while it plays. Note which resist you see.
9. **Warmth, level 27.** `vclevel 27`. `vcalle`. Use Warmth. `vchit frost 40` and `vchit frost ally 40`. The group should take less frost than with the song down.
10. **Dissonance, level 30.** `vclevel 30`. Keep a song playing. `spawn Greyling`. Use Dissonance. A short stun. The song should keep playing.
11. **Anthem of the Mire, level 37.** `vclevel 37`. `vcalle`. Use Anthem of the Mire. `vchit poison 40` and `vchit poison ally 40`. The group should take less poison than with the song down.
12. **Largo, level 44.** `vclevel 44`. `spawn Greyling 3`. Use Largo. Foes in the song's reach should move slower.
13. **Plains Hymn, level 51.** `vclevel 51`. `vcalle`. Use Plains Hymn. `vchit fire 40` and `vchit pierce ally 40`. The group should take less fire and less pierce than with the song down.
14. **Reprise (P), level 58.** `vclevel 58`. Play a song until it ends and note the wait. Play the next one. The next song should come sooner, and it should start at full strength.
15. **Resilience, level 73.** `vclevel 73`. `vcalle`. Use Resilience. `vchit blunt ally 40`. The group should have more armor than with the song down, and `vchit blunt 40` should stagger you less.
16. **Aria, level 80.** `vclevel 80`. Have two songs playing. Use Aria. For a short time, every song you are playing should be doubled. Compare `vcswing` during Aria with the same songs and no Aria.
