using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimClasses.UI
{
    /// <summary>
    /// Keeps longer on-screen messages up longer. Valheim shows a Center or TopLeft message by fading it in at once and
    /// then fading it out over 4 seconds, however long the text is. Short messages keep that timing. A longer message is
    /// held fully visible, and then fades out over the usual 4 seconds, so the whole time on screen grows with the
    /// length of the text, up to a cap. A new message always replaces the one showing and gets its own time.
    /// Only public game members are used: the message texts, the top-left icon, and the canvas alpha.
    /// </summary>
    internal static class MessageDuration
    {
        /// <summary>Seconds Valheim takes to fade a message out.</summary>
        internal const float VanillaFade = 4f;

        /// <summary>Messages up to this many characters keep the vanilla timing.</summary>
        internal const int ShortLength = 38;

        /// <summary>Extra seconds on screen for each character past <see cref="ShortLength"/>.</summary>
        internal const float PerCharacter = 0.07f;

        /// <summary>Longest time any message stays on screen, fade included.</summary>
        internal const float MaxSeconds = 11f;

        private static readonly Slot Center = new Slot();
        private static readonly Slot TopLeft = new Slot();

        private sealed class Slot
        {
            public string Text;
            public float LastAlpha;
            public bool Extended;
            public float HoldUntil;
            public bool IconHeld;
        }

        /// <summary>
        /// Seconds a message stays on screen before it has fully faded: 4 seconds up to 38 characters, then 0.07 seconds
        /// more per extra character, capped at 11 seconds.
        /// </summary>
        /// <param name="text">The message as shown.</param>
        /// <returns>The total seconds on screen.</returns>
        internal static float SecondsFor(string text)
        {
            int length = VisibleLength(text);
            if (length <= ShortLength)
            {
                return VanillaFade;
            }

            return Mathf.Min(MaxSeconds, VanillaFade + ((length - ShortLength) * PerCharacter));
        }

        private static int VisibleLength(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            int count = 0;
            bool inTag = false;
            foreach (char c in text)
            {
                if (c == '<')
                {
                    inTag = true;
                }
                else if (c == '>' && inTag)
                {
                    inTag = false;
                }
                else if (!inTag)
                {
                    count++;
                }
            }

            return count;
        }

        private static float Alpha(Graphic graphic)
        {
            return graphic != null && graphic.canvasRenderer != null ? graphic.canvasRenderer.GetAlpha() : 0f;
        }

        /// <summary>Starts timing a newly shown message from this moment.</summary>
        private static void Begin(Slot slot, TMP_Text text)
        {
            string shown = text != null ? text.text : null;
            slot.Text = shown;
            slot.IconHeld = false;
            float seconds = SecondsFor(shown);
            slot.Extended = seconds > VanillaFade + 0.01f;
            slot.HoldUntil = Time.unscaledTime + (seconds - VanillaFade);
        }

        /// <summary>Notes a Center message, which Valheim shows at once.</summary>
        /// <param name="hud">The message HUD.</param>
        internal static void CenterShown(MessageHud hud)
        {
            if (hud == null || hud.m_messageCenterText == null)
            {
                return;
            }

            if (Hud.IsUserHidden())
            {
                Center.Extended = false;
                return;
            }

            Begin(Center, hud.m_messageCenterText);
            Center.LastAlpha = Alpha(hud.m_messageCenterText);
        }

        /// <summary>
        /// Watches the TopLeft message, which Valheim may queue before showing it, and holds extended messages visible.
        /// </summary>
        /// <param name="hud">The message HUD.</param>
        internal static void Tick(MessageHud hud)
        {
            if (hud == null)
            {
                return;
            }

            if (Hud.IsUserHidden())
            {
                Center.Extended = false;
                TopLeft.Extended = false;
                return;
            }

            TMP_Text top = hud.m_messageText;
            if (top != null)
            {
                float alpha = Alpha(top);
                string shown = top.text;
                bool changed = shown != TopLeft.Text;
                bool restarted = alpha > TopLeft.LastAlpha + 0.01f && alpha > 0.5f;
                if (changed || restarted)
                {
                    Begin(TopLeft, top);
                }

                TopLeft.LastAlpha = alpha;
                Hold(TopLeft, top, hud.m_messageIcon);
                TopLeft.LastAlpha = Alpha(top);
            }

            TMP_Text center = hud.m_messageCenterText;
            if (center != null)
            {
                if (center.text != Center.Text)
                {
                    // Something else replaced the center text; time it afresh.
                    Begin(Center, center);
                }

                Hold(Center, center, null);
                Center.LastAlpha = Alpha(center);
            }
        }

        private static void Hold(Slot slot, TMP_Text text, Image icon)
        {
            if (!slot.Extended || text == null)
            {
                return;
            }

            if (Time.unscaledTime < slot.HoldUntil)
            {
                if (text.canvasRenderer != null)
                {
                    text.canvasRenderer.SetAlpha(1f);
                }

                if (icon != null && icon.canvasRenderer != null)
                {
                    if (icon.canvasRenderer.GetAlpha() > 0.5f)
                    {
                        slot.IconHeld = true;
                    }

                    if (slot.IconHeld)
                    {
                        icon.canvasRenderer.SetAlpha(1f);
                    }
                }

                return;
            }

            // The hold is over: fade out over the usual 4 seconds, as Valheim does from the start.
            slot.Extended = false;
            text.CrossFadeAlpha(0f, VanillaFade, true);
            if (icon != null && slot.IconHeld)
            {
                icon.CrossFadeAlpha(0f, VanillaFade, true);
            }

            slot.IconHeld = false;
        }
    }

    /// <summary>Times each Center message from the moment it is shown.</summary>
    [HarmonyPatch(typeof(MessageHud), nameof(MessageHud.ShowMessage))]
    public static class MessageHudShowPatch
    {
        /// <summary>Starts the length-based timing for a Center message.</summary>
        /// <param name="__instance">The message HUD.</param>
        /// <param name="type">Where the message is shown.</param>
        public static void Postfix(MessageHud __instance, MessageHud.MessageType type)
        {
            if (type == MessageHud.MessageType.Center)
            {
                MessageDuration.CenterShown(__instance);
            }
        }
    }

    /// <summary>Holds longer messages on screen after Valheim updates the message HUD.</summary>
    [HarmonyPatch(typeof(MessageHud), "Update")]
    public static class MessageHudUpdatePatch
    {
        /// <summary>Watches TopLeft messages and keeps extended messages visible during their hold.</summary>
        /// <param name="__instance">The message HUD.</param>
        public static void Postfix(MessageHud __instance)
        {
            MessageDuration.Tick(__instance);
        }
    }
}
