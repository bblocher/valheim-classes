using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Emerald motes, wisps circling the body, a soft green glow on the hands, and rustling leaves while a
    /// Druid casts Creeping Vines or Entangle. The caster's client marks the cast, so nearby clients show it too.
    /// </summary>
    internal static class GroveCastVfx
    {
        private const string CastKey = "vc_grove_cast";
        private const string VoiceKey = "vc_grove_voice";

        private sealed class Show
        {
            public GameObject Root;
            public ParticleSystem Motes;
            public ParticleSystem Wisps;
            public readonly Light[] Lights = new Light[3];
            public readonly Transform[] Hands = new Transform[2];
            public float Age;
            public float MoteCarry;
            public float WispCarry;
            public AudioSource Sound;
            public int Voice;
        }

        private static readonly Dictionary<int, Show> shown = new Dictionary<int, Show>();
        private static readonly List<int> gone = new List<int>();
        private static AudioClip rustle;

        /// <summary>
        /// Marks the local Druid's cast and keeps every casting Druid's effects in step. Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            Player local = Player.m_localPlayer;
            if (local != null)
            {
                ZNetView view = local.GetComponent<ZNetView>();
                if (view != null && view.IsValid() && view.IsOwner())
                {
                    bool casting = SkillCast.CastingGrove(local) && !local.IsDead();
                    ZDO zdo = view.GetZDO();
                    if (zdo != null && zdo.GetBool(CastKey, false) != casting)
                    {
                        zdo.Set(CastKey, casting);
                    }

                    int voice = casting ? SkillCast.CastingWild(local) : 0;
                    if (zdo != null && zdo.GetInt(VoiceKey, 0) != voice)
                    {
                        zdo.Set(VoiceKey, voice);
                    }
                }
            }

            gone.Clear();
            foreach (KeyValuePair<int, Show> pair in shown)
            {
                gone.Add(pair.Key);
            }

            if (Player.m_localPlayer != null || ZNet.instance != null)
            {
                List<Player> players = Player.GetAllPlayers();
                for (int i = 0; i < players.Count; i++)
                {
                    Player player = players[i];
                    if (player == null || !IsCasting(player))
                    {
                        continue;
                    }

                    int key = player.GetInstanceID();
                    Show show;
                    if (!shown.TryGetValue(key, out show) || show.Root == null)
                    {
                        show = Build(player);
                        shown[key] = show;
                    }

                    gone.Remove(key);
                    Sing(player, show);
                    Update(player, show);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                Show show = shown[gone[i]];
                if (show.Root != null)
                {
                    Object.Destroy(show.Root);
                }

                shown.Remove(gone[i]);
            }
        }

        private static bool IsCasting(Player player)
        {
            if (player.IsDead())
            {
                return false;
            }

            if (player == Player.m_localPlayer)
            {
                return SkillCast.CastingGrove(player);
            }

            ZNetView view = player.GetComponent<ZNetView>();
            return view != null && view.IsValid() && view.GetZDO() != null && view.GetZDO().GetBool(CastKey, false);
        }

        private static Show Build(Player player)
        {
            Show show = new Show();
            show.Root = new GameObject("vc-grove-cast");
            show.Root.transform.position = player.transform.position;
            show.Motes = StormArt.Particles(show.Root.transform, "motes", 300, -0.03f);
            show.Wisps = StormArt.Particles(show.Root.transform, "wisps", 500, 0f);
            for (int i = 0; i < show.Lights.Length; i++)
            {
                GameObject go = new GameObject("glow");
                go.transform.SetParent(show.Root.transform, false);
                Light light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = i == 2 ? new Color(0.2f, 0.85f, 0.5f) : new Color(0.3f, 1f, 0.35f);
                light.range = i == 2 ? 4.5f : 2.4f;
                light.intensity = 0f;
                light.shadows = LightShadows.None;
                show.Lights[i] = light;
            }

            Animator animator = player.GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                show.Hands[0] = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                show.Hands[1] = animator.GetBoneTransform(HumanBodyBones.RightHand);
            }

            AudioSource source = show.Root.AddComponent<AudioSource>();
            source.loop = true;
            State.ClassAudio.Apply(source, 0.55f, State.ClassAudio.IsLocalPlayer(player));
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 7f;
            source.maxDistance = 30f;
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            show.Sound = source;
            show.Voice = -1;
            return show;
        }

        // Each high level spell has its own casting voice. Creeping Vines, Entangle, Snare, and Root rustle like leaves.
        private static void Sing(Player player, Show show)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            int voice = player == Player.m_localPlayer ? SkillCast.CastingWild(player)
                : (view != null && view.IsValid() && view.GetZDO() != null ? view.GetZDO().GetInt(VoiceKey, 0) : 0);
            if (voice != show.Voice)
            {
                show.Voice = voice;
                show.Sound.Stop();
                show.Sound.clip = voice > 0 ? WildSounds.Casting(voice) : Rustle();
                State.ClassAudio.Apply(show.Sound, voice > 0 ? 0.85f : 0.55f, State.ClassAudio.IsLocalPlayer(player));
                show.Sound.Play();
            }

            // The sun hum and the wind whistle climb in pitch as the cast builds.
            show.Sound.pitch = voice == 1 || voice == 2 ? 1f + (0.3f * Mathf.Clamp01(show.Age / 3f)) : 1f;
        }

        private static Vector3 HandPoint(Player player, Show show, int side)
        {
            if (show.Hands[side] != null)
            {
                return show.Hands[side].position;
            }

            Transform body = player.transform;
            return body.position + (Vector3.up * 1.25f) + (body.forward * 0.4f) + (body.right * (side == 0 ? -0.28f : 0.28f));
        }

        private static void Update(Player player, Show show)
        {
            float dt = Time.deltaTime;
            show.Age += dt;
            float swell = Mathf.Clamp01(show.Age / 0.35f);
            Vector3 feet = player.transform.position;
            show.Root.transform.position = feet;
            Vector3 left = HandPoint(player, show, 0);
            Vector3 right = HandPoint(player, show, 1);
            show.Lights[0].transform.position = left;
            show.Lights[1].transform.position = right;
            show.Lights[2].transform.position = feet + (Vector3.up * 1f);
            for (int i = 0; i < show.Lights.Length; i++)
            {
                show.Lights[i].intensity = swell * (i == 2 ? 0.8f : 1.2f) * (0.85f + (0.15f * Mathf.Sin((show.Age * 7f) + (i * 2f))));
            }

            // Leaf-green motes lift off both hands.
            show.MoteCarry += dt * 48f * swell;
            while (show.MoteCarry >= 1f)
            {
                show.MoteCarry -= 1f;
                Vector3 at = Random.value < 0.5f ? left : right;
                Vector3 velocity = (Random.insideUnitSphere * 0.3f) + (Vector3.up * Random.Range(0.2f, 0.6f));
                Color color = Color.Lerp(new Color(0.1f, 0.8f, 0.4f, 0.9f), new Color(0.55f, 1f, 0.3f, 0.95f), Random.value);
                StormArt.Emit(show.Motes, at + (Random.insideUnitSphere * 0.06f), velocity, Random.Range(0.05f, 0.12f), Random.Range(0.6f, 1.2f), color);
            }

            // Three wisps wind up around the body from the ground.
            show.WispCarry += dt * 90f * swell;
            while (show.WispCarry >= 1f)
            {
                show.WispCarry -= 1f;
                int strand = Random.Range(0, 3);
                float climb = Mathf.Repeat((show.Age * 0.75f) + (strand / 3f), 1f);
                float angle = (show.Age * 4.5f) + (strand * 2.094f);
                float wide = 0.75f - (climb * 0.3f);
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * wide, 0.1f + (climb * 1.8f), Mathf.Sin(angle) * wide);
                StormArt.Emit(show.Wisps, at + (Random.insideUnitSphere * 0.03f), Vector3.up * 0.1f, Random.Range(0.06f, 0.12f), 0.45f, new Color(0.2f, 0.95f, 0.45f, 0.75f));
            }
        }

        /// <summary>
        /// Wraps generated samples in a clip.
        /// </summary>
        /// <param name="name">Clip name.</param>
        /// <param name="data">Mono samples.</param>
        /// <param name="rate">Samples per second.</param>
        /// <returns>The clip.</returns>
        internal static AudioClip Clip(string name, float[] data, int rate)
        {
            int read = 0;
            return AudioClip.Create(name, data.Length, 1, rate, false, delegate (float[] buffer)
            {
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = data[read % data.Length];
                    read++;
                }
            });
        }

        // A soft looping rustle of leaves.
        private static AudioClip Rustle()
        {
            if (rustle != null)
            {
                return rustle;
            }

            const int rate = 22050;
            float[] data = new float[rate * 2];
            System.Random random = new System.Random(29);
            float low = 0f;
            float grain = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float noise = (float)((random.NextDouble() * 2.0) - 1.0);
                if (random.NextDouble() < 0.0022)
                {
                    grain = 0.3f + (0.7f * (float)random.NextDouble());
                }

                grain *= 0.997f;
                low = Mathf.Lerp(low, noise, 0.3f);
                float edge = Mathf.Clamp01(t / 0.05f) * Mathf.Clamp01((2f - t) / 0.05f);
                data[i] = (noise - low) * (0.05f + (grain * 0.35f)) * edge;
            }

            rustle = Clip("vc_grove_rustle", data, rate);
            return rustle;
        }
    }
}
