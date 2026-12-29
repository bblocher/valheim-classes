using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Quiet looping inscription sounds: a light stone etching while Inscribe Rune of Revive runs,
    /// and a soft pen on paper while Inscribe Scroll of Revive runs. The caster's state is written to
    /// the caster's ZDO, the same way Wizard cast loops are shared, so nearby players hear it too.
    /// The loop stops when the inscription finishes, is interrupted, or the caster leaves.
    /// </summary>
    internal static class InscribeSounds
    {
        /// <summary>No inscription is running.</summary>
        internal const int KindNone = 0;

        /// <summary>Inscribe Rune of Revive is running.</summary>
        internal const int KindRune = 1;

        /// <summary>Inscribe Scroll of Revive is running.</summary>
        internal const int KindScroll = 2;

        private const string StateKey = "vc_inscribe_sound";
        private const int Rate = 22050;
        private const float LoopSeconds = 4f;
        private const float FadeInSeconds = 0.15f;
        private const float FadeOutSeconds = 0.2f;
        private const float RuneVolume = 0.28f;
        private const float ScrollVolume = 0.24f;

        private sealed class Loop
        {
            public GameObject Root;
            public AudioSource Source;
            public int Kind;
            public bool Local;
            public float Gain;
            public bool Stopping;
        }

        private static readonly Dictionary<int, Loop> loops = new Dictionary<int, Loop>();
        private static readonly List<int> gone = new List<int>();
        private static readonly List<int> fading = new List<int>();
        private static AudioClip runeClip;
        private static AudioClip scrollClip;
        private static int lastWritten = -1;
        private static long lastWriter;

        /// <summary>
        /// Shares the local player's inscription state and starts or stops inscription loops on every visible player.
        /// Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            SyncLocal();
            float dt = Time.deltaTime;
            gone.Clear();
            foreach (KeyValuePair<int, Loop> pair in loops)
            {
                gone.Add(pair.Key);
            }

            if (Player.m_localPlayer != null || ZNet.instance != null)
            {
                List<Player> players = Player.GetAllPlayers();
                for (int i = 0; i < players.Count; i++)
                {
                    Player player = players[i];
                    if (player == null)
                    {
                        continue;
                    }

                    int kind = ReadKind(player);
                    int key = player.GetInstanceID();
                    Loop loop;
                    loops.TryGetValue(key, out loop);
                    if (kind == KindNone)
                    {
                        if (loop != null)
                        {
                            loop.Stopping = true;
                        }

                        continue;
                    }

                    if (loop != null && (loop.Root == null || loop.Kind != kind || loop.Stopping))
                    {
                        if (loop.Root != null)
                        {
                            Object.Destroy(loop.Root);
                        }

                        loops.Remove(key);
                        loop = null;
                    }

                    if (loop == null)
                    {
                        loop = Start(player, kind);
                        if (loop == null)
                        {
                            continue;
                        }

                        loops[key] = loop;
                    }

                    gone.Remove(key);
                    loop.Root.transform.position = player.transform.position + (Vector3.up * 1.1f);
                    loop.Gain = Mathf.Min(1f, loop.Gain + (dt / FadeInSeconds));
                    ClassAudio.Apply(loop.Source, BaseVolume(kind) * loop.Gain, loop.Local);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                Loop loop = loops[gone[i]];
                if (loop != null)
                {
                    loop.Stopping = true;
                }
            }

            FadeStopped(dt);
        }

        private static void FadeStopped(float dt)
        {
            fading.Clear();
            foreach (KeyValuePair<int, Loop> pair in loops)
            {
                Loop loop = pair.Value;
                if (loop == null || loop.Root == null)
                {
                    fading.Add(pair.Key);
                    continue;
                }

                if (!loop.Stopping)
                {
                    continue;
                }

                loop.Gain -= dt / FadeOutSeconds;
                if (loop.Gain <= 0f)
                {
                    Object.Destroy(loop.Root);
                    fading.Add(pair.Key);
                    continue;
                }

                ClassAudio.Apply(loop.Source, BaseVolume(loop.Kind) * loop.Gain, loop.Local);
            }

            for (int i = 0; i < fading.Count; i++)
            {
                loops.Remove(fading[i]);
            }
        }

        private static float BaseVolume(int kind)
        {
            return kind == KindRune ? RuneVolume : ScrollVolume;
        }

        private static void SyncLocal()
        {
            Player local = Player.m_localPlayer;
            if (local == null)
            {
                lastWritten = -1;
                return;
            }

            ZNetView view = local.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            if (zdo == null)
            {
                return;
            }

            int kind = local.IsDead() ? KindNone : SkillCast.LocalScribeKind();
            if (lastWriter != local.GetPlayerID())
            {
                lastWriter = local.GetPlayerID();
                lastWritten = -1;
            }

            if (kind != lastWritten || zdo.GetInt(StateKey, 0) != kind)
            {
                zdo.Set(StateKey, kind);
                lastWritten = kind;
            }
        }

        private static int ReadKind(Player player)
        {
            if (player.IsDead())
            {
                return KindNone;
            }

            if (player == Player.m_localPlayer)
            {
                return SkillCast.LocalScribeKind();
            }

            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || view.GetZDO() == null)
            {
                return KindNone;
            }

            int kind = view.GetZDO().GetInt(StateKey, 0);
            return kind == KindRune || kind == KindScroll ? kind : KindNone;
        }

        private static Loop Start(Player player, int kind)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return null;
            }

            AudioClip clip = kind == KindRune ? RuneClip() : ScrollClip();
            if (clip == null)
            {
                return null;
            }

            Loop loop = new Loop();
            loop.Kind = kind;
            loop.Local = ClassAudio.IsLocalPlayer(player);
            loop.Root = new GameObject(kind == KindRune ? "vc-inscribe-rune-sound" : "vc-inscribe-scroll-sound");
            loop.Root.transform.position = player.transform.position + (Vector3.up * 1.1f);
            AudioSource source = loop.Root.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = 14f;
            ClassAudio.RouteSfxMixer(source);
            ClassAudio.Apply(source, 0f, loop.Local);
            source.Play();
            loop.Source = source;
            return loop;
        }

        private static AudioClip RuneClip()
        {
            if (runeClip == null)
            {
                runeClip = Build(true);
            }

            return runeClip;
        }

        private static AudioClip ScrollClip()
        {
            if (scrollClip == null)
            {
                scrollClip = Build(false);
            }

            return scrollClip;
        }

        // A run of short strokes with brief pauses, like a hand etching or writing a line and moving on.
        // The stone is a gritty, mid-high scrape with a faint grainy chatter; the pen is a lighter, higher,
        // smoother scratch. Both are band-limited noise, normalized well below full scale, and crossfaded
        // at the seam so the loop repeats without a click.
        private static AudioClip Build(bool stone)
        {
            int length = (int)(Rate * LoopSeconds);
            int fade = (int)(Rate * 0.08f);
            float[] data = new float[length + fade];
            System.Random rng = new System.Random(stone ? 4071 : 9133);

            float low = 0f;
            float band = 0f;
            float slow = 0f;
            float strokeLeft = 0f;
            float strokeLength = 0.2f;
            float pauseLeft = 0.05f;
            float strokeAge = 0f;
            float direction = 1f;

            for (int i = 0; i < data.Length; i++)
            {
                float dt = 1f / Rate;
                float env = 0f;
                if (strokeLeft > 0f)
                {
                    strokeAge += dt;
                    float p = Mathf.Clamp01(strokeAge / strokeLength);
                    env = Mathf.Sin(Mathf.PI * p);
                    env *= 0.75f + (0.25f * Mathf.Sin(2f * Mathf.PI * (stone ? 38f : 23f) * strokeAge * direction));
                    strokeLeft -= dt;
                    if (strokeLeft <= 0f)
                    {
                        pauseLeft = (stone ? 0.05f : 0.04f) + ((float)rng.NextDouble() * (stone ? 0.12f : 0.1f));
                    }
                }
                else
                {
                    pauseLeft -= dt;
                    if (pauseLeft <= 0f)
                    {
                        strokeLength = (stone ? 0.14f : 0.1f) + ((float)rng.NextDouble() * (stone ? 0.26f : 0.22f));
                        strokeLeft = strokeLength;
                        strokeAge = 0f;
                        direction = rng.NextDouble() < 0.5 ? 1f : 1.3f;
                    }
                }

                float white = ((float)rng.NextDouble() * 2f) - 1f;
                float cutoff = stone ? 2600f : 4200f;
                float f = 2f * Mathf.Sin(Mathf.PI * cutoff / Rate);
                float high = white - low - (0.9f * band);
                band += f * high;
                low += f * band;
                // Remove the low rumble so only the light scrape remains.
                slow += 0.12f * (band - slow);
                float sample = band - slow;

                if (stone)
                {
                    sample *= 0.8f + (0.2f * Mathf.Sin(2f * Mathf.PI * 170f * i / Rate));
                }

                data[i] = sample * env;
            }

            for (int i = 0; i < fade; i++)
            {
                float a = i / (float)fade;
                data[i] = (data[i] * a) + (data[length + i] * (1f - a));
            }

            float peak = 0.0001f;
            for (int i = 0; i < length; i++)
            {
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }

            float[] loop = new float[length];
            float scale = 0.6f / peak;
            for (int i = 0; i < length; i++)
            {
                loop[i] = Mathf.Clamp(data[i] * scale, -1f, 1f);
            }

            return GroveCastVfx.Clip(stone ? "vc_inscribe_stone" : "vc_inscribe_pen", loop, Rate);
        }
    }
}
