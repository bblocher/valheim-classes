using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Multiplayer-synced casting wind-up VFX and organic SFX for the 11 Druid cast-bar spells
    /// outside Grove/Wild spells: Regrowth, Nature's Wrath, Thorns, Barkskin, Murder of Crows,
    /// Wolf Form, Lox Form, Aquatic Form, Bear Form, Drake Form, and Nature's Avatar.
    /// </summary>
    internal static class DruidCastVfx
    {
        private const string KindKey = "vc_druid_cast";
        private const string ProgKey = "vc_druid_prog";

        internal const int KindNone = 0;
        internal const int KindRegrowth = 1;
        internal const int KindNaturesWrath = 2;
        internal const int KindThorns = 3;
        internal const int KindBarkskin = 4;
        internal const int KindMurderOfCrows = 5;
        internal const int KindWolfForm = 6;
        internal const int KindLoxForm = 7;
        internal const int KindAquaticForm = 8;
        internal const int KindBearForm = 9;
        internal const int KindDrakeForm = 10;
        internal const int KindNaturesAvatar = 11;

        private sealed class CastShow
        {
            public GameObject Root;
            public int Kind;
            public ParticleSystem Primary;
            public ParticleSystem Secondary;
            public readonly Transform[] Hands = new Transform[2];
            public readonly Light[] HandLights = new Light[2];
            public Light BodyLight;
            public AudioSource Sound;
            public float CarryA;
            public float CarryB;
            public float Age;
        }

        private static readonly Dictionary<int, CastShow> shown = new Dictionary<int, CastShow>();
        private static readonly List<int> gone = new List<int>();
        private static float lastSentProg = -1f;

        /// <summary>
        /// Syncs the local Druid's cast state and updates all active Druid casting wind-up effects.
        /// Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            SyncLocal();
            TickCasts();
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
            bool casting = !local.IsDead() && SkillCast.CastingDruidExtra(local, out kind, out prog);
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
                    GameObject fadeGo = new GameObject("vc_druid_cast_fade");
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
                return SkillCast.CastingDruidExtra(player, out kind, out prog);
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
            show.Root = new GameObject("vc_druid_cast_" + kind);
            show.Root.transform.position = player.transform.position;

            bool isAvatar = kind == KindNaturesAvatar;
            int maxParticles = isAvatar ? 520 : 280;
            float gravityA = kind == KindAquaticForm ? 0.12f : -0.04f;
            float gravityB = kind == KindLoxForm || kind == KindBarkskin ? 0.08f : -0.02f;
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
                light.range = isAvatar ? 3.8f : 2.5f;
                light.intensity = 0f;
                light.shadows = LightShadows.None;
                show.HandLights[side] = light;
            }

            GameObject bodyGo = new GameObject("body_light");
            bodyGo.transform.SetParent(show.Root.transform, false);
            Light bodyLight = bodyGo.AddComponent<Light>();
            bodyLight.type = LightType.Point;
            bodyLight.color = secondaryColor;
            bodyLight.range = isAvatar ? 5.6f : 4.0f;
            bodyLight.intensity = 0f;
            bodyLight.shadows = LightShadows.None;
            show.BodyLight = bodyLight;

            GameObject soundGo = new GameObject("sound");
            soundGo.transform.SetParent(show.Root.transform, false);
            AudioSource source = soundGo.AddComponent<AudioSource>();
            source.clip = DruidCastSounds.CastLoop(kind);
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 6f;
            source.maxDistance = isAvatar ? 34f : 26f;
            State.ClassAudio.Apply(source, isAvatar ? 0.62f : 0.52f, State.ClassAudio.IsLocalPlayer(player));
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
            float swell = Mathf.Clamp01(show.Age / 0.28f);
            float intensityScale = swell * (0.85f + (0.35f * prog));

            Vector3 feet = player.transform.position;
            show.Root.transform.position = feet;
            Vector3 left = HandPoint(player, show, 0);
            Vector3 right = HandPoint(player, show, 1);

            for (int side = 0; side < 2; side++)
            {
                if (show.HandLights[side] != null)
                {
                    show.HandLights[side].transform.position = side == 0 ? left : right;
                    float pulse = 0.85f + (0.15f * Mathf.Sin((show.Age * 7.5f) + (side * 2.1f)));
                    show.HandLights[side].intensity = (show.Kind == KindNaturesAvatar ? 1.7f : 1.15f) * intensityScale * pulse;
                }
            }

            if (show.BodyLight != null)
            {
                show.BodyLight.transform.position = feet + (Vector3.up * 1.1f);
                float bodyPulse = 0.88f + (0.12f * Mathf.Sin(show.Age * 5.2f));
                show.BodyLight.intensity = (show.Kind == KindNaturesAvatar ? 1.45f : 0.78f) * intensityScale * bodyPulse;
            }

            if (show.Sound != null)
            {
                float targetVol = (show.Kind == KindNaturesAvatar ? 0.62f : 0.52f) * swell;
                State.ClassAudio.Apply(show.Sound, targetVol, State.ClassAudio.IsLocalPlayer(player));
                show.Sound.pitch = 0.96f + (0.10f * prog);
            }

            Color c1 = PrimaryColor(show.Kind);
            Color c2 = SecondaryColor(show.Kind);

            // Hand motes / sparks
            float rateA = show.Kind == KindNaturesAvatar ? 72f : 44f;
            show.CarryA += dt * rateA * swell;
            while (show.CarryA >= 1f)
            {
                show.CarryA -= 1f;
                Vector3 hand = Random.value < 0.5f ? left : right;
                Vector3 vel = HandVelocity(show.Kind);
                Color col = Color.Lerp(c1, c2, Random.value);
                float size = show.Kind == KindMurderOfCrows ? Random.Range(0.08f, 0.16f) : Random.Range(0.05f, 0.12f);
                float life = Random.Range(0.45f, 0.95f);
                StormArt.Emit(show.Primary, hand + (Random.insideUnitSphere * 0.08f), vel, size, life, col);
            }

            // Body / aura swirls tailored per spell
            float rateB = show.Kind == KindNaturesAvatar ? 110f : 68f;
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
                case KindNaturesWrath:
                    return (Random.insideUnitSphere * 0.55f) + (Vector3.up * Random.Range(0.4f, 0.9f));
                case KindMurderOfCrows:
                    return (Random.insideUnitSphere * 0.65f) + (Vector3.up * Random.Range(0.15f, 0.55f));
                case KindAquaticForm:
                    return (Random.insideUnitSphere * 0.4f) + (Vector3.up * Random.Range(0.25f, 0.65f));
                case KindDrakeForm:
                    return (Random.insideUnitSphere * 0.55f) + (Vector3.up * Random.Range(0.3f, 0.8f));
                case KindLoxForm:
                case KindBarkskin:
                    return (Random.insideUnitSphere * 0.28f) + (Vector3.up * Random.Range(0.1f, 0.35f));
                default:
                    return (Random.insideUnitSphere * 0.35f) + (Vector3.up * Random.Range(0.25f, 0.65f));
            }
        }

        private static void EmitAuraParticle(Vector3 feet, CastShow show, Color c1, Color c2, float prog)
        {
            int kind = show.Kind;
            float age = show.Age;
            Color col = Color.Lerp(c1, c2, Random.value);

            if (kind == KindThorns)
            {
                // Tight briar-green & amber thorny motes spiraling upward around the caster
                int strand = Random.Range(0, 3);
                float climb = Mathf.Repeat((age * 0.85f) + (strand / 3f), 1f);
                float angle = (age * 5.8f) + (strand * 2.094f);
                float rad = 0.72f - (climb * 0.18f);
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * rad, 0.15f + (climb * 1.75f), Mathf.Sin(angle) * rad);
                StormArt.Emit(show.Secondary, at, new Vector3(-Mathf.Sin(angle) * 0.35f, 0.25f, Mathf.Cos(angle) * 0.35f), Random.Range(0.06f, 0.13f), 0.48f, col);
                return;
            }

            if (kind == KindMurderOfCrows)
            {
                // Swirling dark charcoal/violet feather motes orbiting around the caster
                float angle = (age * 4.4f) + Random.Range(0f, Mathf.PI * 2f);
                float rad = Random.Range(0.55f, 1.35f);
                float y = Random.Range(0.3f, 2.0f);
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * rad, y, Mathf.Sin(angle) * rad);
                Vector3 tang = new Vector3(-Mathf.Sin(angle), Random.Range(-0.15f, 0.35f), Mathf.Cos(angle)) * 1.15f;
                StormArt.Emit(show.Secondary, at, tang, Random.Range(0.09f, 0.18f), 0.62f, col);
                return;
            }

            if (kind == KindAquaticForm)
            {
                // Shimmering seafoam/cyan water droplets and mist lifting in a swirl
                float angle = (age * 3.8f) + Random.Range(0f, Mathf.PI * 2f);
                float rad = Random.Range(0.35f, 1.05f);
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * rad, Random.Range(0.1f, 1.3f), Mathf.Sin(angle) * rad);
                Vector3 vel = new Vector3(-Mathf.Sin(angle) * 0.5f, Random.Range(0.5f, 1.1f), Mathf.Cos(angle) * 0.5f);
                StormArt.Emit(show.Secondary, at, vel, Random.Range(0.06f, 0.14f), 0.58f, col);
                return;
            }

            if (kind == KindNaturesAvatar)
            {
                // Grand surging emerald-and-gold woodland aura with swirling leaves and rising motes
                float angle = (age * 4.8f) + Random.Range(0f, Mathf.PI * 2f);
                float rad = Random.Range(0.45f, 1.55f + (0.4f * prog));
                float y = Random.Range(0.08f, 2.2f);
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * rad, y, Mathf.Sin(angle) * rad);
                Vector3 vel = new Vector3(-Mathf.Sin(angle) * 0.9f, Random.Range(0.45f, 1.25f), Mathf.Cos(angle) * 0.9f);
                StormArt.Emit(show.Secondary, at, vel, Random.Range(0.08f, 0.18f), 0.72f, col);
                return;
            }

            if (kind == KindDrakeForm)
            {
                // Swirling pale-blue frost mist & high-altitude gusts
                float angle = (age * 5.2f) + Random.Range(0f, Mathf.PI * 2f);
                float rad = Random.Range(0.45f, 1.25f);
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * rad, Random.Range(0.25f, 1.9f), Mathf.Sin(angle) * rad);
                Vector3 vel = new Vector3(-Mathf.Sin(angle) * 1.1f, Random.Range(0.2f, 0.7f), Mathf.Cos(angle) * 1.1f);
                StormArt.Emit(show.Secondary, at, vel, Random.Range(0.09f, 0.19f), 0.60f, col);
                return;
            }

            if (kind == KindLoxForm || kind == KindBarkskin || kind == KindBearForm)
            {
                // Heavy earthen / primal / timber aura rising from the ground around the caster
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float rad = Random.Range(0.35f, 1.15f);
                Vector3 at = feet + new Vector3(Mathf.Cos(angle) * rad, Random.Range(0.05f, 0.85f), Mathf.Sin(angle) * rad);
                Vector3 vel = new Vector3(Mathf.Cos(angle) * 0.15f, Random.Range(0.35f, 0.85f), Mathf.Sin(angle) * 0.15f);
                StormArt.Emit(show.Secondary, at, vel, Random.Range(0.08f, 0.17f), 0.68f, col);
                return;
            }

            // Regrowth, Nature's Wrath, Wolf Form: graceful rising spiral motes & mist
            int strandDef = Random.Range(0, 2);
            float climbDef = Mathf.Repeat((age * 0.7f) + (strandDef * 0.5f), 1f);
            float angleDef = (age * 3.9f) + (strandDef * Mathf.PI);
            float radDef = 0.82f - (climbDef * 0.25f);
            Vector3 posDef = feet + new Vector3(Mathf.Cos(angleDef) * radDef, 0.12f + (climbDef * 1.85f), Mathf.Sin(angleDef) * radDef);
            StormArt.Emit(show.Secondary, posDef + (Random.insideUnitSphere * 0.08f), Vector3.up * 0.35f, Random.Range(0.07f, 0.15f), 0.58f, col);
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

        private static Color PrimaryColor(int kind)
        {
            switch (kind)
            {
                case KindRegrowth:
                    return new Color(0.22f, 0.92f, 0.46f, 0.92f);
                case KindNaturesWrath:
                    return new Color(0.98f, 0.72f, 0.18f, 0.95f);
                case KindThorns:
                    return new Color(0.32f, 0.74f, 0.22f, 0.92f);
                case KindBarkskin:
                    return new Color(0.58f, 0.40f, 0.22f, 0.90f);
                case KindMurderOfCrows:
                    return new Color(0.32f, 0.24f, 0.46f, 0.92f);
                case KindWolfForm:
                    return new Color(0.76f, 0.80f, 0.86f, 0.90f);
                case KindLoxForm:
                    return new Color(0.78f, 0.52f, 0.24f, 0.90f);
                case KindAquaticForm:
                    return new Color(0.24f, 0.88f, 0.86f, 0.92f);
                case KindBearForm:
                    return new Color(0.74f, 0.36f, 0.18f, 0.92f);
                case KindDrakeForm:
                    return new Color(0.58f, 0.86f, 1f, 0.94f);
                default:
                    return new Color(0.26f, 0.96f, 0.48f, 0.95f);
            }
        }

        private static Color SecondaryColor(int kind)
        {
            switch (kind)
            {
                case KindRegrowth:
                    return new Color(0.96f, 0.86f, 0.34f, 0.88f);
                case KindNaturesWrath:
                    return new Color(0.38f, 0.94f, 0.32f, 0.90f);
                case KindThorns:
                    return new Color(0.84f, 0.62f, 0.22f, 0.88f);
                case KindBarkskin:
                    return new Color(0.36f, 0.68f, 0.30f, 0.86f);
                case KindMurderOfCrows:
                    return new Color(0.14f, 0.12f, 0.18f, 0.88f);
                case KindWolfForm:
                    return new Color(0.54f, 0.60f, 0.68f, 0.82f);
                case KindLoxForm:
                    return new Color(0.54f, 0.36f, 0.18f, 0.84f);
                case KindAquaticForm:
                    return new Color(0.68f, 0.98f, 0.94f, 0.88f);
                case KindBearForm:
                    return new Color(0.92f, 0.60f, 0.22f, 0.86f);
                case KindDrakeForm:
                    return new Color(0.82f, 0.95f, 1f, 0.86f);
                default:
                    return new Color(1f, 0.86f, 0.28f, 0.92f);
            }
        }
    }
}
