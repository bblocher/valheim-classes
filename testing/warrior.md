# Sentinel

Heavy armor. Strength. These skills spend stamina.

`devcommands` once. F8 and pick Sentinel. `vcarmor heavy`. Sentinel is heavy. `spawn ShieldWood` and equip it in the left hand.

Test in level order. (P) skills stay off the bar.

1. **Bulwark (P), level 1.** Your armor should be 1% higher than without the passive. At level 34 it should be 34% higher, and the skill tooltip and Active effects should say Armor bonus: +34%. At level 80 it is 80% higher.
2. **Bash, level 2.** `vclevel 2`. Use Bash with no shield. It should refuse. Equip the wood shield, `spawn Greyling`, stand in melee, and use Bash. A blunt hit on your target. It spends stamina. One hit should not kill the greyling. Step back and use it again. It should say the target is too far.
3. **Brace (P), level 5.** `vclevel 5`. `spawn Greyling`. Hold block and let it hit the shield. You should get stamina back. Riposte is not on the bar yet.
4. **War Cry (Aura), level 13.** `vclevel 13`. `vcalle`. `spawn Greyling`. `vcswing ally` and note the number. Hold block until the greyling hits your shield, then `vcswing ally` again within a few seconds. That swing should be harder.
5. **Challenge, level 17.** `vclevel 17`. `vcalle`. `spawn Greyling 3`. Use Challenge. They should turn on you. Wait a couple of seconds. They should still be on you, not on the ally. The call flashes again while it lasts.
6. **Intercept, level 21.** `vclevel 21`. `vcalle`. Stand away from the ally and use Intercept. You should cross to them and gain armor. With no ally in reach you step forward instead.
7. **Riposte, level 25.** `vclevel 25`. Use Riposte before you block. It should refuse. `spawn Draugr 2` close together, hold block, let one hit the shield, then use Riposte. Both should take a blunt hit and stagger. Note that hit. Shield Wall is not learned yet, so this is the base slam. `spawn Eikthyr`, block a hit, and use Riposte again. The boss should slow, not freeze.
8. **Shield Wall (P), level 27.** `vclevel 27`. Hold block and `vchit blunt 40`. The shield should cover more of the hit than it did at `vclevel 26`. Block a hit, then use Riposte. That slam should be heavier than the one at level 25.
9. **Shield Oath (Aura), level 29.** `vclevel 29`. `vcalle`. `heal`. Hold block and `vchit blunt ally 40`. The ally should lose less than the same hit while your shield is down.
10. **Living Shield (P), level 33.** `vclevel 33`. `heal`. `vchit blunt 40` and note it. Use Challenge, `heal`, and `vchit blunt 40` again. You should take less while Challenge is up.
11. **Slam, level 37.** `vclevel 37`. `spawn Greyling 3`. Use Slam. A blunt hit around you, and any that live should move slower. `spawn Eikthyr` and use Slam again. The boss should slow, not freeze.
12. **Hold the Line, level 41.** `vclevel 41`. `heal`. `vchit blunt 40` and note it. Use Hold the Line, `heal`, and `vchit blunt 40` again. You should take less. Hold block during the buff and `vchit blunt 40` once more. The shield should cover more than block alone.
13. **Phalanx (P), level 46.** `vclevel 46`. `vcalle`. Stand next to the ally. `vchit blunt ally 40` with Challenge down and note both health bars. `heal`, use Challenge, and `vchit blunt ally 40` again. The ally should lose less, and you should lose some of that hit.
14. **Punish (P), level 50.** `vclevel 49`. `spawn Draugr`. Bash it and note the hit. It should not stagger. `vclevel 50` and Bash the same draugr. The hit should be harder, and it should stagger. `spawn Eikthyr` and Bash it. The boss should slow, not freeze.
15. **Rally (P), level 55.** `vclevel 55`. `vcalle`. `vchp ally 60`. Hold block and let a foe hit the shield. The ally should regain a little health. A second block right away should not heal them again. Wait a few seconds and block once more. The ally should heal again.
16. **Last Stand (P), level 60.** `vclevel 60`. `vchp 25`. Your armor should be higher, and your health should creep up. `heal` when you are done so the later hits are readable.
17. **Fortress, level 66.** `vclevel 66`. `vcalle`. `vchit blunt ally 40` and note it. Use Fortress, `heal`, and `vchit blunt ally 40` again. The ally should take less, and the armor should last a long time.
18. **Anchor (P), level 72.** `vclevel 72`. `heal`. Hold block and `vchit blunt 40`. That hit should hurt less than the same blocked hit at `vclevel 71`. Drop the shield and `vchit blunt 40` again. Without blocking it should not have Anchor's cut.
19. **To the Front, level 76.** `vclevel 76`. Let Challenge end, or the killing hit can jump onto you. Use To the Front with nobody down. It should refuse. `vcalle`. `spawn Greyling 2`. `vchit blunt ally 500` so the ally falls. Stand away, inside the skill's reach, and use To the Front. You should cross and stand between the ally and the greylings. The greylings should turn on you, and your armor should rise.
20. **Unyielding (P), level 80.** `vclevel 80`. `spawn Greyling 2` so they stand together. Drop block and let Challenge end. `vcswing` the one you are looking at. The other should not take that swing. Hold block and `vcswing` again. The foe beside your target should take a blunt splash. `vchit blunt 80` while you are still blocking. It should barely stagger you. Drop the shield, let Challenge and Hold the Line end, and `vchit blunt 80` again. That one can stagger you. Use Hold the Line, or Challenge, and the splash and the stagger refusal should come back without the shield up.
