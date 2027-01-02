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
        private static readonly HashSet<string> loggedErrors = new HashSet<string>();

        internal static void LogOnce(string feature, Exception ex)
        {
            try
            {
                if (loggedErrors.Add(feature))
                {
                    Debug.LogError("Valheim Classes: " + feature + " failed; other features continue. " + ex);
                }
            }
            catch (Exception)
            {
                // Logging must not interrupt the remaining features.
            }
        }

        public static void Tick()
        {
            try
            {
                TickFeatures();
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.Tick", ex);
            }
        }

        private static void TickFeatures()
        {
            try
            {
                DownedCooldowns.Sync();
            }
            catch (Exception ex)
            {
                LogOnce("DownedCooldowns.Sync", ex);
            }
            try
            {
                DivineInterventionCooldown.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("DivineInterventionCooldown.Tick", ex);
            }
            try
            {
                SkillCast.TickLights();
            }
            catch (Exception ex)
            {
                LogOnce("SkillCast.TickLights", ex);
            }
            try
            {
                BleedDrips.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("BleedDrips.Tick", ex);
            }
            try
            {
                ThornsWrap.Register();
            }
            catch (Exception ex)
            {
                LogOnce("ThornsWrap.Register", ex);
            }
            try
            {
                ThornsWrap.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("ThornsWrap.Tick", ex);
            }
            try
            {
                PackStrength.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("PackStrength.Tick", ex);
            }
            try
            {
                SkillCast.TickCasts();
            }
            catch (Exception ex)
            {
                LogOnce("SkillCast.TickCasts", ex);
            }
            try
            {
                SpireWorld.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("SpireWorld.Tick", ex);
            }
            try
            {
                SpireMap.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("SpireMap.Tick", ex);
            }
            try
            {
                SpirePortal.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("SpirePortal.Tick", ex);
            }
            try
            {
                SpireCastVfx.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("SpireCastVfx.Tick", ex);
            }
            try
            {
                GroveCastVfx.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("GroveCastVfx.Tick", ex);
            }
            try
            {
                DruidCastVfx.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("DruidCastVfx.Tick", ex);
            }
            try
            {
                WizardCastVfx.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("WizardCastVfx.Tick", ex);
            }
            try
            {
                InscribeSounds.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("InscribeSounds.Tick", ex);
            }
            try
            {
                BardKit.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("BardKit.Tick", ex);
            }
            try
            {
                MagicianCastVfx.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("MagicianCastVfx.Tick", ex);
            }
            try
            {
                DruidFormSave.Tick();
                TreeForm.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("TreeForm.Tick", ex);
            }
            try
            {
                ArcaneShield.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("ArcaneShield.Tick", ex);
            }
            try
            {
                GroveZones.Register();
            }
            catch (Exception ex)
            {
                LogOnce("GroveZones.Register", ex);
            }
            try
            {
                VampiricTouch.Register();
            }
            catch (Exception ex)
            {
                LogOnce("VampiricTouch.Register", ex);
            }
            try
            {
                SacredFlame.Register();
            }
            catch (Exception ex)
            {
                LogOnce("SacredFlame.Register", ex);
            }
            try
            {
                LayOnHands.Register();
            }
            catch (Exception ex)
            {
                LogOnce("LayOnHands.Register", ex);
            }
            try
            {
                LesserRestoration.Register();
            }
            catch (Exception ex)
            {
                LogOnce("LesserRestoration.Register", ex);
            }
            try
            {
                CleaveSweep.Register();
            }
            catch (Exception ex)
            {
                LogOnce("CleaveSweep.Register", ex);
            }
            try
            {
                CleaveHitEffect.Register();
            }
            catch (Exception ex)
            {
                LogOnce("CleaveHitEffect.Register", ex);
            }
            try
            {
                DivinitySkill.RegisterNetwork();
            }
            catch (Exception ex)
            {
                LogOnce("DivinitySkill.RegisterNetwork", ex);
            }
            try
            {
                DivineSmiteStrike.Register();
            }
            catch (Exception ex)
            {
                LogOnce("DivineSmiteStrike.Register", ex);
            }
            try
            {
                DivineLightBeam.Register();
            }
            catch (Exception ex)
            {
                LogOnce("DivineLightBeam.Register", ex);
            }
            try
            {
                HolyPaladinEffects.Register();
            }
            catch (Exception ex)
            {
                LogOnce("HolyPaladinEffects.Register", ex);
            }
            try
            {
                HolyWeapon.Register();
            }
            catch (Exception ex)
            {
                LogOnce("HolyWeapon.Register", ex);
            }
            try
            {
                AuraProtectionStatus.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("AuraProtectionStatus.Tick", ex);
            }
            try
            {
                ShieldBashSwing.Register();
            }
            catch (Exception ex)
            {
                LogOnce("ShieldBashSwing.Register", ex);
            }
            try
            {
                ShieldingGongEffect.Register();
            }
            catch (Exception ex)
            {
                LogOnce("ShieldingGongEffect.Register", ex);
            }
            try
            {
                RetaliateEffect.Register();
            }
            catch (Exception ex)
            {
                LogOnce("RetaliateEffect.Register", ex);
            }
            try
            {
                WordOfSpiritField.Register();
            }
            catch (Exception ex)
            {
                LogOnce("WordOfSpiritField.Register", ex);
            }
            try
            {
                MesmerizeVisual.Register();
            }
            catch (Exception ex)
            {
                LogOnce("MesmerizeVisual.Register", ex);
            }
            try
            {
                EchoVisual.Register();
            }
            catch (Exception ex)
            {
                LogOnce("EchoVisual.Register", ex);
            }
            try
            {
                MirrorImageVanish.Register();
            }
            catch (Exception ex)
            {
                LogOnce("MirrorImageVanish.Register", ex);
            }
            try
            {
                HolyBarrierVisual.Register();
            }
            catch (Exception ex)
            {
                LogOnce("HolyBarrierVisual.Register", ex);
            }
            try
            {
                SenseUndead.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("SenseUndead.Tick", ex);
            }
            try
            {
                ClericSummons.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("ClericSummons.Tick", ex);
            }
            try
            {
                InterceptDash.Register();
            }
            catch (Exception ex)
            {
                LogOnce("InterceptDash.Register", ex);
            }
            try
            {
                DivineInterventionEffect.Register();
            }
            catch (Exception ex)
            {
                LogOnce("DivineInterventionEffect.Register", ex);
            }
            try
            {
                ShieldBashKnockback.Register();
            }
            catch (Exception ex)
            {
                LogOnce("ShieldBashKnockback.Register", ex);
            }
            try
            {
                MonkMendSound.Register();
            }
            catch (Exception ex)
            {
                LogOnce("MonkMendSound.Register", ex);
            }
            try
            {
                MonkFear.Register();
                TurnUndeadVfx.Register();
            }
            catch (Exception ex)
            {
                LogOnce("MonkFear.Register", ex);
            }
            try
            {
                MonkSpinSweep.Register();
            }
            catch (Exception ex)
            {
                LogOnce("MonkSpinSweep.Register", ex);
            }
            try
            {
                MonkFlyingKick.Register();
            }
            catch (Exception ex)
            {
                LogOnce("MonkFlyingKick.Register", ex);
            }
            try
            {
                RangerShots.Register();
            }
            catch (Exception ex)
            {
                LogOnce("RangerShots.Register", ex);
            }
            try
            {
                SacredBurn.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("SacredBurn.Tick", ex);
            }
            try
            {
                Cremation.Register();
            }
            catch (Exception ex)
            {
                LogOnce("Cremation.Register", ex);
            }
            try
            {
                GroveZones.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("GroveZones.Tick", ex);
            }
            try
            {
                WildSpells.Register();
            }
            catch (Exception ex)
            {
                LogOnce("WildSpells.Register", ex);
            }
            try
            {
                WildSpells.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("WildSpells.Tick", ex);
            }
            try
            {
                Anglerfish.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("Anglerfish.Tick", ex);
            }
            try
            {
                BloodTether.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("BloodTether.Tick", ex);
            }
            try
            {
                PainDistribution.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("PainDistribution.Tick", ex);
            }
            try
            {
                DrainingEssence.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("DrainingEssence.Tick", ex);
            }
            try
            {
                ElementalBeam.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("ElementalBeam.Tick", ex);
            }
            try
            {
                FieldZones.Register();
            }
            catch (Exception ex)
            {
                LogOnce("FieldZones.Register", ex);
            }
            try
            {
                FieldZones.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("FieldZones.Tick", ex);
            }
            try
            {
                AreaStorm.Register();
            }
            catch (Exception ex)
            {
                LogOnce("AreaStorm.Register", ex);
            }
            try
            {
                Curse.Register();
            }
            catch (Exception ex)
            {
                LogOnce("Curse.Register", ex);
            }
            try
            {
                CurseVisuals.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("CurseVisuals.Tick", ex);
            }
            try
            {
                InfectSkulls.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("InfectSkulls.Tick", ex);
            }
            try
            {
                AreaStorm.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("AreaStorm.Tick", ex);
            }
            try
            {
                CreatureHealthBars.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("CreatureHealthBars.Tick", ex);
            }
            try
            {
                CrashingLeap.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("CrashingLeap.Tick", ex);
            }
            try
            {
                SomerAssault.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("SomerAssault.Tick", ex);
            }
            try
            {
                SkillCast.TickForms();
            }
            catch (Exception ex)
            {
                LogOnce("SkillCast.TickForms", ex);
            }
            try
            {
                Statuses.Flush();
            }
            catch (Exception ex)
            {
                LogOnce("Statuses.Flush", ex);
            }
            try
            {
                BigBones.ShowCooldown(Player.m_localPlayer);
            }
            catch (Exception ex)
            {
                LogOnce("BigBones.ShowCooldown", ex);
            }
            try
            {
                if (ZNet.instance != null && ZNet.instance.IsServer())
                {
                    PassiveHooks.RearmAll();
                }
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.ZNet instance null ZNet instance IsServer", ex);
            }
            if (!xpRegistered && ZRoutedRpc.instance != null)
            {
                try
                {
                    ZRoutedRpc.instance.Register<int>("VC_XP", OnXp);
                }
                catch (Exception ex)
                {
                    LogOnce("WorldTicker.ZRoutedRpc instance Register int VC XP OnXp", ex);
                }
                try
                {
                    PetService.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("PetService.Register", ex);
                }
                try
                {
                    ElementalSkill.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("ElementalSkill.Register", ex);
                }
                try
                {
                    NatureSkill.Register(ZRoutedRpc.instance);
                }
                catch (Exception ex)
                {
                    LogOnce("NatureSkill.Register", ex);
                }
                try
                {
                    RecklessAttack.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("RecklessAttack.Register", ex);
                }
                try
                {
                    BloodSavage.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("BloodSavage.Register", ex);
                }
                try
                {
                    PackFusion.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("PackFusion.Register", ex);
                }
                try
                {
                    Menagerie.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("Menagerie.Register", ex);
                }
                try
                {
                    PackArrival.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("PackArrival.Register", ex);
                }
                try
                {
                    RangerKit.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("RangerKit.Register", ex);
                }
                try
                {
                    BeastArrival.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("BeastArrival.Register", ex);
                }
                try
                {
                    CrocCatch.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("CrocCatch.Register", ex);
                }
                try
                {
                    Infect.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("Infect.Register", ex);
                }
                try
                {
                    DownedBody.Register();
                }
                catch (Exception ex)
                {
                    LogOnce("DownedBody.Register", ex);
                }
                try
                {
                    xpRegistered = true;
                }
                catch (Exception ex)
                {
                    LogOnce("WorldTicker.xpRegistered", ex);
                }
            }

            try
            {
                Rescue.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("Rescue.Tick", ex);
            }
            try
            {
                RevivalAid.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("RevivalAid.Tick", ex);
            }

            try
            {
                ElementalSkill.Publish(Player.m_localPlayer);
            }
            catch (Exception ex)
            {
                LogOnce("ElementalSkill.Publish", ex);
            }
            try
            {
                NatureSkill.Publish(Player.m_localPlayer);
            }
            catch (Exception ex)
            {
                LogOnce("NatureSkill.Publish", ex);
            }
            try
            {
                MonkFists.Publish(Player.m_localPlayer);
            }
            catch (Exception ex)
            {
                LogOnce("MonkFists.Publish", ex);
            }
            try
            {
                NecroFormula.Publish(Player.m_localPlayer);
            }
            catch (Exception ex)
            {
                LogOnce("NecroFormula.Publish", ex);
            }
            try
            {
                BloodSavage.PublishHaste(Player.m_localPlayer);
            }
            catch (Exception ex)
            {
                LogOnce("BloodSavage.PublishHaste", ex);
            }
            try
            {
                BloodSavage.Tick(Player.m_localPlayer);
            }
            catch (Exception ex)
            {
                LogOnce("BloodSavage.Tick", ex);
            }
            try
            {
                if (ZNet.instance != null && ZNet.instance.IsServer())
                {
                    PackFusion.Frame();
                    Menagerie.Frame();
                }
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.ZNet instance null ZNet instance IsServer #2", ex);
            }
            try
            {
                wait += Time.deltaTime;
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.wait", ex);
            }
            try
            {
                if (wait < 1f)
                {
                    return;
                }
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.wait 1f", ex);
            }

            try
            {
                wait = 0f;
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.wait #2", ex);
            }
            try
            {
                ConvertUndead.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("ConvertUndead.Tick", ex);
            }
            try
            {
                Possession.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("Possession.Tick", ex);
            }
            try
            {
                BeastForm.Sweep();
            }
            catch (Exception ex)
            {
                LogOnce("BeastForm.Sweep", ex);
            }
            try
            {
                BigBones.Sweep();
            }
            catch (Exception ex)
            {
                LogOnce("BigBones.Sweep", ex);
            }
            try
            {
                BigBones.Publish(Player.m_localPlayer);
            }
            catch (Exception ex)
            {
                LogOnce("BigBones.Publish", ex);
            }
            bool server = false;
            try
            {
                server = ZNet.instance != null && ZNet.instance.IsServer();
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.ServerCheck", ex);
            }

            if (!server)
            {
                try
                {
                    if (ZNet.instance != null)
                    {
                        PetService.ApplyRemoteSizes();
                    }
                }
                catch (Exception ex)
                {
                    LogOnce("PetService.ApplyRemoteSizes", ex);
                }

                return;
            }

            try
            {
                if (Player.m_localPlayer != null)
                {
                    SaveSync.PushAll(Player.m_localPlayer);
                }
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.Player m localPlayer null", ex);
            }

            try
            {
                if (dummySweeps < 120)
                {
                    dummySweeps++;
                    RemoveDummyClones();
                }
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.dummySweeps 120", ex);
            }

            try
            {
                SkillCast.TickGolemTaunts();
            }
            catch (Exception ex)
            {
                LogOnce("SkillCast.TickGolemTaunts", ex);
            }
            try
            {
                SkillCast.TickPetOrders();
            }
            catch (Exception ex)
            {
                LogOnce("SkillCast.TickPetOrders", ex);
            }
            try
            {
                PetService.SweepLegacy();
            }
            catch (Exception ex)
            {
                LogOnce("PetService.SweepLegacy", ex);
            }
            try
            {
                PetService.DismissRetiredAsksvin();
            }
            catch (Exception ex)
            {
                LogOnce("PetService.DismissRetiredAsksvin", ex);
            }
            try
            {
                PackFusion.Tick();
            }
            catch (Exception ex)
            {
                LogOnce("PackFusion.Tick", ex);
            }
            try
            {
                Fieldwork.TickSmelters();
            }
            catch (Exception ex)
            {
                LogOnce("Fieldwork.TickSmelters", ex);
            }
            try
            {
                quietHeal++;
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.quietHeal", ex);
            }
            bool quiet = false;
            try
            {
                quiet = quietHeal >= 2;
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.QuietHealCheck", ex);
            }
            try
            {
                if (quiet)
                {
                    quietHeal = 0;
                }
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.quiet", ex);
            }

            int playerCount = 0;
            try
            {
                playerCount = GameRefs.Players.Count;
            }
            catch (Exception ex)
            {
                LogOnce("WorldTicker.Players", ex);
            }

            for (int i = 0; i < playerCount; i++)
            {
                try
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

                    if (!waiting && SentinelLastStand.Below(player) && SkillMath.Stat(player, "lowRegen") > 0f)
                    {
                        player.Heal(SentinelLastStand.Regen(player), false);
                    }

                    if (!waiting && player.GetHealth() / Mathf.Max(1f, player.GetMaxHealth()) < 0.3f)
                    {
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
                catch (Exception ex)
                {
                    LogOnce("WorldTicker.PlayerUpkeep", ex);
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
