using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Audio;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Audio cues for the Celestial Knight:
    /// - Vanilla Valheim sword swing (sfx_sword_swing) and sword hit (sfx_sword_hit) prefabs.
    /// - Deeper, slightly muffled hollow horse-hoof clop (ck_hooves.wav, pitched down ~23% and low-passed near 2.3 kHz), routed through
    ///   Valheim's AudioMan SFX mixer group, played per footfall with alternating front/rear
    ///   clip-clop pitch and 3-30 m 3D rolloff.
    /// - Public Domain horse neigh (ck_whinny.wav) routed through Valheim's SFX mixer group
    ///   on arrival and occasionally during combat.
    /// - Short subtle one-shot arrival/departure cues. No continuous mystical loop.
    /// </summary>
    internal static class CelestialKnightAudio
    {
        private static AudioClip hooves;
        private static AudioClip whinny;
        private static AudioClip arrive;
        private static AudioClip whoosh;
        private static AudioClip depart;
        private static bool loaded;

        private static void EnsureLoaded()
        {
            if (loaded)
            {
                return;
            }

            loaded = true;
            hooves = LoadEmbeddedWav("ValheimClasses.Catalog.ck_hooves.wav", "VC_CK_Hooves");
            whinny = LoadEmbeddedWav("ValheimClasses.Catalog.ck_whinny.wav", "VC_CK_Whinny");
            arrive = LoadEmbeddedWav("ValheimClasses.Catalog.ck_arrive.wav", "VC_CK_Arrive");
            whoosh = LoadEmbeddedWav("ValheimClasses.Catalog.ck_whoosh.wav", "VC_CK_Whoosh");
            depart = LoadEmbeddedWav("ValheimClasses.Catalog.ck_depart.wav", "VC_CK_Depart");
        }

        private static AudioClip LoadEmbeddedWav(string resourceName, string clipName)
        {
            try
            {
                Assembly asm = typeof(CelestialKnightAudio).Assembly;
                using (Stream s = asm.GetManifestResourceStream(resourceName))
                {
                    if (s == null)
                    {
                        return null;
                    }

                    using (BinaryReader br = new BinaryReader(s))
                    {
                        if (new string(br.ReadChars(4)) != "RIFF") return null;
                        br.ReadInt32();
                        if (new string(br.ReadChars(4)) != "WAVE") return null;

                        int channels = 1;
                        int sampleRate = 22050;
                        int bitsPerSample = 16;
                        byte[] pcm = null;

                        while (s.Position + 8 <= s.Length)
                        {
                            string chunkId = new string(br.ReadChars(4));
                            int chunkSize = br.ReadInt32();
                            if (chunkId == "fmt ")
                            {
                                long start = s.Position;
                                br.ReadInt16();
                                channels = br.ReadInt16();
                                sampleRate = br.ReadInt32();
                                br.ReadInt32();
                                br.ReadInt16();
                                bitsPerSample = br.ReadInt16();
                                s.Position = start + chunkSize;
                            }
                            else if (chunkId == "data")
                            {
                                pcm = br.ReadBytes(chunkSize);
                                break;
                            }
                            else
                            {
                                s.Position += chunkSize;
                            }

                            if ((chunkSize & 1) == 1 && s.Position < s.Length)
                            {
                                s.Position++;
                            }
                        }

                        if (pcm == null || bitsPerSample != 16 || channels <= 0)
                        {
                            return null;
                        }

                        int sampleCount = pcm.Length / 2;
                        float[] data = new float[sampleCount];
                        for (int i = 0; i < sampleCount; i++)
                        {
                            short v = (short)(pcm[i * 2] | (pcm[i * 2 + 1] << 8));
                            data[i] = v / 32768f;
                        }

                        AudioClip clip = AudioClip.Create(clipName, sampleCount / channels, channels, sampleRate, false);
                        MethodInfo setData = typeof(AudioClip).GetMethod("SetData", new[] { typeof(float[]), typeof(int) });
                        if (setData != null) setData.Invoke(clip, new object[] { data, 0 });
                        return clip;
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        internal static void PlayArrive(Vector3 spawnPos, Vector3 rallyPos)
        {
            EnsureLoaded();
            Vector3 neighPos = Vector3.Lerp(spawnPos, rallyPos, 0.45f) + Vector3.up * 1.6f;
            PlayClip(whinny, neighPos, 0.92f, UnityEngine.Random.Range(0.96f, 1.04f), 4f, 44f);
            PlayClip(arrive, spawnPos + Vector3.up * 1.6f, 0.35f, 1.0f, 3f, 30f);
        }

        internal static void PlayWhinny(Vector3 pos, float volume = 0.88f)
        {
            EnsureLoaded();
            PlayClip(whinny, pos, volume, UnityEngine.Random.Range(0.94f, 1.06f), 4f, 42f);
        }

        internal static void PlayHoofStep(Vector3 pos, bool galloping, bool frontHoof)
        {
            EnsureLoaded();
            // Alternating front ("clip") and hind ("clop") pitch gives unmistakable horse hoof cadence
            // Slightly lower pitch center so each footfall sits deeper (0.3.382)
            float basePitch = frontHoof ? 1.04f : 0.86f;
            float jitter = UnityEngine.Random.Range(-0.04f, 0.04f);
            float vol = galloping ? UnityEngine.Random.Range(0.76f, 0.88f) : UnityEngine.Random.Range(0.62f, 0.74f);
            PlayClip(hooves, pos, vol, basePitch + jitter, 3f, 30f);
        }

        internal static void PlaySwordSwing(Vector3 pos)
        {
            if (TryPlayVanillaSfx(pos, 0.90f, "sfx_sword_swing"))
            {
                return;
            }

            EnsureLoaded();
            PlayClip(whoosh, pos, 0.72f, UnityEngine.Random.Range(0.92f, 1.10f), 3f, 26f);
        }

        internal static void PlaySwordHit(Vector3 pos)
        {
            TryPlayVanillaSfx(pos, 0.95f, "sfx_sword_hit", "sfx_mace_hit");
        }

        internal static void PlayDepart(Vector3 pos)
        {
            EnsureLoaded();
            PlayClip(depart, pos, 0.42f, 1.0f, 3f, 30f);
        }

        private static bool TryPlayVanillaSfx(Vector3 pos, float volume, params string[] names)
        {
            if (ZNetScene.instance == null)
            {
                return false;
            }

            for (int i = 0; i < names.Length; i++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(names[i]);
                if (prefab != null)
                {
                    ClericSummons.PlaySfx(pos, false, volume, names[i]);
                    return true;
                }
            }

            return false;
        }

        private static void PlayClip(AudioClip clip, Vector3 pos, float volume, float pitch, float minDist, float maxDist)
        {
            if (clip == null)
            {
                return;
            }

            GameObject go = new GameObject("VC_CK_Sfx");
            go.transform.position = pos;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.pitch = pitch;
            src.spatialBlend = 1f;
            src.minDistance = minDist;
            src.maxDistance = maxDist;
            src.rolloffMode = AudioRolloffMode.Logarithmic;

            // Route through Valheim's SFX mixer group so volume matches normal game audio
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    src.outputAudioMixerGroup = groups[0];
                }
            }

            src.Play();
            UnityEngine.Object.Destroy(go, clip.length / Mathf.Max(0.25f, pitch) + 0.15f);
        }
    }
}
