using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Procedural organic dark/necrotic sound effects for all Necromancer attacking spells
    /// and Grim Possession, synchronized over ZRoutedRpc and routed through ClassAudio
    /// so Self and Others volume settings (0% - 200%) apply cleanly.
    /// </summary>
    public static class NecromancerSounds
    {
        public const int KindGrimMoan = 1;
        public const int KindLifetapCast = 2;
        public const int KindLifetapHit = 3;
        public const int KindInfectCast = 4;
        public const int KindInfectHit = 5;
        public const int KindCurseCast = 6;
        public const int KindCurseHit = 7;
        public const int KindPossessionCast = 8;
        public const int KindPossessionHit = 9;
        public const int KindDrainCast = 10;
        public const int KindDrainTick = 11;
        public const int KindVampiricCast = 12;
        public const int KindVampiricHit = 13;
        public const int KindCremationCast = 14;
        public const int KindPainChain = 15;
        public const int KindBloodTetherCreate = 16;

        private const int Rate = 22050;
        private const string RpcName = "VC_NecroSfx";
        private static readonly Dictionary<int, AudioClip> cache = new Dictionary<int, AudioClip>();
        private static ZRoutedRpc listening;

        /// <summary>
        /// Registers the Necromancer SFX network RPC on the current ZRoutedRpc instance.
        /// </summary>
        public static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<int, Vector3, float, float>(RpcName, OnRpc);
        }

        /// <summary>
        /// Broadcasts a Necromancer sound effect to all nearby clients (including the caster)
        /// so each client applies its own Self or Others ClassAudio volume multiplier.
        /// </summary>
        /// <param name="kind">One of the Kind* constants on NecromancerSounds.</param>
        /// <param name="at">World position where the sound plays.</param>
        /// <param name="volume">Baseline volume before ClassAudio scaling.</param>
        /// <param name="maxDistance">Maximum 3D audible distance in meters.</param>
        public static void Broadcast(int kind, Vector3 at, float volume, float maxDistance = 32f)
        {
            Register();
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, RpcName, kind, at, volume, maxDistance);
                return;
            }

            PlayLocal(kind, at, volume, maxDistance, true);
        }

        /// <summary>
        /// Plays a Necromancer sound effect on this client only, scaled by Self or Others ClassAudio volume.
        /// </summary>
        /// <param name="kind">One of the Kind* constants on NecromancerSounds.</param>
        /// <param name="at">World position where the sound plays.</param>
        /// <param name="volume">Baseline volume before ClassAudio scaling.</param>
        /// <param name="maxDistance">Maximum 3D audible distance in meters.</param>
        /// <param name="isLocalPlayer">True when the sound belongs to the local player.</param>
        public static void PlayLocal(int kind, Vector3 at, float volume, float maxDistance, bool isLocalPlayer)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            if (ClassAudio.ScaleFor(isLocalPlayer) <= 0.0001f)
            {
                return;
            }

            AudioClip clip = ClipFor(kind);
            if (clip == null)
            {
                return;
            }

            GameObject go = new GameObject("vc_necro_sfx");
            go.transform.position = at;
            AudioSource source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 5f;
            source.maxDistance = maxDistance;
            source.pitch = Random.Range(0.95f, 1.05f);
            ClassAudio.RouteSfxMixer(source);
            ClassAudio.Apply(source, volume, isLocalPlayer);
            source.Play();
            Object.Destroy(go, clip.length + 0.25f);
        }

        private static void OnRpc(long sender, int kind, Vector3 at, float volume, float maxDistance)
        {
            PlayLocal(kind, at, volume, maxDistance, ClassAudio.IsLocalSender(sender));
        }

        private static AudioClip ClipFor(int kind)
        {
            AudioClip clip;
            if (cache.TryGetValue(kind, out clip) && clip != null)
            {
                return clip;
            }

            clip = BuildClip(kind);
            if (clip != null)
            {
                cache[kind] = clip;
            }

            return clip;
        }

        private struct Pink
        {
            private float b0, b1, b2, b3, b4, b5, b6;

            public float Next(System.Random rng)
            {
                float w = ((float)rng.NextDouble() * 2f) - 1f;
                b0 = (0.99886f * b0) + (w * 0.0555179f);
                b1 = (0.99332f * b1) + (w * 0.0750759f);
                b2 = (0.96900f * b2) + (w * 0.1538520f);
                b3 = (0.86650f * b3) + (w * 0.3104856f);
                b4 = (0.55000f * b4) + (w * 0.5329522f);
                b5 = (-0.7616f * b5) - (w * 0.0168980f);
                float o = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + (w * 0.5362f)) * 0.11f;
                b6 = w * 0.115926f;
                return o;
            }
        }

        private struct Svf
        {
            private float low;
            private float band;

            public void Step(float input, float freq, float q, out float lp, out float bp, out float hp)
            {
                float f = Mathf.Clamp(2f * Mathf.Sin(Mathf.PI * Mathf.Min(freq, Rate * 0.42f) / Rate), 0.0005f, 1.35f);
                float damp = 1f / Mathf.Max(0.55f, q);
                low += f * band;
                hp = input - low - (damp * band);
                band += f * hp;
                lp = low;
                bp = band;
            }
        }

        private static AudioClip BuildClip(int kind)
        {
            switch (kind)
            {
                case KindGrimMoan:
                    return BuildGrimWail();
                case KindLifetapCast:
                    return BuildLifetapCast();
                case KindLifetapHit:
                    return BuildLifetapHit();
                case KindInfectCast:
                    return BuildInfectCast();
                case KindInfectHit:
                    return BuildInfectHit();
                case KindCurseCast:
                    return BuildCurseCast();
                case KindCurseHit:
                    return BuildCurseHit();
                case KindPossessionCast:
                    return BuildPossessionCast();
                case KindPossessionHit:
                    return BuildPossessionHit();
                case KindDrainCast:
                    return BuildDrainCast();
                case KindDrainTick:
                    return BuildDrainTick();
                case KindVampiricCast:
                    return BuildVampiricCast();
                case KindVampiricHit:
                    return BuildVampiricHit();
                case KindCremationCast:
                    return BuildCremationCast();
                case KindPainChain:
                    return BuildPainChain();
                case KindBloodTetherCreate:
                    return BuildBloodTetherCreate();
                default:
                    return null;
            }
        }

        // Low ghostly moan: resonant hollow vocal-tract formants excited by filtered pink/brown noise
        // with slow airy breath modulation and a haunting downward pitch sigh.
        private static AudioClip BuildGrimMoan()
        {
            float seconds = 2.2f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(6201);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();
            Svf f3 = new Svf();
            float drift = 0f;
            float brown = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                brown = Mathf.Clamp((brown * 0.96f) + (p * 0.25f), -1f, 1f);
                drift += ((((float)rng.NextDouble() * 2f) - 1f) - drift) * 0.00055f;

                // Slow eerie downward vocal sweep: starts ~185 Hz, sighs down to ~132 Hz.
                float sway = Mathf.Sin(t * 2.4f) * 8f + (drift * 22f);
                float form1 = Mathf.Lerp(182f, 130f, u * u) + sway;
                float form2 = Mathf.Lerp(355f, 255f, u) + (sway * 1.4f);
                float form3 = Mathf.Lerp(780f, 540f, u) + (drift * 90f);

                float l1, b1, h1, l2, b2, h2, l3, b3, h3;
                f1.Step(p + (brown * 0.7f), form1, 7.5f, out l1, out b1, out h1);
                f2.Step(p, form2, 6.2f, out l2, out b2, out h2);
                f3.Step(p, form3, 3.4f, out l3, out b3, out h3);

                // Smooth haunt envelope: slow swell in, gentle quiver, long airy fade.
                float attack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.42f));
                float decay = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((u - 0.36f) / 0.64f));
                float breath = 0.84f + (0.16f * Mathf.Sin(t * 4.2f));
                raw[i] = ((b1 * 0.72f) + (b2 * 0.44f) + (b3 * 0.16f) + (l1 * 0.28f)) * attack * decay * breath;
            }

            return Normalize("vc_necro_grim_moan", raw, 0.90f);
        }

        // Lifetap Cast: dark raspy necrotic shadow-draw whoosh.
        private static AudioClip BuildLifetapCast()
        {
            float seconds = 0.58f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(2011);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(210f, 640f, u), 3.2f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(950f, 420f, u), 2.4f, out l2, out b2, out h2);
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.06f)) * Mathf.Pow(1f - u, 1.35f);
                raw[i] = ((b1 * 0.65f) + (b2 * 0.35f) + (l1 * 0.28f)) * env;
            }

            return Normalize("vc_necro_lifetap_cast", raw, 0.82f);
        }

        // Lifetap Hit: hollow crimson siphon thump + wet life-pull hiss.
        private static AudioClip BuildLifetapHit()
        {
            float seconds = 0.65f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(2012);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(150f, 75f, u), 2.8f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(540f, 1180f, u), 3.6f, out l2, out b2, out h2);
                float thump = Mathf.Exp(-t * 14f) * l1 * 1.4f;
                float pull = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.05f)) * Mathf.Pow(1f - u, 1.5f) * ((b1 * 0.4f) + (b2 * 0.55f));
                raw[i] = thump + pull;
            }

            return Normalize("vc_necro_lifetap_hit", raw, 0.84f);
        }

        // Infect Cast: viscous bubbling blight lob + wet plague hiss.
        private static AudioClip BuildInfectCast()
        {
            float seconds = 0.62f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(1101);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float bubble = 0.55f + (0.45f * Mathf.Sin(t * 58f + Mathf.Sin(t * 19f) * 2.5f));
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, 260f + (bubble * 240f), 4.2f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(1100f, 1850f, u), 2.0f, out l2, out b2, out h2);
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.05f)) * Mathf.Pow(1f - u, 1.3f);
                raw[i] = ((b1 * 0.68f * bubble) + (b2 * 0.30f) + (l1 * 0.25f)) * env;
            }

            return Normalize("vc_necro_infect_cast", raw, 0.82f);
        }

        // Infect Hit: acidic ooze splatter + sizzling pestilent burst.
        private static AudioClip BuildInfectHit()
        {
            float seconds = 0.72f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(1102);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float w = ((float)rng.NextDouble() * 2f) - 1f;
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(320f, 130f, u), 3.0f, out l1, out b1, out h1);
                f2.Step(w, Mathf.Lerp(2600f, 1200f, u), 1.8f, out l2, out b2, out h2);
                float splat = Mathf.Exp(-t * 16f) * (b1 + l1) * 1.15f;
                float sizzle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.03f)) * Mathf.Pow(1f - u, 1.6f) * (b2 * 0.45f + b1 * 0.35f);
                raw[i] = splat + sizzle;
            }

            return Normalize("vc_necro_infect_hit", raw, 0.85f);
        }

        // Curse Cast: sinister whispered hex incantation + dry bone rattle.
        private static AudioClip BuildCurseCast()
        {
            float seconds = 0.68f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(1601);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(310f, 195f, u), 5.5f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(1450f, 820f, u), 3.8f, out l2, out b2, out h2);
                float flutter = 0.72f + (0.28f * Mathf.Sin(t * 34f));
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.08f)) * Mathf.Pow(1f - u, 1.4f);
                raw[i] = ((b1 * 0.64f) + (b2 * 0.38f * flutter)) * env;
            }

            return Normalize("vc_necro_curse_cast", raw, 0.80f);
        }

        // Curse Hit: ominous low dread-snap + dark hollow resonance.
        private static AudioClip BuildCurseHit()
        {
            float seconds = 0.82f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(1602);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(165f, 108f, u), 7.2f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(680f, 410f, u), 5.8f, out l2, out b2, out h2);
                float snap = Mathf.Exp(-t * 22f) * (h2 * 0.45f + l1 * 0.9f);
                float dread = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.04f)) * Mathf.Pow(1f - u, 1.65f) * ((b1 * 0.72f) + (b2 * 0.32f));
                raw[i] = snap + dread;
            }

            return Normalize("vc_necro_curse_hit", raw, 0.84f);
        }

        // Possession Cast: eerie spirit-projection wind whoosh.
        private static AudioClip BuildPossessionCast()
        {
            float seconds = 0.85f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(3001);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(220f, 480f, Mathf.Sin(u * Mathf.PI)), 5.8f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(620f, 1120f, u), 3.6f, out l2, out b2, out h2);
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.12f)) * Mathf.Pow(1f - u, 1.35f);
                raw[i] = ((b1 * 0.65f) + (b2 * 0.34f) + (l1 * 0.22f)) * env;
            }

            return Normalize("vc_necro_possess_cast", raw, 0.82f);
        }

        // Possession Hit: hollow spectral latch + cold soul-grip gasp.
        private static AudioClip BuildPossessionHit()
        {
            float seconds = 0.92f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(3002);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(240f, 140f, u), 6.8f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(520f, 290f, u), 5.2f, out l2, out b2, out h2);
                float latch = Mathf.Exp(-t * 16f) * l1 * 1.15f;
                float gasp = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.09f)) * Mathf.Pow(1f - u, 1.55f) * ((b1 * 0.68f) + (b2 * 0.42f));
                raw[i] = latch + gasp;
            }

            return Normalize("vc_necro_possess_hit", raw, 0.84f);
        }

        // Draining Essence Cast: deep necrotic vortex lock-on whoosh.
        private static AudioClip BuildDrainCast()
        {
            float seconds = 0.78f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(4301);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(145f, 340f, u), 4.8f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(420f, 890f, u), 3.4f, out l2, out b2, out h2);
                float swirl = 0.78f + (0.22f * Mathf.Sin(t * 28f));
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.08f)) * Mathf.Pow(1f - u, 1.25f);
                raw[i] = ((b1 * 0.64f) + (b2 * 0.36f) + (l1 * 0.32f)) * swirl * env;
            }

            return Normalize("vc_necro_drain_cast", raw, 0.82f);
        }

        // Draining Essence Tick: subtle dark pulsing essence-siphon throb.
        private static AudioClip BuildDrainTick()
        {
            float seconds = 0.44f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(4302);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(180f, 290f, u), 4.6f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(560f, 840f, u), 3.2f, out l2, out b2, out h2);
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.07f)) * Mathf.Pow(1f - u, 1.45f);
                raw[i] = ((b1 * 0.60f) + (b2 * 0.32f) + (l1 * 0.28f)) * env;
            }

            return Normalize("vc_necro_drain_tick", raw, 0.72f);
        }

        // Vampiric Touch Cast: sharp cold shadow-thrust rush.
        private static AudioClip BuildVampiricCast()
        {
            float seconds = 0.48f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(5701);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(260f, 880f, u), 2.8f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(1250f, 620f, u), 2.4f, out l2, out b2, out h2);
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.04f)) * Mathf.Pow(1f - u, 1.4f);
                raw[i] = ((b1 * 0.58f) + (b2 * 0.42f)) * env;
            }

            return Normalize("vc_necro_vamp_cast", raw, 0.84f);
        }

        // Vampiric Touch Hit: visceral deep life-rending dark crunch + crimson siphon rush.
        private static AudioClip BuildVampiricHit()
        {
            float seconds = 0.86f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(5702);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(135f, 68f, u), 2.6f, out l1, out b1, out h1);
                f2.Step(p, Mathf.Lerp(420f, 1040f, u), 3.8f, out l2, out b2, out h2);
                float punch = Mathf.Exp(-t * 15f) * (l1 * 1.65f + h2 * 0.35f);
                float siphon = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.06f)) * Mathf.Pow(1f - u, 1.45f) * ((b1 * 0.46f) + (b2 * 0.56f));
                raw[i] = punch + siphon;
            }

            return Normalize("vc_necro_vamp_hit", raw, 0.90f);
        }

        // Cremation Cast: dark pyre ignition whoosh + crackling necrotic ember spark.
        private static AudioClip BuildCremationCast()
        {
            float seconds = 0.55f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(6601);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float p = pink.Next(rng);
                float w = ((float)rng.NextDouble() * 2f) - 1f;
                float l1, b1, h1, l2, b2, h2;
                f1.Step(p, Mathf.Lerp(190f, 520f, u), 2.2f, out l1, out b1, out h1);
                f2.Step(w, Mathf.Lerp(1600f, 2900f, u), 1.9f, out l2, out b2, out h2);
                float crackle = rng.NextDouble() < 0.008 ? (w * 0.65f) : 0f;
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.05f)) * Mathf.Pow(1f - u, 1.35f);
                raw[i] = ((b1 * 0.55f) + (l1 * 0.35f) + (b2 * 0.28f) + crackle) * env;
            }

            return Normalize("vc_necro_cremate_cast", raw, 0.84f);
        }


        // Pain Distribution cast: metallic chain links rattling, clinking, and tightening.
        private static AudioClip BuildPainChain()
        {
            float seconds = 1.15f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(7315);
            Pink pink = new Pink();
            Svf metal = new Svf();
            Svf scrape = new Svf();

            // Irregular link impacts, closer together as the chain pulls taut.
            float[] hits = { 0.02f, 0.09f, 0.15f, 0.23f, 0.30f, 0.36f, 0.43f, 0.49f, 0.56f, 0.62f, 0.69f, 0.76f, 0.84f, 0.93f };
            float[] hitAge = new float[hits.Length];
            float[] hitFreq = new float[hits.Length];
            float[] hitAmp = new float[hits.Length];
            for (int h = 0; h < hits.Length; h++)
            {
                hitAge[h] = -1f;
                hitFreq[h] = 1450f + ((float)rng.NextDouble() * 1700f) + (h * 35f);
                hitAmp[h] = 0.55f + ((float)rng.NextDouble() * 0.45f);
            }

            float phaseA = 0f;
            float phaseB = 0f;
            float phaseC = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float noise = pink.Next(rng);
                float sample = 0f;
                for (int h = 0; h < hits.Length; h++)
                {
                    if (hitAge[h] < 0f && t >= hits[h])
                    {
                        hitAge[h] = 0f;
                    }

                    if (hitAge[h] < 0f)
                    {
                        continue;
                    }

                    float age = hitAge[h];
                    float env = Mathf.Exp(-age * 28f);
                    float f = hitFreq[h];
                    // Inharmonic metal partials.
                    float ring = (Mathf.Sin(age * f * Mathf.PI * 2f) * 0.55f)
                        + (Mathf.Sin(age * f * 1.47f * Mathf.PI * 2f) * 0.28f)
                        + (Mathf.Sin(age * f * 2.09f * Mathf.PI * 2f) * 0.16f)
                        + (Mathf.Sin(age * f * 2.76f * Mathf.PI * 2f) * 0.08f);
                    float click = age < 0.004f ? noise * (1f - (age / 0.004f)) * 0.8f : 0f;
                    sample += (ring + click) * env * hitAmp[h];
                    hitAge[h] += 1f / Rate;
                }

                // Tightening scrape and low chain tension toward the end.
                float lp, bp, hp;
                scrape.Step(noise, Mathf.Lerp(700f, 1800f, u), 2.2f, out lp, out bp, out hp);
                float tighten = bp * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.35f) / 0.25f)) * Mathf.SmoothStep(1f, 0.15f, u) * 0.35f;
                float tension = Mathf.Sin(t * Mathf.Lerp(90f, 140f, u) * Mathf.PI * 2f) * 0.12f * Mathf.SmoothStep(0f, 1f, u);
                metal.Step(noise, 2400f, 3.5f, out lp, out bp, out hp);
                float rattle = bp * 0.08f * (0.6f + (0.4f * Mathf.Sin(t * 38f)));
                float body = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.02f)) * Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((u - 0.78f) / 0.22f));
                raw[i] = (sample + tighten + tension + rattle) * body;
                phaseA += 0f;
                phaseB += 0f;
                phaseC += 0f;
            }

            return Normalize("vc_necro_pain_chain", raw, 0.88f);
        }

        // Blood Tether creation: sharp wet tear, visceral snap and squelch, then a heavy latching pulse.
        private static AudioClip BuildBloodTetherCreate()
        {
            float seconds = 1.05f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(8841);
            Pink pink = new Pink();
            Svf tear = new Svf();
            Svf wet = new Svf();
            Svf body = new Svf();
            float brown = 0f;
            float ripPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float noise = pink.Next(rng);
                brown = Mathf.Clamp((brown * 0.94f) + (noise * 0.35f), -1f, 1f);

                // Sharp tearing rip: bright noisy burst with a fast downward rip.
                float tearEnv = t < 0.16f ? Mathf.Exp(-t * 14f) * Mathf.SmoothStep(0f, 1f, t / 0.006f) : Mathf.Exp(-(t - 0.16f) * 9f) * 0.35f;
                float lp, bp, hp;
                tear.Step(noise, Mathf.Lerp(3200f, 900f, Mathf.Clamp01(t / 0.18f)), 1.6f, out lp, out bp, out hp);
                ripPhase += (Mathf.Lerp(420f, 140f, Mathf.Clamp01(t / 0.2f)) / Rate) * Mathf.PI * 2f;
                float rip = (hp * 0.7f + bp * 0.45f + (Mathf.Sin(ripPhase) * noise * 0.35f)) * tearEnv;

                // Visceral snap around 0.18s.
                float snapAge = t - 0.17f;
                float snap = 0f;
                if (snapAge >= 0f)
                {
                    snap = ((noise * 0.9f) + (Mathf.Sin(snapAge * 180f * Mathf.PI * 2f) * 0.7f)) * Mathf.Exp(-snapAge * 36f);
                }

                // Wet squelch: low resonant gurgle after the snap.
                wet.Step(brown + (noise * 0.4f), Mathf.Lerp(280f, 150f, u), 4.2f, out lp, out bp, out hp);
                float squelchEnv = 0f;
                if (t > 0.16f)
                {
                    squelchEnv = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.16f) / 0.05f)) * Mathf.Exp(-(t - 0.16f) * 3.4f);
                }

                float squelch = ((bp * 0.85f) + (lp * 0.45f) + (brown * 0.25f)) * squelchEnv;

                // Heavy pulse / latch.
                float latchAge = t - 0.34f;
                float latch = 0f;
                if (latchAge >= 0f)
                {
                    float pulse = Mathf.Sin(latchAge * Mathf.Lerp(78f, 46f, Mathf.Clamp01(latchAge / 0.4f)) * Mathf.PI * 2f);
                    latch = (pulse * 0.85f + (brown * 0.35f)) * Mathf.Exp(-latchAge * 5.5f) * Mathf.SmoothStep(0f, 1f, latchAge / 0.012f);
                }

                body.Step(noise, 120f, 1.4f, out lp, out bp, out hp);
                raw[i] = (rip * 1.15f) + (snap * 1.05f) + (squelch * 0.95f) + (latch * 0.9f) + (lp * 0.05f);
            }

            return Normalize("vc_necro_blood_tether", raw, 0.92f);
        }

        // Distant mournful wail: airy vocal formants, gentle vibrato and pitch glide, with a soft reverb-like tail.
        private static AudioClip BuildGrimWail()
        {
            float seconds = 3.1f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] raw = new float[n];
            System.Random rng = new System.Random(4419);
            Pink pink = new Pink();
            Svf f1 = new Svf();
            Svf f2 = new Svf();
            Svf f3 = new Svf();
            Svf air = new Svf();
            float phase = 0f;
            float drift = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)n;
                float noise = pink.Next(rng);
                drift += ((((float)rng.NextDouble() * 2f) - 1f) - drift) * 0.0004f;

                // Weeping glide: rises slightly, then falls, with slow vibrato.
                float vibrato = Mathf.Sin(t * 5.1f * Mathf.PI * 2f) * Mathf.Lerp(2.5f, 7f, u);
                float glide;
                if (u < 0.28f)
                {
                    glide = Mathf.Lerp(246f, 292f, Mathf.SmoothStep(0f, 1f, u / 0.28f));
                }
                else
                {
                    glide = Mathf.Lerp(292f, 176f, Mathf.SmoothStep(0f, 1f, (u - 0.28f) / 0.72f));
                }

                float freq = glide + vibrato + (drift * 6f);
                phase += (freq / Rate) * Mathf.PI * 2f;
                // Soft glottal-like source: a few harmonics plus breath.
                float voice = (Mathf.Sin(phase) * 0.62f)
                    + (Mathf.Sin(phase * 2f) * 0.22f)
                    + (Mathf.Sin(phase * 3f) * 0.10f)
                    + (Mathf.Sin(phase * 4f) * 0.04f)
                    + (noise * 0.28f);

                // "ah" / "oh" weeping formants, slightly unstable.
                float cry = 0.5f + (0.5f * Mathf.Sin((t * 1.7f) + 0.6f));
                float form1 = Mathf.Lerp(620f, 480f, u) + (cry * 40f);
                float form2 = Mathf.Lerp(1180f, 860f, u) - (cry * 70f);
                float form3 = Mathf.Lerp(2500f, 2100f, u);
                float l1, b1, h1, l2, b2, h2, l3, b3, h3, la, ba, ha;
                f1.Step(voice, form1, 6.5f, out l1, out b1, out h1);
                f2.Step(voice, form2, 5.4f, out l2, out b2, out h2);
                f3.Step(voice, form3, 3.2f, out l3, out b3, out h3);
                air.Step(noise, 1800f, 1.3f, out la, out ba, out ha);

                float attack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.55f));
                float release = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((u - 0.48f) / 0.52f));
                float sob = 0.78f + (0.22f * Mathf.Sin(t * 3.3f));
                float voiced = ((b1 * 0.85f) + (b2 * 0.48f) + (b3 * 0.12f) + (l1 * 0.22f) + (ba * 0.08f)) * attack * release * sob;
                raw[i] = voiced;
            }

            // Soft distant tail: a few decaying echoes.
            int[] delays = { Mathf.RoundToInt(Rate * 0.18f), Mathf.RoundToInt(Rate * 0.37f), Mathf.RoundToInt(Rate * 0.61f) };
            float[] gains = { 0.28f, 0.16f, 0.08f };
            float[] wet = new float[n];
            for (int i = 0; i < n; i++)
            {
                float v = raw[i];
                for (int d = 0; d < delays.Length; d++)
                {
                    if (i >= delays[d])
                    {
                        v += raw[i - delays[d]] * gains[d];
                    }
                }

                wet[i] = v;
            }

            return Normalize("vc_necro_grim_wail", wet, 0.72f);
        }

        private static AudioClip Normalize(string name, float[] raw, float peakTarget)
        {
            int n = raw.Length;
            float peak = 0.0001f;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Abs(raw[i]);
                if (a > peak)
                {
                    peak = a;
                }
            }

            float scale = peakTarget / peak;
            int tail = Mathf.Min(n / 8, 220);
            for (int i = 0; i < n; i++)
            {
                float v = raw[i] * scale;
                if (i < 64)
                {
                    v *= i / 64f;
                }
                else if (i > n - tail)
                {
                    v *= (n - i) / (float)tail;
                }

                raw[i] = Mathf.Clamp(v, -0.98f, 0.98f);
            }

            return GroveCastVfx.Clip(name, raw, Rate);
        }
    }
}
