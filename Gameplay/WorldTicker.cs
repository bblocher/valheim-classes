using System;
using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Once-a-second upkeep for songs, pets, rescue, and the owner's saved data.
    /// </summary>
    public static class WorldTicker
    {
        private static float wait;
        private static bool xpRegistered;
        private static int dummySweeps;
        private static int quietHeal;

        public static void Tick()
        {
            DownedCooldowns.Sync();
            SkillCast.TickLights();
            BleedDrips.Tick();
            ThornsWrap.Register();
            ThornsWrap.Tick();
            PackStrength.Tick();
            SkillCast.TickCasts();
            SpireWorld.Tick();
            SpireMap.Tick();
            SpirePortal.Tick();
            SpireCastVfx.Tick();
            GroveCastVfx.Tick();
            DruidCastVfx.Tick();
            WizardCastVfx.Tick();
            InscribeSounds.Tick();
            BardKit.Tick();
            MagicianCastVfx.Tick();
            TreeForm.Tick();
            ArcaneShield.Tick();
            GroveZones.Register();
            VampiricTouch.Register();
            SacredFlame.Register();
            LayOnHands.Register();
            LesserRestoration.Register();
            CleaveSweep.Register();
            CleaveHitEffect.Register();
            DivinitySkill.RegisterNetwork();
            DivineSmiteStrike.Register();
            DivineLightBeam.Register();
            HolyPaladinEffects.Register();
            HolyWeapon.Register();
            AuraProtectionStatus.Tick();
            ShieldBashSwing.Register();
            ShieldingGongEffect.Register();
            RetaliateEffect.Register();
            WordOfSpiritField.Register();
            HolyBarrierVisual.Register();
            SenseUndead.Tick();
            ClericSummons.Tick();
            InterceptDash.Register();
            DivineInterventionEffect.Register();
            ShieldBashKnockback.Register();
            MonkMendSound.Register();
            MonkFear.Register();
            MonkSpinSweep.Register();
            MonkFlyingKick.Register();
            RangerShots.Register();
            SacredBurn.Tick();
            Cremation.Register();
            GroveZones.Tick();
            WildSpells.Register();
            WildSpells.Tick();
            Anglerfish.Tick();
            BloodTether.Tick();
            PainDistribution.Tick();
            DrainingEssence.Tick();
            ElementalBeam.Tick();
            FieldZones.Register();
            FieldZones.Tick();
            AreaStorm.Register();
            Curse.Register();
            CurseVisuals.Tick();
            InfectSkulls.Tick();
            AreaStorm.Tick();
            CreatureHealthBars.Tick();
            CrashingLeap.Tick();
            SomerAssault.Tick();
            SkillCast.TickForms();
            Statuses.Flush();
            BigBones.ShowCooldown(Player.m_localPlayer);
            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                PassiveHooks.RearmAll();
            }
            if (!xpRegistered && ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.Register<int>("VC_XP", OnXp);
                PetService.Register();
                ElementalSkill.Register();
                NatureSkill.Register(ZRoutedRpc.instance);
                RecklessAttack.Register();
                BloodSavage.Register();
                PackFusion.Register();
                Menagerie.Register();
                PackArrival.Register();
                RangerKit.Register();
                BeastArrival.Register();
                CrocCatch.Register();
                Infect.Register();
                DownedBody.Register();
                xpRegistered = true;
            }

            Rescue.Tick();
            RevivalAid.Tick();

            ElementalSkill.Publish(Player.m_localPlayer);
            NatureSkill.Publish(Player.m_localPlayer);
            MonkFists.Publish(Player.m_localPlayer);
            NecroFormula.Publish(Player.m_localPlayer);
            BloodSavage.PublishHaste(Player.m_localPlayer);
            BloodSavage.Tick(Player.m_localPlayer);
            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                PackFusion.Frame();
                Menagerie.Frame();
            }
            wait += Time.deltaTime;
            if (wait < 1f)
            {
                return;
            }

            wait = 0f;
            ConvertUndead.Tick();
            Possession.Tick();
            BeastForm.Sweep();
            BigBones.Sweep();
            BigBones.Publish(Player.m_localPlayer);
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                if (ZNet.instance != null)
                {
                    PetService.ApplyRemoteSizes();
                }

                return;
            }

            if (Player.m_localPlayer != null)
            {
                SaveSync.PushAll(Player.m_localPlayer);
            }

            if (dummySweeps < 120)
            {
                dummySweeps++;
                RemoveDummyClones();
            }

            SkillCast.TickGolemTaunts();
            SkillCast.TickPetOrders();
            PetService.SweepLegacy();
            PetService.DismissRetiredAsksvin();
            PackFusion.Tick();
            Fieldwork.TickSmelters();
            quietHeal++;
            bool quiet = quietHeal >= 2;
            if (quiet)
            {
                quietHeal = 0;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player == null || player.IsDead())
                {
                    continue;
                }

                bool waiting = DownedBody.BlocksRecovery(player);
                if (quiet && !waiting)
                {
                    player.Heal(1f, false);
                }

                PetService.Leash(player);
                if (SkillMath.Aura(player, "hasteAura") > 0f)
                {
                    Statuses.FromSkill(player, "vc_haste", "haste", 3f, SkillMath.Aura(player, "hasteAura"), HasteSkill(player), false);
                }

                if (!waiting && (SkillMath.Stat(player, "regen") > 0f || SkillMath.Aura(player, "regenAura") > 0f))
                {
                    player.Heal(SkillMath.Stat(player, "regen") + SkillMath.Aura(player, "regenAura"), false);
                }

                if (!waiting && player.GetHealth() / Mathf.Max(1f, player.GetMaxHealth()) < 0.3f)
                {
                    float low = SkillMath.Stat(player, "lowRegen");
                    if (low > 0f)
                    {
                        player.Heal(low, false);
                    }

                    if (SkillMath.Stat(player, "petSave") > 0f && PassiveHooks.TauntDue(player))
                    {
                        Character pet = PetService.Pet(player, 0);
                        if (pet != null)
                        {
                            SkillCast.Taunt(player, 10f, pet);
                            PassiveHooks.MarkTaunt(player);
                        }
                    }
                }

                if (player != Player.m_localPlayer && player.IsBlocking())
                {
                    float back = SkillMath.Stat(player, "blockStam");
                    if (back > 0f)
                    {
                        player.AddStamina(back);
                    }
                }
            }
        }

        private static void RemoveDummyClones()
        {
            if (ZNetScene.instance == null)
            {
                return;
            }

            Player[] found = UnityEngine.Object.FindObjectsOfType<Player>();
            for (int i = 0; i < found.Length; i++)
            {
                Player player = found[i];
                if (player == null || player == Player.m_localPlayer)
                {
                    continue;
                }

                string name = player.GetPlayerName();
                string hover = player.GetHoverName();
                bool dummy = string.Equals(name, "Dummy", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(hover, "Dummy", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(player.m_name, "Dummy", StringComparison.OrdinalIgnoreCase);
                if (!dummy)
                {
                    continue;
                }

                ZNetScene.instance.Destroy(player.gameObject);
            }
        }

        private static SkillDef HasteSkill(Player player)
        {
            SkillDef best = null;
            float bestValue = 0f;
            ConsiderHaste(player, ref best, ref bestValue);
            if (GameRefs.Players == null)
            {
                return best;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (other == null || other == player || GameRefs.IsDummy(other))
                {
                    continue;
                }

                if (Vector3.Distance(other.transform.position, player.transform.position) > 20f)
                {
                    continue;
                }

                ConsiderHaste(other, ref best, ref bestValue);
            }

            return best;
        }

        private static void ConsiderHaste(Player who, ref SkillDef best, ref float bestValue)
        {
            float value = SkillMath.Stat(who, "hasteAura");
            if (value <= bestValue)
            {
                return;
            }

            SkillDef skill = SkillMath.Best(who, "haste");
            if (skill == null || skill.Op != "stats")
            {
                return;
            }

            best = skill;
            bestValue = value;
        }

        private static void OnXp(long sender, int amount)
        {
            if (Player.m_localPlayer != null)
            {
                Progress.AddKillXp(Player.m_localPlayer, amount);
            }
        }

    }
}
