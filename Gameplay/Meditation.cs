using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The local player sits while the world fades to a dark blur. Health, eitr, and the spell book stay on screen,
    /// all sound is muted, and eitr comes back faster the longer the sit lasts. Any class with a meditate skill can use it.
    /// </summary>
    public static class Meditation
    {
        // Eitr per second starts at 1% of the pool, grows 15% every second, and tops out at 12% of the pool.
        // From empty that alone fills the pool in about 20 seconds; the game's own regen runs beside it.
        private const float StartShare = 0.01f;
        private const float StartFloor = 0.5f;
        private const float GrowthPerSecond = 1.15f;
        private const float MaxMultiplier = 12f;

        // Short hops from a hit or a rocking deck are forgiven.
        private const float AirGrace = 0.6f;

        private static Player sitter;
        private static MeditationScreen screen;
        private static float heldVolume = 1f;
        private static float elapsed;
        private static float airborne;
        private static float lastHealth;
        private static float lastMaxHealth;

        /// <summary>
        /// True while the local player is meditating.
        /// </summary>
        public static bool Active
        {
            get { return screen != null; }
        }

        /// <summary>
        /// Starts meditation, or ends it when it is already running.
        /// </summary>
        /// <param name="player">The player who pressed Meditate.</param>
        /// <param name="skill">The meditate row that was pressed.</param>
        public static void Toggle(Player player, SkillDef skill)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }

            if (Active)
            {
                End();
                return;
            }

            string refusal = Refusal(player);
            if (refusal != null)
            {
                Refuse(player, skill, refusal);
                return;
            }

            if (!(Sitting(player) && player.IsSitting()) && !player.StartEmote("sit", false))
            {
                Refuse(player, skill, "You cannot sit down right now.");
                return;
            }

            sitter = player;
            elapsed = 0f;
            airborne = 0f;
            BreakConcentration(player);
            EffectVisuals.Flash(player.transform.position + Vector3.up, "blue", 3f);
            lastHealth = player.GetHealth();
            lastMaxHealth = player.GetMaxHealth();
            screen = MeditationScreen.Open(player);
            heldVolume = AudioListener.volume;
            AudioListener.volume = 0f;
            OpenBook();
        }

        // The same break as a full concentration meter without its Sacrificial Rites exception: every spell ends.
        private static void BreakConcentration(Player player)
        {
            try
            {
                Concentration.EndAll(player);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not end every concentration spell for meditation: " + ex.Message);
            }
        }

        private static void OpenBook()
        {
            try
            {
                if (ClassBook.Instance != null)
                {
                    ClassBook.Instance.OpenForMeditation();
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not open the spell book for meditation: " + ex.Message);
            }
        }

        private static void CloseBook()
        {
            try
            {
                if (ClassBook.Instance != null)
                {
                    ClassBook.Instance.Close();
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not close the spell book after meditation: " + ex.Message);
            }
        }

        /// <summary>
        /// Ends meditation: stands the player up and brings back the screen and sound. Safe to call at any time.
        /// </summary>
        public static void End()
        {
            Finish(true);
        }

        private static void Finish(bool close)
        {
            if (ReferenceEquals(screen, null))
            {
                return;
            }

            MeditationScreen closing = screen;
            Player player = sitter;
            screen = null;
            sitter = null;
            AudioListener.volume = heldVolume;
            if (close && closing != null)
            {
                closing.Close();
            }

            CloseBook();

            try
            {
                if (player != null && !player.IsDead() && Sitting(player))
                {
                    GameRefs.StopEmote(player);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not stand the player up after meditation: " + ex.Message);
            }
        }

        /// <summary>
        /// Ends meditation if the given screen is the one now showing. A screen torn down by Unity calls this.
        /// </summary>
        /// <param name="closing">The screen being disabled or destroyed.</param>
        public static void Lost(MeditationScreen closing)
        {
            if (ReferenceEquals(screen, closing))
            {
                // Unity is already tearing it down, so it is not closed a second time here.
                Finish(false);
            }
        }

        /// <summary>
        /// Checks the exit rules and adds this frame's eitr. The meditation screen calls this every frame.
        /// </summary>
        /// <param name="dt">Seconds since the last frame.</param>
        public static void Tick(float dt)
        {
            Player player = sitter;
            if (player == null || player != Player.m_localPlayer || Broken(player, dt))
            {
                End();
                return;
            }

            MeditationDamage.CheckHealth(player, ref lastHealth, ref lastMaxHealth);
            if (!Active)
            {
                return;
            }

            float max = player.GetMaxEitr();
            if (max <= 0f || dt <= 0f)
            {
                return;
            }

            float step = Mathf.Min(dt, 0.1f);
            elapsed = Mathf.Min(elapsed + step, 600f);
            float multiplier = Mathf.Min(MaxMultiplier, Mathf.Pow(GrowthPerSecond, Mathf.Min(elapsed, 60f)));
            float rate = Mathf.Max(StartFloor, max * StartShare) * multiplier;
            player.AddEitr(rate * step);
        }

        /// <summary>
        /// Keeps the game silent while meditating, in case something else set the volume this frame.
        /// </summary>
        public static void HoldSilence()
        {
            if (Active && AudioListener.volume != 0f)
            {
                AudioListener.volume = 0f;
            }
        }

        private static void Refuse(Player player, SkillDef skill, string why)
        {
            SkillAudit.Fail(player, skill, why);
            EffectVisuals.Say(player, why);
        }

        private static string Refusal(Player player)
        {
            if (player.IsDead() || player.IsTeleporting() || player.InCutscene() || player.InBed())
            {
                return "You cannot meditate right now.";
            }

            if (player.IsSwimming())
            {
                return "You cannot meditate while swimming.";
            }

            if (player.IsAttached() || player.IsAttachedToShip() || player.IsRiding())
            {
                return "Get up from your seat before you meditate.";
            }

            if (!player.IsOnGround())
            {
                return "You must be on solid ground to meditate.";
            }

            if (player.GetMoveDir().sqrMagnitude > 0.01f)
            {
                return "Stand still.";
            }

            string name;
            float fraction;
            float left;
            if (SkillCast.Casting(player, out name, out fraction, out left) || Rescue.Channel(player, out name, out fraction, out left) || RevivalAid.Channel(player, out name, out fraction, out left))
            {
                return "Finish your cast first.";
            }

            if (WindowOpen())
            {
                return "Close your menus first.";
            }

            return null;
        }

        private static bool Broken(Player player, float dt)
        {
            airborne = player.IsOnGround() ? 0f : airborne + dt;
            if (player.IsDead() || player.IsSwimming() || airborne > AirGrace)
            {
                return true;
            }

            if (player.IsTeleporting() || player.InCutscene() || player.InBed() || player.IsAttached() || player.IsRiding())
            {
                return true;
            }

            if (player.InAttack() || player.InDodge() || !Sitting(player))
            {
                return true;
            }

            if (Game.instance == null || Game.instance.IsShuttingDown())
            {
                return true;
            }

            // With the book open, its own patch takes Escape, so the game menu does not open on the same press.
            bool reading = ClassBook.Instance != null && ClassBook.Instance.IsOpen;
            if ((!reading && Input.GetKeyDown(KeyCode.Escape)) || ZInput.GetButtonDown("JoyMenu") || ZInput.GetButtonDown("Use"))
            {
                return true;
            }

            // The open book holds back the game's input, so SetControls never sees a movement key. Read them here.
            if (reading && (ZInput.GetButton("Forward") || ZInput.GetButton("Backward") || ZInput.GetButton("Left")
                || ZInput.GetButton("Right") || ZInput.GetButton("Jump") || ZInput.GetButton("Crouch") || ZInput.GetButton("Sit")))
            {
                return true;
            }

            return WindowOpen();
        }

        // Chat counts only while the player is typing. A message from someone else pops the window up but changes nothing.
        private static bool WindowOpen()
        {
            return Console.IsVisible()
                || InventoryGui.IsVisible()
                || Menu.IsVisible()
                || (TextInput.IsVisible() && !(ClassBook.Instance != null && ClassBook.Instance.IsOpen))
                || (Chat.instance != null && Chat.instance.HasFocus())
                || Minimap.IsOpen()
                || StoreGui.IsVisible()
                || (TextViewer.instance != null && TextViewer.instance.IsVisible());
        }

        // The sit key, a movement key, or another emote all change the emote stored on the player.
        private static bool Sitting(Player player)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            return view != null && view.IsValid() && view.GetZDO().GetString(ZDOVars.s_emote) == "sit";
        }
    }

    /// <summary>
    /// Any movement, jump, crouch, attack, block, or dodge input ends meditation.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
    public static class MeditationControlsPatch
    {
        /// <summary>
        /// Ends meditation before the game acts on the input.
        /// </summary>
        /// <param name="__instance">The player receiving input.</param>
        /// <param name="movedir">Movement input.</param>
        /// <param name="attack">Attack pressed.</param>
        /// <param name="attackHold">Attack held.</param>
        /// <param name="secondaryAttack">Secondary attack pressed.</param>
        /// <param name="secondaryAttackHold">Secondary attack held.</param>
        /// <param name="block">Block pressed.</param>
        /// <param name="blockHold">Block held.</param>
        /// <param name="jump">Jump pressed.</param>
        /// <param name="crouch">Crouch pressed.</param>
        /// <param name="autoRun">Auto run pressed.</param>
        /// <param name="dodge">Dodge pressed.</param>
        public static void Prefix(Player __instance, Vector3 movedir, bool attack, bool attackHold, bool secondaryAttack, bool secondaryAttackHold, bool block, bool blockHold, bool jump, bool crouch, bool autoRun, bool dodge)
        {
            if (!Meditation.Active || __instance != Player.m_localPlayer)
            {
                return;
            }

            if (movedir.sqrMagnitude > 0.01f || attack || attackHold || secondaryAttack || secondaryAttackHold
                || block || blockHold || jump || crouch || autoRun || dodge)
            {
                Meditation.End();
            }
        }
    }

    /// <summary>
    /// Dying brings the screen and sound back at once.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.OnDeath))]
    public static class MeditationDeathPatch
    {
        /// <summary>
        /// Ends meditation when the local player dies.
        /// </summary>
        /// <param name="__instance">The player who died.</param>
        public static void Prefix(Player __instance)
        {
            if (__instance == Player.m_localPlayer)
            {
                Meditation.End();
            }
        }
    }
}
