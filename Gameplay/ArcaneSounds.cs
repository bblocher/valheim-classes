using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Small generated sounds for the Grounding Stone and the Spire Astrolabe.
    /// </summary>
    internal static class ArcaneSounds
    {
        private const int Rate = 22050;
        private static AudioClip bind;
        private static AudioClip draw;
        private static AudioClip refuse;

        /// <summary>
        /// A bright copper chime over a low thump.
        /// </summary>
        /// <returns>The sound.</returns>
        internal static AudioClip Bind()
        {
            if (bind == null)
            {
                bind = Make("vc_ground_bind", 1.4f, t => ((Tone(392f, t) + (0.7f * Tone(587f, t)) + (0.4f * Tone(1175f, t))) * 0.22f * Mathf.Exp(-t * 3f)) + (Tone(70f, t) * 0.5f * Mathf.Exp(-t * 7f)));
            }

            return bind;
        }

        /// <summary>
        /// A rising rush as the sphere draws the wizard in.
        /// </summary>
        /// <returns>The sound.</returns>
        internal static AudioClip Draw()
        {
            if (draw == null)
            {
                System.Random random = new System.Random(91);
                draw = Make("vc_astrolabe_draw", 1.6f, t =>
                {
                    float rise = Mathf.Clamp01(t / 1.4f);
                    float fade = t > 1.4f ? Mathf.Clamp01((1.6f - t) / 0.2f) : 1f;
                    float sweep = Mathf.Sin(Mathf.PI * 2f * ((110f * t) + (260f * t * t)));
                    float wind = ((float)random.NextDouble() * 2f) - 1f;
                    return ((sweep * 0.3f) + (wind * 0.18f * rise)) * (0.25f + (0.75f * rise)) * fade;
                });
            }

            return draw;
        }

        /// <summary>
        /// A dull, deep tone for someone the stone will not answer.
        /// </summary>
        /// <returns>The sound.</returns>
        internal static AudioClip Refuse()
        {
            if (refuse == null)
            {
                refuse = Make("vc_arcane_refuse", 1.2f, t => (Tone(55f, t) + (0.6f * Tone(58.5f, t)) + (0.25f * Tone(164f, t))) * 0.3f * Mathf.Exp(-t * 2.4f) * Mathf.Clamp01(t / 0.05f));
            }

            return refuse;
        }

        /// <summary>
        /// Plays a sound at a place in the world.
        /// </summary>
        /// <param name="clip">The sound.</param>
        /// <param name="at">Where it comes from.</param>
        /// <param name="volume">How loud, up to 1.</param>
        internal static void Play(AudioClip clip, Vector3 at, float volume, bool isLocalPlayer = true)
        {
            if (clip == null || State.ClassAudio.ScaleFor(isLocalPlayer) <= 0.0001f)
            {
                return;
            }

            GameObject go = new GameObject("vc_arcane_sound");
            go.transform.position = at;
            AudioSource source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 4f;
            source.maxDistance = 30f;
            State.ClassAudio.Apply(source, volume, isLocalPlayer);
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            source.Play();
            Object.Destroy(go, clip.length + 0.2f);
        }

        private static float Tone(float frequency, float t)
        {
            return Mathf.Sin(Mathf.PI * 2f * frequency * t);
        }

        internal static AudioClip Make(string name, float seconds, System.Func<float, float> wave)
        {
            float[] data = new float[Mathf.RoundToInt(Rate * seconds)];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = Mathf.Clamp(wave(i / (float)Rate), -0.9f, 0.9f);
            }

            int next = 0;
            return AudioClip.Create(name, data.Length, 1, Rate, false, delegate (float[] buffer)
            {
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = data[next % data.Length];
                    next++;
                }
            });
        }
    }
}
