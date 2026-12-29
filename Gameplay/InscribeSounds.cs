using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Quiet looping inscription sounds: light chisel taps on stone while Inscribe Rune of Revive runs,
    /// and slow, soft quill strokes on paper while Inscribe Scroll of Revive runs. The caster's state is written to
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
            source.pitch = 1f;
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
                runeClip = BuildRune();
            }

            return runeClip;
        }

        private static AudioClip ScrollClip()
        {
            if (scrollClip == null)
            {
                scrollClip = BuildScroll();
            }

            return scrollClip;
        }

        // Light chisel taps on stone: discrete taps spaced irregularly about 0.4-0.8 s apart, with silence
        // between them. Each tap is a short sharp metal-on-stone click, a brief ringing of a few metal
        // partials, a dull low stone thud, and a small low-passed grit crumble tail. Pitch and volume vary
        // slightly per tap. Taps wrap around the end of the buffer so the loop repeats without a click.
        private static AudioClip BuildRune()
        {
            int length = (int)(Rate * LoopSeconds);
            float[] data = new float[length];
            System.Random rng = new System.Random(4071);

            List<float> taps = new List<float>();
            float first = 0.05f + ((float)rng.NextDouble() * 0.2f);
            taps.Add(first);
            float t = first;
            while (true)
            {
                float gap = 0.4f + ((float)rng.NextDouble() * 0.4f);
                if (t + gap > LoopSeconds + first - 0.4f)
                {
                    break;
                }

                t += gap;
                taps.Add(t);
            }

            int n = (int)(Rate * 0.35f);
            for (int k = 0; k < taps.Count; k++)
            {
                float pitch = 0.92f + ((float)rng.NextDouble() * 0.16f);
                float vol = 0.75f + ((float)rng.NextDouble() * 0.25f);
                float[] white = new float[n];
                for (int i = 0; i < n; i++)
                {
                    white[i] = ((float)rng.NextDouble() * 2f) - 1f;
                }

                float[] click = BandLimit(white, 1200f, 7000f);
                float[] thudNoise = LowPass(white, 900f, 1);
                float[] grit = LowPass(white, 2500f, 1);
                float p1 = (float)rng.NextDouble() * 6.28f;
                float p2 = (float)rng.NextDouble() * 6.28f;
                float p3 = (float)rng.NextDouble() * 6.28f;
                int start = (int)(taps[k] * Rate);
                for (int i = 0; i < n; i++)
                {
                    float tt = i / (float)Rate;
                    float c = click[i] * Mathf.Exp(-tt / 0.0015f);
                    float ring = (Mathf.Sin((2f * Mathf.PI * 2350f * pitch * tt) + p1) * Mathf.Exp(-tt / 0.045f))
                        + (0.6f * Mathf.Sin((2f * Mathf.PI * 3710f * pitch * tt) + p2) * Mathf.Exp(-tt / 0.03f))
                        + (0.35f * Mathf.Sin((2f * Mathf.PI * 5230f * pitch * tt) + p3) * Mathf.Exp(-tt / 0.02f));
                    ring *= Mathf.Min(1f, tt / 0.0008f);
                    float thud = (Mathf.Sin(2f * Mathf.PI * 190f * pitch * tt) * Mathf.Exp(-tt / 0.025f))
                        + (0.5f * thudNoise[i] * Mathf.Exp(-tt / 0.012f));
                    float crumble = grit[i] * Mathf.Exp(-tt / 0.06f) * Mathf.Min(1f, tt / 0.004f);
                    data[(start + i) % length] += vol * ((0.9f * c) + (0.35f * ring) + (0.8f * thud) + (0.35f * crumble));
                }
            }

            return GroveCastVfx.Clip("vc_inscribe_stone", Normalize(data, 0.6f), Rate);
        }

        // Slow, soft quill strokes on paper: broadband noise with a gentle two-pole low-pass (no resonance)
        // and the rumble removed. Each stroke lasts about 0.3-0.7 s with a soft raised-cosine attack and
        // release, short gaps inside a word and longer gaps between words. Only slow pressure variation
        // (under 5 Hz) shapes a stroke, so nothing modulates in the insect-like 10-40 Hz range.
        private static AudioClip BuildScroll()
        {
            int length = (int)(Rate * LoopSeconds);
            float[] data = new float[length];
            System.Random rng = new System.Random(9133);

            float t = 0.1f;
            int word = 0;
            while (true)
            {
                float strokeLength = 0.3f + ((float)rng.NextDouble() * 0.4f);
                if (t + strokeLength > LoopSeconds - 0.15f)
                {
                    break;
                }

                WriteStroke(data, rng, t, strokeLength);
                t += strokeLength;
                word++;
                if (word >= 2 + rng.Next(2))
                {
                    t += 0.3f + ((float)rng.NextDouble() * 0.25f);
                    word = 0;
                }
                else
                {
                    t += 0.08f + ((float)rng.NextDouble() * 0.08f);
                }
            }

            return GroveCastVfx.Clip("vc_inscribe_pen", Normalize(data, 0.5f), Rate);
        }

        private static void WriteStroke(float[] data, System.Random rng, float startSeconds, float strokeLength)
        {
            int length = data.Length;
            int n = (int)(strokeLength * Rate);
            float[] white = new float[n];
            for (int i = 0; i < n; i++)
            {
                white[i] = ((float)rng.NextDouble() * 2f) - 1f;
            }

            float[] paper = LowPass(BandLimit(white, 250f, 0f), 2200f, 2);
            float pressure = 1.5f + ((float)rng.NextDouble() * 2f);
            float phase = (float)rng.NextDouble() * 6.28f;
            float vol = 0.7f + ((float)rng.NextDouble() * 0.3f);
            int start = (int)(startSeconds * Rate);
            for (int i = 0; i < n; i++)
            {
                float tt = i / (float)Rate;
                float env = Raised(tt / 0.07f) * Raised((strokeLength - tt) / 0.12f);
                env *= 0.8f + (0.2f * Mathf.Sin((2f * Mathf.PI * pressure * tt) + phase));
                data[(start + i) % length] += vol * paper[i] * env;
            }
        }

        // Raised-cosine ramp from 0 to 1 as x goes from 0 to 1, flat outside.
        private static float Raised(float x)
        {
            x = Mathf.Clamp01(x);
            return 0.5f - (0.5f * Mathf.Cos(Mathf.PI * x));
        }

        private static float[] LowPass(float[] input, float cutoff, int poles)
        {
            float[] y = (float[])input.Clone();
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);
            for (int p = 0; p < poles; p++)
            {
                float s = 0f;
                for (int i = 0; i < y.Length; i++)
                {
                    s += a * (y[i] - s);
                    y[i] = s;
                }
            }

            return y;
        }

        // One-pole high-pass above lowCut, then optionally a one-pole low-pass below highCut (0 skips it).
        private static float[] BandLimit(float[] input, float lowCut, float highCut)
        {
            float[] low = LowPass(input, lowCut, 1);
            float[] y = new float[input.Length];
            for (int i = 0; i < y.Length; i++)
            {
                y[i] = input[i] - low[i];
            }

            return highCut > 0f ? LowPass(y, highCut, 1) : y;
        }

        private static float[] Normalize(float[] data, float peak)
        {
            float max = 0.0001f;
            for (int i = 0; i < data.Length; i++)
            {
                max = Mathf.Max(max, Mathf.Abs(data[i]));
            }

            float scale = peak / max;
            float[] result = new float[data.Length];
            for (int i = 0; i < data.Length; i++)
            {
                result[i] = Mathf.Clamp(data[i] * scale, -1f, 1f);
            }

            return result;
        }
    }
}
