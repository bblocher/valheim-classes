using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx.Configuration;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    // Continuous layered Bard music. Each held song loops its own part of one shared piece, and every part
    // on every machine sits at the same place in that piece, taken from world time.
    internal static class BardLayers
    {
        private const float Volume = 0.5f;
        private const float FadeIn = 1.5f;
        private const float FadeOut = 2f;
        private const double Lead = 0.1;
        // World time may wander this far from the audio clock before the parts jump to catch up.
        private const double Resync = 0.75;

        private sealed class Layer
        {
            public Player Bard;
            public GameObject Root;
            public AudioSource Source;
            public bool Local;
            public bool Wanted;
            public float Gain;
            public float Applied = -1f;
        }

        private static ConfigEntry<bool> setting;
        private static readonly Dictionary<string, Layer> layers = new Dictionary<string, Layer>();
        private static readonly List<string> drop = new List<string>();
        private static readonly Dictionary<string, Task<float[]>> renders = new Dictionary<string, Task<float[]>>();
        private static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private static int warmed;
        private static bool anchored;
        private static double offset;
        private static float share = 1f;

        internal static void Bind(ConfigFile config)
        {
            setting = config.Bind("Bard", "LayeredMusic", true, "Bard songs play continuous, layered parts of one shared piece. Set to false to use the older short melodies instead.");
        }

        internal static bool Enabled
        {
            get { return setting == null || setting.Value; }
        }

        internal static void Sync(bool visible)
        {
            foreach (Layer l in layers.Values)
            {
                l.Wanted = false;
            }

            if (!visible || !Enabled)
            {
                return;
            }

            Warm();
            CheckClock();
            List<BardKit.Heard> all = BardKit.All;
            for (int i = 0; i < all.Count; i++)
            {
                BardKit.Heard h = all[i];
                if (h.Bard == null)
                {
                    continue;
                }

                string id = h.Song.Button;
                string slot = h.Bard.GetInstanceID() + ":" + id;
                Layer layer;
                if (layers.TryGetValue(slot, out layer) && layer.Source != null)
                {
                    layer.Wanted = true;
                    continue;
                }

                AudioClip clip = Clip(id);
                if (clip != null)
                {
                    layers[slot] = Start(h.Bard, id, clip);
                }
            }
        }

        internal static void Tick()
        {
            if (layers.Count == 0)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            int live = 0;
            foreach (Layer l in layers.Values)
            {
                if (l.Wanted && l.Bard != null && Player.m_localPlayer != null
                    && (l.Bard.transform.position - Player.m_localPlayer.transform.position).sqrMagnitude < 900f)
                {
                    live++;
                }
            }

            // Each extra part is turned down a little so a full set stays gentle.
            share = Mathf.MoveTowards(share, 1f / Mathf.Pow(Mathf.Max(1, live), 0.3f), dt * 0.5f);
            drop.Clear();
            foreach (KeyValuePair<string, Layer> pair in layers)
            {
                Layer l = pair.Value;
                if (l.Source == null || l.Root == null)
                {
                    drop.Add(pair.Key);
                    continue;
                }

                bool on = l.Wanted && l.Bard != null;
                l.Gain = Mathf.MoveTowards(l.Gain, on ? 1f : 0f, dt / (on ? FadeIn : FadeOut));
                if (!on && l.Gain <= 0f)
                {
                    UnityEngine.Object.Destroy(l.Root);
                    drop.Add(pair.Key);
                    continue;
                }

                if (l.Bard != null)
                {
                    l.Root.transform.position = l.Bard.transform.position + (Vector3.up * 1.4f);
                }

                float volume = Volume * share * l.Gain * l.Gain;
                if (Mathf.Abs(volume - l.Applied) > 0.002f)
                {
                    l.Applied = volume;
                    ClassAudio.ApplyBardMusic(l.Source, volume, l.Local);
                }            }

            for (int i = 0; i < drop.Count; i++)
            {
                layers.Remove(drop[i]);
            }

            if (layers.Count == 0)
            {
                anchored = false;
            }
        }

        // Parts on this machine follow the audio clock, so they stay locked to each other. The audio clock is
        // tied to world time when the first part starts, and again only if world time jumps.
        private static void CheckClock()
        {
            double now = BardKit.Clock - AudioSettings.dspTime;
            if (!anchored)
            {
                offset = now;
                anchored = true;
                return;
            }

            if (Math.Abs(now - offset) > Resync)
            {
                offset = now;
                foreach (Layer l in layers.Values)
                {
                    if (l.Source != null)
                    {
                        l.Source.Stop();
                        Schedule(l);
                    }
                }
            }
        }

        private static Layer Start(Player bard, string id, AudioClip clip)
        {
            Layer l = new Layer { Bard = bard, Local = ClassAudio.IsLocalPlayer(bard), Wanted = true };
            l.Root = new GameObject("vc-bard-layer-" + id);
            l.Root.transform.position = bard.transform.position + (Vector3.up * 1.4f);
            AudioSource source = l.Root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.loop = true;
            source.pitch = 1f;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 6f;
            source.maxDistance = 30f;
            ClassAudio.RouteSfxMixer(source);
            ClassAudio.ApplyBardMusic(source, 0f, l.Local);
            l.Source = source;
            Schedule(l);
            return l;
        }

        private static void Schedule(Layer l)
        {
            double at = AudioSettings.dspTime + Lead;
            double place = (at + offset) % BardStems.Seconds;
            if (place < 0)
            {
                place += BardStems.Seconds;
            }

            int sample = Math.Min(BardStems.Length - 1, (int)(place * BardStems.Rate));
            l.Source.timeSamples = sample;
            l.Source.PlayScheduled(at);
        }

        private static void Warm()
        {
            if (warmed >= BardStems.Ids.Length)
            {
                return;
            }

            if (warmed == 0)
            {
                bool any = false;
                List<Player> players = GameRefs.Players;
                for (int i = 0; i < players.Count; i++)
                {
                    any |= players[i] != null && ClassSave.GetClassId(players[i]) == "bard";
                }

                if (!any)
                {
                    return;
                }
            }
            else if (!Render(BardStems.Ids[warmed - 1]).IsCompleted)
            {
                return;
            }

            Render(BardStems.Ids[warmed++]);
        }

        private static Task<float[]> Render(string id)
        {
            Task<float[]> task;
            if (!renders.TryGetValue(id, out task))
            {
                task = Task.Run(() => BardStems.Render(id));
                renders[id] = task;
            }

            return task;
        }

        private static AudioClip Clip(string id)
        {
            AudioClip clip;
            if (clips.TryGetValue(id, out clip) && clip != null)
            {
                return clip;
            }

            Task<float[]> task = Render(id);
            if (!task.IsCompleted || task.IsFaulted || task.Result == null)
            {
                return null;
            }

            clip = GroveCastVfx.Clip("vc_bard_layer_" + id, task.Result, BardStems.Rate);
            clips[id] = clip;
            return clip;
        }
    }
}
