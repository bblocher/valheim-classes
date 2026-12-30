using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    public static class DamagePatch
    {
        // The scale sits on the skeleton's ZDO, so it holds whichever machine is running that skeleton.
        private static void ScaleTinyBones(HitData hit)
        {
            Character source = hit == null ? null : hit.GetAttacker();
            ZNetView view = source == null ? null : GameRefs.View(source);
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            float scale = zdo == null ? 0f : zdo.GetFloat(PetService.TinyDamageKey, 0f);
            if (scale > 0f)
            {
                hit.ApplyModifier(scale);
            }
        }

        // A reanimated ally runs on whichever machine owned the creature it came from, not always the host.
        private static void ScaleRisen(HitData hit)
        {
            Character source = hit == null ? null : hit.GetAttacker();
            GrimShade shade = source == null ? null : source.GetComponent<GrimShade>();
            if (shade != null && shade.DamageScale > 0f && Mathf.Abs(shade.DamageScale - 1f) > 0.001f)
            {
                hit.ApplyModifier(shade.DamageScale);
            }
        }

        public static void Prefix(Character __instance, HitData hit, out float __state)
        {
            __state = __instance != null ? __instance.GetHealth() : 0f;
            SkillAudit.BeginDamage(__instance, hit);
            if (EvadePassive.TryEvade(__instance, hit))
            {
                hit.ApplyModifier(0f);
            }

            ScaleTinyBones(hit);
            ScaleRisen(hit);
            if (hit == null || __instance == null || ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            Character source = hit.GetAttacker();
            Player tagged = source as Player;
            if (tagged != null)
            {
                SkillAudit.TagAttacker(tagged);
            }
            else if (source != null && (source.GetComponent<PetMark>() != null || source.GetComponentInParent<PetMark>() != null))
            {
                SkillAudit.TagPet(source);
            }
            if (source != null)
            {
                ClassStatus slow = Statuses.Find(source, "vc_slow");
                if (slow != null && slow.DamageCut > 0f)
                {
                    hit.ApplyModifier(1f - Mathf.Clamp(slow.DamageCut, 0f, 0.75f));
                }
            }

            ClassStatus blind = source != null ? Statuses.Find(source, "vc_forget") : null;
            if (blind != null && blind.DamageCut > 0f)
            {
                hit.ApplyModifier(1f - Mathf.Clamp(blind.DamageCut, 0f, 0.75f));
            }

            ClassStatus brace = Statuses.Find(__instance, "vc_brace");
            if (brace != null && brace.DamageCut > 0f)
            {
                hit.ApplyModifier(1f - Mathf.Clamp(brace.DamageCut, 0f, 0.6f));
            }

            if (Statuses.Has(__instance, "vc_sleep"))
            {
                Statuses.Clear(__instance, "vc_sleep");
            }

            Player caster = __instance as Player;
            if (caster != null && hit.GetTotalDamage() > 0.5f)
            {
                SkillCast.Interrupt(caster);
                Statuses.Clear(caster, "vc_stealth");
            }

            Player attacker = source as Player;
            if (attacker != null)
            {
                if (hit.GetTotalDamage() > 0.5f)
                {
                    SkillCast.Notice(attacker, __instance);
                }

                ApplyUndead(attacker, __instance, hit);
                ChannelDivinityUndead.Apply(attacker, __instance, hit);
            }

            if (EffectVisuals.IsClassHit(hit.m_statusEffectHash) || hit.m_statusEffectHash == PainDistribution.HitMark)
            {
                if (attacker != null && hit.GetTotalDamage() > 0.5f)
                {
                    Statuses.Clear(attacker, "vc_stealth");
                }

                return;
            }

            Player victim = __instance as Player;
            if (victim != null)
            {
                Resist(attacker, victim, hit);
                ShareDamage(victim, hit);
                ApplyThorns(victim, source, hit);
            }
            else
            {
                PetResist(attacker, __instance, hit);
            }

            if (attacker == null)
            {
                PetHit(hit, __instance);
                return;
            }

            PassiveHooks.NoteFocus(attacker, __instance);
            if (hit.m_toolTier != 99)
            {
                PassiveHooks.RearmAmbush(attacker);
                if (PassiveHooks.ConsumeAmbush(attacker))
                {
                    float ambush = SkillMath.Stat(attacker, "ambush");
                    if (ambush > 0f)
                    {
                        hit.ApplyModifier(1f + ambush);
                    }

                    Statuses.FromSkill(__instance, "vc_mark", "blunt", 12f, SkillMath.Scale(attacker, "mark", 0.2f), SkillMath.Best(attacker, "expose"), true);
                }

                if (hit.GetTotalDamage() > 0.5f)
                {
                    Statuses.Clear(attacker, "vc_stealth");
                }

                ScaleWeapon(attacker, hit);
                PierceArmor(attacker, __instance, hit);
                NextStrike(attacker, __instance, hit);
                Cleave(attacker, __instance, hit);
                ApplyBleed(attacker, __instance);
            }

            float marked = SkillMath.Stat(attacker, "markOnHit");
            if (marked > 0f)
            {
                Statuses.FromSkill(__instance, "vc_mark", "blunt", 8f, marked, SkillMath.Best(attacker, "unholy"), false);
            }

            ApplyMark(attacker, __instance, hit);
            ApplyAuras(attacker, __instance, hit);
            if (SkillMath.Stat(attacker, "hitLeech") > 0f && hit.m_toolTier != 99)
            {
                attacker.Heal(SkillMath.Stat(attacker, "hitLeech"), true);
            }
        }

        public static void Postfix(Character __instance, HitData hit, float __state)
        {
            SkillAudit.EndDamage(__instance, hit);
            Player hurt = __instance as Player;
            if (hurt != null && hit != null && hit.GetAttacker() != null)
            {
                float lost = __state - hurt.GetHealth();
                if (lost > 0f)
                {
                    Concentration.OnHit(hurt, lost);
                }
            }
            if (__instance == null || !__instance.IsDead())
            {
                return;
            }

            PetMark mark = __instance.GetComponent<PetMark>();
            if (mark == null)
            {
                return;
            }

            Player owner = null;
            if (GameRefs.Players != null)
            {
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Player player = GameRefs.Players[i];
                    if (player != null && player.GetPlayerID() == mark.OwnerId)
                    {
                        owner = player;
                        break;
                    }
                }
            }

            PetService.OnCompanionDied(owner);
        }

        private static void ApplyUndead(Player attacker, Character victim, HitData hit)
        {
            float bonus = SkillMath.Stat(attacker, "undead");
            if (bonus <= 0f || !SkillCast.IsUndead(victim))
            {
                return;
            }

            hit.ApplyModifier(1f + bonus);
        }

        private static void Cleave(Player attacker, Character victim, HitData hit)
        {
            ClassStatus buff = Statuses.Find(attacker, "vc_buff");
            if (buff == null || buff.Cleave <= 0f)
            {
                return;
            }

            float splash = hit.GetTotalDamage() * 0.4f;
            if (splash <= 1f)
            {
                return;
            }

            Character[] all = UnityEngine.Object.FindObjectsOfType<Character>();
            for (int i = 0; i < all.Length; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == victim || foe == attacker || foe.IsDead() || foe is Player || foe.IsTamed())
                {
                    continue;
                }

                if (Vector3.Distance(foe.transform.position, victim.transform.position) > buff.Cleave)
                {
                    continue;
                }

                EffectVisuals.Hit(foe, attacker, "slash", splash, false);
            }
        }

        private static void Resist(Player attacker, Player victim, HitData hit)
        {
            bool blocking = victim.IsBlocking();
            float songResist = SongAmount(victim, "resist");
            float pen = attacker != null ? Mathf.Clamp(SkillMath.Stat(attacker, "penetrate"), 0f, 1f) : 0f;
            float shellCut;
            string shell = Shell(victim, out shellCut);
            float poisonBefore = hit.m_damage.m_poison;
            Cut(ref hit.m_damage.m_poison, (blocking ? SkillMath.Stat(victim, "blockPoison") : SkillMath.Stat(victim, "poison")) + SkillMath.Aura(victim, "poisonAura") + SongAmount(victim, "poison") + songResist);
            ClassStatus ward = Statuses.Find(victim, "vc_ward");
            if (ward != null && ward.PoisonCut > 0f)
            {
                Cut(ref hit.m_damage.m_poison, ward.PoisonCut);
            }

            ClassStatus shape = Statuses.Find(victim, "vc_shape");
            if (shape != null && shape.PoisonCut > 0f)
            {
                Cut(ref hit.m_damage.m_poison, shape.PoisonCut);
            }

            Restore(ref hit.m_damage.m_poison, poisonBefore, pen);
            float frostBefore = hit.m_damage.m_frost;
            Cut(ref hit.m_damage.m_frost, SkillMath.Aura(victim, "frostAura") + SkillMath.Stat(victim, "frost") + SongAmount(victim, "frost") + songResist + (shell == "frost" ? shellCut : 0f));
            Restore(ref hit.m_damage.m_frost, frostBefore, pen);
            float fireBefore = hit.m_damage.m_fire;
            Cut(ref hit.m_damage.m_fire, SkillMath.Aura(victim, "fireAura") + SkillMath.Stat(victim, "fire") + SongAmount(victim, "fire") + songResist + (shell == "fire" ? shellCut : 0f));
            Restore(ref hit.m_damage.m_fire, fireBefore, pen);
            float shockBefore = hit.m_damage.m_lightning;
            Cut(ref hit.m_damage.m_lightning, SkillMath.Stat(victim, "lightning") + songResist + (shell == "lightning" ? shellCut : 0f));
            Restore(ref hit.m_damage.m_lightning, shockBefore, pen);
            Cut(ref hit.m_damage.m_pierce, SkillMath.Aura(victim, "pierceAura") + SkillMath.Stat(victim, "pierce") + SongAmount(victim, "pierce"));
            if (shell == "physical")
            {
                GuardPhysical(hit, shellCut, pen);
            }
            ClassStatus guard = Statuses.Find(victim, "vc_buff");
            if (guard != null && guard.ResistAdd > 0f)
            {
                hit.ApplyModifier(1f - Mathf.Clamp(guard.ResistAdd, 0f, 0.75f));
            }

            if (SkillMath.Stat(victim, "dodge") > 0f && Random.value < SkillMath.Stat(victim, "dodge"))
            {
                hit.ApplyModifier(0f);
            }
        }

        private static void PetResist(Player attacker, Character victim, HitData hit)
        {
            if (victim == null)
            {
                return;
            }

            // Creatures have no body armor in the game, so Pack Strength's armor is applied to the hit itself.
            ClassStatus pack = Statuses.Find(victim, PackStrength.Status);
            if (pack != null && pack.ArmorAdd > 0f)
            {
                hit.ApplyArmor(pack.ArmorAdd);
            }

            PetMark mark = victim.GetComponent<PetMark>();
            if (mark == null)
            {
                return;
            }

            Player owner = PetService.Owner(victim);
            if (owner == null)
            {
                return;
            }

            string classId = ClassSave.GetClassId(owner);
            float pen = attacker != null ? Mathf.Clamp(SkillMath.Stat(attacker, "penetrate"), 0f, 1f) : 0f;
            if (classId == "magician")
            {
                int level = mark.AppliedLevel > 0 ? mark.AppliedLevel : Progress.GetLevel(owner);
                ApplyShell(hit, PetService.ElementalGuard(mark.Look), PetService.ElementalResist(mark.Look, level) * ElementalSkill.Factor(owner), pen);
            }

            if (classId == "beastlord")
            {
                float frostBefore = hit.m_damage.m_frost;
                float fireBefore = hit.m_damage.m_fire;
                Cut(ref hit.m_damage.m_frost, SkillMath.Stat(owner, "frost"));
                Cut(ref hit.m_damage.m_fire, SkillMath.Stat(owner, "fire"));
                Restore(ref hit.m_damage.m_frost, frostBefore, pen);
                Restore(ref hit.m_damage.m_fire, fireBefore, pen);
            }
        }

        private static string Shell(Player player, out float cut)
        {
            cut = 0f;
            if (player == null || ClassSave.GetClassId(player) != "magician")
            {
                return string.Empty;
            }

            Character pet = PetService.Pet(player, 0);
            if (pet == null || pet.IsDead())
            {
                return string.Empty;
            }

            PetMark mark = pet.GetComponent<PetMark>();
            if (mark == null)
            {
                return string.Empty;
            }

            int level = mark.AppliedLevel > 0 ? mark.AppliedLevel : Progress.GetLevel(player);
            cut = PetService.ElementalResist(mark.Look, level) * ElementalSkill.Factor(player);
            return PetService.ElementalGuard(mark.Look);
        }

        private static void ApplyShell(HitData hit, string shell, float cut, float pen)
        {
            if (shell == "physical")
            {
                GuardPhysical(hit, cut, pen);
                return;
            }

            if (shell == "frost")
            {
                float before = hit.m_damage.m_frost;
                Cut(ref hit.m_damage.m_frost, cut);
                Restore(ref hit.m_damage.m_frost, before, pen);
            }
            else if (shell == "fire")
            {
                float before = hit.m_damage.m_fire;
                Cut(ref hit.m_damage.m_fire, cut);
                Restore(ref hit.m_damage.m_fire, before, pen);
            }
            else if (shell == "lightning")
            {
                float before = hit.m_damage.m_lightning;
                Cut(ref hit.m_damage.m_lightning, cut);
                Restore(ref hit.m_damage.m_lightning, before, pen);
            }
        }

        private static void GuardPhysical(HitData hit, float cut, float pen)
        {
            float blunt = hit.m_damage.m_blunt;
            float slash = hit.m_damage.m_slash;
            float pierce = hit.m_damage.m_pierce;
            Cut(ref hit.m_damage.m_blunt, cut);
            Cut(ref hit.m_damage.m_slash, cut);
            Cut(ref hit.m_damage.m_pierce, cut);
            Restore(ref hit.m_damage.m_blunt, blunt, pen);
            Restore(ref hit.m_damage.m_slash, slash, pen);
            Restore(ref hit.m_damage.m_pierce, pierce, pen);
        }

        private static void Restore(ref float damage, float before, float penetrate)
        {
            if (penetrate <= 0f || damage >= before)
            {
                return;
            }

            damage += penetrate * (before - damage);
        }

        private static void ApplyThorns(Player victim, Character attacker, HitData hit)
        {
            if (victim == null || attacker == null || attacker == victim || hit.GetTotalDamage() <= 0.5f)
            {
                return;
            }

            float thorns = SkillMath.Stat(victim, "thorns");
            if (thorns > 0f)
            {
                EffectVisuals.Hit(attacker, victim, "blunt", thorns, false);
            }
        }

        private static void ApplyBleed(Player owner, Character victim)
        {
            if (owner == null || victim == null || victim == owner)
            {
                return;
            }

            float bleed = SkillMath.Stat(owner, "bleed");
            if (bleed <= 0f)
            {
                return;
            }

            Statuses.FromSkill(victim, "vc_bleed", "slash", 4f, bleed, SkillMath.Best(owner, "feral"), false, delegate (ClassStatus status)
            {
                status.DotElement = "slash";
                status.DotDps = bleed;
            });
        }

        private static void Cut(ref float damage, float resist)
        {
            if (damage <= 0f || resist <= 0f)
            {
                return;
            }

            damage *= 1f - Mathf.Clamp(resist, 0f, 0.75f);
        }

        private static void ScaleWeapon(Player attacker, HitData hit)
        {
            string skill = hit.m_skill.ToString();
            float str = 1f + (Progress.AttributePoints(attacker, "str") * 0.003f);
            float dex = 1f + (Progress.AttributePoints(attacker, "dex") * 0.003f);
            float mul = 1f;
            if (skill == "Bows" || skill == "Crossbows" || skill == "Knives")
            {
                mul *= dex;
            }
            else if (!hit.m_ranged)
            {
                mul *= str;
            }

            if (skill == "Bows" || skill == "Crossbows")
            {
                mul *= 1f + SkillMath.Stat(attacker, "bow");
            }

            if (skill == "Axes")
            {
                mul *= 1f + SkillMath.Stat(attacker, "axe");
            }

            if (skill == "Unarmed" || skill == "Clubs")
            {
                mul *= 1f + SkillMath.Stat(attacker, "unarmed") + SkillMath.Stat(attacker, "clubs");
            }

            float lowAt = SkillMath.Stat(attacker, "lowAt");
            if (lowAt <= 0f)
            {
                lowAt = 0.5f;
            }

            if (attacker.GetHealth() / Mathf.Max(1f, attacker.GetMaxHealth()) < lowAt)
            {
                mul *= 1f + SkillMath.Stat(attacker, "lowHp");
            }

            ClassStatus buff = Statuses.Find(attacker, "vc_buff");
            if (buff != null && buff.Token == "damage")
            {
                mul *= 1f + buff.Power;
            }

            if (buff != null && buff.DamagePercent > 0f)
            {
                mul *= 1f + buff.DamagePercent;
            }

            HolyWeapon.ApplyHit(attacker, hit);
            BlessedHammer.ApplyHit(attacker, hit);

            ClassStatus shape = Statuses.Find(attacker, "vc_shape");
            if (shape != null && shape.HitMul != 0f)
            {
                mul *= Mathf.Max(0.1f, 1f + shape.HitMul);
            }

            float knuckles = BloodyKnuckles.Bonus(attacker);
            if (knuckles > 0f)
            {
                mul *= 1f + knuckles;
            }

            float savage = BloodSavage.Bonus(attacker);
            if (savage > 0f)
            {
                mul *= 1f + savage;
            }

            hit.m_damage.m_blunt *= mul * (1f + SkillMath.Stat(attacker, "blunt"));
            hit.m_damage.m_slash *= mul * (1f + SkillMath.Stat(attacker, "slash"));
            hit.m_damage.m_pierce *= mul;

            // DamagePercent is Channel Divinity's Divinity-scaled bonus. Only that bonus trains Divinity here;
            // Holy Weapon already trained Divinity from its own bonus above.
            if (buff != null && buff.DamagePercent > 0f)
            {
                float physical = hit.m_damage.m_blunt + hit.m_damage.m_slash + hit.m_damage.m_pierce;
                float bonus = physical * buff.DamagePercent / (1f + buff.DamagePercent);

                // Remove the overlap with Holy Weapon's bonus so the two sources do not count the same damage twice.
                if (HolyWeapon.AppliedShare(attacker, hit) > 0f)
                {
                    bonus /= 1f + HolyWeapon.AppliedShare(attacker, hit);
                }

                if (bonus > 0f)
                {
                    DivinitySkill.NoteFormulaDamage(attacker, bonus);
                }
            }

            if (shape != null && shape.BonusHit > 0f)
            {
                AddLargest(hit, shape.BonusHit);
            }

            if (buff != null)
            {
                hit.m_damage.m_blunt += buff.TakeRune();
            }

            float weaponFrost = SkillMath.Aura(attacker, "weaponFrost");
            if (weaponFrost > 0f)
            {
                if (Random.value < 0.5f)
                {
                    hit.m_damage.m_frost += weaponFrost;
                }
                else
                {
                    hit.m_damage.m_lightning += weaponFrost;
                }
            }
            else
            {
                hit.m_damage.m_fire += SkillMath.Stat(attacker, "arrowFire");
            }

            hit.m_damage.m_frost += SkillMath.Stat(attacker, "arrowFrost");

            if (buff != null && buff.Token == "poison" && buff.Power > 0f)
            {
                hit.m_damage.m_poison += buff.Power;
            }

            if (buff != null && buff.SpiritShare > 0f)
            {
                float weapon = hit.m_damage.m_blunt + hit.m_damage.m_slash + hit.m_damage.m_pierce;
                hit.m_damage.m_spirit += weapon * buff.SpiritShare;
            }
        }

        private static void PierceArmor(Player attacker, Character victim, HitData hit)
        {
            ClassStatus buff = Statuses.Find(attacker, "vc_buff");
            if (buff == null || buff.ArmorPierce <= 0f || victim == null)
            {
                return;
            }

            hit.m_damage.m_pierce += victim.GetBodyArmor() * buff.ArmorPierce;
        }

        private static void NextStrike(Player attacker, Character victim, HitData hit)
        {
            string next = SaveSync.Read(attacker, "ValheimClasses.Next");
            if (string.IsNullOrEmpty(next))
            {
                return;
            }

            if (next == "backstab")
            {
                SaveSync.Write(attacker, "ValheimClasses.Next", string.Empty);
                SaveSync.Write(attacker, "ValheimClasses.NextSkill", string.Empty);
                return;
            }

            bool arrow = next == "true" || next == "line";
            if (arrow && hit.m_skill != Skills.SkillType.Bows && hit.m_skill != Skills.SkillType.Crossbows)
            {
                return;
            }

            if ((next == "kill" || next == "arc") && !Behind(attacker, victim))
            {
                return;
            }

            SkillDef armed = SkillCatalog.Find(SaveSync.Read(attacker, "ValheimClasses.NextSkill"));
            SaveSync.Write(attacker, "ValheimClasses.Next", string.Empty);
            SaveSync.Write(attacker, "ValheimClasses.NextSkill", string.Empty);
            if (next == "arc")
            {
                SkillCast.MarkArc(attacker, victim, armed);
                return;
            }

            if (next == "kill")
            {
                return;
            }

            if (next == "true" || next == "line")
            {
                hit.ApplyModifier(1.5f);
                Statuses.FromSkill(victim, "vc_mark", "bow", 16f, 0.3f, armed, true);
            }
        }

        private static void ApplyMark(Player attacker, Character victim, HitData hit)
        {
            ApplyExecute(attacker, victim, hit);
            ClassStatus mark = Statuses.Find(victim, "vc_mark");
            if (mark == null)
            {
                return;
            }

            bool spell = hit.m_toolTier == 99;
            bool bow = hit.m_ranged || mark.Token == "bow";
            if (mark.Token == "spell" && spell)
            {
                hit.ApplyModifier(1f + mark.Power);
            }
            else if (mark.Token == "bow" && bow)
            {
                hit.ApplyModifier(1f + mark.Power);
            }
            else if (mark.Token == "dot" && spell)
            {
                hit.ApplyModifier(1f + (mark.Power * 0.5f));
            }
            else if (mark.Token == "blunt" || mark.Token == "slash")
            {
                hit.ApplyModifier(1f + mark.Power);
            }

            hit.ApplyModifier(1f + SkillMath.Stat(attacker, "markDamage"));
            float backstabMark = SkillMath.Stat(attacker, "backstabMark");
            if (backstabMark > 0f && IsBehind(attacker, victim))
            {
                hit.ApplyModifier(1f + backstabMark);
            }
        }

        private static bool IsBehind(Player attacker, Character victim)
        {
            if (attacker == null || victim == null)
            {
                return false;
            }

            Vector3 toAttacker = attacker.transform.position - victim.transform.position;
            toAttacker.y = 0f;
            Vector3 forward = victim.transform.forward;
            forward.y = 0f;
            if (toAttacker.sqrMagnitude < 0.0001f || forward.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            return Vector3.Dot(forward.normalized, toAttacker.normalized) < -0.25f;
        }

        private static void ApplyExecute(Player attacker, Character victim, HitData hit)
        {
            if (attacker == null || victim == null || hit.m_toolTier == 99)
            {
                return;
            }

            float execute = SkillMath.Stat(attacker, "execute");
            if (execute > 0f && victim.GetHealth() / Mathf.Max(1f, victim.GetMaxHealth()) < 0.2f)
            {
                hit.m_damage.m_slash *= 1f + execute;
            }

            float assassinate = SkillMath.Stat(attacker, "assassinate");
            if (assassinate > 0f && !SkillCast.Boss(victim) && !(victim is Player) && IsBehind(attacker, victim) && Random.value < assassinate)
            {
                hit.m_damage.m_damage += victim.GetHealth() + victim.GetMaxHealth();
            }
        }

        private static void ApplyAuras(Player attacker, Character victim, HitData hit)
        {
            float aura = SkillMath.Aura(attacker, "damageAura");
            aura += SongAmount(attacker, "damage");
            if (aura > 0f)
            {
                hit.ApplyModifier(1f + aura);
            }

            float focus = SkillMath.Stat(attacker, "focus");
            if (focus > 0f && PetService.CompanionSharesTarget(attacker, victim))
            {
                hit.ApplyModifier(1f + focus);
            }
        }

        internal static float SongAmount(Player listener, string key)
        {
            // The other song effects live on each listener's own status in BardKit.
            return key == "speed" ? BardKit.Amount(listener, BardKit.Speed) : 0f;
        }

        private static void AddLargest(HitData hit, float bonus)
        {
            if (hit.m_damage.m_slash >= hit.m_damage.m_blunt && hit.m_damage.m_slash >= hit.m_damage.m_pierce)
            {
                hit.m_damage.m_slash += bonus;
                return;
            }

            if (hit.m_damage.m_blunt >= hit.m_damage.m_pierce)
            {
                hit.m_damage.m_blunt += bonus;
                return;
            }

            hit.m_damage.m_pierce += bonus;
        }

        private static void PetHit(HitData hit, Character victim)
        {
            Character attacker = hit.GetAttacker();
            if (attacker == null)
            {
                return;
            }

            PetMark mark = attacker.GetComponent<PetMark>();
            if (mark != null && mark.Look == BigBones.Look)
            {
                BigBones.Strike(hit, mark);
                return;
            }

            if (mark == null || mark.Slot == PetService.TinySlot)
            {
                return;
            }

            float scale = 1f;
            Player owner = PetService.Owner(attacker);
            if (NecroFormula.Owns(owner))
            {
                NecroFormula.Strike(hit, mark, owner, mark.Elite ? 1.45f : 1f);
                ApplyBleed(owner, victim);
                return;
            }

            bool natureSpirit = mark.Look == "nature";
            if (natureSpirit)
            {
                scale = PetService.NatureSpiritScale(owner);
            }
            else if (owner != null)
            {
                scale = BeastCompanions.IsBeast(mark)
                    ? BeastCompanions.Scale(mark.Slot, Progress.GetLevel(owner), attacker)
                    : PetService.DamageScale(Progress.GetLevel(owner));
            }

            if (!natureSpirit && owner != null && ClassSave.GetClassId(owner) == "magician")
            {
                scale *= ElementalSkill.Factor(owner);
            }

            if (!natureSpirit)
            {
                scale *= NatureSkill.Factor(owner);
            }

            if (!natureSpirit && mark.Elite)
            {
                scale *= 1.45f;
            }

            // Beastlord wolves bite for a quarter of the full pet scale.
            if (PetService.IsPackWolf(mark))
            {
                scale *= PetService.PackBite * PackFusion.DamageFactor(mark);
                float savage = owner != null ? BloodSavage.Bonus(owner) : 0f;
                if (savage > 0f)
                {
                    scale *= 1f + savage;
                }
            }

            if (owner != null && PetService.SharesSavage(mark) && PassiveHooks.RecentFocus(owner, victim))
            {
                scale *= 1f + SkillMath.Stat(owner, "focus");
            }

            PetService.UnifyWolfCharisma(mark, owner);
            if (owner != null && PetService.IsBeastlordCompanion(mark))
            {
                scale *= PetService.CharismaFactor(owner);
            }

            hit.ApplyModifier(scale);
            float bonus = (mark.BaseBonus > 0f ? mark.BaseBonus : mark.Bonus) * scale;
            string elemental = PetService.ElementalType(mark.Look);
            if (!string.IsNullOrEmpty(elemental))
            {
                // The body keeps its hit, but chop, pickaxe, and every other type are dropped.
                HitData.DamageTypes damage = hit.m_damage;
                float kept = damage.m_damage + damage.m_blunt + damage.m_slash + damage.m_pierce + damage.m_fire + damage.m_frost + damage.m_lightning + damage.m_poison + damage.m_spirit;
                damage.m_damage = 0f;
                damage.m_blunt = 0f;
                damage.m_slash = 0f;
                damage.m_pierce = 0f;
                damage.m_chop = 0f;
                damage.m_pickaxe = 0f;
                damage.m_fire = 0f;
                damage.m_frost = 0f;
                damage.m_lightning = 0f;
                damage.m_poison = 0f;
                damage.m_spirit = 0f;
                hit.m_damage = damage;
                EffectVisuals.ApplyElement(hit, elemental, kept + bonus);
            }
            else
            {
                EffectVisuals.ApplyElement(hit, mark.Element, bonus);
                if (mark.Bleed)
                {
                    hit.m_damage.m_slash += bonus * 0.4f;
                }
            }

            ApplyBleed(owner, victim);
        }

        private static void ShareDamage(Player victim, HitData hit)
        {
            if (GameRefs.Players == null)
            {
                return;
            }

            float total = hit.GetTotalDamage();
            if (total <= 0f)
            {
                return;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player caster = GameRefs.Players[i];
                if (caster == null)
                {
                    continue;
                }

                if (SkillMath.Stat(caster, "exemplar") > 0f && caster != victim && Vector3.Distance(caster.transform.position, victim.transform.position) < 16f)
                {
                    float share = Mathf.Clamp(SkillMath.Stat(caster, "exemplar"), 0f, 0.5f);
                    hit.ApplyModifier(1f - share);
                    caster.UseHealth(total * share);
                }

                string source = SaveSync.Read(caster, "ValheimClasses.BondSource");
                if (source != victim.GetPlayerID().ToString())
                {
                    continue;
                }

                float bond;
                if (!float.TryParse(SaveSync.Read(caster, "ValheimClasses.BondShare"), out bond))
                {
                    continue;
                }

                long destId;
                if (!long.TryParse(SaveSync.Read(caster, "ValheimClasses.BondDest"), out destId))
                {
                    continue;
                }

                Player dest = null;
                for (int j = 0; j < GameRefs.Players.Count; j++)
                {
                    if (GameRefs.Players[j] != null && GameRefs.Players[j].GetPlayerID() == destId)
                    {
                        dest = GameRefs.Players[j];
                        break;
                    }
                }

                if (dest == null)
                {
                    continue;
                }

                hit.ApplyModifier(1f - bond);
                dest.UseHealth(total * bond);
            }
        }


        /// <summary>
        /// Gives a rogue who has learned Bleed a 10% chance to bleed the creature this attack damaged.
        /// Each bleed is 15% of that hit at level 15, rising to 25% at level 80, and is spread over 15 seconds.
        /// Up to 5 bleeds stack on one creature.
        /// Damage-over-time ticks have no attacker, so a bleed cannot start another bleed.
        /// </summary>
        /// <param name="victim">The character who was hit.</param>
        /// <param name="hit">The hit that landed. A hit with no player attacker is ignored.</param>
        /// <param name="healthBefore">The victim's health before this hit.</param>
        internal static void ApplyRogueBleed(Character victim, HitData hit, float healthBefore)
        {
            if (victim == null || hit == null || victim.IsDead())
            {
                return;
            }

            ZNetView view = victim.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            Player attacker = hit.GetAttacker() as Player;
            if (attacker == null || attacker == victim)
            {
                return;
            }

            float portion = SkillMath.Stat(attacker, "rogueBleed");
            if (portion <= 0f)
            {
                return;
            }

            float dealt = healthBefore - victim.GetHealth();
            if (dealt <= 0.5f)
            {
                return;
            }

            if (UnityEngine.Random.value >= 0.1f)
            {
                return;
            }

            float dps = dealt * portion / ClassStatus.BleedStackSeconds;
            Statuses.FromSkill(victim, "vc_roguebleed", "slash", ClassStatus.BleedStackSeconds, dps, SkillMath.Best(attacker, "bleed"), true, delegate (ClassStatus status)
            {
                status.DotElement = "slash";
                status.AddBleedStack(dps);
            });
        }

        private static bool Behind(Character attacker, Character victim)
        {
            if (attacker == null || victim == null)
            {
                return false;
            }

            Vector3 toAttacker = (attacker.transform.position - victim.transform.position).normalized;
            return Vector3.Dot(victim.transform.forward, toAttacker) < -0.25f;
        }
    }

    /// <summary>
    /// Rolls the rogue Bleed where the hit is actually applied.
    /// Character.Damage only sends RPC_Damage to the creature's owner, so on the attacking client the health has not changed yet when Damage returns.
    /// RPC_Damage runs on the owner after the health is taken off, and status effects only tick on the owner.
    /// </summary>
    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    public static class RogueBleedDamagePatch
    {
        /// <summary>
        /// Records the victim's health before the hit.
        /// </summary>
        /// <param name="__instance">The character being hit.</param>
        /// <param name="__state">Health before the hit.</param>
        public static void Prefix(Character __instance, out float __state)
        {
            __state = __instance != null ? __instance.GetHealth() : 0f;
        }

        /// <summary>
        /// Gives the rogue Bleed its chance after the hit lands.
        /// </summary>
        /// <param name="__instance">The character that was hit.</param>
        /// <param name="hit">The hit that was applied.</param>
        /// <param name="__state">Health before the hit.</param>
        public static void Postfix(Character __instance, HitData hit, float __state)
        {
            DamagePatch.ApplyRogueBleed(__instance, hit, __state);
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
    public static class DeathGate
    {
        public static void Postfix(Character __instance)
        {
            Infect.OnDeath(__instance);
            Curse.OnDeath(__instance);
        }

        public static bool Prefix(Character __instance)
        {
            Player player = __instance as Player;
            if (player == null)
            {
                // Before the death runs, while the creature's network record still exists.
                Possession.OnDeath(__instance);
                GrimPossession.OnDeath(__instance);
                return true;
            }

            return !Rescue.TryIntercept(player);
        }
    }

    /// <summary>
    /// Player death does not run Character.OnDeath, because Player overrides OnDeath and does not call the base method.
    /// This prefix is the death check for players, so Sacrificial Rites, Divine Intervention, and the downed save can hold a lethal hit.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.OnDeath))]
    public static class PlayerDeathGate
    {
        /// <summary>
        /// Holds this player's death when a death save applies.
        /// </summary>
        /// <param name="__instance">The player who is dying.</param>
        /// <returns>False when the death was held, so the player stays alive.</returns>
        public static bool Prefix(Player __instance)
        {
            if (__instance == null)
            {
                return true;
            }

            if (Rescue.TryIntercept(__instance))
            {
                return false;
            }

            SphereShrink.Release(__instance);
            Possession.EndAll(__instance);
            Concentration.EndAll(__instance);
            return true;
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.BlockAttack))]
    public static class BlockPatch
    {
        public static void Prefix(Humanoid __instance, HitData hit, out float __state)
        {
            __state = hit != null ? hit.GetTotalDamage() : 0f;
            Player player = __instance as Player;
            if (player == null || hit == null)
            {
                return;
            }

            float block = SkillMath.Stat(player, "block");
            ClassStatus blockBuff = Statuses.Find(player, "vc_buff");
            if (blockBuff != null)
            {
                block += blockBuff.BlockAdd;
            }

            if (block > 0f)
            {
                hit.ApplyModifier(1f - Mathf.Clamp(block, 0f, 0.5f));
            }
        }

        public static void Postfix(Humanoid __instance, bool __result, float __state)
        {
            Player player = __instance as Player;
            if (player == null || !__result)
            {
                return;
            }

            player.AddStamina(SkillMath.Stat(player, "brace"));
            float shock = SkillMath.Stat(player, "shock") > 0f ? 60f : 0f;
            AegisHeal.OnBlocked(player, __state);
            if (shock > 0f)
            {
                Character[] all = UnityEngine.Object.FindObjectsOfType<Character>();
                for (int i = 0; i < all.Length; i++)
                {
                    Character foe = all[i];
                    if (foe == null || foe == player || foe.IsDead() || foe is Player || foe.IsTamed())
                    {
                        continue;
                    }

                    if (Vector3.Distance(foe.transform.position, player.transform.position) > 4.5f)
                    {
                        continue;
                    }

                    EffectVisuals.Hit(foe, player, "blunt", shock, false);
                }

                EffectVisuals.Flash(player.transform.position, "blunt", 4f);
            }
        }
    }

    // Player.GetBodyArmor overrides Character.GetBodyArmor without calling base, so passive armor
    // bonuses must patch Player.GetBodyArmor. Status ArmorAdd already applies via ClassStatus.ModifyArmorMods,
    // and SentinelBulwarkArmorPatch runs at Priority.Last so Bulwark is never double-counted.
    [HarmonyPatch(typeof(Player), nameof(Player.GetBodyArmor))]
    public static class ArmorPatch
    {
        public static void Postfix(Player __instance, ref float __result)
        {
            if (__instance == null || GameRefs.IsDummy(__instance))
            {
                return;
            }

            __result += SkillMath.Stat(__instance, "armor");
            __result += SkillMath.Aura(__instance, "armorAura");
            __result += BlockArmor(__instance);
            if (__instance.GetHealth() / Mathf.Max(1f, __instance.GetMaxHealth()) < 0.3f)
            {
                __result += SkillMath.Stat(__instance, "lastStand");
            }

            if (Statuses.Has(__instance, "vc_challenge"))
            {
                __result += SkillMath.Stat(__instance, "challengeArmor");
            }

            ClassStatus buff = Statuses.Find(__instance, "vc_buff");
            if (buff != null && buff.ArmorPercent > 0f)
            {
                __result *= 1f + buff.ArmorPercent;
            }

            if (__result < 0f)
            {
                __result = 0f;
            }
        }

        private static float BlockArmor(Player listener)
        {
            float best = 0f;
            if (listener == null || GameRefs.Players == null)
            {
                return 0f;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (other == null || GameRefs.IsDummy(other) || !other.IsBlocking())
                {
                    continue;
                }

                if (Vector3.Distance(other.transform.position, listener.transform.position) > 20f)
                {
                    continue;
                }

                best = Mathf.Max(best, SkillMath.Stat(other, "blockArmor"));
            }

            return best;
        }
    }

    /// <summary>
    /// Lowers stamina spent while Inner Focus is up.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.UseStamina))]
    public static class StaminaCostPatch
    {
        /// <summary>
        /// Multiplies the stamina cost by the active buff factor.
        /// </summary>
        /// <param name="__instance">The player spending stamina.</param>
        /// <param name="v">The stamina cost about to be spent.</param>
        public static void Prefix(Player __instance, ref float v)
        {
            ClassStatus buff = Statuses.Find(__instance, "vc_buff");
            if (buff == null || buff.StaminaMul <= 0f || buff.StaminaMul >= 1f)
            {
                return;
            }

            v *= buff.StaminaMul;
        }
    }

    /// <summary>
    /// Speeds up a swing that already has a class bonus.
    /// A punch clip sets its own animator speed. That speed is the vanilla punch, so it is left alone until a bonus exists.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.Update))]
    public static class AttackSpeedPatch
    {
        private static bool scaled;

        private static float clipSpeed = 1f;

        private static float writtenSpeed = 1f;

        public static void Postfix(Player __instance)
        {
            if (__instance == null || __instance != Player.m_localPlayer)
            {
                return;
            }

            if (__instance.IsBlocking() && ZNet.instance != null && ZNet.instance.IsServer())
            {
                float back = SkillMath.Stat(__instance, "blockStam");
                if (back > 0f)
                {
                    __instance.AddStamina(back * Time.deltaTime);
                }
            }

            Animator animator = GameRefs.AnimatorOf(__instance);
            if (animator == null)
            {
                return;
            }

            Apply(__instance, animator, false, false);
        }

        private static Animator trackedAnimator;

        internal static void Apply(Player __instance, Animator animator, bool clipEvent, bool monkOnly, bool fixedUpdate = false)
        {
            if (trackedAnimator != null && trackedAnimator != animator)
            {
                scaled = false;
            }
            trackedAnimator = animator;

            bool monk = ClassSave.GetClassId(__instance) == "monk";
            bool rapid = monk && PaladinSwing.Rapid(__instance);
            bool monkFast = monk && !__instance.IsDead() && (rapid || MonkFists.FastBonus(__instance) > 0f);
            if (monkOnly && !monkFast)
            {
                return;
            }

            bool attacking = __instance.InAttack();
            if (monkFast)
            {
                attacking = attacking || MonkAttackAnimation(animator, clipEvent);
            }

            if (!attacking)
            {
                if (scaled)
                {
                    if (!monkOnly || animator.speed >= 0.05f)
                    {
                        animator.speed = 1f;
                    }
                    scaled = false;
                }

                return;
            }

            float current = animator.speed;
            if (current < 0.05f)
            {
                return;
            }

            float mul = SwingBonus(__instance);
            if (monkFast)
            {
                mul = MonkFists.EffectiveSpeed(mul, rapid);
            }
            float tolerance = monkFast ? 0.0001f : 0.02f;
            // Vanilla resets to 1 as a punch blends back to movement. Keep that punch's clip speed until the blend ends.
            bool recoveryReset = fixedUpdate && monkFast && scaled && !__instance.InAttack()
                && Mathf.Abs(current - 1f) < 0.0001f;
            if (!recoveryReset && (clipEvent || !scaled || Mathf.Abs(current - writtenSpeed) > tolerance))
            {
                clipSpeed = current;
            }

            if (Mathf.Abs(mul - 1f) <= 0.001f)
            {
                if (scaled)
                {
                    animator.speed = clipSpeed;
                }

                scaled = false;
                writtenSpeed = clipSpeed;
                return;
            }

            float next = clipSpeed * mul;
            if (Mathf.Abs(current - next) > tolerance)
            {
                animator.speed = next;
            }

            writtenSpeed = next;
            scaled = true;
        }

        /// <summary>
        /// Attack-speed multiplier from dexterity, haste, flurry, songs, and a low-health bonus.
        /// One means the swing stays at the speed the clip already chose.
        /// </summary>
        /// <param name="player">The local player who is swinging.</param>
        /// <returns>A multiplier applied on top of the clip speed.</returns>
        private static float SwingBonus(Player player)
        {
            float haste = Mathf.Max(SkillMath.Stat(player, "attackSpeed"), SkillMath.Aura(player, "hasteAura"));
            float dex = Progress.AttributePoints(player, "dex") * 0.0025f;
            ClassStatus shape = Statuses.Find(player, "vc_shape");
            float form = 0f;
            if (shape != null)
            {
                form = shape.AttackSpeedAdd;
                if (shape.Token == "damage")
                {
                    form += shape.Power;
                }
            }
            ClassStatus pack = Statuses.Find(player, PackStrength.Status);
            if (pack != null)
            {
                form += pack.AttackSpeedAdd;
            }

            float savageSpeed = BloodSavage.Bonus(player);
            if (savageSpeed > 0f)
            {
                form += savageSpeed;
            }

            ClassStatus recklessAttack = Statuses.Find(player, RecklessAttack.Status);
            if (recklessAttack != null)
            {
                form += recklessAttack.AttackSpeedAdd;
            }

            ClassStatus hasteBuff = Statuses.Find(player, "vc_buff");
            float flurry = hasteBuff != null && hasteBuff.Token == "haste" ? hasteBuff.Power : 0f;
            ClassStatus celestialBuff = Statuses.Find(player, MonkFists.CelestialStatus);
            if (celestialBuff != null && celestialBuff.Power > flurry)
            {
                flurry = celestialBuff.Power;
            }
            ClassStatus monkFlurry = Statuses.Find(player, MonkFists.FlurryStatus);
            if (monkFlurry != null && monkFlurry.Token == "haste" && monkFlurry.Power > flurry)
            {
                flurry = monkFlurry.Power;
            }
            float bonus = haste + dex + form + flurry + BardWork.HasteBonus(player) + BardWork.SwingBonus(player);
            float lowAt = SkillMath.Stat(player, "lowAt");
            if (lowAt <= 0f)
            {
                lowAt = 0.5f;
            }

            if (player.GetHealth() / Mathf.Max(1f, player.GetMaxHealth()) < lowAt)
            {
                bonus += SkillMath.Stat(player, "lowHp");
            }

            return 1f + bonus;
        }

        private static readonly int MonkAttackTag = Animator.StringToHash("attack");
        private static readonly int MovementState = Animator.StringToHash("Base Layer.Movement");

        // The outgoing transition to Movement is still part of the punch's recovery.
        private static bool MonkAttackAnimation(Animator animator, bool clipEvent)
        {
            AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
            bool transition = animator.IsInTransition(0);
            AnimatorStateInfo next = transition ? animator.GetNextAnimatorStateInfo(0) : current;
            if (clipEvent && (current.tagHash == MonkAttackTag || next.tagHash == MonkAttackTag))
            {
                return true;
            }
            if (next.tagHash == MonkAttackTag)
            {
                return true;
            }
            return transition && next.fullPathHash == MovementState && MonkFists.IsMonkAnimation(current.fullPathHash);
        }

        // Animation events and fixed updates write the clip speed between Player updates.
        // The player animator advances in the physics step, so restore the bonus before that step.
        internal static void RefreshMonk(Player player, Animator animator, bool clipEvent, bool fixedUpdate = false)
        {
            if (player == null || player != Player.m_localPlayer || animator == null || ClassSave.GetClassId(player) != "monk")
            {
                return;
            }
            bool rapid = PaladinSwing.Rapid(player);
            if (player.IsDead() || (!rapid && MonkFists.FastBonus(player) <= 0f))
            {
                return;
            }
            if (animator.speed < 0.05f)
            {
                return;
            }
            MonkKit.RiseSpeedPatch.Strip(player, clipEvent);
            Apply(player, animator, clipEvent, true, fixedUpdate);
            MonkKit.RiseSpeedPatch.Postfix(player);
        }

        internal static void EndCustomSpeed(Player player, Animator animator, float customSpeed, float baseSpeed)
        {
            if (player == null || player != Player.m_localPlayer || animator == null || animator.speed < 0.05f)
            {
                return;
            }
            if (!scaled)
            {
                if (Mathf.Abs(animator.speed - customSpeed) < 0.02f)
                {
                    animator.speed = baseSpeed;
                    Apply(player, animator, true, true);
                }
                return;
            }
            if (Mathf.Abs(clipSpeed - customSpeed) >= 0.02f)
            {
                return;
            }
            MonkKit.RiseSpeedPatch.Strip(player, true);
            clipSpeed = baseSpeed;
            writtenSpeed = baseSpeed;
            animator.speed = baseSpeed;
            Apply(player, animator, true, false);
            MonkKit.RiseSpeedPatch.Postfix(player);
        }
    }

    /// <summary>
    /// Woodsman and Prospector bonuses. Trees and logs use TreeBase and TreeLog, and ore deposits use MineRock and MineRock5, so each Damage entry point is patched.
    /// </summary>
    public static class GatherBonus
    {
        /// <summary>
        /// Scales chop and pickaxe damage and returns stamina for the attacking player.
        /// </summary>
        /// <param name="hit">The hit about to be applied.</param>
        public static void Apply(HitData hit)
        {
            if (hit == null)
            {
                return;
            }

            Player player = hit.GetAttacker() as Player;
            if (player == null)
            {
                return;
            }

            if (hit.m_damage.m_chop > 0f)
            {
                int rank = Progress.SecondaryRank(player, "woodsman");
                if (rank > 0)
                {
                    hit.m_damage.m_chop *= 1f + (rank * 0.03f);
                    player.AddStamina(rank * 0.4f);
                }
            }

            if (hit.m_damage.m_pickaxe > 0f)
            {
                int rank = Progress.SecondaryRank(player, "prospector");
                if (rank > 0)
                {
                    hit.m_damage.m_pickaxe *= 1f + (rank * 0.03f);
                    player.AddStamina(rank * 0.4f);
                }
            }
        }
    }

    [HarmonyPatch(typeof(Destructible), nameof(Destructible.Damage))]
    public static class GatherPatch
    {
        public static void Prefix(HitData hit)
        {
            GatherBonus.Apply(hit);
        }
    }

    /// <summary>Woodsman bonus on standing trees.</summary>
    [HarmonyPatch(typeof(TreeBase), nameof(TreeBase.Damage))]
    public static class TreeBaseGatherPatch
    {
        /// <summary>Applies the chop bonus before the tree receives the hit.</summary>
        /// <param name="hit">The hit about to be applied.</param>
        public static void Prefix(HitData hit)
        {
            GatherBonus.Apply(hit);
        }
    }

    /// <summary>Woodsman bonus on logs and stumps.</summary>
    [HarmonyPatch(typeof(TreeLog), nameof(TreeLog.Damage))]
    public static class TreeLogGatherPatch
    {
        /// <summary>Applies the chop bonus before the log receives the hit.</summary>
        /// <param name="hit">The hit about to be applied.</param>
        public static void Prefix(HitData hit)
        {
            GatherBonus.Apply(hit);
        }
    }

    /// <summary>Prospector bonus on mine rocks.</summary>
    [HarmonyPatch(typeof(MineRock), nameof(MineRock.Damage))]
    public static class MineRockGatherPatch
    {
        /// <summary>Applies the mining bonus before the rock receives the hit.</summary>
        /// <param name="hit">The hit about to be applied.</param>
        public static void Prefix(HitData hit)
        {
            GatherBonus.Apply(hit);
        }
    }

    /// <summary>Prospector bonus on large mine rocks.</summary>
    [HarmonyPatch(typeof(MineRock5), nameof(MineRock5.Damage))]
    public static class MineRock5GatherPatch
    {
        /// <summary>Applies the mining bonus before the rock receives the hit.</summary>
        /// <param name="hit">The hit about to be applied.</param>
        public static void Prefix(HitData hit)
        {
            GatherBonus.Apply(hit);
        }
    }

    [HarmonyPatch(typeof(Bed), nameof(Bed.Interact))]
    public static class RestPatch
    {
        public static void Postfix(Humanoid human, bool __result)
        {
            if (!__result)
            {
                return;
            }

            Rescue.ClearCheat(human as Player);
        }
    }

    /// <summary>
    /// Terror and Death Peace hide the caster from a creature that has already lost them.
    /// </summary>
    [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.CanSeeTarget), typeof(Character))]
    public static class LostSightPatch
    {
        /// <summary>
        /// Blocks sight of a player this creature has lost.
        /// </summary>
        /// <param name="__instance">The creature looking.</param>
        /// <param name="target">The character in front of it.</param>
        /// <param name="__result">False when the skill still hides the target.</param>
        /// <returns>False when the original sight check should be skipped.</returns>
        public static bool Prefix(BaseAI __instance, Character target, ref bool __result)
        {
            Character self = __instance != null ? __instance.GetComponent<Character>() : null;
            if (!SkillCast.Lost(self, target))
            {
                return true;
            }

            __result = false;
            return false;
        }
    }

    /// <summary>
    /// Same hide as <see cref="LostSightPatch"/>, for hearing.
    /// </summary>
    [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.CanHearTarget), typeof(Character))]
    public static class LostHearPatch
    {
        /// <summary>
        /// Blocks hearing a player this creature has lost.
        /// </summary>
        /// <param name="__instance">The creature listening.</param>
        /// <param name="target">The character it might hear.</param>
        /// <param name="__result">False when the skill still hides the target.</param>
        /// <returns>False when the original hearing check should be skipped.</returns>
        public static bool Prefix(BaseAI __instance, Character target, ref bool __result)
        {
            Character self = __instance != null ? __instance.GetComponent<Character>() : null;
            if (!SkillCast.Lost(self, target))
            {
                return true;
            }

            __result = false;
            return false;
        }
    }

    /// <summary>
    /// Drops a search result that is a player this creature has lost.
    /// </summary>
    [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.FindEnemy))]
    public static class LostFindPatch
    {
        /// <summary>
        /// Clears a found enemy when that enemy is still hidden from this creature.
        /// </summary>
        /// <param name="__instance">The creature searching.</param>
        /// <param name="__result">The enemy it found. Set to null when that enemy is hidden.</param>
        public static void Postfix(BaseAI __instance, ref Character __result)
        {
            Character self = __instance != null ? __instance.GetComponent<Character>() : null;
            if (SkillCast.Lost(self, __result))
            {
                __result = null;
            }
        }
    }

    /// <summary>
    /// Turrets search with the shared static sense check, which skips the creature sight and hearing checks.
    /// </summary>
    [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.FindClosestCreature))]
    public static class LostClosestPatch
    {
        /// <summary>
        /// Clears a found creature when it is a player who is feigning death or otherwise hidden.
        /// </summary>
        /// <param name="__result">The creature found. Set to null when that player is hidden.</param>
        public static void Postfix(ref Character __result)
        {
            if (SkillCast.Lost(null, __result))
            {
                __result = null;
            }
        }
    }

    /// <summary>
    /// Clears a target the creature picked up again after Terror or Death Peace.
    /// </summary>
    [HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI))]
    public static class LostMonsterPatch
    {
        /// <summary>
        /// Drops the player again when this creature should still have lost them.
        /// </summary>
        /// <param name="__instance">The creature that just thought.</param>
        public static void Postfix(MonsterAI __instance)
        {
            SkillCast.Calm(__instance);
            PetService.HuntForWarder(__instance);
        }
    }

    /// <summary>
    /// Boars and deer use this AI. They have no character target, only an alert.
    /// </summary>
    [HarmonyPatch(typeof(AnimalAI), nameof(AnimalAI.UpdateAI))]
    public static class LostAnimalPatch
    {
        /// <summary>
        /// Clears the alert when a nearby player is still hidden from this animal.
        /// </summary>
        /// <param name="__instance">The animal that just thought.</param>
        public static void Postfix(AnimalAI __instance)
        {
            SkillCast.Calm(__instance);
        }
    }

    /// <summary>
    /// Keeps Death Peace on the ground until the lie ends or a hit lands.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.UpdateEmote))]
    public static class FeignEmotePatch
    {
        /// <summary>
        /// Holds the rest pose still for the lie.
        /// </summary>
        /// <param name="__instance">The player updating an emote.</param>
        public static void Prefix(Player __instance)
        {
            if (__instance == null || !Statuses.Has(__instance, "vc_feign"))
            {
                return;
            }

            __instance.SetVelocity(Vector3.zero);
        }

        /// <summary>
        /// Starts the rest pose again when the lie is up and the emote is not playing.
        /// </summary>
        /// <param name="__instance">The player who just updated an emote.</param>
        public static void Postfix(Player __instance)
        {
            if (__instance == null || __instance.InEmote() || __instance.InAttack() || !Statuses.Has(__instance, "vc_feign"))
            {
                return;
            }

            __instance.StartEmote("rest", false);
        }
    }

    /// <summary>
    /// Crouch fallback when the rest pose cannot start.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.UpdateCrouch))]
    public static class FeignCrouchPatch
    {
        /// <summary>
        /// Holds crouch for the lie when the rest emote is not playing.
        /// </summary>
        /// <param name="__instance">The player updating crouch from the keys.</param>
        public static void Postfix(Player __instance)
        {
            if (__instance == null)
            {
                return;
            }

            if (Statuses.Has(__instance, "vc_stealth"))
            {
                ClassStatus hidden = Statuses.Find(__instance, "vc_stealth");
                if (hidden != null && hidden.SpeedMul > 1f)
                {
                    return;
                }

                GameRefs.SetCrouch(__instance, true);
                return;
            }

            if (Statuses.Has(__instance, "vc_feign") && !__instance.InEmote())
            {
                GameRefs.SetCrouch(__instance, true);
            }
        }
    }
}
