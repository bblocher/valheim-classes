# Beastlord

Medium armor. Strength. Actives spend stamina. The wolf is out from level 1.

`devcommands` once. F8 and pick Beastlord. `vcarmor medium`.

Test in level order. (P) skills stay off the bar. Pack and Savage need a living wolf. `vchit blunt pet 500` kills the wolf. Summon it again after that check.

1. **Warder, level 1.** `vclevel 1`. Use Warder if the wolf is not already out. A permanent wolf. Use it again. It should be dismissed and start its cooldown. `spawn Greyling` so it has something to fight.
2. **Claw, level 2.** `vclevel 2`. `spawn Greyling`. Use Claw.
3. **Malaise, level 8.** `vclevel 8`. `spawn Greyling`. Use Malaise. A foe should move slower.
4. **Strike, level 15.** Drag Strike to the bar. With a summon out, look at a foe and use it. Your summons should attack it.

4b. **Mend, level 15.** `vclevel 15`. `vchp 60`. `vchp pet 60`. Use Mend. The heal should split between you and the wolf.
5. **Feral Haste, level 19.** `vclevel 19`. Use Feral Haste. You should swing faster for a short time.
6. **Pack (P), level 23.** `vclevel 23`. `vcalle`. `spawn Greyling`. `vcswing ally` while the wolf is alive. Kill the wolf with `vchit blunt pet 500` and `vcswing ally` again. The ally should deal more damage while the wolf is alive. Summon the wolf again.
7. **Feral Strike (P), level 30.** `vclevel 30`. `spawn Greyling`. Hit it, and let the wolf hit it. Your hits and the wolf's hits should bleed.
8. **Blood Savage (P), level 35.** `vclevel 35`. `spawn Greyling 3`. Kill them with you and the wolves. Your attack damage and speed should rise for a short time.
9. **Savage (P), level 37.** `vclevel 37`. `spawn Greyling`. Attack the same foe the wolf is attacking. You and the wolf should both hit harder while you share a target. Hit a different foe and compare.
10. **Hide, level 41.** `vclevel 41`. `spawn Greyling`. Use Hide. Nearby foes should lose sight of you.
11. **Howl, level 44.** `vclevel 44`. `spawn Greyling 3`. Use Howl. The wolf should taunt briefly.
13. **Savage Roar, level 62.** `vclevel 62`. `spawn Greyling 3`. Use Savage Roar. Nearby foes should slow, and some should be stunned.
14. **Reptile Master, level 66.** `vclevel 66`. Use Reptile Master. One named Asksvin joins you; press again with all of them out to dismiss them. At 73 you can have two, at 80 three.
15. **Spirit Bond (P), level 73.** `vclevel 73`. `vchp 40`. `spawn Greyling 3`. `vchit blunt pet 500`. If the wolf dies, you should heal and burst. Summon it again. `vchp 25`. If you drop low, the wolf should taunt.
16. **Pack Fusion, level 80.** `vclevel 80`. Summon the Warder, then use Pack Fusion with at least two wolves alive. One alpha wolf replaces the pack until it dies. Summon the Warder again inside 2 minutes after; the pack should be weaker.

**Crocodile, level 28.** `vclevel 28`. Use Crocodile. A crocodile runs in and joins you. Spawn a tough foe: the first two bites are chomps and the third is a death roll, then it repeats. Try it on land and in shallow water. Press again to dismiss it.

**Snow Leopard, level 40.** `vclevel 40`. Use Snow Leopard. A named, spotted cat joins you and fights. Press again to dismiss it.

**Shaggy Companion, level 50.** `vclevel 50`. Use Shaggy Companion. A Lox named Shaggy joins you (press again to dismiss it) and your max carry weight rises while it is near. Walk away from it or let it die and the bonus should drop.

**Primal Menagerie, level 75.** `vclevel 75`. Use Primal Menagerie. A wolf, bear, snow leopard, lox, and Asksvin join you. Use it again with all five alive: they fuse. Use it again, or with one of the five dead: they are dismissed and the cooldown starts.
