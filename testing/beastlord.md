# Beastlord

Medium armor. Strength. Actives spend stamina. The wolf is out from level 1.

`devcommands` once. F8 and pick Beastlord. `vcarmor medium`.

Test in level order. (P) skills stay off the bar. Pack, Savage, and Peel need a living wolf. `vchit blunt pet 500` kills the wolf. Summon it again after that check.

1. **Warder, level 1.** `vclevel 1`. Use Warder if the wolf is not already out. A permanent wolf. Use it again. Recast should replace it. `spawn Greyling` so it has something to fight.
2. **Claw, level 2.** `vclevel 2`. `spawn Greyling`. Use Claw.
3. **Malaise, level 8.** `vclevel 8`. `spawn Greyling`. Use Malaise. A foe should move slower.
4. **Mend, level 15.** `vclevel 15`. `vchp 60`. `vchp pet 60`. Use Mend. The heal should split between you and the wolf.
5. **Feral Haste, level 19.** `vclevel 19`. Use Feral Haste. You should swing faster for a short time.
6. **Pack (P), level 23.** `vclevel 23`. `vcalle`. `spawn Greyling`. `vcswing ally` while the wolf is alive. Kill the wolf with `vchit blunt pet 500` and `vcswing ally` again. The ally should deal more damage while the wolf is alive. Summon the wolf again.
7. **Feral Strike (P), level 30.** `vclevel 30`. `spawn Greyling`. Hit it, and let the wolf hit it. Your hits and the wolf's hits should bleed.
8. **Savage (P), level 37.** `vclevel 37`. `spawn Greyling`. Attack the same foe the wolf is attacking. You and the wolf should both hit harder while you share a target. Hit a different foe and compare.
9. **Hide, level 41.** `vclevel 41`. `spawn Greyling`. Use Hide. Nearby foes should lose sight of you.
10. **Howl, level 44.** `vclevel 44`. `spawn Greyling 3`. Use Howl. The wolf should taunt briefly.
11. **Winter Bond (P), level 51.** `vclevel 51`. `vchit frost 40` and `vchit frost pet 40`. You and the wolf should take less frost than at `vclevel 50`.
12. **Peel (P), level 58.** `vclevel 58`. `heal`. `vchit pierce 40` with the wolf alive. Kill the wolf with `vchit blunt pet 500` and `vchit pierce 40` again. Pierce should hurt less while the wolf is alive. Summon it again.
13. **Savage Roar, level 62.** `vclevel 62`. `spawn Greyling 3`. Use Savage Roar. Nearby foes should slow, and some should be stunned.
14. **Cinder Bond (P), level 66.** `vclevel 66`. `vchit fire 40` and `vchit fire pet 40`. You and the wolf should take less fire than at `vclevel 65`.
15. **Spirit Bond (P), level 73.** `vclevel 73`. `vchp 40`. `spawn Greyling 3`. `vchit blunt pet 500`. If the wolf dies, you should heal and burst. Summon it again. `vchp 25`. If you drop low, the wolf should taunt.
16. **Savage Lord, level 80.** `vclevel 80`. Use Savage Lord. The wolf should become stronger until it dies. `spawn Greyling`. Use the slow. It should also cut enemy damage. Let the slowed foe hit you, or `vcswing` is your own swing, so compare a greyling hit before and after the slow.
