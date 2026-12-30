using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Embedded CC0 / Public Domain sound effects for the Celestial Knight:
    /// hoofbeats, horse whinny, celestial arrival chime, war cry taunt,
    /// sword whoosh, sword hit, and departure shimmer.
    /// </summary>
    internal static class CelestialKnightAudio
    {
        private static AudioClip hooves;
        private static AudioClip whinny;
        private static AudioClip arrive;
        private static AudioClip taunt;
        private static AudioClip whoosh;
        private static AudioClip hit;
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
            taunt = LoadEmbeddedWav("ValheimClasses.Catalog.ck_taunt.wav", "VC_CK_Taunt");
            whoosh = LoadEmbeddedWav("ValheimClasses.Catalog.ck_whoosh.wav", "VC_CK_Whoosh");
            hit = LoadEmbeddedWav("ValheimClasses.Catalog.ck_hit.wav", "VC_CK_Hit");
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
                        br.ReadInt32(); // file size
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
                                br.ReadInt16(); // audio format (1 = PCM)
                                channels = br.ReadInt16();
                                sampleRate = br.ReadInt32();
                                br.ReadInt32(); // byte rate
                                br.ReadInt16(); // block align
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

        internal static void PlayArrive(Vector3 pos)
        {
            EnsureLoaded();
            PlayClip(arrive, pos, 0.85f, 1.0f, 36f);
            PlayClip(whinny, pos, 0.72f, UnityEngine.Random.Range(0.96f, 1.04f), 34f);
        }

        internal static void PlayHooves(Vector3 pos)
        {
            EnsureLoaded();
            PlayClip(hooves, pos, 0.58f, UnityEngine.Random.Range(0.95f, 1.08f), 28f);
        }

        internal static void PlayTaunt(Vector3 pos)
        {
            EnsureLoaded();
            PlayClip(taunt, pos, 0.78f, UnityEngine.Random.Range(0.97f, 1.03f), 34f);
        }

        internal static void PlayWhoosh(Vector3 pos)
        {
            EnsureLoaded();
            PlayClip(whoosh, pos, 0.70f, UnityEngine.Random.Range(0.92f, 1.10f), 24f);
        }

        internal static void PlayHit(Vector3 pos)
        {
            EnsureLoaded();
            PlayClip(hit, pos, 0.82f, UnityEngine.Random.Range(0.94f, 1.08f), 28f);
        }

        internal static void PlayDepart(Vector3 pos)
        {
            EnsureLoaded();
            PlayClip(depart, pos, 0.82f, 1.0f, 34f);
        }

        private static void PlayClip(AudioClip clip, Vector3 pos, float volume, float pitch, float maxDist)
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
            src.minDistance = 4f;
            src.maxDistance = maxDist;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.Play();
            UnityEngine.Object.Destroy(go, clip.length / Mathf.Max(0.25f, pitch) + 0.15f);
        }
    }
}
