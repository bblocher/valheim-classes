using System;

namespace ValheimClasses.Gameplay
{
    // One shared piece for the Bard's layered music. Every song is a single instrument part of it.
    // All parts share the key, tempo, chords, sample rate, and length, and each loops without a seam.
    // No Unity types, so the same samples can be rendered outside the game.
    internal static class BardStems
    {
        internal const int Rate = 22050;
        // 96 beats a minute, eight bars of 4/4: a 20 second loop.
        internal const double Beat = 0.625;
        internal const int Bars = 8;
        internal const int Length = Rate * 20;
        internal const double Seconds = 20.0;

        internal static readonly string[] Ids = { "wayfarer", "hearthjig", "toilchant", "mending", "tideshanty", "warcadence", "haulmarch", "runesong", "skyair", "lullaby", "dirge" };

        // D dorian: Dm, C, G, Dm, Dm, C, F, Am.
        private static readonly int[] Roots = { 50, 48, 43, 50, 50, 48, 41, 45 };
        private static readonly int[] Thirds = { 3, 4, 4, 3, 3, 4, 4, 3 };

        private const int TableSize = 4096;
        private static readonly float[] Sine = MakeSine();

        private static float[] MakeSine()
        {
            float[] t = new float[TableSize + 1];
            for (int i = 0; i <= TableSize; i++)
            {
                t[i] = (float)Math.Sin(2.0 * Math.PI * i / TableSize);
            }

            return t;
        }

        private sealed class Voice
        {
            public float[] Partials;
            public float Attack;
            public float Decay;
            public float Sustain;
            public float Release;
            public float Vibrato;
            // How fast the upper partials fade, per second.
            public float Bright;
            // A second copy this many cents away, for a fuller sound. Kept small so the beating stays slow.
            public float Spread;
        }

        private static Voice V(float attack, float decay, float sustain, float release, float vibrato, float bright, float spread, params float[] partials)
        {
            return new Voice { Attack = attack, Decay = decay, Sustain = sustain, Release = release, Vibrato = vibrato, Bright = bright, Spread = spread, Partials = partials };
        }

        private static readonly Voice Fiddle = V(0.06f, 2f, 0.75f, 0.15f, 0.004f, 0f, 0f, 1f, 0.6f, 0.4f, 0.22f, 0.12f);
        private static readonly Voice Bass = V(0.01f, 4.5f, 0f, 0.2f, 0f, 2.5f, 0f, 1f, 0.7f, 0.4f, 0.2f, 0.08f);
        private static readonly Voice Harp = V(0.012f, 2.8f, 0f, 0.8f, 0f, 1.4f, 0f, 1f, 0.4f, 0.15f, 0.05f);
        private static readonly Voice Reed = V(0.07f, 1.5f, 0.85f, 0.2f, 0.002f, 0f, 0f, 1f, 0.12f, 0.45f, 0.08f, 0.2f);
        private static readonly Voice Horn = V(0.1f, 1.2f, 0.8f, 0.25f, 0f, 0f, 0f, 1f, 0.75f, 0.5f, 0.28f, 0.14f);
        private static readonly Voice Lute = V(0.012f, 3.5f, 0f, 0.4f, 0f, 2.2f, 0f, 1f, 0.6f, 0.35f, 0.18f, 0.08f);
        private static readonly Voice Bell = V(0.012f, 2.2f, 0f, 1.2f, 0f, 1.6f, 0f, 1f, 0.1f, 0.25f, 0.2f);
        private static readonly Voice Flute = V(0.09f, 1.5f, 0.8f, 0.25f, 0.003f, 0f, 0f, 1f, 0.2f, 0.06f);
        private static readonly Voice Choir = V(0.6f, 0.6f, 0.9f, 0.9f, 0.002f, 0f, 5f, 1f, 0.5f, 0.35f, 0.12f);
        private static readonly Voice Strings = V(0.25f, 1f, 0.85f, 0.5f, 0.003f, 0f, 6f, 1f, 0.7f, 0.5f, 0.3f, 0.18f, 0.1f);

