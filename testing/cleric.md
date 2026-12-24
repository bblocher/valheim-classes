# Cleric

Heavy armor. Wisdom. These skills spend eitr unless the sheet says otherwise.

`devcommands` once. F8 and pick Cleric. `vcarmor heavy`.

Test in level order. (P) skills stay off the bar.

1. **Divine Favor (P), level 1.** `vclevel 1`. You should have more health and stronger heals, and no eitr yet. `vchp 50`, then use Heal once you have it, and compare the heal at `vclevel 1` with a later level.
2. **Wrath, level 2.** `vclevel 2`. `spawn Greyling`. Use Wrath. A short spirit hit. Your eitr should cover one Wrath.
3. **Holy Light, level 5.** `vclevel 5`. Use Holy Light. A holy light should circle you. Use it again to toggle it off.
4. **Heal, level 6.** `vclevel 6`. `vchp 50`. Use Heal on yourself. `vcalle`, `vchp ally 50`, look at the ally, and use Heal again. It should heal you, and a nearby ally if you aim at them.
5. **Sound, level 10.** `vclevel 10`. `spawn Greyling`. Use Sound. A short stun.
6. **Blessing (P), level 14.** `vclevel 14`. `vcalle`. `vchit blunt ally 40`. Nearby allies should have more armor than the same hit at `vclevel 13`.
7. **Smite, level 21.** `vclevel 21`. `spawn Draugr`. Use Smite. `spawn Boar` and use Smite again. It should hit the draugr harder than the boar.
8. **Renewal, level 25.** `vclevel 25`. `vchp 50`. Use Renewal. `vcalle`, `vchp ally 50`, look at the ally, and use it again. A heal over time on you or an ally.
9. **Undead Bane (P), level 29.** `vclevel 29`. `spawn Skeleton`. Hit it, then `spawn Boar` and hit that. Draugr, skeletons, and similar should take extra damage.
10. **Barrier, level 33.** `vclevel 33`. Use Barrier, then `vchit blunt 40`. The shield should absorb before health does. `vcalle`, put Barrier on the ally, then `vchit blunt ally 40`.
11. **Antidote, level 37.** `vclevel 37`. `vcalle`. `vcstatus Poison`. Use Antidote. The poison should clear, and `vchit poison 40` should hurt less for a short time. `vcstatus clear` if any is left.
12. **Sanctuary (P), level 45.** `vclevel 45`. `vcalle`. `vchit blunt ally 500`. A nearby ally who dies should lose less skill. If the ally has no weapon skills, write that down.
13. **Judgment, level 48.** `vclevel 48`. `spawn Skeleton` and use Judgment. `spawn Boar` and use it again. The spirit bolt should hit the skeleton harder.
14. **Ward, level 52.** `vclevel 52`. `vcalle`. Look at the ally and use Ward, then `vchit blunt ally 40`. A damage shield on one ally.
15. **Resurrection, level 60.** `vclevel 60`. `vcalle`. `vchit blunt ally 500`. The ally should fall down instead of dying. Hold Resurrection on them. The cast bar fills for the channel. They should return with most of their health.
16. **Exemplar, level 70.** `vclevel 70`. This is not a separate bar button. `vcalle`. `vchp ally 50`. Nearby allies should regenerate, and `vchit blunt ally 40` should also take a share of your health.
17. **Divine Intervention (P), level 80.** `vclevel 80`. `god` off. `vchit blunt 500`. A killing blow should leave you at 1 health and start a heal. `vchit blunt 500` again before you rest. It should not save you a second time. `spawn bed`, sleep in it, then `vchit blunt 500` once more. It should save you again.
