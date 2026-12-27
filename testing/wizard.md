# Wizard

Leather. Intelligence. Actives spend eitr.

`devcommands` once. F8 and pick Wizard. `vcarmor leather`.

Test in level order. (P) skills stay off the bar. A step or a hit during a cast cancels it. `vchit blunt 10` during a cast is enough to confirm the cancel.

1. **Evocation (P), level 1.** `vclevel 1`. You should have harder spells and less health, and no eitr yet. Compare a Bolt after `vclevel 2` with the same Bolt after `vclevel 20`.
2. **Bolt, level 2.** `vclevel 2`. `spawn Greyling`. Use Bolt. It is frost. Your eitr should cover one Bolt.
3. **Spark, level 5.** `vclevel 5`. Use Spark. A spark should circle you. Use it again to toggle it off.
4. **Concussion, level 12.** `vclevel 12`. `spawn Greyling`. Use Concussion. A bolt that stuns briefly. The hit is blunt.
5. **Hex, level 17.** `vclevel 17`. `spawn Greyling`. Use Hex, then Bolt it again. Later spells should hurt that foe more.
6. **Meditate, level 10.** `vclevel 10`. Spend your eitr with Bolt, then use Meditate. You sit, the screen goes black except health, eitr, and the skill bar, sound stops, and eitr fills faster the longer you sit. Move, press Escape, or use Meditate again. The view and sound come back.
7. **Blink, level 26.** `vclevel 26`. Use Blink. You should teleport a short distance forward.
8. **Blizzard, level 31.** `vclevel 31`. `spawn Greyling 3`. Use Blizzard. A frost blast on the ground.
9. **Meteor, level 36.** `vclevel 36`. `spawn Greyling 3`. Use Meteor. A fire blast that lands after a delay. Do not expect the hit on the same instant you finish the cast.
10. **Winter Focus (P), level 41.** `vclevel 41`. `heal`. `vchit frost 40`. You should take less frost than at `vclevel 40`. `vcstatus Cold`. Being cold should cut your eitr regen less. `vcstatus clear` after.
11. **Glass Ward (P), level 46.** `vclevel 46`. `heal`. `vchit fire 40`, then `heal` and `vchit pierce 40`. You should take less fire and less pierce than at `vclevel 45`.
12. **Evacuate, level 51.** `vclevel 51`. `spawn bed` and sleep in it so you have a spawn. Walk away. Use Evacuate. You should return to that spawn.
13. **Lightning, level 56.** `vclevel 56`. `spawn Greyling`. Use Lightning.
14. **Harvest (P), level 60.** `vclevel 60`. Spend your eitr, then `spawn Greyling` and kill it with a spell. A kill should restore eitr.
15. **Triad, level 70.** `vclevel 70`. `spawn Greyling`. Use Triad. One cast should release frost, fire, and lightning.
16. **Penetration (P), level 75.** `vclevel 75`. `spawn Draugr`. Hit it with Bolt. A share of your elemental damage should still land on a foe that resists that element. Write down the number and compare with `vclevel 74` if you can reset.
17. **Staff of the Four, level 80.** `vclevel 80`. This replaces Triad on the bar. `spawn Draugr`. Use it. More of that cast should ignore resistance than Triad did.

**Wizard Spires.** Place each on a slope: no underside should show. Hit one with an axe: it takes no damage, but the hammer still removes it. Old moss and vines should cover them.

**Spire Portal (level 20).** Cast it, click a spire pin, and stand still through the cast. Esc on the map cancels for free. Walk into the blue portal with a second player: both should land beside the spire. It should close when the concentration bar fills.

**Arcane Shield (level 24).** Use it: a blue ward surrounds you for 20 seconds. `vchit blunt 40` should be soaked, with a flash and a crystal knock. Spend the pool and it shatters; so does letting it run out. Watch with a second player.