        internal static float[] Render(string id)
        {
            float[] d = new float[Length];
            float cutoff = 2200f;
            float loud = 0.07f;
            switch (id)
            {
                case "wayfarer": // Fiddle: the main tune.
                    Line(d, Fiddle, 0.9f,
                        69, 1, 74, 1, 72, 0.5f, 69, 0.5f, 67, 1,
                        67, 1.5f, 64, 0.5f, 67, 1, 72, 1,
                        71, 1.5f, 69, 0.5f, 67, 1, 71, 1,
                        69, 3, 0, 1,
                        74, 1, 77, 1, 76, 0.5f, 74, 0.5f, 72, 1,
                        72, 1.5f, 71, 0.5f, 67, 2,
                        69, 1, 72, 1, 69, 1, 65, 1,
                        64, 2, 67, 1, 0, 1);
                    break;
                case "hearthjig": // Frame drum.
                    for (int b = 0; b < Bars; b++)
                    {
                        double at = b * 4;
                        Drum(d, at, 95, 1f);
                        Drum(d, at + 1.5, 150, 0.45f);
                        Drum(d, at + 2, 95, 0.8f);
                        Drum(d, at + 3, 150, 0.55f);
                        Drum(d, at + 3.5, 150, b % 4 == 3 ? 0.6f : 0.35f);
                    }

                    cutoff = 1200f;
                    loud = 0.065f;
                    break;
                case "toilchant": // Plucked bass: a steady working pulse.
                    for (int b = 0; b < Bars; b++)
                    {
                        int r = Roots[b] < 45 ? Roots[b] + 12 : Roots[b];
                        double at = b * 4;
                        Note(d, Bass, r, at, 1, 1f);
                        Note(d, Bass, r + 7, at + 1, 1, 0.7f);
                        Note(d, Bass, r, at + 2, 0.5, 0.9f);
                        Note(d, Bass, r, at + 2.5, 0.5, 0.6f);
                        Note(d, Bass, r + 7, at + 3, 1, 0.75f);
                    }

                    cutoff = 1400f;
                    break;
                case "mending": // Harp: rolling broken chords.
                    for (int b = 0; b < Bars; b++)
                    {
                        int r = Roots[b] < 48 ? Roots[b] + 24 : Roots[b] + 12;
                        int t = Thirds[b];
                        int[] shape = { 0, 7, 12, 12 + t, 19, 12 + t, 12, 7 };
                        for (int i = 0; i < 8; i++)
                        {
                            Note(d, Harp, r + shape[i], (b * 4) + (i * 0.5), 1.5, i == 0 ? 1f : 0.7f);
                        }
                    }

                    cutoff = 2600f;
                    loud = 0.06f;
                    break;
                case "tideshanty": // Reed: a swaying answer in the middle.
                    Line(d, Reed, 0.9f,
                        0, 1, 62, 1, 65, 2,
                        64, 3, 0, 1,
                        0, 1, 62, 1, 59, 2,
                        57, 1.5f, 60, 0.5f, 62, 2,
                        0, 1, 65, 1, 69, 2,
                        67, 2, 64, 2,
                        65, 3, 0, 1,
                        60, 1.5f, 64, 0.5f, 60, 2);
                    cutoff = 1800f;
                    loud = 0.06f;
                    break;
                case "warcadence": // Horn: short calls.
                    Line(d, Horn, 1f,
                        62, 0.75f, 62, 0.25f, 69, 2, 0, 1,
                        0, 2, 64, 0.75f, 64, 0.25f, 67, 1,
                        67, 0.75f, 67, 0.25f, 71, 2, 0, 1,
                        0, 2, 65, 1, 62, 1,
                        62, 0.75f, 62, 0.25f, 69, 2, 0, 1,
                        0, 2, 67, 0.75f, 67, 0.25f, 64, 1,
                        65, 0.75f, 65, 0.25f, 69, 2, 0, 1,
                        64, 2, 0, 2);
                    cutoff = 1600f;
                    loud = 0.06f;
                    break;
                case "haulmarch": // Lute: strummed chords.
                    for (int b = 0; b < Bars; b++)
                    {
                        int r = Roots[b] < 48 ? Roots[b] + 12 : Roots[b];
                        int[] chord = { r, r + 7, r + 12 + Thirds[b], r + 19 };
                        double[] hits = { 0, 1.5, 2, 3 };
                        for (int h = 0; h < hits.Length; h++)
                        {
                            for (int i = 0; i < chord.Length; i++)
                            {
                                Note(d, Lute, chord[i], (b * 4) + hits[h] + (i * 0.04), 1, h == 0 ? 0.9f : 0.8f);
                            }
                        }
                    }

                    cutoff = 2000f;
                    loud = 0.065f;
                    break;
                case "runesong": // Bells: sparse high chord tones.
                    for (int b = 0; b < Bars; b++)
                    {
                        int r = Roots[b] < 48 ? Roots[b] + 36 : Roots[b] + 24;
                        double at = b * 4;
                        if (b % 2 == 0)
                        {
                            Note(d, Bell, r + 7, at, 2, 1f);
                            Note(d, Bell, r + Thirds[b], at + 1.5, 2, 0.75f);
                            Note(d, Bell, r, at + 3, 1.5, 0.8f);
                        }
                        else
                        {
                            Note(d, Bell, r + Thirds[b], at + 1, 2, 0.9f);
                            Note(d, Bell, r + 7, at + 2.5, 2, 0.75f);
                        }
                    }

                    cutoff = 2800f;
                    loud = 0.05f;
                    break;
                case "skyair": // Flute: long, high, floating notes.
                    Line(d, Flute, 0.9f,
                        81, 3, 79, 1,
                        79, 2, 76, 2,
                        74, 3, 0, 1,
                        77, 2, 81, 2,
                        86, 3, 84, 1,
                        79, 3, 0, 1,
                        81, 2, 84, 2,
                        81, 3, 0, 1);
                    cutoff = 2600f;
                    loud = 0.05f;
                    break;
                case "lullaby": // Choir: soft held chords.
                    for (int b = 0; b < Bars; b++)
                    {
                        int r = Roots[b] < 48 ? Roots[b] + 12 : Roots[b];
                        Note(d, Choir, r + 12, b * 4, 4, 0.8f);
                        Note(d, Choir, r + 12 + Thirds[b], b * 4, 4, 0.7f);
                        Note(d, Choir, r + 7, b * 4, 4, 0.8f);
                    }

                    cutoff = 1400f;
                    loud = 0.06f;
                    break;
                case "dirge": // Low strings: a heavy, dark line under everything.
                    Line(d, Strings, 1f,
                        50, 2, 53, 2,
                        52, 2, 48, 2,
                        47, 2, 50, 2,
                        53, 2, 50, 2,
                        50, 1, 53, 1, 57, 2,
                        55, 2, 52, 2,
                        53, 2, 48, 2,
                        52, 2, 45, 2);
                    for (int b = 0; b < Bars; b++)
                    {
                        Note(d, Strings, Roots[b] < 45 ? Roots[b] + 12 : Roots[b], b * 4, 4, 0.5f);
                    }

                    cutoff = 1200f;
                    loud = 0.065f;
                    break;
                default:
                    return null;
            }

            Finish(d, cutoff, loud);
            return d;
        }

