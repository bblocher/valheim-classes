using System;

namespace ValheimClasses.Gameplay
{
    // Pure synthesis for the Bard's song melodies. No Unity types, so the same samples can be rendered outside the game.
    internal static class BardMelody
    {
        internal const int Rate = 22050;

        private sealed class Voice
        {
            public float[] Partials;
            public float Attack;
            public float Decay;
            public float Sustain;
            public float Release;
            public float Vibrato;
            public float Bright;
        }

        private sealed class Tune
        {
            public int Root;
            public float Beat;
            public Voice Lead;
            // Pairs of semitone offset and length in beats. 99 is a rest.
            public float[] Notes;
            public Voice Under;
            public float[] Bass;
            public float UnderGain = 0.45f;
            public float Drum;
            public float DrumEvery = 1f;
            public float Cutoff = 2400f;
        }

        private static Voice V(float attack, float decay, float sustain, float release, float vibrato, float bright, params float[] partials)
        {
            return new Voice { Attack = attack, Decay = decay, Sustain = sustain, Release = release, Vibrato = vibrato, Bright = bright, Partials = partials };
        }

        private static readonly Voice Lute = V(0.008f, 5.5f, 0f, 0.25f, 0f, 2.2f, 1f, 0.55f, 0.3f, 0.14f, 0.06f);
        private static readonly Voice Harp = V(0.012f, 3.2f, 0f, 0.5f, 0f, 1.4f, 1f, 0.35f, 0.12f, 0.04f);
        private static readonly Voice Flute = V(0.07f, 1.5f, 0.8f, 0.18f, 0.003f, 0f, 1f, 0.22f, 0.07f);
        private static readonly Voice Fiddle = V(0.05f, 2f, 0.75f, 0.12f, 0.004f, 0f, 1f, 0.6f, 0.38f, 0.2f, 0.1f);
        private static readonly Voice Reed = V(0.05f, 1.5f, 0.85f, 0.15f, 0.002f, 0f, 1f, 0.15f, 0.45f, 0.08f, 0.18f);
        private static readonly Voice Bell = V(0.01f, 2.6f, 0f, 0.7f, 0f, 1.8f, 1f, 0.08f, 0.22f, 0.18f, 0f, 0.05f);
        private static readonly Voice Horn = V(0.09f, 1.2f, 0.8f, 0.2f, 0f, 0f, 1f, 0.7f, 0.45f, 0.25f, 0.12f);
        private static readonly Voice Choir = V(0.22f, 0.8f, 0.85f, 0.45f, 0.003f, 0f, 1f, 0.45f, 0.3f, 0.1f);
        private static readonly Voice Mallet = V(0.006f, 8f, 0f, 0.15f, 0f, 3f, 1f, 0.1f, 0.05f, 0.25f);
        private static readonly Voice Cello = V(0.1f, 1f, 0.85f, 0.25f, 0.003f, 0f, 1f, 0.65f, 0.4f, 0.22f, 0.1f);
        private static readonly Voice Chant = V(0.04f, 3f, 0.6f, 0.12f, 0f, 0f, 1f, 0.6f, 0.35f, 0.15f, 0.05f);
        private static readonly Voice Lyre = V(0.01f, 4f, 0f, 0.35f, 0f, 1.8f, 1f, 0.5f, 0.22f, 0.1f, 0.04f);
        private static readonly Voice Pad = V(0.25f, 0.6f, 0.9f, 0.5f, 0f, 0f, 1f, 0.3f, 0.1f);

