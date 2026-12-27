using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Procedural organic, elemental casting wind-up loops for all 10 Magician Active cast-bar spells,
    /// plus the resonant temple-bell and wind-vortex release sound for Orb of Mastery.
    /// Synthesized from filtered pink/brown noise, Chamberlin state-variable resonant bands, and physical grains.
    /// </summary>
    internal static class MagicianCastSounds
    {
        private const int Rate = 22050;
        private static readonly Dictionary<int, AudioClip> castLoops = new Dictionary<int, AudioClip>();
        private static AudioClip orbRelease;

        /// <summary>
        /// 2-pole Chamberlin state-variable filter for organic noise sculpting.
        /// </summary>
        private struct Svf
        {
            private float low;
            private float band;

            internal void Step(float input, float cutoffHz, float q, out float lp, out float bp, out float hp)
            {
                float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Clamp(cutoffHz, 24f, Rate * 0.42f) / Rate);
                float damp = 1f / Mathf.Max(0.5f, q);
                low += f * band;
                hp = input - low - (damp * band);
                band += f * hp;
                lp = low;
                bp = band;
            }
        }

        /// <summary>
        /// 3-pole pink noise generator for natural acoustic spectrum.
        /// </summary>
        private struct PinkNoise
        {
            private float b0;
            private float b1;
            private float b2;

            internal float Next(System.Random rng)
            {
                float white = ((float)rng.NextDouble() * 2f) - 1f;
                b0 = (0.997f * b0) + (white * 0.029f);
                b1 = (0.985f * b1) + (white * 0.032f);
                b2 = (0.950f * b2) + (white * 0.048f);
                return (b0 + b1 + b2 + (white * 0.184f)) * 1.45f;
            }
        }

        /// <summary>
        /// Seamless looping organic cast wind-up sound for a Magician cast kind.
        /// </summary>
        /// <param name="kind">Magician cast kind id (1..14).</param>
        /// <returns>The looping audio clip.</returns>
        internal static AudioClip CastLoop(int kind)
        {
            AudioClip clip;
            if (castLoops.TryGetValue(kind, out clip) && clip != null)
            {
                return clip;
            }

            clip = BuildLoop(kind);
            castLoops[kind] = clip;
            return clip;
        }

        /// <summary>
        /// Resonant wind-vortex burst and warm bronze temple-bell overtone when Orb of Mastery completes.
        /// </summary>
        /// <returns>The one-shot release clip.</returns>
        internal static AudioClip OrbOfMasteryRelease()
        {
            if (orbRelease != null)
            {
                return orbRelease;
            }

            System.Random rng = new System.Random(9417);
            float seconds = 1.45f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            PinkNoise pink = new PinkNoise();
            Svf vortex = new Svf();
            Svf sub = new Svf();

            // Warm bronze temple-bell partials with natural slightly inharmonic ratios & staggered decay
            float[] bellFreqs = { 261.63f, 524.8f, 786.2f, 1175.4f, 1572.0f };
            float[] bellAmps = { 0.25f, 0.16f, 0.10f, 0.06f, 0.035f };
            float[] bellDecays = { 1.85f, 2.75f, 3.85f, 5.2f, 6.8f };

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float p = pink.Next(rng);
                float windEnv = Mathf.Clamp01(t / 0.045f) * Mathf.Exp(-t * 2.1f);
                float lp, bp, hp;
                vortex.Step(p, 360f + (640f * Mathf.Clamp01(t * 1.6f) * Mathf.Exp(-t * 0.9f)), 2.5f, out lp, out bp, out hp);
                float slp, sbp, shp;
                sub.Step(p, 95f, 1.15f, out slp, out sbp, out shp);

                float strike = Mathf.Clamp01(t / 0.008f);
                float bell = 0f;
                for (int b = 0; b < bellFreqs.Length; b++)
                {
                    bell += Mathf.Sin(Mathf.PI * 2f * bellFreqs[b] * t) * bellAmps[b] * Mathf.Exp(-t * bellDecays[b]);
                }

                data[i] = (bp * 0.56f * windEnv) + (slp * 0.72f * Mathf.Exp(-t * 5.2f)) + (bell * strike);
            }

            AddChimeGrains(data, rng, 5, 0.05f, 0.65f, 0.14f);
            SoftClip(data, 0.92f);
            orbRelease = GroveCastVfx.Clip("vc_mag_orb_rel", data, Rate);
            return orbRelease;
        }

        private static AudioClip BuildLoop(int kind)
        {
            float seconds = 2.8f;
            int n = Mathf.RoundToInt(Rate * seconds);
            int fade = Mathf.RoundToInt(Rate * 0.34f);
            float[] raw = new float[n + fade];
            System.Random rng = new System.Random(9100 + (kind * 127));
            PinkNoise pink = new PinkNoise();
            Svf f1 = new Svf();
            Svf f2 = new Svf();
            float drift = 0f;
            float drift2 = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float p = pink.Next(rng);
                float w = ((float)rng.NextDouble() * 2f) - 1f;
                drift += ((((float)rng.NextDouble() * 2f) - 1f) - drift) * 0.00078f;
                drift2 += ((((float)rng.NextDouble() * 2f) - 1f) - drift2) * 0.0019f;
                float l1, b1, h1, l2, b2, h2;

                switch (kind)
                {
                    case MagicianCastVfx.KindStoneStrike:
                    case MagicianCastVfx.KindProjEarth:
                        // Grinding stone & shifting gravel rumble
                        f1.Step(p, 84f + (drift * 28f), 1.2f, out l1, out b1, out h1);
                        f2.Step(p, 330f + (drift2 * 135f), 1.6f, out l2, out b2, out h2);
                        raw[i] = (l1 * 1.02f) + (b2 * 0.44f);
                        break;
                    case MagicianCastVfx.KindFrostBolt:
                    case MagicianCastVfx.KindProjFrost:
                        // Crisp arctic wind gusting across ice
                        f1.Step(p, 580f + (drift * 340f), 2.9f, out l1, out b1, out h1);
                        f2.Step(w, 1820f + (drift2 * 620f), 2.0f, out l2, out b2, out h2);
                        raw[i] = (b1 * 0.44f) + (b2 * 0.22f) + (l1 * 0.24f);
                        break;
                    case MagicianCastVfx.KindAirBolt:
                    case MagicianCastVfx.KindProjAir:
                        // Rushing gale & airy whistle-gust
                        f1.Step(p, 440f + (drift * 280f), 3.4f, out l1, out b1, out h1);
                        f2.Step(p, 1180f + (drift2 * 460f), 3.2f, out l2, out b2, out h2);
                        raw[i] = (b1 * 0.46f) + (b2 * 0.26f) + (l1 * 0.22f);
                        break;
                    case MagicianCastVfx.KindFireBolt:
                    case MagicianCastVfx.KindProjFire:
                        // Warm roaring flame rush
                        f1.Step(p, 152f + (drift * 72f), 1.05f, out l1, out b1, out h1);
                        f2.Step(p, 440f + (drift2 * 185f), 1.35f, out l2, out b2, out h2);
                        float flicker = 0.82f + (0.28f * Mathf.Clamp(drift2 * 2.4f, -0.5f, 0.5f));
                        raw[i] = ((l1 * 0.92f) + (b2 * 0.38f)) * flicker;
                        break;
                    case MagicianCastVfx.KindMendCompanion:
                        // Gentle warm airy swell
                        f1.Step(p, 310f + (drift * 150f), 2.3f, out l1, out b1, out h1);
                        f2.Step(p, 780f + (drift2 * 280f), 2.6f, out l2, out b2, out h2);
                        raw[i] = (b1 * 0.34f) + (b2 * 0.18f) + (l1 * 0.24f);
                        break;
                    case MagicianCastVfx.KindProjMulti:
                        // Surging multi-elemental wind bed
                        f1.Step(p, 130f + (drift * 65f), 1.15f, out l1, out b1, out h1);
                        f2.Step(p, 680f + (drift2 * 340f), 2.4f, out l2, out b2, out h2);
                        raw[i] = (l1 * 0.88f) + (b2 * 0.44f);
                        break;
                    case MagicianCastVfx.KindSacrifice:
                        // Deep volatile pressure rumble with pulsing tension
                        float pulse = 0.78f + (0.22f * Mathf.Sin(t * 14f + (drift * 4f)));
                        f1.Step(p, 76f + (drift * 30f), 1.25f, out l1, out b1, out h1);
                        f2.Step(p, 360f + (drift2 * 190f), 1.8f, out l2, out b2, out h2);
                        raw[i] = ((l1 * 1.08f) + (b2 * 0.42f)) * pulse;
                        break;
                    case MagicianCastVfx.KindDifficultTerrain:
                        // Heavy grinding earth & churning rock bed
                        f1.Step(p, 72f + (drift * 26f), 1.15f, out l1, out b1, out h1);
                        f2.Step(p, 270f + (drift2 * 120f), 1.55f, out l2, out b2, out h2);
                        raw[i] = (l1 * 1.12f) + (b2 * 0.46f);
                        break;
                    case MagicianCastVfx.KindElementalBond:
                        // Calm protective swirling wind
                        f1.Step(p, 330f + (drift * 160f), 2.6f, out l1, out b1, out h1);
                        f2.Step(p, 760f + (drift2 * 280f), 3.0f, out l2, out b2, out h2);
                        raw[i] = (b1 * 0.36f) + (b2 * 0.20f) + (l1 * 0.24f);
                        break;
                    default:
                        // Orb of Mastery: resonant swirling wind vortex
                        f1.Step(p, 370f + (drift * 210f), 2.8f, out l1, out b1, out h1);
                        f2.Step(p, 840f + (drift2 * 340f), 3.4f, out l2, out b2, out h2);
                        raw[i] = (b1 * 0.42f) + (b2 * 0.24f) + (l1 * 0.32f);
                        break;
                }
            }

            float totalSec = raw.Length / (float)Rate;
            switch (kind)
            {
                case MagicianCastVfx.KindStoneStrike:
                case MagicianCastVfx.KindProjEarth:
                    AddBurstGrains(raw, rng, 34, 0.02f, totalSec - 0.08f, 0.012f, 0.044f, 380f, 1450f, 2.0f, 0.34f);
                    break;
                case MagicianCastVfx.KindFrostBolt:
                case MagicianCastVfx.KindProjFrost:
                    AddIceCreakGrains(raw, rng, 20, 0.03f, totalSec - 0.06f, 0.24f);
                    break;
                case MagicianCastVfx.KindAirBolt:
                case MagicianCastVfx.KindProjAir:
                    AddBurstGrains(raw, rng, 22, 0.03f, totalSec - 0.08f, 0.025f, 0.075f, 650f, 2100f, 2.4f, 0.26f);
                    break;
                case MagicianCastVfx.KindFireBolt:
                case MagicianCastVfx.KindProjFire:
                    AddBurstGrains(raw, rng, 34, 0.02f, totalSec - 0.05f, 0.004f, 0.016f, 1500f, 4100f, 1.8f, 0.35f);
                    break;
                case MagicianCastVfx.KindMendCompanion:
                    AddChimeGrains(raw, rng, 7, 0.10f, totalSec - 0.36f, 0.18f);
                    break;
                case MagicianCastVfx.KindProjMulti:
                    AddBurstGrains(raw, rng, 32, 0.02f, totalSec - 0.06f, 0.005f, 0.022f, 1400f, 4000f, 1.7f, 0.38f);
                    AddIceCreakGrains(raw, rng, 10, 0.04f, totalSec - 0.08f, 0.18f);
                    break;
                case MagicianCastVfx.KindSacrifice:
                    AddBurstGrains(raw, rng, 40, 0.02f, totalSec - 0.05f, 0.004f, 0.018f, 1400f, 4300f, 1.6f, 0.46f);
                    AddBurstGrains(raw, rng, 10, 0.05f, totalSec - 0.14f, 0.040f, 0.110f, 70f, 175f, 1.2f, 0.38f);
                    break;
                case MagicianCastVfx.KindDifficultTerrain:
                    AddBurstGrains(raw, rng, 40, 0.02f, totalSec - 0.08f, 0.016f, 0.058f, 260f, 1150f, 1.8f, 0.40f);
                    break;
                case MagicianCastVfx.KindElementalBond:
                    AddBellOvertoneGrains(raw, rng, 6, 0.12f, totalSec - 0.42f, 0.16f);
                    break;
                default:
                    AddBellOvertoneGrains(raw, rng, 7, 0.10f, totalSec - 0.44f, 0.20f);
                    break;
            }

            SoftClip(raw, 0.90f);
            return CrossfadeLoop("vc_mag_loop_" + kind, raw, n, fade);
        }

        private static void AddBurstGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float minDur, float maxDur, float minFreq, float maxFreq, float q, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = minDur + ((float)rng.NextDouble() * (maxDur - minDur));
                float freq = minFreq + ((float)rng.NextDouble() * (maxFreq - minFreq));
                float amp = gain * (0.45f + (0.55f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(8, Mathf.RoundToInt(durSec * Rate));
                Svf svf = new Svf();

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float env = Mathf.Clamp01(u * 8f) * Mathf.Exp(-u * 4.5f);
                    float w = ((float)rng.NextDouble() * 2f) - 1f;
                    float lp, bp, hp;
                    svf.Step(w, freq, q, out lp, out bp, out hp);
                    buffer[start + i] += bp * env * amp;
                }
            }
        }

        private static void AddIceCreakGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = 0.025f + ((float)rng.NextDouble() * 0.062f);
                float baseFreq = 1900f + ((float)rng.NextDouble() * 2350f);
                float amp = gain * (0.4f + (0.6f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(16, Mathf.RoundToInt(durSec * Rate));
                Svf svf = new Svf();

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float t = i / (float)Rate;
                    float env = Mathf.Clamp01(u * 14f) * Mathf.Exp(-u * 6.2f);
                    float w = ((float)rng.NextDouble() * 2f) - 1f;
                    float lp, bp, hp;
                    svf.Step(w, baseFreq, 6.0f, out lp, out bp, out hp);
                    float crystal = Mathf.Sin(Mathf.PI * 2f * baseFreq * t) * 0.24f * Mathf.Exp(-u * 7.5f);
                    buffer[start + i] += ((bp * 0.85f) + crystal) * env * amp;
                }
            }
        }

        private static void AddChimeGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            float[] notes = { 392f, 440f, 523.25f, 587.33f, 659.25f, 783.99f };
            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = 0.28f + ((float)rng.NextDouble() * 0.34f);
                float freq = notes[rng.Next(notes.Length)] * (0.992f + ((float)rng.NextDouble() * 0.016f));
                float amp = gain * (0.5f + (0.5f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(32, Mathf.RoundToInt(durSec * Rate));

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float t = i / (float)Rate;
                    float env = Mathf.Clamp01(u * 10f) * Mathf.Exp(-u * 4.2f);
                    float tone = (Mathf.Sin(Mathf.PI * 2f * freq * t) * 0.72f)
                        + (Mathf.Sin(Mathf.PI * 2f * freq * 2.71f * t) * 0.22f * Mathf.Exp(-u * 3f));
                    buffer[start + i] += tone * env * amp;
                }
            }
        }

        // Warm bronze/crystal temple-bell resonant overtones for Elemental Bond & Orb of Mastery.
        private static void AddBellOvertoneGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            float[] notes = { 261.63f, 293.66f, 329.63f, 392.0f, 440.0f };
            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = 0.36f + ((float)rng.NextDouble() * 0.36f);
                float freq = notes[rng.Next(notes.Length)] * (0.994f + ((float)rng.NextDouble() * 0.012f));
                float amp = gain * (0.5f + (0.5f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(32, Mathf.RoundToInt(durSec * Rate));

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float t = i / (float)Rate;
                    float env = Mathf.Clamp01(u * 12f) * Mathf.Exp(-u * 3.8f);
                    float tone = (Mathf.Sin(Mathf.PI * 2f * freq * t) * 0.62f)
                        + (Mathf.Sin(Mathf.PI * 2f * freq * 2.008f * t) * 0.26f * Mathf.Exp(-u * 2.5f))
                        + (Mathf.Sin(Mathf.PI * 2f * freq * 2.994f * t) * 0.14f * Mathf.Exp(-u * 4.2f));
                    buffer[start + i] += tone * env * amp;
                }
            }
        }

        private static void SoftClip(float[] data, float ceiling)
        {
            for (int i = 0; i < data.Length; i++)
            {
                float shaped = (float)System.Math.Tanh(data[i] * 1.15);
                data[i] = Mathf.Clamp(shaped * ceiling, -ceiling, ceiling);
            }
        }

        private static AudioClip CrossfadeLoop(string name, float[] raw, int n, int fade)
        {
            float[] loop = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (i < fade)
                {
                    float phase = (i / (float)fade) * (Mathf.PI * 0.5f);
                    loop[i] = (raw[n + i] * Mathf.Cos(phase)) + (raw[i] * Mathf.Sin(phase));
                }
                else
                {
                    loop[i] = raw[i];
                }
            }

            return GroveCastVfx.Clip(name, loop, Rate);
        }
    }
}
