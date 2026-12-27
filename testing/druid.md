# Druid

Leather armor. Wisdom.

`devcommands` once. F8 and pick Druid. `vcarmor leather`.

Test in level order. (P) skills stay off the bar. Forms spend stamina. The other actives spend eitr.

1. **Nature's Blessing (P), level 1.** `vclevel 1`. You should regenerate, and you should have no eitr yet. `puke`, then `spawn CookedMeat` and eat it. Food should last longer than it did with no class.
2. **Stinging Swarm, level 2.** `vclevel 2`. `spawn Greyling`. Use Stinging Swarm. It should be quick to cast, and a swarm should damage the greyling over time. Use it again while that is still ticking. The timer should reset, and the damage should not stack.
3. **Firefly, level 5.** `vclevel 5`. Use Firefly. A firefly should circle you. Use it again to toggle it off.
4. **Nature Spirit, level 7.** `vclevel 7`. `spawn Greyling`. Use Nature Spirit. A random nature animal should appear and fight. It should despawn after 30 seconds. Use it again. Recast should replace it.
5. **Regrowth, level 8.** `vclevel 8`. `vchp 50`. Use Regrowth. `vcalle`, `vchp ally 50`, look at the ally, and use it again. A heal over time on you or an ally.
6. **Snare, level 11.** `vclevel 11`. `spawn Greyling`. Use Snare. Vines wrap that one foe, slow it, and poison it. At level 31, Creeping Vines grows over an area.
7. **Nature's Wrath, level 15.** `vclevel 15`. `spawn Greyling`. Use Nature's Wrath. It should be a direct hit of fire, frost, or lightning, and the element can change between casts.
8. **Thorns, level 20.** `vclevel 20`. Use Thorns, then `spawn Greyling` and let it hit you. The attacker should take damage. `vcalle`, put Thorns on the ally, and `vchit blunt ally 40` from a greyling is the live version. The command hit has no attacker, so use the greyling for the thorns check.
9. **Wolf Form, level 26.** `vclevel 26`. Use Wolf Form. You should become a wolf and move 30% faster. Use it again to leave the form.
10. **Root, level 30.** `vclevel 30`. `spawn Greyling`. Use Root. That one foe should be rooted. `spawn Eikthyr` and use it again. A boss should slow. At level 50, Entangle grows over an area.
11. **Lox Form, level 35.** `vclevel 35`. Use Lox Form. You should become a lox, with a lot more health, and carry much more. `spawn Wood 20` and pick it up if you want to see the weight.
12. **Bear Form, level 44.** `vclevel 44`. Use Bear Form. You should become a bear, with more health and armor. `vchit poison 40` in the form should hurt less. Use it again to leave.
13. **Barkskin, level 48.** `vclevel 48`. Use Barkskin, then `vchit blunt 40`. `vcalle`, put it on the ally, then `vchit blunt ally 40`. A damage shield on you or an ally.
14. **Pack Stride (P), level 50.** `vclevel 50`. Use Wolf Form. `vcalle`. A nearby ally should move about 30% faster. A tamed animal or pet near you should move faster too. Frost hits on the ally should not be reduced by Pack Stride.
15. **Drake Form, level 56.** `vclevel 56`. Use Drake Form. You should become a drake, with no extra health, and fly instead of crawling. Move forward while looking up to climb, and look down to descend. You should fly about twice as fast as you run. Use it again to leave the form and fall normally.
16. **Stormhide (P), level 62.** `vclevel 62`. Be a wolf so Pack Stride is on you. `vchit blunt 40`. You should have more armor than the same hit out of the form.
17. **Solar Flare, level 66.** `vclevel 66`. `spawn Draugr`. Aim at it and use Solar Flare. A pillar of sunlight should strike with rings, rays, embers, and a blast sound. Undead take more. Casting at bare ground should also work, and the icon should never turn red.
18. **Cyclone, level 68.** `spawn Greyling 3`. Aim at the ground between them. A wind funnel with leaves should stay up and hold 50 concentration, pull them in gently, hit for about a quarter of the old damage each second, stagger on the first hit and every 10 seconds, and throw them every 20 seconds. Cast it again, use Meditate, or die: the funnel and wind should stop at once for every player.
19. **Tranquility, level 70.** `vchp 30`. Aim at your feet and use it. A green and gold grove should stay up and hold 50 concentration, pulsing about a quarter of the old health and 2 stamina each second. Step out and it should stop healing you. Cast it again, use Meditate, or die: the grove and chime should stop at once for every player.
20. **Earthquake, level 74.** `spawn Greydwarf 3`. Aim at them. Cracks, flying rock, dust, camera shake, and five pulses that slow and stagger.
21. **Wild Stampede, level 76.** Line up a few foes ahead of you. Glowing beasts should charge the lane and knock them back. Check with a second player that all five spells look and sound the same for them.
22. **Nature's Avatar, level 80.** `vclevel 80`. Use Nature's Avatar. You should gain every form at once, plus physical damage. `vcalle`, `vchp ally 70`. A group heal over time should tick on the ally.

## Tree Form and spell sounds (0.3.193)

- **Tree Form, level 38.** `vclevel 38`, stand still, use Tree Form. A tree matching the biome should stand where you are and your body should vanish. `spawn Greydwarf` should lose you and ignore you. Walk, jump, crouch, dodge, block, attack, cast, or press Tree Form again: the tree breaks with falling leaves. Try each biome, and watch with a second player.
- **Spell sounds, levels 66 to 76.** Each of the five should have its own casting sound (sun hum, wind whistle, chime breath, ground tremor, horn calls), with no leaf rustle or vine sound.
