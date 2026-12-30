# Paladin

Heavy armor. Strength. Spells spend eitr. The stamina skills are named below.

`devcommands` once. F8 and pick Paladin. `vcarmor heavy`.

Test in level order. (P) skills stay off the bar.

1. **Oath Of Divinity (P), level 1.** `vclevel 1`. `spawn Skeleton` and hit it, then `spawn Boar` and hit that. You should hit the skeleton harder. Hold block against `spawn Greyling`. You should block more, gain a little stamina when you block, and have no eitr yet.
2. **Swing, level 2.** `vclevel 2`. `spawn Greyling`. Stand in melee and use Swing. It spends stamina. Step back and it should say the target is too far.
3. **Lesser Restoration, level 5.** `vclevel 5`. Look at a friendly player, the practice ally, or a tamed creature within 16 m and use Lesser Restoration. That target should heal for (20% + 10% x Divinity/100) of its own current health, with a green heal number, a soft golden glow and a heal sound. Look away and use it again to heal yourself. It costs 8 eitr and has an 8 second cooldown.
4. **Yaulp, level 8.** `vclevel 8`. `spawn Greyling`. Use Yaulp. A short burst of damage. It spends stamina.
5. **Bash, level 13.** `vclevel 13`. `spawn Greyling`. Use Bash with no shield. It should refuse. `spawn ShieldWood`, equip it, stand in melee, and use Bash. A short stun. It spends stamina. Step back and it should say the target is too far.
6. **Divine Smite, level 18.** `vclevel 18`. `spawn Draugr` and use Divine Smite. `spawn Boar` and use it again. It should hit the draugr harder. Your eitr should cover one Divine Smite. Before this level the class gives none.
7. **Lay on Hands, level 24.** `vclevel 24`. `vchp 40`. Use Lay on Hands. A large heal.
8. **Aura Of Protection (P), level 33.** `vclevel 33`. `vcalle`. `vchit blunt ally 40`. The ally should lose less than the same hit at `vclevel 32`.
9. **Symbol, level 37.** `vclevel 37`. `vchp 50`. Use Symbol. `vcalle`, `vchp ally 50`, look at the ally, and use it again. A heal over time on you or an ally.
10. **Holy Weapon (P), level 42.** `vclevel 42`. `spawn Skeleton` and `spawn Boar`. Your hits should deal more to the skeleton than Oath Of Divinity alone did at level 1.
11. **Guard, level 47.** `vclevel 47`. Use Guard, then `vchit blunt 40`. `vcalle`, put Guard on the ally, then `vchit blunt ally 40`. A damage shield on you or an ally.
12. **Cleanse, level 52.** `vclevel 52`. `vcstatus Poison`. Use Cleanse. The poison should clear. `vcstatus clear` if it does not.
13. **Divine Light, level 56.** `vclevel 56`. `spawn Greyling`. Use Divine Light. The greyling should be blinded by a flash of light, lose track of you, and hit softer for a few seconds. `spawn Skeleton` and use it again. The skeleton should also take slight damage.
14. **Divine Strength, level 61.** `vclevel 61`. `spawn Greyling`. Use Divine Strength. Compare `vcswing` before and during it, and hold block during it. You should gain damage and block together. It spends stamina.
15. **Challenge, level 66.** `vclevel 66`. `spawn Greyling 3`. Use Challenge. Nearby foes should turn on you. It spends stamina.
16. **Resurrection, level 70.** `vclevel 70`. `vcalle`. `vchit blunt ally 500`. The ally should fall down. Hold Resurrection. The cast bar fills for the long channel. They should return with less health than a cleric resurrection, and the lost skill should not be refunded.
17. **Aegis, level 80.** `vclevel 80`. This is not a separate bar button. `vcalle`. `vchit blunt ally 40`. Nearby allies should take less damage than at `vclevel 79`. Hold block near `spawn Greyling 3`. A block should release a physical shock.
