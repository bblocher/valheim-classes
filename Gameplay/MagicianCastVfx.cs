using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Multiplayer-synced casting wind-up VFX and organic SFX for all 10 Magician Active cast-bar spells,
    /// plus a synced golden-arcane burst and expanding ring finish visual when Orb of Mastery completes.
    /// </summary>
    internal static class MagicianCastVfx
    {
        private const string KindKey = "vc_mag_cast";
        private const string ProgKey = "vc_mag_prog";
        private const string OrbBurstRpc = "VC_OrbMasteryBurst";
        private const int RingSegments = 36;

        internal const int KindNone = 0;
        internal const int KindStoneStrike = 1;
        internal const int KindFrostBolt = 2;
        internal const int KindAirBolt = 3;
        internal const int KindFireBolt = 4;
        internal const int KindMendCompanion = 5;
        internal const int KindProjEarth = 6;
        internal const int KindProjFrost = 7;
        internal const int KindProjAir = 8;
        internal const int KindProjFire = 9;
        internal const int KindProjMulti = 10;
        internal const int KindSacrifice = 11;
        internal const int KindDifficultTerrain = 12;
        internal const int KindElementalBond = 13;
        internal const int KindOrbOfMastery = 14;

        private sealed class CastShow
        {
            public GameObject Root;
            public int Kind;
            public ParticleSystem Primary;
            public ParticleSystem Secondary;
            public readonly Transform[] Hands = new Transform[2];
            public readonly Light[] HandLights = new Light[2];
            public Light BodyLight;
            public readonly List<GameObject> Orbiters = new List<GameObject>();
            public AudioSource Sound;
            public float CarryA;
            public float CarryB;
            public float Age;
        }

        private sealed class OrbBurst
        {
            public GameObject Root;
            public Vector3 Center;
            public GameObject CoreOrb;
            public Renderer CoreRenderer;
            public LineRenderer Ring;
            public Light FlashLight;
            public ParticleSystem Sparks;
            public float Elapsed;
            public float Duration;
        }

        private static readonly Dictionary<int, CastShow> shown = new Dictionary<int, CastShow>();
        private static readonly List<int> gone = new List<int>();
        private static readonly List<OrbBurst> bursts = new List<OrbBurst>();
        private static ZRoutedRpc listening;
        private static Material orbMat;
        private static Material lineMat;
        private static float lastSentProg = -1f;

        /// <summary>
        /// Registers the Orb of Mastery burst RPC on the active world network. Safe to call every frame.
        /// </summary>
        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            ClearBursts();
            listening = ZRoutedRpc.instance;
            listening.Register<Vector3>(OrbBurstRpc, OnOrbBurstRpc);
        }

        /// <summary>
        /// Syncs the local Magician's cast state and updates all active Magician wind-up effects and Orb bursts.
        /// Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            Register();
            SyncLocal();
            TickCasts();
            TickBursts();
        }

        /// <summary>
        /// Broadcasts and spawns the golden-arcane completion burst for Orb of Mastery at the caster's position.
        /// </summary>
        /// <param name="at">World position of the burst center.</param>
        internal static void BurstOrbOfMastery(Vector3 at)
        {
            SpawnOrbBurst(at);
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, OrbBurstRpc, at);
            }
        }

        private static void OnOrbBurstRpc(long sender, Vector3 at)
        {
            if (ZNet.instance != null && sender == ZNet.GetUID())
            {
                return;
            }

            SpawnOrbBurst(at, false);
        }

        private static void SpawnOrbBurst(Vector3 at, bool isLocalPlayer = true)
        {
            OrbBurst burst = new OrbBurst();
            burst.Center = at;
            burst.Duration = 1.15f;
            burst.Root = new GameObject("vc_orb_mastery_burst");
            burst.Root.transform.position = at;

            // Radiant golden-arcane orb core flash
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "orb_core";
            Collider col = core.GetComponent<Collider>();
            if (col != null)
            {
                Object.Destroy(col);
            }

            core.transform.SetParent(burst.Root.transform, false);
            core.transform.localScale = Vector3.one * 0.25f;
            Renderer rend = core.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = OrbMaterial();
                rend.material.color = new Color(1f, 0.92f, 0.48f, 0.95f);
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                burst.CoreRenderer = rend;
            }

            burst.CoreOrb = core;

            // Expanding golden-arcane ring
            GameObject ringGo = new GameObject("orb_ring");
            ringGo.transform.SetParent(burst.Root.transform, false);
            LineRenderer line = ringGo.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = RingSegments;
            line.startWidth = 0.22f;
            line.endWidth = 0.22f;
            line.sharedMaterial = LineMaterial();
            line.startColor = new Color(1f, 0.88f, 0.36f, 0.95f);
            line.endColor = new Color(0.76f, 0.94f, 1f, 0.92f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            burst.Ring = line;

            // Radiant flash light
            GameObject lightGo = new GameObject("orb_light");
            lightGo.transform.SetParent(burst.Root.transform, false);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.88f, 0.42f);
            light.range = 8.5f;
            light.intensity = 4.2f;
            light.shadows = LightShadows.None;
            burst.FlashLight = light;

            // Expanding golden/elemental motes burst
            burst.Sparks = StormArt.Particles(burst.Root.transform, "orb_sparks", 240, -0.04f);
            for (int i = 0; i < 64; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                Vector3 vel = (dir * Random.Range(2.4f, 5.8f)) + (Vector3.up * Random.Range(0.5f, 2.2f));
                Color c = Color.Lerp(new Color(1f, 0.88f, 0.32f, 0.96f), new Color(0.68f, 0.92f, 1f, 0.94f), Random.value);
                StormArt.Emit(burst.Sparks, at + (dir * 0.25f), vel, Random.Range(0.10f, 0.22f), Random.Range(0.55f, 1.05f), c);
            }

            WizardSounds.Play(MagicianCastSounds.OrbOfMasteryRelease(), at, 0.85f, 36f, isLocalPlayer);
            bursts.Add(burst);
        }

        private static void TickBursts()
        {
            float dt = Time.deltaTime;
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                OrbBurst burst = bursts[i];
                burst.Elapsed += dt;
                float u = Mathf.Clamp01(burst.Elapsed / burst.Duration);
                float fade = 1f - u;

                if (burst.CoreOrb != null)
                {
                    float scale = Mathf.Lerp(0.35f, 2.1f, Mathf.Sqrt(u));
                    burst.CoreOrb.transform.localScale = Vector3.one * scale;
                    if (burst.CoreRenderer != null)
                    {
                        Color col = new Color(1f, 0.92f, 0.50f, Mathf.Pow(fade, 1.6f) * 0.90f);
                        burst.CoreRenderer.material.color = col;
                    }
                }

                if (burst.Ring != null)
                {
                    float radius = Mathf.Lerp(0.4f, 4.8f, 1f - ((1f - u) * (1f - u)));
                    float width = Mathf.Lerp(0.24f, 0.03f, u);
                    burst.Ring.startWidth = width;
                    burst.Ring.endWidth = width;
                    Color ringA = new Color(1f, 0.88f, 0.36f, fade * 0.95f);
                    Color ringB = new Color(0.72f, 0.94f, 1f, fade * 0.88f);
                    burst.Ring.startColor = ringA;
                    burst.Ring.endColor = ringB;
                    for (int s = 0; s < RingSegments; s++)
                    {
                        float ang = (s / (float)RingSegments) * Mathf.PI * 2f;
                        Vector3 pt = burst.Center + new Vector3(Mathf.Cos(ang) * radius, 0.1f * Mathf.Sin((ang * 3f) + (u * 6f)), Mathf.Sin(ang) * radius);
                        burst.Ring.SetPosition(s, pt);
                    }
                }

                if (burst.FlashLight != null)
                {
                    burst.FlashLight.intensity = 4.2f * Mathf.Pow(fade, 1.8f);
                }

                if (burst.Elapsed >= burst.Duration)
                {
                    if (burst.Root != null)
                    {
                        Object.Destroy(burst.Root);
                    }

                    bursts.RemoveAt(i);
                }
            }
        }

        private static void ClearBursts()
        {
            for (int i = 0; i < bursts.Count; i++)
            {
                if (bursts[i].Root != null)
                {
                    Object.Destroy(bursts[i].Root);
                }
            }

            bursts.Clear();
        }

        private static void SyncLocal()
        {
            Player local = Player.m_localPlayer;
            if (local == null)
            {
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

            int kind = KindNone;
            float prog = 0f;
            bool casting = !local.IsDead() && SkillCast.CastingMagician(local, out kind, out prog);
            int targetKind = casting ? kind : KindNone;
            if (zdo.GetInt(KindKey, 0) != targetKind)
            {
                zdo.Set(KindKey, targetKind);
                lastSentProg = -1f;
            }

            if (casting)
            {
                if (lastSentProg < 0f || Mathf.Abs(prog - lastSentProg) >= 0.05f)
                {
                    zdo.Set(ProgKey, prog);
                    lastSentProg = prog;
                }
            }
            else if (lastSentProg >= 0f)
            {
                zdo.Set(ProgKey, 0f);
                lastSentProg = -1f;
            }
        }

        private static void TickCasts()
        {
            gone.Clear();
            foreach (KeyValuePair<int, CastShow> pair in shown)
            {
                gone.Add(pair.Key);
            }

            if (Player.m_localPlayer != null || ZNet.instance != null)
            {
                List<Player> players = Player.GetAllPlayers();
                for (int i = 0; i < players.Count; i++)
                {
                    Player player = players[i];
                    if (player == null || player.IsDead())
                    {
                        continue;
                    }

                    int kind;
                    float prog;
                    if (!ReadCast(player, out kind, out prog) || kind == KindNone)
                    {
                        continue;
                    }

                    int key = player.GetInstanceID();
                    CastShow show;
                    if (!shown.TryGetValue(key, out show) || show.Root == null || show.Kind != kind)
                    {
                        if (show != null)
                        {
                            ReleaseShow(show);
                        }

                        show = BuildCast(player, kind);
                        shown[key] = show;
                    }

                    gone.Remove(key);
                    UpdateCast(player, show, prog);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                CastShow show = shown[gone[i]];
                if (show != null)
                {
                    ReleaseShow(show);
                }

                shown.Remove(gone[i]);
            }
        }

        private static void ReleaseShow(CastShow show)
        {
            if (show.Sound != null)
            {
                if (show.Sound.isPlaying)
                {
                    GameObject fadeGo = new GameObject("vc_mag_cast_fade");
                    fadeGo.transform.position = show.Root != null ? show.Root.transform.position : Vector3.zero;
                    show.Sound.transform.SetParent(fadeGo.transform, true);
                    WizardSounds.FadeOutAndDestroy(show.Sound, 0.22f);
                    Object.Destroy(fadeGo, 0.4f);
                }
                else
                {
                    show.Sound.Stop();
                }

                show.Sound = null;
            }

            if (show.Root != null)
            {
                Object.Destroy(show.Root);
                show.Root = null;
            }
        }

        private static bool ReadCast(Player player, out int kind, out float prog)
        {
            if (player == Player.m_localPlayer)
            {
                return SkillCast.CastingMagician(player, out kind, out prog);
            }

            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || view.GetZDO() == null)
            {
                kind = KindNone;
                prog = 0f;
                return false;
            }

            ZDO zdo = view.GetZDO();
            kind = zdo.GetInt(KindKey, 0);
            prog = Mathf.Clamp01(zdo.GetFloat(ProgKey, 0f));
            return kind != KindNone;
        }

        private static CastShow BuildCast(Player player, int kind)
        {
            CastShow show = new CastShow();
            show.Kind = kind;
            show.Root = new GameObject("vc_mag_cast_" + kind);
            show.Root.transform.position = player.transform.position;

            bool isOrb = kind == KindOrbOfMastery;
            int maxParticles = isOrb ? 480 : 280;
            float gravityA = (kind == KindStoneStrike || kind == KindDifficultTerrain || kind == KindProjEarth) ? 0.14f : -0.05f;
            float gravityB = (kind == KindDifficultTerrain) ? 0.10f : -0.02f;
            show.Primary = StormArt.Particles(show.Root.transform, "primary", maxParticles, gravityA);
            show.Secondary = StormArt.Particles(show.Root.transform, "secondary", maxParticles, gravityB);

            Animator animator = player.GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                show.Hands[0] = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                show.Hands[1] = animator.GetBoneTransform(HumanBodyBones.RightHand);
            }

            Color primaryColor = PrimaryColor(kind);
            Color secondaryColor = SecondaryColor(kind);
            for (int side = 0; side < 2; side++)
            {
                GameObject go = new GameObject("hand_light");
                go.transform.SetParent(show.Root.transform, false);
                Light light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = primaryColor;
                light.range = isOrb ? 3.6f : 2.5f;
                light.intensity = 0f;
                light.shadows = LightShadows.None;
                show.HandLights[side] = light;
            }

            GameObject bodyGo = new GameObject("body_light");
            bodyGo.transform.SetParent(show.Root.transform, false);
            Light bodyLight = bodyGo.AddComponent<Light>();
            bodyLight.type = LightType.Point;
            bodyLight.color = secondaryColor;
            bodyLight.range = isOrb ? 5.4f : 3.9f;
            bodyLight.intensity = 0f;
            bodyLight.shadows = LightShadows.None;
            show.BodyLight = bodyLight;

            // Orbiting radiant light motes for Orb of Mastery
            if (isOrb)
            {
                Color[] orbColors =
                {
                    new Color(1f, 0.88f, 0.32f, 0.95f),
                    new Color(0.55f, 0.90f, 1f, 0.92f),
                    new Color(1f, 0.56f, 0.24f, 0.92f),
                    new Color(0.95f, 0.82f, 0.45f, 0.95f),
                };

                for (int i = 0; i < orbColors.Length; i++)
                {
                    GameObject mote = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    mote.name = "orb_mote_" + i;
                    Collider col = mote.GetComponent<Collider>();
                    if (col != null)
                    {
                        Object.Destroy(col);
                    }

                    mote.transform.SetParent(show.Root.transform, false);
                    mote.transform.localScale = Vector3.one * 0.14f;
                    Renderer rend = mote.GetComponent<Renderer>();
                    if (rend != null)
                    {
                        rend.sharedMaterial = OrbMaterial();
                        rend.material.color = orbColors[i];
                        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }

                    show.Orbiters.Add(mote);
                }
            }

            GameObject soundGo = new GameObject("sound");
            soundGo.transform.SetParent(show.Root.transform, false);
            AudioSource source = soundGo.AddComponent<AudioSource>();
            source.clip = MagicianCastSounds.CastLoop(kind);
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 6f;
            source.maxDistance = isOrb ? 34f : 26f;
            State.ClassAudio.Apply(source, isOrb ? 0.60f : 0.50f, State.ClassAudio.IsLocalPlayer(player));
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            source.Play();
            show.Sound = source;
            return show;
        }

        private static void UpdateCast(Player player, CastShow show, float prog)
        {
            float dt = Time.deltaTime;
            show.Age += dt;
            float swell = Mathf.Clamp01(show.Age / 0.25f);
            float intensityScale = swell * (0.85f + (0.40f * prog));

            Vector3 feet = player.transform.position;
            show.Root.transform.position = feet;
            Vector3 left = HandPoint(player, show, 0);
            Vector3 right = HandPoint(player, show, 1);

            float pulseSpeed = show.Kind == KindSacrifice ? 15f : 7.5f;
            float pulseAmp = show.Kind == KindSacrifice ? 0.30f : 0.15f;
            for (int side = 0; side < 2; side++)
            {
                if (show.HandLights[side] != null)
                {
                    show.HandLights[side].transform.position = side == 0 ? left : right;
                    float pulse = (1f - pulseAmp) + (pulseAmp * Mathf.Sin((show.Age * pulseSpeed) + (side * 2.1f)));
                    show.HandLights[side].intensity = (show.Kind == KindOrbOfMastery ? 1.65f : 1.15f) * intensityScale * pulse;
                }
            }

            if (show.BodyLight != null)
            {
                show.BodyLight.transform.position = feet + (Vector3.up * 1.15f);
                float bodyPulse = (1f - pulseAmp) + (pulseAmp * Mathf.Sin(show.Age * (pulseSpeed * 0.7f)));
                show.BodyLight.intensity = (show.Kind == KindOrbOfMastery ? 1.55f : 0.80f) * intensityScale * bodyPulse;
            }

            if (show.Sound != null)
            {
                State.ClassAudio.Apply(show.Sound, (show.Kind == KindOrbOfMastery ? 0.60f : 0.50f) * swell, State.ClassAudio.IsLocalPlayer(player));
                show.Sound.pitch = show.Kind == KindSacrifice ? 0.94f + (0.18f * prog) : 0.96f + (0.10f * prog);
            }

            // Orbiting radiant light motes for Orb of Mastery
            for (int i = 0; i < show.Orbiters.Count; i++)
            {
                GameObject mote = show.Orbiters[i];
                if (mote == null)
                {
                    continue;
                }

                float ang = (show.Age * (3.2f + (1.8f * prog))) + (i * (Mathf.PI * 2f / show.Orbiters.Count));
                float radius = Mathf.Lerp(1.15f, 0.55f, prog);
                float y = 1.15f + (0.35f * Mathf.Sin((show.Age * 2.6f) + (i * 1.5f)));
                mote.transform.position = feet + new Vector3(Mathf.Cos(ang) * radius, y, Mathf.Sin(ang) * radius);
                mote.transform.localScale = Vector3.one * (0.11f + (0.07f * prog));
            }

            Color c1 = PrimaryColor(show.Kind);
            Color c2 = SecondaryColor(show.Kind);

            // Hand motes / sparks
            float rateA = show.Kind == KindOrbOfMastery ? 68f : 44f;
            show.CarryA += dt * rateA * swell;
            while (show.CarryA >= 1f)
            {
                show.CarryA -= 1f;
                Vector3 hand = Random.value < 0.5f ? left : right;
                Vector3 vel = HandVelocity(show.Kind);
                Color col = show.Kind == KindProjMulti ? MultiElementColor() : Color.Lerp(c1, c2, Random.value);
                float size = Random.Range(0.05f, 0.13f);
                float life = Random.Range(0.40f, 0.88f);
                StormArt.Emit(show.Primary, hand + (Random.insideUnitSphere * 0.08f), vel, size, life, col);
            }

            // Body / aura motes
            float rateB = show.Kind == KindOrbOfMastery ? 105f : 64f;
            show.CarryB += dt * rateB * swell;
            while (show.CarryB >= 1f)
            {
                show.CarryB -= 1f;
                EmitAuraParticle(feet, show, c1, c2, prog);
            }
        }

        private static Vector3 HandVelocity(int kind)
        {
            switch (kind)
            {
                case KindFireBolt:
                case KindProjFire:
                case KindSacrifice:
                    return (Random.insideUnitSphere * 0.45f) + (Vector3.up * Random.Range(0.45f, 1.05f));
                case KindAirBolt:
                case KindProjAir:
                    return (Random.insideUnitSphere * 0.65f) + (Vector3.up * Random.Range(0.25f, 0.75f));
                case KindStoneStrike:
                case KindDifficultTerrain:
                case KindProjEarth:
                    return (Random.insideUnitSphere * 0.35f) + (Vector3.up * Random.Range(0.15f, 0.45f));
                default:
                    return (Random.insideUnitSphere * 0.35f) + (Vector3.up * Random.Range(0.20f, 0.60f));
            }
        }

        private static void EmitAuraParticle(Vector3 feet, CastShow show, Color c1, Color c2, float prog)
        {
            int kind = show.Kind;
            float age = show.Age;
            Color col = kind == KindProjMulti ? MultiElementColor() : Color.Lerp(c1, c2, Random.value);

            if (kind == KindElementalBond)
            {
                // Protective shimmering elemental-blue/gold aura spiraling around the caster
                int strand = Random.Range(0, 3);
                float climb = Mathf.Repeat((age * 0.72f) + (strand / 3f), 1f);
                float angle = (age * 4.4f) + (strand * 2.094f);
                float rad = 0.88f;
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * rad, 0.15f + (climb * 1.85f), Mathf.Sin(angle) * rad);
                StormArt.Emit(show.Secondary, at, new Vector3(-Mathf.Sin(angle) * 0.35f, 0.15f, Mathf.Cos(angle) * 0.35f), Random.Range(0.06f, 0.13f), 0.54f, col);
                return;
            }

            if (kind == KindOrbOfMastery)
            {
                // Radiant arcane-gold/elemental gathering aura pulling inward toward the caster
                float angle = (age * 4.6f) + Random.Range(0f, Mathf.PI * 2f);
                float rad = Random.Range(0.55f, 1.55f);
                float y = Random.Range(0.2f, 2.1f);
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * rad, y, Mathf.Sin(angle) * rad);
                Vector3 inward = ((feet + (Vector3.up * 1.15f)) - at).normalized * (0.75f + (0.6f * prog));
                StormArt.Emit(show.Secondary, at, inward, Random.Range(0.07f, 0.16f), 0.65f, col);
                return;
            }

            if (kind == KindDifficultTerrain || kind == KindStoneStrike)
            {
                // Churning brown/stone dust & pebble motes lifting from the ground
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float rad = Random.Range(0.35f, kind == KindDifficultTerrain ? 1.45f : 0.95f);
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * rad, Random.Range(0.05f, 0.55f), Mathf.Sin(angle) * rad);
                Vector3 vel = new Vector3(-Mathf.Sin(angle) * 0.45f, Random.Range(0.35f, 0.95f), Mathf.Cos(angle) * 0.45f);
                StormArt.Emit(show.Secondary, at, vel, Random.Range(0.07f, 0.16f), 0.62f, col);
                return;
            }

            if (kind == KindSacrifice)
            {
                // Volatile crimson-orange pulsing energy & ember sparks surging outward/upward
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float rad = Random.Range(0.35f, 1.05f);
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * rad, Random.Range(0.15f, 1.5f), Mathf.Sin(angle) * rad);
                Vector3 vel = new Vector3(Mathf.Cos(angle) * 0.5f, Random.Range(0.6f, 1.45f), Mathf.Sin(angle) * 0.5f);
                StormArt.Emit(show.Secondary, at, vel, Random.Range(0.07f, 0.16f), 0.52f, col);
                return;
            }

            // Frost Bolt, Air Bolt, Fire Bolt, Mend Companion, Elemental Projection: graceful swirling aura
            int strandDef = Random.Range(0, 2);
            float climbDef = Mathf.Repeat((age * 0.78f) + (strandDef * 0.5f), 1f);
            float angleDef = (age * 4.5f) + (strandDef * Mathf.PI);
            float radDef = 0.80f - (climbDef * 0.22f);
            Vector3 posDef = feet + new Vector3(Mathf.Cos(angleDef) * radDef, 0.12f + (climbDef * 1.80f), Mathf.Sin(angleDef) * radDef);
            StormArt.Emit(show.Secondary, posDef + (Random.insideUnitSphere * 0.08f), Vector3.up * 0.35f, Random.Range(0.06f, 0.14f), 0.52f, col);
        }

        private static Vector3 HandPoint(Player player, CastShow show, int side)
        {
            if (show.Hands[side] != null)
            {
                return show.Hands[side].position;
            }

            Transform body = player.transform;
            return body.position + (Vector3.up * 1.25f) + (body.forward * 0.4f) + (body.right * (side == 0 ? -0.28f : 0.28f));
        }

        private static Color MultiElementColor()
        {
            int pick = Random.Range(0, 4);
            switch (pick)
            {
                case 0:
                    return new Color(0.86f, 0.62f, 0.28f, 0.92f);
                case 1:
                    return new Color(0.55f, 0.88f, 1f, 0.92f);
                case 2:
                    return new Color(0.85f, 0.96f, 1f, 0.90f);
                default:
                    return new Color(1f, 0.48f, 0.16f, 0.94f);
            }
        }

        private static Color PrimaryColor(int kind)
        {
            switch (kind)
            {
                case KindStoneStrike:
                case KindProjEarth:
                    return new Color(0.86f, 0.60f, 0.26f, 0.92f);
                case KindFrostBolt:
                case KindProjFrost:
                    return new Color(0.56f, 0.88f, 1f, 0.94f);
                case KindAirBolt:
                case KindProjAir:
                    return new Color(0.82f, 0.95f, 1f, 0.92f);
                case KindFireBolt:
                case KindProjFire:
                    return new Color(1f, 0.48f, 0.14f, 0.95f);
                case KindMendCompanion:
                    return new Color(1f, 0.86f, 0.36f, 0.92f);
                case KindProjMulti:
                    return new Color(0.95f, 0.78f, 0.36f, 0.94f);
                case KindSacrifice:
                    return new Color(1f, 0.22f, 0.12f, 0.96f);
                case KindDifficultTerrain:
                    return new Color(0.66f, 0.46f, 0.24f, 0.92f);
                case KindElementalBond:
                    return new Color(0.42f, 0.82f, 1f, 0.92f);
                default:
                    return new Color(1f, 0.86f, 0.34f, 0.96f);
            }
        }

        private static Color SecondaryColor(int kind)
        {
            switch (kind)
            {
                case KindStoneStrike:
                case KindProjEarth:
                    return new Color(0.56f, 0.40f, 0.22f, 0.86f);
                case KindFrostBolt:
                case KindProjFrost:
                    return new Color(0.82f, 0.96f, 1f, 0.86f);
                case KindAirBolt:
                case KindProjAir:
                    return new Color(0.64f, 0.86f, 0.98f, 0.84f);
                case KindFireBolt:
                case KindProjFire:
                    return new Color(1f, 0.78f, 0.22f, 0.90f);
                case KindMendCompanion:
                    return new Color(0.44f, 0.94f, 0.92f, 0.88f);
                case KindProjMulti:
                    return new Color(0.54f, 0.88f, 1f, 0.90f);
                case KindSacrifice:
                    return new Color(1f, 0.56f, 0.14f, 0.92f);
                case KindDifficultTerrain:
                    return new Color(0.44f, 0.34f, 0.22f, 0.86f);
                case KindElementalBond:
                    return new Color(1f, 0.84f, 0.36f, 0.88f);
                default:
                    return new Color(0.68f, 0.92f, 1f, 0.92f);
            }
        }

        private static Material LineMaterial()
        {
            if (lineMat == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    lineMat = new Material(shader);
                }
            }

            return lineMat;
        }

        private static Material OrbMaterial()
        {
            if (orbMat == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null)
                {
                    shader = Shader.Find("Standard");
                }

                if (shader != null)
                {
                    orbMat = new Material(shader);
                }
            }

            return orbMat;
        }
    }
}
