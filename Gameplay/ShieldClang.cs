using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Plays a metallic shield clang where paladin Shield Bash strikes an enemy.
    /// </summary>
    public static class ShieldClang
    {
        private static readonly string[] Prefabs = { "sfx_metal_shield_blocked", "sfx_metal_blocked", "sfx_perfectblock", "sfx_sword_hit", "sfx_blocked", "sfx_block", "sfx_shield_block" };
        private static AudioClip fallback;
        private static bool searched;

        /// <summary>
        /// Plays the clang at a point, using the game's own block sound when one is loaded.
        /// </summary>
        /// <param name="point">World position of the strike, usually the enemy that was hit.</param>
        public static void Play(Vector3 point)
        {
            Play(point, true);
        }

        /// <summary>
        /// Plays the clang at a point, scaled by Self or Others class SFX volume.
        /// </summary>
        /// <param name="point">World position of the strike, usually the enemy that was hit.</param>
        /// <param name="isLocalPlayer">True when the strike belongs to the local player.</param>
        public static void Play(Vector3 point, bool isLocalPlayer)
        {
            if (State.ClassAudio.ScaleFor(isLocalPlayer) <= 0.0001f)
            {
                return;
            }

            if (ZNetScene.instance != null)
            {
                for (int i = 0; i < Prefabs.Length; i++)
                {
                    GameObject prefab = ZNetScene.instance.GetPrefab(Prefabs[i]);
                    if (prefab == null || prefab.GetComponentInChildren<AudioSource>(true) == null)
                    {
                        continue;
                    }

                    EffectList list = new EffectList();
                    EffectList.EffectData data = new EffectList.EffectData();
                    data.m_prefab = prefab;
                    data.m_enabled = true;
                    list.m_effectPrefabs = new EffectList.EffectData[] { data };
                    State.ClassAudio.ScaleCreated(list.Create(point, Quaternion.identity, null, 1f, -1, ZDOID.None), 1f, isLocalPlayer);
                    return;
                }
            }

            AudioClip clip = Fallback();
            GameObject go = new GameObject("vc-shield-clang");
            go.transform.position = point;
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.minDistance = 4f;
            source.maxDistance = 30f;
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            source.pitch = Random.Range(0.95f, 1.05f);
            State.ClassAudio.PlayOneShot(source, clip, 0.9f, isLocalPlayer);
            Object.Destroy(go, clip.length + 0.2f);
        }

        // A short metallic ring made from a few detuned partials, used only when no block sound is loaded.
        private static AudioClip Fallback()
        {
            if (fallback != null || searched)
            {
                return fallback;
            }

            searched = true;
            const int rate = 22050;
            int length = (int)(rate * 0.45f);
            float[] data = new float[length];
            float[] freqs = { 1180f, 1870f, 2630f, 3490f, 4720f };
            float[] decays = { 7f, 9f, 12f, 15f, 20f };
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                float sample = 0f;
                for (int p = 0; p < freqs.Length; p++)
                {
                    sample += Mathf.Sin(2f * Mathf.PI * freqs[p] * t) * Mathf.Exp(-decays[p] * t) / (p + 1);
                }

                float strike = Mathf.Exp(-90f * t) * (((i * 7919) % 101) / 50f - 1f) * 0.6f;
                data[i] = Mathf.Clamp((sample * 0.7f) + strike, -1f, 1f);
            }

            int read = 0;
            fallback = AudioClip.Create("vc-shield-clang", length, 1, rate, false, delegate (float[] buffer)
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
