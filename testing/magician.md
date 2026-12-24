# Magician

Robes. Intelligence. Pet casts and the other spells spend eitr. Command does not.

`devcommands` once. F8 and pick Magician. `vcarmor robes`.

A summon takes 15 seconds when you first learn it and 5 seconds at level 80. You must stand still. A step or a `vchit blunt 10` cancels it. While it is summoning you hear its element: earth rumbles, water splashes, air whooshes, and fire cracks. A greater elemental uses the same sound as its basic form. Recast replaces the elemental you have out. Only one elemental is out at a time.

There is no poison, frost, fire, or lightning passive on the skill list. The elemental that is out is the resist. Earth covers blunt, slash, and pierce. Water is frost, air is lightning, and fire is fire. A basic elemental cuts a tenth when you learn it and a quarter when its greater form opens, then stays at a quarter. A greater elemental cuts a quarter when you learn it and half at level 80. Greater Fire is learned at 80, so that cut is half. With no elemental out, those hits are full.

Test in level order. (P) skills stay off the bar.

1. **Elemental Pact (P), level 1.** `vclevel 1`. You should have enough eitr for one cast of your largest spell, a little more spell damage, and less health. Food and intelligence add more.
2. **Bolt, level 2.** `vclevel 2`. `spawn Greyling`. Use Bolt. A frost bolt. It is ready again after one second.
3. **Mote, level 5.** `vclevel 5`. Use Mote. A mote should circle you. Use it again to toggle it off.
4. **Earth Elemental, level 10.** `vclevel 10`. `spawn Greyling`. Use Earth Elemental and stand still until it finishes. A stone golem. Its hits are blunt. It should have the most health and the least damage of the four base pets. `vchp pet 100` and note the health. `heal`. `vchit blunt 40`, `vchit slash 40`, and `vchit pierce 40` should each take about a tenth off. A 40 hit lands near 36. `vchit blunt pet 40` should do the same to the golem. `vclevel 50` without changing pets, then `vchit pierce 40` should take about a quarter off, near 30. The name over its head is Earth Elemental. At level 10 it is a normal golem. `vclevel 80` makes that same golem about half again as big. Set the level back with `vclevel 10` if you still have the next steps, or keep going.
5. **Command, level 12.** `vclevel 12`. `spawn Greyling`. Look at it and use Command. You should hear "Attack." The elemental should chase that foe until the foe dies, then come back. `spawn Greydwarf` and use Command again. It should switch. `killenemies`, then use Command with no elemental out. It should say you have no companion.
6. **Water Elemental, level 20.** `vclevel 20`. Use Water Elemental. A frost blob. Its hits are frost. Recast should replace the golem. `heal`. `vchit frost 40` and `vchit frost pet 40` should hurt less than the same hits with the earth elemental out.
7. **Mend Companion, level 23.** `vclevel 23`. `vchp pet 50`. Use Mend Companion. It should heal the elemental. Use Unbind once you have it, or dismiss the elemental, then try Mend. It should refuse.
8. **Elemental Projection, level 28.** `vclevel 28`. Summon the elemental you want, then `spawn Greyling 3`.
   - Earth calls nearby foes for about 10 seconds, then slams them for blunt damage. The orange call should stop after that slam.
   - Water slows foes near it and hits them with frost.
   - Air stuns foes near it and hits them with lightning.
   - Fire burns them.
9. **Air Elemental, level 30.** `vclevel 30`. Use Air Elemental. A wraith. Its hits are lightning. `heal`. `vchit lightning 40` and `vchit lightning pet 40` should hurt less than the same hits with the water elemental out.
10. **Unbind, level 38.** `vclevel 38`. Have an elemental out. Use Unbind. It should explode and die. It should not come back on its own. `heal`. `vchit frost 40` should be a full hit with nothing summoned. Summon again to get one. Use Unbind with no elemental out. It should say you have no companion and should not spend eitr.
11. **Fire Elemental, level 40.** `vclevel 40`. Use Fire Elemental. A surtling. Its hits are fire. `vchp pet 100`. It should have the least health and the most damage of the four base pets. `heal`. `vchit fire 40` and `vchit fire pet 40` should hurt less than the same hits with the air elemental out.
12. **Greater Earth Elemental, level 50.** `vclevel 50`. Use Greater Earth Elemental. The name over its head should say Greater Earth Elemental. A stronger golem. Its own button. `vchp pet 100`. It should have more health and more damage than the level 10 golem. Recast replaces whatever is out. `vchit pierce 40` should take about a quarter off, the same as a basic earth elemental at level 50. `vclevel 80`, recast it, and `vchit pierce 40` should take about half off, near 20. That golem should be about half again as big as the level 10 one. Summon the basic earth elemental again at 80 and the cut should still be a quarter. It should be the same bigger size. Set the level back with `vclevel 50` if you still have later steps, or keep going.
13. **Elemental Bond, level 59.** `vclevel 59`. Have an elemental out. `vchp pet 100`. Use Elemental Bond, then `heal` and `vchit blunt 40`. About half of that health loss should land on the elemental. The earth cover still reduces the hit before the split. `vchit blunt pet 500` to kill it. The bond should end. Use Elemental Bond with no elemental out. It should refuse. It lasts 60 seconds when you learn it. `vclevel 80`, recast it, and it should last 15 minutes. Set the level back with `vclevel 59` if you still have later steps, or keep going.
14. **Greater Water Elemental, level 60.** `vclevel 60`. Use Greater Water Elemental. The name should say Greater Water Elemental. A stronger frost blob than the level 20 pet. `vchp pet 100` and compare the health. `vchit frost 40` should hurt less.
15. **Greater Air Elemental, level 70.** `vclevel 70`. Use Greater Air Elemental. The name should say Greater Air Elemental. A stronger wraith than the level 30 pet. `vchit lightning 40` should hurt less.
16. **Greater Fire Elemental, level 80.** `vclevel 80`. Use Greater Fire Elemental. The name should say Greater Fire Elemental. A stronger surtling than the level 40 pet. It should be about half again as big as a normal surtling. `vchit fire 40` should hurt less.
17. **Orb of Mastery, level 80.** `vclevel 80`. Have an elemental out. Use Orb of Mastery. The elemental should get stronger until it dies, and your bolts should cost less eitr. `spawn Greyling` and use Bolt before and after. Both level 80 skills can be on the bar. They do not replace each other.
