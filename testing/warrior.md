# Warrior

Heavy armor. Strength.

`devcommands` once. F8 and pick Warrior. `vcarmor heavy`.

Test in level order. (P) skills stay off the bar.

1. **Defender (P), level 1.** `vclevel 1`. `heal`. `vchit blunt 40`. You should have more health, and you should block more of a hit than an unclassed character in the same armor.
2. **Strike, level 2.** `vclevel 2`. `spawn Greyling`. Use Strike on it. It spends stamina.
3. **Brace (P), level 5.** `vclevel 5`. `spawn Greyling`. Hold block and let it hit you. You should get stamina back.
4. **Shield Wall (P), level 9.** `vclevel 9`. Hold block against a greyling. A block should cover more of the hit than Defender alone.
5. **War Cry (P), level 13.** `vclevel 13`. `vcalle`. `spawn Greyling`. Hold block and let it hit you. Look at a greyling and `vcswing ally`. That swing should be harder than `vcswing ally` before the block.
6. **Challenge, level 17.** `vclevel 17`. `spawn Greyling 3`. Use Challenge. They should turn on you.
7. **Intercept, level 21.** `vclevel 21`. `vcalle`. Stand away from the ally and use Intercept. You should cross to them and gain block.
8. **Riposte, level 25.** `vclevel 25`. `spawn Greyling 3`. Use Riposte. It should burst around you.
9. **Shield Oath (P), level 29.** `vclevel 29`. `vcalle`. `heal`. Hold block, then `vchit pierce ally 40`. The ally should lose less than the same hit while you are not blocking.
10. **Poison Hardened (P), level 33.** `vclevel 33`. `heal`. Hold block, then `vchit poison 40`. You should take less poison than with the block down.
11. **Ground Slam, level 37.** `vclevel 37`. `spawn Greyling 3`. Use Ground Slam.
12. **Winter Guard (P), level 40.** `vclevel 40`. `heal`. `vchit frost 40`. A frost hit should hurt less than the same hit at `vclevel 39`.
13. **Living Shield (P), level 44.** `vclevel 44`. Use Challenge, then `heal` and `vchit blunt 40`. You should take less than with Challenge down.
14. **Pierce Guard (P), level 48.** `vclevel 48`. `vcalle`. `vchit pierce ally 40`. A nearby ally should take less pierce than at `vclevel 47`.
15. **Fire Stance (P), level 52.** `vclevel 52`. `heal`. `vchit fire 40`. A fire hit should hurt less than at `vclevel 51`.
16. **Endurance (P), level 56.** `vclevel 56`. `vcalle`. A nearby ally should regain stamina faster.
17. **Last Stand (P), level 60.** `vclevel 60`. `vchp 25`. Armor and regeneration should rise.
18. **Fortress, level 68.** `vclevel 68`. `vcalle`. Use Fortress, then `vchit blunt ally 40`. Nearby allies should take less damage for a while.
19. **Cleave (P), level 72.** `vclevel 72`. `spawn Club` and equip it. `spawn Greyling`. Your slash and blunt hits should be harder than at `vclevel 71`.
20. **Discipline (P), level 76.** `vclevel 76`. Hold block. Stamina should keep returning.
21. **Blade of War, level 80.** `vclevel 80`. `spawn Greyling 3`. `vchit blunt 40` should not stagger you, and your swings should hit more than one foe.
