using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The voices of the high level Druid spells. Each is made in code and layered over game sounds when those are loaded.
    /// </summary>
    internal static class WildSounds
    {
        private const int Rate = 22050;

        private static AudioClip solar;
        private static AudioClip wind;
        private static AudioClip chime;
        private static AudioClip quake;
        private static AudioClip quakeLoop;
        private static AudioClip hooves;
        private static AudioClip bellow;
        private static readonly AudioClip[] casting = new AudioClip[5];

        /// <summary>
        /// The looping two second voice of a spell while it is being cast. Every pitch fits the loop a whole number of times.
        /// </summary>
        /// <param name="voice">1 Solar Flare, 2 Cyclone, 3 Tranquility, 4 Earthquake, 5 Wild Stampede.</param>
        /// <returns>The clip.</returns>
        internal static AudioClip Casting(int voice)
        {
            int at = Mathf.Clamp(voice, 1, 5) - 1;
            if (casting[at] == null)
            {
                System.Random random = new System.Random(90 + at);
                float low = 0f;
                float band = 0f;
                float grit = 0f;
                float phase = 0f;
                System.Func<float, float> wave;
                switch (at)
                {
                    case 0:
                        // A warm solar hum with a glittering shimmer on top.
                        wave = delegate (float t)
                        {
                            float pulse = 0.8f + (0.2f * Sine(t * 6f));
                            float hum = (Sine(220f * t) + (0.6f * Sine(330f * t)) + (0.4f * Sine(440.5f * t))) * 0.2f * pulse;
                            float shimmer = (Sine(2640f * t) + Sine(3520.5f * t)) * 0.06f * Mathf.Abs(Sine(t * 5.5f)) * Mathf.Abs(Sine(t * 3f));
                            return hum + shimmer;
                        };
                        break;
                    case 1:
                        // A thin whistle of gathering wind: a narrow filter swept up and down.
                        wave = delegate (float t)
                        {
                            float centre = 1150f + (380f * Sine(t * 0.5f)) + (90f * Sine(t * 3f));
                            float f = 2f * Mathf.Sin(Mathf.PI * centre / Rate);
                            float noise = Noise(random);
                            low += f * band;
                            float high = noise - low - (0.04f * band);
                            band += f * high;
                            return Mathf.Clamp((band * 0.11f) + (noise * 0.03f), -1f, 1f);
                        };
                        break;
                    case 2:
                        // A soft open chord that breathes in, with small chimes climbing over it.
                        wave = delegate (float t)
                        {
                            float breath = 0.55f - (0.45f * Sine((t * 0.5f) + 0.25f));
                            float pad = (Sine(330f * t) + Sine(415.5f * t) + Sine(494f * t)) * 0.11f * breath;
                            float[] notes = { 1318.5f, 1661f, 1975.5f, 2637f };
                            float bells = 0f;
                            for (int i = 0; i < notes.Length; i++)
                            {
                                float after = t - (i * 0.45f);
                                if (after > 0f)
                                {
                                    bells += Sine(notes[i] * after) * Mathf.Exp(-after * 6f) * Mathf.Clamp01(after / 0.005f);
                                }
                            }

                            return pad + (bells * 0.13f);
                        };
                        break;
                    case 3:
                        // A low trembling under the ground with loose stones ticking.
                        wave = delegate (float t)
                        {
                            float noise = Noise(random);
                            low = Mathf.Lerp(low, noise, 0.03f);
                            if (random.NextDouble() < 0.0012)
                            {
                                grit = 1f;
                            }

                            grit *= 0.985f;
                            float shake = 0.7f + (0.3f * Sine(t * 9f));
                            float deep = (low * 2.4f) + (Sine(46f * t) * 0.35f) + (Sine(69f * t) * 0.2f) + (Sine(92f * t) * 0.1f);
                            return Mathf.Clamp(((deep * shake) + (noise * grit * 0.3f)) * 0.8f, -1f, 1f);
                        };
                        break;
                    default:
                        // Two hunting horn calls, a low note answered a fifth above.
                        wave = delegate (float t)
                        {
                            float note = t < 0.7f ? 146.5f : 220f;
                            float local = t < 0.7f ? t : t - 0.7f;
                            float length = t < 0.7f ? 0.7f : 1.3f;
                            phase += (note + (2.5f * Sine(t * 5.5f) * Mathf.Clamp01(local / 0.3f))) / Rate;
                            float voiced = 0f;
                            for (int h = 1; h <= 8; h++)
                            {
                                voiced += Sine(phase * h) / h * (h == 3 || h == 4 ? 1.6f : 1f);
                            }

                            float swell = Mathf.Clamp01(local / 0.09f) * Mathf.Clamp01((length - local) / (length * 0.35f));
                            return voiced * 0.22f * swell;
                        };
                        break;
                }

                casting[at] = Make("vc_casting_" + at, 2f, wave);
            }

            return casting[at];
        }

        /// <summary>
        /// A rising shimmer that bursts into a bright chord at the moment the sunlight strikes.
        /// </summary>
        /// <returns>The clip.</returns>
        internal static AudioClip SolarFlare()
        {
            if (solar == null)
            {
                System.Random random = new System.Random(66);
                float strike = WildSpells.SolarStrike;
                solar = Make("vc_solar", 2.2f, delegate (float t)
                {
                    float noise = Noise(random);
                    if (t < strike)
                    {
                        float rise = t / strike;
                        return ((Sine(500f * t + (900f * t * t / strike)) * 0.3f) + (noise * 0.12f)) * rise * rise;
                    }

                    float after = t - strike;
                    float blast = noise * Mathf.Exp(-after * 9f) * 0.7f;
                    float chord = (Sine(523f * t) + Sine(659f * t) + Sine(784f * t) + (0.6f * Sine(1568f * t))) * 0.17f * Mathf.Exp(-after * 2.4f);
                    float boom = Sine(70f * after) * Mathf.Exp(-after * 5f) * 0.6f;
                    return blast + chord + boom;
                });
            }

            return solar;
        }

        /// <summary>
        /// Howling wind that loops while the vortex spins.
        /// </summary>
        /// <returns>The clip.</returns>
        internal static AudioClip Wind()
        {
            if (wind == null)
            {
                System.Random random = new System.Random(68);
                float low = 0f;
                float band = 0f;
                wind = Make("vc_wind", 3f, delegate (float t)
                {
                    // A resonant filter swept slowly gives the howl. Whole cycles per loop keep the seam quiet.
                    float centre = 520f + (260f * Sine(t / 1.5f)) + (90f * Sine(t));
                    float f = 2f * Mathf.Sin(Mathf.PI * centre / Rate);
                    float noise = Noise(random);
                    low += f * band;
                    float high = noise - low - (0.18f * band);
                    band += f * high;
                    float gust = 0.75f + (0.25f * Sine(t * 2f));
                    float edge = Mathf.Clamp01(t / 0.08f) * Mathf.Clamp01((3f - t) / 0.08f);
                    return ((band * 0.16f) + (low * 0.12f) + (noise * 0.04f)) * gust * edge;
                });
            }

            return wind;
        }

        /// <summary>
        /// A soft stack of bell notes over a warm low tone.
        /// </summary>
        /// <returns>The clip.</returns>
        internal static AudioClip Chime()
        {
            if (chime == null)
            {
                float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
                chime = Make("vc_chime", 1.6f, delegate (float t)
                {
                    float sum = 0f;
                    for (int i = 0; i < notes.Length; i++)
                    {
                        float after = t - (i * 0.09f);
                        if (after > 0f)
                        {
                            sum += (Sine(notes[i] * after) + (0.25f * Sine(notes[i] * 2.76f * after))) * Mathf.Exp(-after * 3.2f) * Mathf.Clamp01(after / 0.01f);
                        }
                    }

                    float pad = (Sine(261.63f * t) + Sine(392f * t)) * 0.3f * Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((1.6f - t) / 0.8f);
                    return (sum * 0.14f) + (pad * 0.2f);
                });
            }

            return chime;
        }

        /// <summary>
        /// A deep rumble with a sharp crack of stone at its start.
        /// </summary>
        /// <returns>The clip.</returns>
        internal static AudioClip Quake()
        {
            if (quake == null)
            {
                System.Random random = new System.Random(74);
                float low = 0f;
                float grit = 0f;
                quake = Make("vc_quake", 1.3f, delegate (float t)
                {
                    float noise = Noise(random);
                    low = Mathf.Lerp(low, noise, 0.025f);
                    if (random.NextDouble() < 0.004)
                    {
                        grit = 1f;
                    }

                    grit *= 0.99f;
                    float swell = Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((1.3f - t) / 0.6f);
                    float crack = noise * Mathf.Exp(-t * 28f) * 0.75f;
                    float deep = (low * 2.6f) + (Sine(41f * t) * 0.45f) + (Sine(57f * t) * 0.25f);
                    return ((deep * swell) + (noise * grit * 0.2f * swell) + crack) * 0.75f;
                });
            }

            return quake;
        }

        /// <summary>
        /// A clean, seamless eight-second looping seismic rumble for Earthquake.
        /// Built from layered low-frequency brown/pink earth rumble and subtle shifting gravel,
        /// wrapped with an equal-power crossfade so the loop boundary is inaudible.
        /// </summary>
        /// <returns>The looping clip.</returns>
        internal static AudioClip QuakeLoop()
        {
            if (quakeLoop == null)
            {
                const float length = 8f;
                const float fade = 1.5f;
                int loopLen = (int)(Rate * length);
                int fadeLen = (int)(Rate * fade);
                int totalLen = loopLen + fadeLen;
                float[] raw = new float[totalLen];
                System.Random random = new System.Random(741);

                // Cascaded low-pass states for deep sub-rumble, mid tectonic roll, and soft gravel texture.
                float sub1 = 0f;
                float sub2 = 0f;
                float mid1 = 0f;
                float mid2 = 0f;
                float grit1 = 0f;
                float grit2 = 0f;

                // Warm up filter states so t=0 starts with steady energy.
                for (int w = 0; w < Rate / 2; w++)
                {
                    float n = Noise(random);
                    sub1 += (n - sub1) * 0.018f;
                    sub2 += (sub1 - sub2) * 0.018f;
                    mid1 += (n - mid1) * 0.065f;
                    mid2 += (mid1 - mid2) * 0.065f;
                    grit1 += (n - grit1) * 0.19f;
                    grit2 += (grit1 - grit2) * 0.12f;
                }

                for (int i = 0; i < totalLen; i++)
                {
                    float t = i / (float)Rate;
                    float n = Noise(random);

                    // Deep seismic sub-rumble (~60 Hz rolloff).
                    sub1 += (n - sub1) * 0.018f;
                    sub2 += (sub1 - sub2) * 0.018f;

                    // Mid-low tectonic grinding body (~90-220 Hz band).
                    mid1 += (n - mid1) * 0.065f;
                    mid2 += (mid1 - mid2) * 0.065f;
                    float midBand = mid2 - sub2;

                    // Soft shifting earth/gravel texture (~250-550 Hz band).
                    grit1 += (n - grit1) * 0.19f;
                    grit2 += (grit1 - grit2) * 0.12f;
                    float gravel = grit2 - mid2;

                    // Slow organic swell with whole cycles over the 8-second loop.
                    float swell = 0.86f + (0.09f * Sine(t * 0.125f)) + (0.05f * Sine((t * 0.25f) + 0.31f));
                    float gravelSwell = 0.65f + (0.35f * Sine((t * 0.375f) + 0.17f));
                    float bed = (Sine(34f * t) * 0.10f) + (Sine(47.5f * t) * 0.06f);

                    float sample = ((sub2 * 3.4f) + (midBand * 1.45f) + (gravel * 0.38f * gravelSwell) + bed) * swell;
                    raw[i] = Mathf.Clamp(sample, -0.92f, 0.92f);
                }

                // Equal-power crossfade the extra tail into the head so loop[loopLen - 1] flows seamlessly into loop[0].
                float[] loop = new float[loopLen];
                for (int i = 0; i < fadeLen; i++)
                {
                    float p = i / (float)fadeLen;
                    float wIn = Mathf.Sin(p * Mathf.PI * 0.5f);
                    float wOut = Mathf.Cos(p * Mathf.PI * 0.5f);
                    loop[i] = Mathf.Clamp((raw[i] * wIn) + (raw[loopLen + i] * wOut), -0.92f, 0.92f);
                }

                for (int i = fadeLen; i < loopLen; i++)
                {
                    loop[i] = raw[i];
                }

                quakeLoop = GroveCastVfx.Clip("vc_quake_loop", loop, Rate);
            }

            return quakeLoop;
        }

        /// <summary>
        /// Many galloping hooves arriving and passing.
        /// </summary>
        /// <returns>The clip.</returns>
        internal static AudioClip Hooves()
        {
            if (hooves == null)
            {
                const float length = 2.8f;
                System.Random random = new System.Random(76);
                float[] data = new float[(int)(Rate * length)];
                // Seven beasts, each with the three quick beats and pause of a gallop.
                for (int beast = 0; beast < 7; beast++)
                {
                    float stride = 0.34f + (0.1f * (float)random.NextDouble());
                    for (float start = (float)random.NextDouble() * stride; start < length - 0.3f; start += stride)
                    {
                        for (int beat = 0; beat < 3; beat++)
                        {
                            int at = (int)((start + (beat * 0.075f)) * Rate);
                            float pitch = 55f + (50f * (float)random.NextDouble());
                            float dirt = 0f;
                            for (int n = 0; n < Rate / 9 && at + n < data.Length; n++)
                            {
                                float t = n / (float)Rate;
                                dirt = Mathf.Lerp(dirt, Noise(random), 0.2f);
                                data[at + n] += ((Sine(pitch * t) * 0.16f) + (dirt * 0.22f)) * Mathf.Exp(-t * 38f);
                            }
                        }
                    }
                }

                float rumble = 0f;
                for (int i = 0; i < data.Length; i++)
                {
                    float t = i / (float)Rate;
                    rumble = Mathf.Lerp(rumble, Noise(random), 0.03f);
                    float swell = Mathf.Clamp01(t / 0.25f) * Mathf.Clamp01((length - t) / 0.9f);
                    data[i] = Mathf.Clamp((data[i] + (rumble * 1.3f)) * swell, -1f, 1f);
                }

                hooves = GroveCastVfx.Clip("vc_hooves", data, Rate);
            }

            return hooves;
        }

        /// <summary>
        /// A low beast bellow.
        /// </summary>
        /// <returns>The clip.</returns>
        internal static AudioClip Bellow()
        {
            if (bellow == null)
            {
                System.Random random = new System.Random(77);
                float phase = 0f;
                float breath = 0f;
                bellow = Make("vc_bellow", 1.4f, delegate (float t)
                {
                    float pitch = 92f + (55f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 1.1f))) + (6f * Sine(23f * t));
                    phase += pitch / Rate;
                    float voice = 0f;
                    for (int h = 1; h <= 9; h++)
                    {
                        voice += Sine(phase * h) / h * (h == 4 || h == 5 ? 2f : 1f);
                    }

                    breath = Mathf.Lerp(breath, Noise(random), 0.18f);
                    float swell = Mathf.Clamp01(t / 0.12f) * Mathf.Clamp01((1.4f - t) / 0.55f);
                    return Mathf.Clamp((voice * 0.2f) + (breath * 0.5f), -0.9f, 0.9f) * swell;
                });
            }

            return bellow;
        }

        /// <summary>
        /// Adds a positional source on an object, routed to the game's effect volume.
        /// </summary>
        /// <param name="host">The object that carries the sound.</param>
        /// <param name="clip">The clip to play.</param>
        /// <param name="volume">Loudness from 0 to 1.</param>
        /// <param name="loop">True to repeat until the object goes away.</param>
        /// <returns>The playing source.</returns>
        internal static AudioSource Play(GameObject host, AudioClip clip, float volume, bool loop, bool isLocalPlayer = true)
        {
            AudioSource source = host.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            State.ClassAudio.Apply(source, volume, isLocalPlayer);
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 7f;
            source.maxDistance = 55f;
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            source.Play();
            return source;
        }

        /// <summary>
        /// Plays the first loaded game sound from a list, at a chosen pitch and loudness.
        /// </summary>
        /// <param name="point">Where it sounds.</param>
        /// <param name="pitch">Multiplier on the sound's own pitch.</param>
        /// <param name="volume">Multiplier on the sound's own loudness.</param>
        /// <param name="names">Prefab names to try in order.</param>
        internal static void Game(Vector3 point, float pitch, float volume, params string[] names)
        {
            GameFor(point, pitch, volume, true, names);
        }

        internal static void GameFor(Vector3 point, float pitch, float volume, bool isLocalPlayer, params string[] names)
        {
            if (ZNetScene.instance == null || State.ClassAudio.ScaleFor(isLocalPlayer) <= 0.0001f)
            {
                return;
            }

            for (int i = 0; i < names.Length; i++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(names[i]);
                if (prefab == null || prefab.GetComponentInChildren<AudioSource>(true) == null || prefab.GetComponent<ZNetView>() != null)
                {
                    continue;
                }

                EffectList list = new EffectList();
                EffectList.EffectData data = new EffectList.EffectData();
                data.m_prefab = prefab;
                data.m_enabled = true;
                list.m_effectPrefabs = new EffectList.EffectData[] { data };
                GameObject[] made = list.Create(point, Quaternion.identity, null, 1f, -1, ZDOID.None);
                for (int n = 0; made != null && n < made.Length; n++)
                {
                    if (made[n] == null)
                    {
                        continue;
                    }

                    AudioSource[] sources = made[n].GetComponentsInChildren<AudioSource>(true);
                    for (int s = 0; s < sources.Length; s++)
                    {
                        sources[s].pitch *= pitch;
                        State.ClassAudio.Apply(sources[s], sources[s].volume * volume, isLocalPlayer);
                    }
                }

                return;
            }
        }

        private static AudioClip Make(string name, float seconds, System.Func<float, float> wave)
        {
            float[] data = new float[(int)(Rate * seconds)];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = Mathf.Clamp(wave(i / (float)Rate), -1f, 1f);
            }

            return GroveCastVfx.Clip(name, data, Rate);
        }

        private static float Sine(float cycles)
        {
            return Mathf.Sin(cycles * Mathf.PI * 2f);
        }

        private static float Noise(System.Random random)
        {
            return (float)((random.NextDouble() * 2.0) - 1.0);
        }
    }
}
