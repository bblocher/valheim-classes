using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Procedural organic, natural casting wind-up loops for Druid cast-bar spells outside Grove/Wild spells.
    /// Synthesized from filtered pink/brown noise, Chamberlin state-variable resonant bands, and physical grain bursts.
    /// </summary>
    internal static class DruidCastSounds
    {
        private const int Rate = 22050;
        private static readonly Dictionary<int, AudioClip> castLoops = new Dictionary<int, AudioClip>();

        /// <summary>
        /// 2-pole Chamberlin state-variable filter for organic lowpass, bandpass, and highpass noise sculpting.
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
        /// Seamless looping organic cast wind-up sound for a Druid spell kind.
        /// </summary>
        /// <param name="kind">Druid cast kind id (1..11).</param>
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

        private static AudioClip BuildLoop(int kind)
        {
            float seconds = 2.8f;
            int n = Mathf.RoundToInt(Rate * seconds);
            int fade = Mathf.RoundToInt(Rate * 0.34f);
            float[] raw = new float[n + fade];
            System.Random rng = new System.Random(8100 + (kind * 113));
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
                drift += ((((float)rng.NextDouble() * 2f) - 1f) - drift) * 0.00075f;
                drift2 += ((((float)rng.NextDouble() * 2f) - 1f) - drift2) * 0.0018f;
                float l1, b1, h1, l2, b2, h2;

                switch (kind)
                {
                    case DruidCastVfx.KindRegrowth:
                        // Gentle woodland breeze through soft foliage
                        f1.Step(p, 340f + (drift * 160f), 2.1f, out l1, out b1, out h1);
                        f2.Step(p, 920f + (drift2 * 320f), 1.8f, out l2, out b2, out h2);
                        raw[i] = (b1 * 0.38f) + (b2 * 0.18f) + (l1 * 0.22f);
                        break;
                    case DruidCastVfx.KindNaturesWrath:
                        // Brisk surging solar-nature wind rush
                        f1.Step(p, 260f + (drift * 130f), 1.5f, out l1, out b1, out h1);
                        f2.Step(p, 740f + (drift2 * 340f), 2.2f, out l2, out b2, out h2);
                        raw[i] = (l1 * 0.56f) + (b2 * 0.44f);
                        break;
                    case DruidCastVfx.KindThorns:
                        // Dry bramble and vine rustle
                        f1.Step(p, 520f + (drift * 220f), 1.8f, out l1, out b1, out h1);
                        f2.Step(w, 1650f + (drift2 * 560f), 2.1f, out l2, out b2, out h2);
                        raw[i] = (b1 * 0.34f) + (b2 * 0.24f) + (l1 * 0.26f);
                        break;
                    case DruidCastVfx.KindBarkskin:
                        // Deep settling timber/bark rumble + woody resonance
                        f1.Step(p, 92f + (drift * 30f), 1.2f, out l1, out b1, out h1);
                        f2.Step(p, 290f + (drift2 * 110f), 2.8f, out l2, out b2, out h2);
                        raw[i] = (l1 * 0.92f) + (b2 * 0.38f);
                        break;
                    case DruidCastVfx.KindMurderOfCrows:
                        // Fluttering shadowy wing-gust bed
                        float wingPulse = 0.62f + (0.38f * Mathf.Sin(t * 24f + (drift * 4f)));
                        f1.Step(p, 240f + (drift * 110f), 1.4f, out l1, out b1, out h1);
                        f2.Step(p, 620f + (drift2 * 260f), 2.0f, out l2, out b2, out h2);
                        raw[i] = ((l1 * 0.55f) + (b2 * 0.32f)) * wingPulse;
                        break;
                    case DruidCastVfx.KindWolfForm:
                        // Low windy feral growl and breath rush
                        float growlMod = 0.72f + (0.28f * Mathf.Sin(t * 17f + (drift2 * 5f)));
                        f1.Step(p, 118f + (drift * 42f), 2.2f, out l1, out b1, out h1);
                        f2.Step(p, 460f + (drift2 * 180f), 1.8f, out l2, out b2, out h2);
                        raw[i] = ((l1 * 0.78f) + (b1 * 0.36f) + (b2 * 0.24f)) * growlMod;
                        break;
                    case DruidCastVfx.KindLoxForm:
                        // Deep grounded rumble + heavy earthen low breath
                        f1.Step(p, 72f + (drift * 24f), 1.15f, out l1, out b1, out h1);
                        f2.Step(p, 220f + (drift2 * 95f), 1.7f, out l2, out b2, out h2);
                        raw[i] = (l1 * 1.12f) + (b2 * 0.36f);
                        break;
                    case DruidCastVfx.KindAquaticForm:
                        // Rushing water stream bed
                        f1.Step(p, 380f + (drift * 170f), 1.5f, out l1, out b1, out h1);
                        f2.Step(w, 1280f + (drift2 * 480f), 1.7f, out l2, out b2, out h2);
                        raw[i] = (l1 * 0.42f) + (b1 * 0.34f) + (b2 * 0.24f);
                        break;
                    case DruidCastVfx.KindBearForm:
                        // Low resonant chesty primal rumble + forest air
                        float chestPulse = 0.78f + (0.22f * Mathf.Sin(t * 8.5f + (drift * 3f)));
                        f1.Step(p, 96f + (drift * 34f), 1.9f, out l1, out b1, out h1);
                        f2.Step(p, 310f + (drift2 * 120f), 1.6f, out l2, out b2, out h2);
                        raw[i] = ((l1 * 0.95f) + (b1 * 0.34f) + (b2 * 0.22f)) * chestPulse;
                        break;
                    case DruidCastVfx.KindDrakeForm:
                        // Cold high-altitude wing-wind
                        f1.Step(p, 560f + (drift * 320f), 2.8f, out l1, out b1, out h1);
                        f2.Step(w, 1750f + (drift2 * 600f), 2.1f, out l2, out b2, out h2);
                        raw[i] = (b1 * 0.44f) + (b2 * 0.22f) + (l1 * 0.26f);
                        break;
                    default:
                        // Nature's Avatar: deep forest gale + low seismic woodland swell
                        f1.Step(p, 84f + (drift * 36f), 1.15f, out l1, out b1, out h1);
                        f2.Step(p, 480f + (drift2 * 260f), 2.3f, out l2, out b2, out h2);
                        raw[i] = (l1 * 1.05f) + (b2 * 0.46f);
                        break;
                }
            }

            float totalSec = raw.Length / (float)Rate;
            switch (kind)
            {
                case DruidCastVfx.KindRegrowth:
                    AddBurstGrains(raw, rng, 20, 0.04f, totalSec - 0.08f, 0.015f, 0.048f, 900f, 2400f, 2.0f, 0.16f);
                    AddChimeGrains(raw, rng, 6, 0.10f, totalSec - 0.36f, 0.16f);
                    break;
                case DruidCastVfx.KindNaturesWrath:
                    AddBurstGrains(raw, rng, 34, 0.02f, totalSec - 0.06f, 0.004f, 0.018f, 1300f, 3800f, 1.7f, 0.40f);
                    break;
                case DruidCastVfx.KindThorns:
                    AddBurstGrains(raw, rng, 30, 0.02f, totalSec - 0.07f, 0.008f, 0.032f, 800f, 2600f, 2.8f, 0.32f);
                    AddWoodCreakGrains(raw, rng, 10, 0.05f, totalSec - 0.12f, 420f, 980f, 0.24f);
                    break;
                case DruidCastVfx.KindBarkskin:
                    AddWoodCreakGrains(raw, rng, 16, 0.04f, totalSec - 0.14f, 180f, 540f, 0.34f);
                    AddBurstGrains(raw, rng, 16, 0.03f, totalSec - 0.08f, 0.014f, 0.044f, 260f, 850f, 1.9f, 0.28f);
                    break;
                case DruidCastVfx.KindMurderOfCrows:
                    AddBurstGrains(raw, rng, 26, 0.02f, totalSec - 0.08f, 0.025f, 0.075f, 220f, 680f, 1.6f, 0.32f);
                    AddCrowCallGrains(raw, rng, 6, 0.12f, totalSec - 0.28f, 0.26f);
                    break;
                case DruidCastVfx.KindWolfForm:
                    AddBurstGrains(raw, rng, 14, 0.04f, totalSec - 0.12f, 0.040f, 0.110f, 180f, 520f, 1.9f, 0.30f);
                    break;
                case DruidCastVfx.KindLoxForm:
                    AddBurstGrains(raw, rng, 10, 0.08f, totalSec - 0.18f, 0.055f, 0.150f, 110f, 340f, 1.4f, 0.42f);
                    break;
                case DruidCastVfx.KindAquaticForm:
                    AddWaterBubbleGrains(raw, rng, 26, 0.03f, totalSec - 0.10f, 0.28f);
                    break;
                case DruidCastVfx.KindBearForm:
                    AddBurstGrains(raw, rng, 18, 0.04f, totalSec - 0.10f, 0.018f, 0.055f, 700f, 1900f, 1.8f, 0.22f);
                    AddBurstGrains(raw, rng, 9, 0.06f, totalSec - 0.16f, 0.050f, 0.130f, 95f, 230f, 1.5f, 0.34f);
                    break;
                case DruidCastVfx.KindDrakeForm:
                    AddIceCreakGrains(raw, rng, 20, 0.03f, totalSec - 0.08f, 0.24f);
                    AddBurstGrains(raw, rng, 12, 0.04f, totalSec - 0.12f, 0.040f, 0.110f, 260f, 760f, 1.6f, 0.28f);
                    break;
                default:
                    AddBurstGrains(raw, rng, 28, 0.02f, totalSec - 0.08f, 0.014f, 0.048f, 700f, 2400f, 1.8f, 0.24f);
                    AddWoodCreakGrains(raw, rng, 10, 0.06f, totalSec - 0.14f, 170f, 440f, 0.26f);
                    AddChimeGrains(raw, rng, 5, 0.12f, totalSec - 0.38f, 0.15f);
                    break;
            }

            SoftClip(raw, 0.90f);
            return CrossfadeLoop("vc_druid_loop_" + kind, raw, n, fade);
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

        // Organic woody creak / bending bark grains (slowly drifting resonant noise bands).
        private static void AddWoodCreakGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float minFreq, float maxFreq, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = 0.055f + ((float)rng.NextDouble() * 0.115f);
                float freqA = minFreq + ((float)rng.NextDouble() * (maxFreq - minFreq));
                float freqB = freqA * (0.76f + ((float)rng.NextDouble() * 0.42f));
                float amp = gain * (0.5f + (0.5f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(24, Mathf.RoundToInt(durSec * Rate));
                Svf svf = new Svf();

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float env = Mathf.Clamp01(u * 7f) * Mathf.Clamp01((1f - u) * 3.5f);
                    float w = ((float)rng.NextDouble() * 2f) - 1f;
                    float freq = Mathf.Lerp(freqA, freqB, u);
                    float lp, bp, hp;
                    svf.Step(w, freq, 5.2f, out lp, out bp, out hp);
                    buffer[start + i] += bp * env * amp;
                }
            }
        }

        // Distant raspy crow-like wind calls formed from dual-formant filtered noise (no electronic buzz).
        private static void AddCrowCallGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = 0.13f + ((float)rng.NextDouble() * 0.10f);
                float f1Base = 1050f + ((float)rng.NextDouble() * 340f);
                float raspRate = 38f + ((float)rng.NextDouble() * 18f);
                float amp = gain * (0.45f + (0.55f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(32, Mathf.RoundToInt(durSec * Rate));
                Svf form1 = new Svf();
                Svf form2 = new Svf();

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float t = i / (float)Rate;
                    float env = Mathf.Clamp01(u * 8f) * Mathf.Clamp01((1f - u) * 3.2f);
                    float rasp = 0.55f + (0.45f * Mathf.Sin(Mathf.PI * 2f * raspRate * t));
                    float w = ((float)rng.NextDouble() * 2f) - 1f;
                    float l1, b1, h1, l2, b2, h2;
                    form1.Step(w, f1Base * (1f - (0.18f * u)), 6.0f, out l1, out b1, out h1);
                    form2.Step(w, f1Base * 1.72f * (1f - (0.14f * u)), 5.0f, out l2, out b2, out h2);
                    buffer[start + i] += ((b1 * 0.68f) + (b2 * 0.32f)) * rasp * env * amp;
                }
            }
        }

        // Organic rising water-bubble plops for Aquatic Form.
        private static void AddWaterBubbleGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = 0.028f + ((float)rng.NextDouble() * 0.042f);
                float fStart = 380f + ((float)rng.NextDouble() * 520f);
                float fEnd = fStart * (1.45f + ((float)rng.NextDouble() * 0.45f));
                float amp = gain * (0.4f + (0.6f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(16, Mathf.RoundToInt(durSec * Rate));
                Svf svf = new Svf();
                float phase = 0f;

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float env = Mathf.Clamp01(u * 12f) * Mathf.Exp(-u * 5.0f);
                    float freq = Mathf.Lerp(fStart, fEnd, u * u);
                    phase += (Mathf.PI * 2f * freq) / Rate;
                    float w = ((float)rng.NextDouble() * 2f) - 1f;
                    float lp, bp, hp;
                    svf.Step(w, freq, 5.5f, out lp, out bp, out hp);
                    float bubble = (Mathf.Sin(phase) * 0.35f) + (bp * 0.70f);
                    buffer[start + i] += bubble * env * amp;
                }
            }
        }

        // Crisp crystalline ice-creak grains for Drake Form.
        private static void AddIceCreakGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = 0.025f + ((float)rng.NextDouble() * 0.060f);
                float baseFreq = 1900f + ((float)rng.NextDouble() * 2300f);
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
                    float crystal = Mathf.Sin(Mathf.PI * 2f * baseFreq * t) * 0.22f * Mathf.Exp(-u * 7.5f);
                    buffer[start + i] += ((bp * 0.85f) + crystal) * env * amp;
                }
            }
        }

        // Gentle woodland wind-chime / wooden harmonic decays for Regrowth & Nature's Avatar.
        private static void AddChimeGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            float[] notes = { 329.63f, 392f, 440f, 523.25f, 587.33f, 659.25f };
            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = 0.26f + ((float)rng.NextDouble() * 0.34f);
                float freq = notes[rng.Next(notes.Length)] * (0.992f + ((float)rng.NextDouble() * 0.016f));
                float amp = gain * (0.5f + (0.5f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(32, Mathf.RoundToInt(durSec * Rate));

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float t = i / (float)Rate;
                    float env = Mathf.Clamp01(u * 10f) * Mathf.Exp(-u * 4.4f);
                    float tone = (Mathf.Sin(Mathf.PI * 2f * freq * t) * 0.74f)
                        + (Mathf.Sin(Mathf.PI * 2f * freq * 2.71f * t) * 0.20f * Mathf.Exp(-u * 3.2f));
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
