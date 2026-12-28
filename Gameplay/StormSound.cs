using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Plays the sound of rock smashing and breaking where an Avalanche boulder lands.
    /// It uses the game's own rock destruction sounds, with a lower, heavier rock hit under them,
    /// and falls back to a generated rumbling crack when none of those sounds is loaded.
    /// </summary>
    internal static class StormSound
    {
        private static readonly string[] BreakPrefabs = { "sfx_rock_destroyed", "sfx_troll_rock_destroyed", "sfx_rock_wall_crumble", "sfx_gdking_rock_destroyed" };
        private static readonly string[] HitPrefabs = { "sfx_stonegolem_attack_hit", "sfx_troll_attack_hit", "sfx_rock_hit" };
        private const float MinGap = 0.16f;
        private const float BreakVolume = 0.9f;
        private const float HitVolume = 0.55f;

        private static float nextAt;
        private static AudioClip fallback;
        private static bool searched;

        /// <summary>
        /// Plays one boulder impact at a point. Impacts closer together than a short gap are skipped so a heavy slide does not pile up into clipping.
        /// </summary>
        /// <param name="point">Where the boulder hit the ground.</param>
        internal static void RockSmash(Vector3 point, bool isLocalPlayer = true)
        {
            if (Time.time < nextAt || State.ClassAudio.ScaleFor(isLocalPlayer) <= 0.0001f)
            {
                return;
            }

            nextAt = Time.time + MinGap;
            bool broke = Play(BreakPrefabs, point, Random.Range(0.78f, 0.92f), BreakVolume * Random.Range(0.85f, 1f), isLocalPlayer);
            bool hit = Play(HitPrefabs, point, Random.Range(0.62f, 0.76f), HitVolume * Random.Range(0.85f, 1f), isLocalPlayer);
            if (broke || hit)
            {
                return;
            }

            AudioClip clip = Fallback();
            if (clip == null)
            {
                return;
            }

            GameObject go = new GameObject("vc-storm-rock-smash");
            go.transform.position = point;
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.minDistance = 6f;
            source.maxDistance = 45f;
            Route(source);
            source.pitch = Random.Range(0.85f, 1.05f);
            State.ClassAudio.PlayOneShot(source, clip, 0.85f, isLocalPlayer);
            Object.Destroy(go, clip.length + 0.2f);
        }

        private static bool Play(string[] names, Vector3 point, float pitch, float volume, bool isLocalPlayer)
        {
            if (ZNetScene.instance == null)
            {
                return false;
            }

            for (int i = 0; i < names.Length; i++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(names[i]);
                if (prefab == null || prefab.GetComponentInChildren<AudioSource>(true) == null)
                {
                    continue;
                }

                EffectList list = new EffectList();
                EffectList.EffectData data = new EffectList.EffectData();
                data.m_prefab = prefab;
                data.m_enabled = true;
                list.m_effectPrefabs = new EffectList.EffectData[] { data };
                GameObject[] made = list.Create(point, Quaternion.identity, null, 1f, -1, ZDOID.None);
                if (made == null || made.Length == 0)
                {
                    continue;
                }

                for (int n = 0; n < made.Length; n++)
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

                return true;
            }

            return false;
        }

        private static void Route(AudioSource source)
        {
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }
        }

        // A low thud with a noisy crack and a short rumble, used only when no rock sound is loaded.
        private static AudioClip Fallback()
        {
            if (fallback != null || searched)
            {
                return fallback;
            }

            searched = true;
            const int rate = 22050;
            int length = (int)(rate * 0.7f);
            float[] data = new float[length];
            float low = 0f;
            System.Random random = new System.Random(7);
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                low = Mathf.Lerp(low, noise, 0.08f);
                float thud = Mathf.Sin(2f * Mathf.PI * (70f - (25f * t)) * t) * Mathf.Exp(-9f * t) * 0.9f;
                float crack = noise * Mathf.Exp(-28f * t) * 0.5f;
                float rumble = low * Mathf.Exp(-4.5f * t) * 1.6f;
                data[i] = Mathf.Clamp(thud + crack + rumble, -1f, 1f);
            }

            int read = 0;
            fallback = AudioClip.Create("vc-storm-rock-smash", length, 1, rate, false, delegate (float[] buffer)
            {
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = data[read % length];
                    read++;
                }
            });
            return fallback;
        }
    }
}
