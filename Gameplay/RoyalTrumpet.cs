using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Plays a short royal trumpet fanfare from Big Bones when he is first summoned.
    /// The server stamps the summon time on him, and every client that draws him soon after plays it once.
    /// </summary>
    public static class RoyalTrumpet
    {
        /// <summary>ZDO float holding the synced time, in seconds, when Big Bones was summoned.</summary>
        internal const string BornKey = "vc_bb_born";
        private const float FreshSeconds = 10f;
        private const int Rate = 44100;
        private static AudioClip fanfare;

        /// <summary>Plays the fanfare at Big Bones if he was summoned in the last few seconds and has not sounded yet.</summary>
        /// <param name="dress">The dressing component on Big Bones.</param>
        public static void PlayIfNew(BigBonesDress dress)
        {
            if (dress == null || dress.GetComponent<RoyalTrumpetPlayed>() != null)
            {
                return;
            }

            dress.gameObject.AddComponent<RoyalTrumpetPlayed>();
            ZNetView view = dress.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo == null || ZNet.instance == null)
            {
                return;
            }

            float born = zdo.GetFloat(BornKey, -1f);
            if (born < 0f)
            {
                return;
            }

            double age = ZNet.instance.GetTimeSeconds() - born;
            if (age < -FreshSeconds || age > FreshSeconds)
            {
                return;
            }

            long ownerId = zdo.GetLong(PetService.OwnerKey, 0L);
            Play(dress.transform.position + (Vector3.up * 1.6f * Mathf.Abs(dress.transform.lossyScale.y)), State.ClassAudio.IsLocalPlayerId(ownerId));
        }

        private static void Play(Vector3 point, bool isLocalPlayer)
        {
            AudioClip clip = Fanfare();
            if (clip == null || State.ClassAudio.ScaleFor(isLocalPlayer) <= 0.0001f)
            {
                return;
            }

            GameObject go = new GameObject("vc_royal_trumpet");
            go.transform.position = point;
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 6f;
            source.maxDistance = 45f;
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            State.ClassAudio.PlayOneShot(source, clip, 0.85f, isLocalPlayer);
            Object.Destroy(go, clip.length + 0.5f);
        }

        // C5, G4, C5, E5, then a held G5: a short heraldic call in warm brass.
        private static AudioClip Fanfare()
        {
            if (fanfare != null)
            {
                return fanfare;
            }

            float[] freq = { 523.25f, 392.00f, 523.25f, 659.25f, 783.99f };
            float[] start = { 0f, 0.26f, 0.50f, 0.74f, 1.00f };
            float[] length = { 0.22f, 0.20f, 0.20f, 0.22f, 0.62f };
            float[] gain = { 0.85f, 0.75f, 0.9f, 0.95f, 1f };
            int total = (int)(Rate * 2.1f);
            float[] dry = new float[total];
            for (int n = 0; n < freq.Length; n++)
            {
                int from = (int)(start[n] * Rate);
                // Let each note ring a little past its written length.
                int count = (int)((length[n] + 0.18f) * Rate);
                for (int i = 0; i < count && from + i < total; i++)
                {
                    float t = i / (float)Rate;
                    float attack = Mathf.Clamp01(t / 0.025f);
                    attack = attack * attack * (3f - (2f * attack));
                    float release = t > length[n] ? Mathf.Exp(-(t - length[n]) * 22f) : 1f;
                    float body = 1f - (0.12f * Mathf.Clamp01(t / length[n]));
                    // Brass brightens as the note is pushed: more upper harmonics early on.
                    float bright = 0.75f + (0.25f * Mathf.Exp(-t * 6f));
                    float vibrato = t > 0.25f ? 0.004f * Mathf.Sin(2f * Mathf.PI * 5.2f * t) * Mathf.Clamp01((t - 0.25f) / 0.2f) : 0f;
                    float f = freq[n] * (1f + vibrato);
                    float phase = 2f * Mathf.PI * f * t;
                    float sample = 0f;
                    for (int h = 1; h <= 9; h++)
                    {
                        float amp = Mathf.Pow(h, -1.15f) * (h >= 3 ? bright : 1f);
                        // Slightly rounded brass: even harmonics a touch softer.
                        if (h % 2 == 0)
                        {
                            amp *= 0.8f;
                        }

                        sample += Mathf.Sin(phase * h) * amp;
                    }

                    // A soft tongue at the start of each note.
                    float tongue = Mathf.Exp(-t * 120f) * 0.15f * Mathf.Sin(phase * 2f);
                    dry[from + i] += ((sample * 0.32f) + tongue) * attack * release * body * gain[n];
                }
            }

            // Subtle hall: a few decaying echoes plus a short feedback tail.
            float[] wet = new float[total];
            int[] delays = { (int)(Rate * 0.071f), (int)(Rate * 0.113f), (int)(Rate * 0.167f) };
            float[] levels = { 0.22f, 0.16f, 0.11f };
            for (int i = 0; i < total; i++)
            {
                float echo = 0f;
                for (int d = 0; d < delays.Length; d++)
                {
                    if (i >= delays[d])
                    {
                        echo += dry[i - delays[d]] * levels[d];
                    }
                }

                int back = (int)(Rate * 0.053f);
                float tail = i >= back ? wet[i - back] * 0.35f : 0f;
                wet[i] = echo + tail;
            }

            float peak = 0.0001f;
            float[] data = new float[total];
            for (int i = 0; i < total; i++)
            {
                float fade = i > total - (Rate / 4) ? (total - i) / (float)(Rate / 4) : 1f;
                data[i] = (dry[i] + (wet[i] * 0.6f)) * fade;
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }

            for (int i = 0; i < total; i++)
            {
                data[i] = Mathf.Clamp(data[i] / peak * 0.8f, -1f, 1f);
            }

            int read = 0;
            fanfare = AudioClip.Create("vc_royal_trumpet", total, 1, Rate, false, delegate (float[] buffer)
            {
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = data[read % total];
                    read++;
                }
            });
            return fanfare;
        }
    }

    /// <summary>Marks a Big Bones whose summon fanfare has already been checked on this client.</summary>
    public sealed class RoyalTrumpetPlayed : MonoBehaviour
    {
    }
}