        // Pairs of MIDI note and length in beats. Note 0 is a rest.
        private static void Line(float[] d, Voice v, float gain, params float[] notes)
        {
            double at = 0;
            for (int i = 0; i + 1 < notes.Length; i += 2)
            {
                if (notes[i] > 0f)
                {
                    Note(d, v, notes[i], at, notes[i + 1], gain);
                }

                at += notes[i + 1];
            }
        }

        private static float[] Table(Voice v, double hz, int first)
        {
            float[] t = new float[TableSize + 1];
            for (int p = first; p < v.Partials.Length; p++)
            {
                float level = v.Partials[p];
                if (level <= 0f || (hz * (p + 1)) > 4000.0)
                {
                    continue;
                }

                for (int i = 0; i < TableSize; i++)
                {
                    t[i] += level * Sine[(i * (p + 1)) % TableSize];
                }
            }

            t[TableSize] = t[0];
            return t;
        }

        private static float Look(float[] t, double phase)
        {
            double x = phase * TableSize;
            int i = (int)x;
            float f = (float)(x - i);
            return t[i] + ((t[i + 1] - t[i]) * f);
        }

        private static void Note(float[] d, Voice v, double midi, double beat, double beats, float gain)
        {
            double hz = 440.0 * Math.Pow(2.0, (midi - 69) / 12.0);
            float[] low = v.Bright > 0f ? Sine : Table(v, hz, 0);
            float[] high = v.Bright > 0f ? Table(v, hz, 1) : null;
            int from = (int)Math.Round(beat * Beat * Rate) % Length;
            int held = (int)(beats * Beat * Rate);
            int release = (int)(v.Release * Rate);
            int attack = Math.Max(1, (int)(v.Attack * Rate));
            int count = held + release;
            float fall = (float)Math.Exp(-v.Decay / Rate);
            float dim = (float)Math.Exp(-v.Bright * 2.0 / Rate);
            float decay = 1f, shine = 1f;
            double step = hz / Rate;
            double step2 = step * Math.Pow(2.0, v.Spread / 1200.0);
            double phase = 0, phase2 = 0.37;
            double vib = 0;
            const double vibStep = 5.0 / Rate;
            float scale = v.Spread > 0f ? gain * 0.6f : gain;
            for (int i = 0; i < count; i++)
            {
                float env = v.Sustain + ((1f - v.Sustain) * decay);
                decay *= fall;
                if (i < attack)
                {
                    env *= i / (float)attack;
                }

                if (i > held)
                {
                    float r = 1f - ((i - held) / (float)release);
                    env *= r * r;
                }

                // Vibrato stays at 5 Hz and only bends pitch.
                double bend = 1.0;
                if (v.Vibrato > 0f)
                {
                    vib += vibStep;
                    if (vib >= 1.0) vib -= 1.0;
                    bend += v.Vibrato * Math.Min(1f, i / (Rate * 0.4f)) * Look(Sine, vib);
                }

                phase += step * bend;
                if (phase >= 1.0) phase -= 1.0;
                float s = Look(low, phase);
                if (high != null)
                {
                    s += Look(high, phase) * shine;
                    shine *= dim;
                }

                if (v.Spread > 0f)
                {
                    phase2 += step2 * bend;
                    if (phase2 >= 1.0) phase2 -= 1.0;
                    s += Look(low, phase2);
                }

                int at = from + i;
                if (at >= Length) at -= Length;
                d[at] += s * env * scale;
            }
        }

