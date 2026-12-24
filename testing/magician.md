# Magician

Robes. Intelligence. Pet casts and the other spells spend eitr. Command does not.

`devcommands` once. F8 and pick Magician. `vcarmor robes`.

A summon takes 15 seconds when you first learn it and 5 seconds at level 80. You must stand still. A step or a `vchit blunt 10` cancels it. Recast replaces the elemental you have out. Only one elemental is out at a time.

Test in level order. (P) skills stay off the bar.

1. **Elemental Pact (P), level 1.** `vclevel 1`. You should have more eitr, a little more spell damage, and less health.
2. **Bolt, level 2.** `vclevel 2`. `spawn Greyling`. Use Bolt. A frost bolt.
3. **Mote, level 5.** `vclevel 5`. Use Mote. A mote should circle you. Use it again to toggle it off.
4. **Earth Elemental, level 10.** `vclevel 10`. `spawn Greyling`. Use Earth Elemental and stand still until it finishes. A stone golem. Its hits are blunt. It should have the most health and the least damage of the four base pets. `vchp pet 100` and note the health.
5. **Command, level 12.** `vclevel 12`. `spawn Greyling`. Look at it and use Command. You should hear "Attack." The elemental should chase that foe until the foe dies, then come back. `spawn Greydwarf` and use Command again. It should switch. `killenemies`, then use Command with no elemental... first dismiss is later. With no elemental out, it should say you have no companion. Use Unbind once you have it, or skip ahead and come back.
6. **Water Elemental, level 20.** `vclevel 20`. Use Water Elemental. A frost blob. Its hits are frost. Recast should replace the golem.
7. **Mend Companion, level 23.** `vclevel 23`. `vchp pet 50`. Use Mend Companion. It should heal the elemental. Use Unbind or wait, then try Mend with no elemental. It should refuse.
8. **Elemental Projection, level 28.** `vclevel 28`. Summon the elemental you want, then `spawn Greyling 3`.
   - Earth calls nearby foes for about 10 seconds, then slams them for blunt damage. The orange call should stop after that slam.
   - Water slows foes near it and hits them with frost.
   - Air stuns foes near it and hits them with lightning.
   - Fire burns them.
9. **Air Elemental, level 30.** `vclevel 30`. Use Air Elemental. A wraith. Its hits are lightning.
10. **Mire Shell (P), level 33.** `vclevel 33`. `vchp pet 100`. `vchit poison pet 40`. `heal`. `vchit poison 40`. You and the elemental should take less poison than the same hits at `vclevel 32`.
11. **Unbind, level 38.** `vclevel 38`. Have an elemental out. Use Unbind. It should explode and die. It should not come back on its own. Summon again to get one. Use Unbind with no elemental out. It should say you have no companion and should not spend eitr.
12. **Fire Elemental, level 40.** `vclevel 40`. Use Fire Elemental. A surtling. Its hits are fire. `vchp pet 100`. It should have the least health and the most damage of the four base pets.
13. **Winter Shell (P), level 49.** `vclevel 49`. `vchit frost pet 40` and `vchit frost 40`. You and the elemental should take less frost than at `vclevel 48`.
14. **Greater Earth, level 50.** `vclevel 50`. Use Greater Earth. A stronger golem. Its own button. `vchp pet 100`. It should have more health and more damage than the level 10 golem. Recast replaces whatever is out.
15. **Elemental Sight (P), level 54.** `vclevel 54`. `vcalle`. You and nearby allies should see through the mist. Walk into mist, or `spawn Greyling` beyond a wall of trees, and confirm the ally's side of it as well as you can.
16. **Elemental Bond, level 59.** `vclevel 59`. Have an elemental out. `vchp pet 100`. Use Elemental Bond, then `heal` and `vchit blunt 40`. About half of that health loss should land on the elemental. `vchit blunt pet 500` to kill it. The bond should end. Use Elemental Bond with no elemental out. It should refuse. It lasts 30 seconds when you learn it. `vclevel 80`, recast it, and it should last 15 minutes. Set the level back with `vclevel 59` if you still have later steps, or keep going.
17. **Greater Water, level 60.** `vclevel 60`. Use Greater Water. A stronger frost blob than the level 20 pet. `vchp pet 100` and compare the health.
18. **Ash Shield (P), level 64.** `vclevel 64`. `vchit fire pet 40` and `vchit fire 40`. You and the elemental should take less fire than at `vclevel 63`.
19. **Greater Air, level 70.** `vclevel 70`. Use Greater Air. A stronger wraith than the level 30 pet.
20. **Greater Fire, level 80.** `vclevel 80`. Use Greater Fire. A stronger surtling than the level 40 pet.
21. **Orb of Mastery, level 80.** `vclevel 80`. Have an elemental out. Use Orb of Mastery. The elemental should get stronger until it dies, and your bolts should cost less eitr. `spawn Greyling` and use Bolt before and after. Both level 80 skills can be on the bar. They do not replace each other.
