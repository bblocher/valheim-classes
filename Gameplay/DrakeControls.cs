using System;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Drake Form's climb and dive keys, its wing flaps, and the silencing of footsteps.
    /// </summary>
    public static class DrakeControls
    {
        private static Func<Player, bool> takeInput;
        private static AudioClip flap;
        private static bool searched;

        /// <summary>
        /// True when this player is wearing Drake Form.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True in Drake Form.</returns>
        public static bool IsDrake(Player player)
        {
            ClassStatus shape = player == null ? null : Statuses.Find(player, "vc_shape");
            return shape != null && shape.DotElement == "drake";
        }

        /// <summary>
        /// Plus one while Jump is held, minus one while Ctrl is held, and zero otherwise or while a menu has the keys.
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <returns>The climb direction.</returns>
        public static float Climb(Player player)
        {
            if (takeInput == null)
            {
                takeInput = AccessTools.MethodDelegate<Func<Player, bool>>(AccessTools.Method(typeof(Player), "TakeInput"));
            }

            if (player == null || !takeInput(player))
            {
                return 0f;
            }

            float climb = 0f;
            if (ZInput.GetButton("Jump") || ZInput.GetButton("JoyJump"))
            {
                climb += 1f;
            }

            if (ZInput.GetButton("Crouch") || ZInput.GetButton("JoyCrouch") || ZInput.GetKey(KeyCode.LeftControl) || ZInput.GetKey(KeyCode.RightControl))
            {
                climb -= 1f;
            }

            return climb;
        }

        /// <summary>
        /// The wing flap sound. A flap clip the game has loaded is used, and a soft whoosh is made when there is none.
        /// </summary>
        /// <returns>The clip.</returns>
        public static AudioClip Flap()
        {
            if (flap != null)
            {
                return flap;
            }

            if (!searched)
            {
                searched = true;
                AudioClip[] clips = Resources.FindObjectsOfTypeAll<AudioClip>();
                int best = 0;
                for (int i = 0; i < clips.Length; i++)
                {
                    string name = clips[i] == null ? string.Empty : clips[i].name.ToLowerInvariant();
                    if (!name.Contains("flap") || name.Contains("sail") || name.Contains("flag") || name.Contains("cloth") || clips[i].length > 1.5f)
                    {
                        continue;
                    }

                    int score = name.Contains("hatch") || name.Contains("dragon") || name.Contains("drake") ? 3 : name.Contains("wing") ? 2 : 1;
                    if (score > best)
                    {
                        best = score;
                        flap = clips[i];
                    }
                }
            }

            if (flap == null)
            {
                flap = Whoosh();
            }

            return flap;
        }

        private static AudioClip Whoosh()
        {
            const int rate = 22050;
            int length = (int)(rate * 0.32f);
            float[] data = new float[length];
            System.Random random = new System.Random(7);
            float low = 0f;
            for (int i = 0; i < length; i++)
            {
                float part = i / (float)length;
                float envelope = Mathf.Sin(Mathf.PI * Mathf.Pow(part, 0.6f));
                low += (((float)random.NextDouble() * 2f) - 1f - low) * 0.09f;
                data[i] = low * envelope * envelope * 2.4f;
            }

            int read = 0;
            return AudioClip.Create("vc-wingflap", length, 1, rate, false, delegate (float[] buffer)
            {
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = data[read % length];
                    read++;
                }
            });
        }

        [HarmonyPatch(typeof(FootStep), "OnFoot", new Type[] { typeof(Transform) })]
        private static class StepPatch
        {
            /// <summary>
            /// A drake makes no footstep sounds.
            /// </summary>
            /// <param name="__instance">The feet about to make a sound.</param>
            /// <returns>False in Drake Form.</returns>
            private static bool Prefix(FootStep __instance)
            {
                return !IsDrake(__instance.GetComponent<Player>());
            }
        }

        [HarmonyPatch(typeof(FootStep), "OnLand")]
        private static class LandPatch
        {
            /// <summary>
            /// A drake makes no landing thud.
            /// </summary>
            /// <param name="__instance">The feet about to make a sound.</param>
            /// <returns>False in Drake Form.</returns>
            private static bool Prefix(FootStep __instance)
            {
                return !IsDrake(__instance.GetComponent<Player>());
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        private static class ControlsPatch
        {
            /// <summary>
            /// Keeps Jump and Crouch from hopping or crouching while they steer the drake.
            /// </summary>
            /// <param name="__instance">The player receiving input.</param>
            /// <param name="jump">The jump press.</param>
            /// <param name="crouch">The crouch press.</param>
            private static void Prefix(Player __instance, ref bool jump, ref bool crouch)
            {
                if (IsDrake(__instance))
                {
                    jump = false;
                    crouch = false;
                }
            }
        }
    }
}