        private static Tune For(string id)
        {
            switch (id)
            {
                case "wayfarer": // D mixolydian, quick fiddle reel
                    return new Tune { Root = 62, Beat = 0.17f, Lead = Fiddle, Notes = new float[] { 0, 1, 4, 1, 7, 1, 9, 1, 7, 2, 4, 1, 5, 1, 7, 1, 10, 1, 9, 1, 7, 1, 12, 4 }, Under = Lute, Bass = new float[] { -12, 4, -5, 4, -2, 4, -12, 4 } };
                case "hearthjig": // G major jig on wooden mallets and a frame drum
                    return new Tune { Root = 67, Beat = 0.2f, Lead = Mallet, Notes = new float[] { 0, 2, 4, 1, 7, 2, 4, 1, 5, 2, 9, 1, 7, 3, 12, 3 }, Under = Lute, Bass = new float[] { -24, 3, -17, 3, -19, 3, -17, 3, -24, 3 }, Drum = 0.5f, DrumEvery = 3f };
                case "mending": // F major harp arpeggio
                    return new Tune { Root = 65, Beat = 0.3f, Lead = Harp, Notes = new float[] { 0, 1, 4, 1, 7, 1, 12, 1, 11, 1, 7, 1, 9, 2, 7, 3 }, Under = Pad, Bass = new float[] { -12, 6, -7, 5 }, UnderGain = 0.3f };
                case "tideshanty": // A dorian shanty on a reed
                    return new Tune { Root = 57, Beat = 0.24f, Lead = Reed, Notes = new float[] { 0, 2, 3, 1, 7, 2, 9, 1, 7, 2, 5, 1, 3, 2, 2, 1, 0, 3 }, Under = Cello, Bass = new float[] { -12, 6, -7, 6, -12, 3 }, UnderGain = 0.35f, Cutoff = 1800f };
                case "toilchant": // G dorian work chant, a call and answer over a steady drum
                    return new Tune { Root = 55, Beat = 0.25f, Lead = Chant, Notes = new float[] { 0, 2, 0, 1, 3, 1, 5, 2, 99, 2, 7, 2, 5, 1, 3, 1, 0, 3 }, Under = Mallet, Bass = new float[] { -12, 2, -5, 2, -12, 2, -5, 2, -7, 2, 0, 2, -12, 3 }, UnderGain = 0.5f, Drum = 0.55f, DrumEvery = 2f, Cutoff = 1600f };
                case "lullaby": // E flat major slow waltz on soft bells
                    return new Tune { Root = 63, Beat = 0.36f, Lead = Bell, Notes = new float[] { 4, 1, 4, 1, 7, 2, 4, 1, 2, 1, 0, 4 }, Under = Harp, Bass = new float[] { -12, 3, -5, 3, -12, 4 }, UnderGain = 0.35f, Cutoff = 2000f };
                case "seasons": // C lydian horn call
                    return new Tune { Root = 60, Beat = 0.3f, Lead = Horn, Notes = new float[] { 0, 1, 7, 1, 6, 1, 7, 2, 11, 1, 12, 4 }, Under = Horn, Bass = new float[] { -12, 5, -5, 5 }, UnderGain = 0.4f, Cutoff = 1600f };
                case "haulmarch": // B flat mixolydian march on a plucked lyre, lifting at the end
                    return new Tune { Root = 58, Beat = 0.27f, Lead = Lyre, Notes = new float[] { 0, 1.5f, 0, 0.5f, 4, 1, 7, 1, 5, 1.5f, 4, 0.5f, 2, 2, 4, 1, 7, 1, 10, 1, 12, 3 }, Under = Horn, Bass = new float[] { -12, 4, -14, 4, -7, 3, -12, 3 }, UnderGain = 0.35f, Drum = 0.4f, DrumEvery = 2f, Cutoff = 1800f };
                case "runesong": // B flat minor pentatonic, glassy bells
                    return new Tune { Root = 70, Beat = 0.26f, Lead = Bell, Notes = new float[] { 0, 1, 7, 1, 3, 1, 10, 1, 5, 1, 12, 2, 7, 1, 10, 4 }, Under = Pad, Bass = new float[] { -24, 7, -17, 5 }, UnderGain = 0.35f, Cutoff = 2600f };
                case "skyair": // E major pentatonic flute
                    return new Tune { Root = 64, Beat = 0.32f, Lead = Flute, Notes = new float[] { 0, 1, 2, 0.5f, 4, 0.5f, 9, 2, 7, 1, 12, 3, 9, 3 }, Under = Pad, Bass = new float[] { -12, 5, -8, 6 }, UnderGain = 0.3f };
                case "vanish": // F sharp minor, falling choir
                    return new Tune { Root = 66, Beat = 0.34f, Lead = Choir, Notes = new float[] { 7, 2, 5, 1.5f, 3, 1.5f, 1, 1.5f, 0, 3 }, Under = Choir, Bass = new float[] { -5, 3.5f, -9, 3, -12, 3 }, UnderGain = 0.5f, Cutoff = 1400f };
                case "dirge": // C sharp phrygian, low strings and drum
                    return new Tune { Root = 56, Beat = 0.28f, Lead = Cello, Notes = new float[] { 0, 1, 1, 1, 0, 1, 6, 2, 5, 1, 1, 1, 0, 3 }, Under = Cello, Bass = new float[] { -5, 3, -6, 2, -5, 2, -12, 3 }, UnderGain = 0.4f, Drum = 0.6f, DrumEvery = 3f, Cutoff = 1500f };
                default:
                    return null;
            }
        }