        private static void Drum(float[] d, double beat, double hz, float gain)
        {
            int from = (int)Math.Round(beat * Beat * Rate) % Length;
            int count = (int)(0.45 * Rate);
            double phase = 0;
            for (int i = 0; i < count; i++)
            {
                double t = i / (double)Rate;
                phase += hz * (1.0 + (0.6 * Math.Exp(-30.0 * t))) / Rate;
                if (phase >= 1.0) phase -= 1.0;
                float env = (float)(Math.Min(1.0, t / 0.008) * Math.Exp(-9.0 * t) * Math.Min(1.0, (count - i) / 400.0));
                int at = from + i;
                if (at >= Length) at -= Length;
                d[at] += Look(Sine, phase) * env * gain;
            }
        }

        private static void Finish(float[] d, float cutoff, float loud)
        {
            // Two soft low-pass poles. The first pass only settles the filter so the seam stays smooth.
            float k = 1f - (float)Math.Exp(-2.0 * Math.PI * cutoff / Rate);
            float a = 0f, c = 0f;
            for (int i = Length - 4000; i < Length; i++)
            {
                a += k * (d[i] - a);
                c += k * (a - c);
            }

            for (int i = 0; i < Length; i++)
            {
                a += k * (d[i] - a);
                c += k * (a - c);
                d[i] = c;
            }

            Echo(d, 0.113, 0.2f);
            Echo(d, 0.187, 0.15f);

            float peak = 0.0001f;
            double square = 0.0;
            for (int i = 0; i < Length; i++)
            {
                peak = Math.Max(peak, Math.Abs(d[i]));
                square += d[i] * d[i];
            }

            float rms = (float)Math.Sqrt((square / Length) + 1e-12);
            // The fixed 0.7 keeps even the sum of every part below full scale.
            float level = 0.7f * Math.Min(0.32f / peak, loud / rms);
            for (int i = 0; i < Length; i++)
            {
                d[i] *= level;
            }
        }

        private static void Echo(float[] d, double delay, float feedback)
        {
            int gap = (int)(delay * Rate);
            float[] line = new float[gap];
            int p = 0;
            // Settle the echo on the end of the loop first.
            for (int i = Length - (Rate * 3); i < Length; i++)
            {
                line[p] = d[i] + (line[p] * feedback);
                if (++p == gap) p = 0;
            }

            for (int i = 0; i < Length; i++)
            {
                float o = d[i] + (line[p] * feedback);
                line[p] = o;
                d[i] = o;
                if (++p == gap) p = 0;
            }
        }
    }
}
