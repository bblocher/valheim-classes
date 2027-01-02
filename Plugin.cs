using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Jotunn.Managers;
using Jotunn.Utils;
using UnityEngine;
using ValheimClasses.Gameplay;
using ValheimClasses.UI;

namespace ValheimClasses
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(Jotunn.Main.ModGuid)]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
    public class ValheimClassesPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.bbloc.valheimclasses";
        public const string Name = "Valheim Classes";
        public const string Version = "0.3.413";

        private ConfigEntry<KeyboardShortcut> openBook;
        private ConfigEntry<KeyboardShortcut> swapKey;
        private ConfigEntry<bool> auditLog;
        private ClassBook book;
        private SkillBar bar;
        private XpBar xpBar;
        private CastBar castBar;
        private ConcentrationBar concentrationBar;
        private DownedPrompt downedPrompt;
        private Harmony harmony;

        private void Awake()
        {
            BepInEx.Logging.ManualLogSource pluginLogger = (BepInEx.Logging.ManualLogSource)AccessTools.Property(typeof(BaseUnityPlugin), "Logger").GetValue(this, null);
            openBook = Config.Bind("Input", "OpenBook", new KeyboardShortcut(KeyCode.F8), "Open the class book.");
            swapKey = Config.Bind("Input", "SwapBar", new KeyboardShortcut(KeyCode.BackQuote), "Tilde swaps the item bar and the skill bar.");
            auditLog = Config.Bind("Debug", "AuditLog", true, "Write each skill's applied numbers to LogOutput.log. Filter on VC.");
            State.ClassAudio.Bind(Config);
            BardLayers.Bind(Config);
            SkillAudit.Enabled = auditLog.Value;
            SkillAudit.Bind(pluginLogger);
            book = new ClassBook(pluginLogger);
            bar = new SkillBar();
            xpBar = new XpBar();
            castBar = new CastBar();
            concentrationBar = new ConcentrationBar();
            downedPrompt = new DownedPrompt();
            harmony = new Harmony(Guid);
            // Apply the same classes as PatchAll, but keep going if one class fails.
            int failedPatches = 0;
            foreach (System.Type type in AccessTools.GetTypesFromAssembly(typeof(ValheimClassesPlugin).Assembly))
            {
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                }
                catch (System.Exception ex)
                {
                    failedPatches++;
                    pluginLogger.LogError("Failed to apply Harmony patch " + type.FullName + ": " + ex);
                }
            }
            if (failedPatches > 0)
            {
                pluginLogger.LogError(failedPatches + " Harmony patch class(es) failed to apply.");
            }
            PickPocketSkill.Register();
            NatureSkill.Register();
            SafeFallSkill.Register();
            TrackingSkill.Register();
            DivinitySkill.Register();
            InscribeSkill.Register();
            BindWoundsSkill.Register();
            InstrumentsSkill.Register();
            EnchantmentSkill.Register();
            RevivalAid.Register();
            IconCheck.WarnDuplicates(pluginLogger);
            pluginLogger.LogInfo(Name + " " + Version + " loaded.");
        }

        private void Update()
        {
            WorldTicker.Tick();
            if (GUIManager.IsHeadless())
            {
                return;
            }

            EffectVisuals.Tick();
            if (Player.m_localPlayer != null)
            {
                Sense.Tick(Player.m_localPlayer);
            }

            Gameplay.RangerShots.TickVolleyMarker();

            if (openBook.Value.IsDown() && !book.HasFocusedInput)
            {
                book.Toggle();
            }

            if (swapKey.Value.IsDown() && !book.IsOpen && SkillBar.AcceptingKeys())
            {
                bar.ToggleSwap();
            }

            bar.Tick(book.IsOpen);
            xpBar.Tick();
            castBar.Tick();
            concentrationBar.Tick();
            downedPrompt.Tick();
        }

        private void LateUpdate()
        {
            Gameplay.FeignBody.Tick();
            Gameplay.DownedBody.Tick();
            Gameplay.SphereShrink.Tick();
            Gameplay.ChannelPose.Tick();
            Gameplay.CrashingLeap.LateTick();
            Gameplay.SomerAssault.LateTick();
            Gameplay.ElementalBeam.DrawAll();
        }

        private void OnApplicationQuit()
        {
            Meditation.End();
            Gameplay.CycloneCamera.Restore();
            Gameplay.DownedBody.Leave();
        }

        private void OnDestroy()
        {
            Meditation.End();
            Gameplay.CycloneCamera.Restore();
            Gameplay.SphereShrink.Clear();
            Gameplay.DownedBody.Leave();
            Gameplay.DownedBody.Clear();
            Gameplay.SomerAssault.Clear();
            if (book != null)
            {
                book.Close();
            }

            if (harmony != null)
            {
                harmony.UnpatchSelf();
            }
        }
    }
}