        internal static float[] Render(string id)
        {
            Tune tune = For(id);
            if (tune == null)
            {
                return null;
            }

            float beats = Beats(tune.Notes);
            float seconds = (beats * tune.Beat) + 1.1f;
            float[] data = new float[(int)(seconds * Rate)];
            Line(data, tune.Lead, tune.Root, tune.Beat, tune.Notes, 1f);
            if (tune.Under != null)
            {
                Line(data, tune.Under, tune.Root, tune.Beat, tune.Bass, tune.UnderGain);
            }

            if (tune.Drum > 0f)
            {
                for (float b = 0f; b < beats - 0.5f; b += tune.DrumEvery)
                {
                    Drum(data, b * tune.Beat, tune.Drum);
                }
            }

            // Two gentle low-pass poles keep the top end soft.
            float k = 1f - (float)Math.Exp(-2.0 * Math.PI * tune.Cutoff / Rate);
            float a = 0f, c = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                a += k * (data[i] - a);
                c += k * (a - c);
                data[i] = c;
            }

            Echo(data, 0.113f, 0.22f);
            Echo(data, 0.187f, 0.16f);

            float peak = 0.0001f;
            double square = 0.0;
            for (int i = 0; i < data.Length; i++)
            {
                peak = Math.Max(peak, Math.Abs(data[i]));
                square += data[i] * data[i];
            }

            // Even loudness across songs, without clipping.
            float level = Math.Min(0.7f / peak, 0.14f / (float)Math.Sqrt((square / data.Length) + 1e-9));

            int fade = (int)(0.4f * Rate);
            for (int i = 0; i < data.Length; i++)
            {
                float tail = Math.Min(1f, (data.Length - 1 - i) / (float)fade);
                data[i] *= level * tail;
            }

            return data;
        }

        private static float Beats(float[] notes)
        {
            float total = 0f;
            for (int i = 1; i < notes.Length; i += 2)
            {
                total += notes[i];
            }

            return total;
        }

        private static void Line(float[] data, Voice voice, int root, float beat, float[] notes, float gain)
        {
            float at = 0.02f;
            for (int i = 0; i + 1 < notes.Length; i += 2)
            {
                float length = notes[i + 1] * beat;
                if (notes[i] < 90f)
                {
                    Note(data, voice, 440.0 * Math.Pow(2.0, (root + notes[i] - 69) / 12.0), at, length, gain);
                }

                at += length;
            }
        }

        private static void Note(float[] data, Voice voice, double hz, float start, float length, float gain)
        {
            int from = (int)(start * Rate);
            int count = Math.Min(data.Length - from, (int)((length + voice.Release) * Rate));
            double phase = 0.0;
            int partials = voice.Partials.Length;
            while (partials > 1 && hz * partials > 4000.0)
            {
                partials--;
            }

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                float env = voice.Sustain + ((1f - voice.Sustain) * (float)Math.Exp(-voice.Decay * t));
                if (t < voice.Attack)
                {
                    env *= t / voice.Attack;
                }

                if (t > length)
                {
                    float r = 1f - ((t - length) / voice.Release);
                    env *= r * r;
                }

                // Vibrato stays near 5 Hz and only bends pitch.
                double bend = voice.Vibrato > 0f ? 1.0 + (voice.Vibrato * Math.Min(1f, t * 3f) * Math.Sin(2.0 * Math.PI * 5.0 * t)) : 1.0;
                phase += 2.0 * Math.PI * hz * bend / Rate;
                double sum = 0.0;
                for (int p = 0; p < partials; p++)
                {
                    float level = voice.Partials[p];
                    if (level <= 0f)
                    {
                        continue;
                    }

                    if (p > 0 && voice.Bright > 0f)
                    {
                        level *= (float)Math.Exp(-voice.Bright * p * t);
                    }

                    sum += level * Math.Sin(phase * (p + 1));
                }

                data[from + i] += (float)sum * env * gain;
            }
        }

        private static void Drum(float[] data, float start, float gain)
        {
            int from = (int)((start + 0.02f) * Rate);
            int count = Math.Min(data.Length - from, (int)(0.35f * Rate));
            double phase = 0.0;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                double hz = 95.0 + (60.0 * Math.Exp(-30.0 * t));
                phase += 2.0 * Math.PI * hz / Rate;
                float env = Math.Min(1f, t / 0.006f) * (float)Math.Exp(-13.0 * t);
                data[from + i] += (float)Math.Sin(phase) * env * gain * 1.6f;
            }
        }

        private static void Echo(float[] data, float delay, float feedback)
        {
            int d = (int)(delay * Rate);
            for (int i = d; i < data.Length; i++)
            {
                data[i] += data[i - d] * feedback;
            }
        }
    }
}
