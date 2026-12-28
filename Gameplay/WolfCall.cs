using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // The sound of a Warder cast: the Beastlord's whistle, then a howl as the wolves run in. Every client plays its own,
    // and it is removed with the runners when the cast is broken.
    internal sealed class WolfCall : MonoBehaviour
    {
        private const float HowlAfter = 0.8f;
        private const float WhistleVolume = 0.3f;
        private const float HowlVolume = 0.35f;
        // The game's howl clips run long, so this one fades out early.
        private const float HowlLength = 1.2f;
        private const float HowlFade = 0.5f;

        private static readonly string[] Howls = { "sfx_wolf_haul", "sfx_fenring_howl", "sfx_wolf_alerted" };
        private static AudioClip whistle;

        private Player owner;
        private float age;
        private bool howled;
        private AudioSource howl;

        internal static GameObject Start(Player caller)
        {
            GameObject go = new GameObject("vc-wolf-call");
            go.transform.position = caller.transform.position;
            go.AddComponent<WolfCall>().owner = caller;
            Play(go, Whistle(), WhistleVolume, State.ClassAudio.IsLocalPlayer(caller));
            return go;
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (owner != null)
            {
                transform.position = owner.transform.position;
            }

            if (!howled && age >= HowlAfter)
            {
                howled = true;
                howl = Play(gameObject, Howl(), HowlVolume, State.ClassAudio.IsLocalPlayer(owner));
            }

            if (howl != null && howl.isPlaying)
            {
                float left = HowlAfter + HowlLength - age;
                if (left <= 0f)
                {
                    howl.Stop();
                }
                else if (left < HowlFade)
                {
                    State.ClassAudio.Apply(howl, HowlVolume * (left / HowlFade), State.ClassAudio.IsLocalPlayer(owner));
                }
            }

            // The extra seconds only matter if the caster's stop message is lost.
            if (age > 15f)
            {
                Destroy(gameObject);
            }
        }

        private static AudioSource Play(GameObject go, AudioClip clip, float volume, bool isLocalPlayer)
        {
            if (clip == null || State.ClassAudio.ScaleFor(isLocalPlayer) <= 0.0001f)
            {
                return null;
            }

            AudioSource source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            source.spatialBlend = 1f;
            source.minDistance = 8f;
            source.maxDistance = 60f;
            source.rolloffMode = AudioRolloffMode.Linear;
            State.ClassAudio.Apply(source, volume, isLocalPlayer);
            State.ClassAudio.RouteSfxMixer(source);
            source.Play();
            return source;
        }

        private static AudioClip Howl()
        {
            for (int i = 0; i < Howls.Length && ZNetScene.instance != null; i++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(Howls[i]);
                ZSFX sound = prefab != null ? prefab.GetComponentInChildren<ZSFX>(true) : null;
                if (sound != null && sound.m_audioClips != null && sound.m_audioClips.Length > 0)
                {
                    return sound.m_audioClips[Random.Range(0, sound.m_audioClips.Length)];
                }
            }

            return null;
        }

        // A two-note finger whistle: a short rising call, a breath, then a longer one that climbs and drops.
        private static AudioClip Whistle()
        {
            if (whistle != null)
            {
                return whistle;
            }

            const int rate = 44100;
            float[] data = new float[(int)(rate * 0.45f)];
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float pitch = 0f;
                float loud = 0f;
                if (t < 0.13f)
                {
                    float along = t / 0.13f;
                    pitch = Mathf.Lerp(1500f, 2500f, along);
                    loud = Mathf.Sin(Mathf.PI * along);
                }
                else if (t > 0.18f)
                {
                    float along = Mathf.Clamp01((t - 0.18f) / 0.26f);
                    pitch = along < 0.45f ? Mathf.Lerp(1600f, 2800f, along / 0.45f) : Mathf.Lerp(2800f, 1300f, (along - 0.45f) / 0.55f);
                    loud = Mathf.Sin(Mathf.PI * along);
                }

                phase += 2f * Mathf.PI * pitch * (1f + (Mathf.Sin(t * 40f) * 0.006f)) / rate;
                data[i] = Mathf.Sin(phase) * Mathf.Sqrt(Mathf.Max(0f, loud)) * 0.6f;
            }

            int read = 0;
            whistle = AudioClip.Create("vc-wolf-whistle", data.Length, 1, rate, false, delegate (float[] buffer)
            {
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = data[read % data.Length];
                    read++;
                }
            });
            return whistle;
        }
    }
}
