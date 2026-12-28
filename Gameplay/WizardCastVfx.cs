using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Element-matched casting wind-up VFX/SFX for all Wizard cast-time spells, escalating elemental build-ups
    /// for Elemental Triad and Fourfold Cataclysm, and massive elemental projections on release.
    /// </summary>
    internal static class WizardCastVfx
    {
        private const string KindKey = "vc_wiz_cast";
        private const string ProgKey = "vc_wiz_prog";
        private const string ProjRpc = "VC_WizProj";
        private const int ArcPoints = 7;

        internal const int KindNone = 0;
        internal const int KindFire = 1;
        internal const int KindFrost = 2;
        internal const int KindLightning = 3;
        internal const int KindEarth = 4;
        internal const int KindArcane = 5;
        internal const int KindTriadFire = 11;
        internal const int KindTriadFrost = 12;
        internal const int KindTriadLightning = 13;
        internal const int KindFourfold = 20;

        private sealed class CastShow
        {
            public GameObject Root;
            public int Kind;
            public ParticleSystem Primary;
            public ParticleSystem Secondary;
            public readonly Transform[] Hands = new Transform[2];
            public readonly Light[] HandLights = new Light[2];
            public Light CoreLight;
            public GameObject CoreOrb;
            public Renderer CoreRenderer;
            public readonly List<GameObject> Satellites = new List<GameObject>();
            public readonly List<LineRenderer> Arcs = new List<LineRenderer>();
            public readonly List<float> NextArc = new List<float>();
            public AudioSource Sound;
            public float CarryA;
            public float CarryB;
            public float Age;
        }

        private sealed class Projection
        {
            public GameObject Root;
            public bool Fourfold;
            public bool IsLocalPlayer = true;
            public string Element;
            public Vector3 From;
            public Vector3 To;
            public float Radius;
            public float Elapsed;
            public float Duration;
            public ParticleSystem Wake;
            public readonly List<GameObject> Orbiters = new List<GameObject>();
            public readonly List<LineRenderer> Arcs = new List<LineRenderer>();
            public float Carry;
            public System.Action OnArrive;
        }

        private static readonly Dictionary<int, CastShow> shown = new Dictionary<int, CastShow>();
        private static readonly List<int> gone = new List<int>();
        private static readonly List<Projection> projections = new List<Projection>();
        private static ZRoutedRpc listening;
        private static Material lineMat;
        private static Material orbMat;
        private static float lastSentProg = -1f;

        /// <summary>
        /// Registers the projection RPC on the current world network. Safe to call every frame.
        /// </summary>
        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            ClearProjections();
            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(ProjRpc, OnProjectionRpc);
        }

        /// <summary>
        /// Syncs the local Wizard's casting state and updates all casting VFX/SFX and flying projections.
        /// Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            Register();
            SyncLocal();
            TickCasts();
            TickProjections();
        }

        /// <summary>
        /// Launches a massive single-element projection for Elemental Triad from caster to target.
        /// </summary>
        /// <param name="from">Launch origin in front of the caster.</param>
        /// <param name="to">Target impact position.</param>
        /// <param name="element">Rolled element: fire, frost, or lightning.</param>
        /// <param name="radius">Impact blast radius in meters.</param>
        /// <param name="onArrive">Damage callback run once when the projection strikes.</param>
        internal static void LaunchTriad(Vector3 from, Vector3 to, string element, float radius, System.Action onArrive)
        {
            SpawnProjection(false, element, from, to, radius, onArrive);
            BroadcastProjection(false, element, from, to, radius);
        }

        /// <summary>
        /// Launches a massive combined four-element projection for Fourfold Cataclysm from caster to target.
        /// </summary>
        /// <param name="from">Launch origin in front of the caster.</param>
        /// <param name="to">Target impact position.</param>
        /// <param name="radius">Impact blast radius in meters.</param>
        /// <param name="onArrive">Damage callback run once when the projection strikes.</param>
        internal static void LaunchFourfold(Vector3 from, Vector3 to, float radius, System.Action onArrive)
        {
            SpawnProjection(true, "fourfold", from, to, radius, onArrive);
            BroadcastProjection(true, "fourfold", from, to, radius);
        }

        private static void BroadcastProjection(bool fourfold, string element, Vector3 from, Vector3 to, float radius)
        {
            if (ZRoutedRpc.instance == null)
            {
                return;
            }

            long selfPeer = ZNet.GetUID();
            ZPackage pkg = new ZPackage();
            pkg.Write(selfPeer);
            pkg.Write(fourfold);
            pkg.Write(element ?? "fire");
            pkg.Write(from);
            pkg.Write(to);
            pkg.Write(radius);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ProjRpc, pkg);
        }

        private static void OnProjectionRpc(long sender, ZPackage pkg)
        {
            if (pkg == null)
            {
                return;
            }

            long sourcePeer = pkg.ReadLong();
            long selfPeer = ZNet.GetUID();
            if (sourcePeer != 0L && sourcePeer == selfPeer)
            {
                return;
            }

            bool fourfold = pkg.ReadBool();
            string element = pkg.ReadString();
            Vector3 from = pkg.ReadVector3();
            Vector3 to = pkg.ReadVector3();
            float radius = pkg.ReadSingle();
            SpawnProjection(fourfold, element, from, to, radius, null, false);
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
            if (!local.IsDead())
            {
                SkillCast.CastingWizard(local, out kind, out prog);
            }

            if (zdo.GetInt(KindKey, 0) != kind)
            {
                zdo.Set(KindKey, kind);
                zdo.Set(ProgKey, prog);
                lastSentProg = prog;
            }
            else if (kind != KindNone && Mathf.Abs(prog - lastSentProg) >= 0.04f)
            {
                zdo.Set(ProgKey, prog);
                lastSentProg = prog;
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
                        if (show != null && show.Root != null)
                        {
                            Object.Destroy(show.Root);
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
                if (show != null && show.Root != null)
                {
                    Object.Destroy(show.Root);
                }

                shown.Remove(gone[i]);
            }
        }

        private static bool ReadCast(Player player, out int kind, out float prog)
        {
            if (player == Player.m_localPlayer)
            {
                return SkillCast.CastingWizard(player, out kind, out prog);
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
            show.Root = new GameObject("vc_wiz_cast_" + kind);
            show.Root.transform.position = player.transform.position;

            bool isTriad = kind >= KindTriadFire && kind <= KindTriadLightning;
            bool isFourfold = kind == KindFourfold;
            int maxParticles = isFourfold ? 900 : isTriad ? 600 : 280;
            show.Primary = StormArt.Particles(show.Root.transform, "primary", maxParticles, -0.05f);
            show.Secondary = StormArt.Particles(show.Root.transform, "secondary", maxParticles, 0.15f);

            Animator animator = player.GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                show.Hands[0] = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                show.Hands[1] = animator.GetBoneTransform(HumanBodyBones.RightHand);
            }

            Color primaryColor = PrimaryColor(kind);
            for (int side = 0; side < 2; side++)
            {
                GameObject go = new GameObject("hand_light");
                go.transform.SetParent(show.Root.transform, false);
                Light light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = primaryColor;
                light.range = isFourfold ? 4.5f : isTriad ? 3.5f : 2.5f;
                light.intensity = 1.2f;
                light.shadows = LightShadows.None;
                show.HandLights[side] = light;
            }

            if (isTriad || isFourfold)
            {
                GameObject coreGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                coreGo.name = "core_orb";
                Collider col = coreGo.GetComponent<Collider>();
                if (col != null)
                {
                    Object.Destroy(col);
                }

                coreGo.transform.SetParent(show.Root.transform, false);
                coreGo.transform.localScale = Vector3.one * 0.22f;
                Renderer rend = coreGo.GetComponent<Renderer>();
                if (rend != null)
                {
                    rend.sharedMaterial = OrbMaterial();
                    rend.material.color = isFourfold ? new Color(0.95f, 0.92f, 1f, 0.92f) : primaryColor;
                    rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rend.receiveShadows = false;
                }

                show.CoreOrb = coreGo;
                show.CoreRenderer = rend;

                GameObject lightGo = new GameObject("core_light");
                lightGo.transform.SetParent(show.Root.transform, false);
                Light coreLight = lightGo.AddComponent<Light>();
                coreLight.type = LightType.Point;
                coreLight.color = primaryColor;
                coreLight.range = isFourfold ? 5f : 4f;
                coreLight.intensity = 1.8f;
                coreLight.shadows = LightShadows.None;
                show.CoreLight = coreLight;
            }

            // Orbiting icicles for Triad Frost or Fourfold Cataclysm
            if (kind == KindTriadFrost || isFourfold)
            {
                int count = 4;
                for (int i = 0; i < count; i++)
                {
                    GameObject shard = BuildIcicle(show.Root.transform, isFourfold ? 0.42f : 0.36f);
                    show.Satellites.Add(shard);
                }
            }

            // Orbiting fractured earth rocks for Earth spells or Fourfold Cataclysm
            if (kind == KindEarth || isFourfold)
            {
                int count = isFourfold ? 5 : 3;
                for (int i = 0; i < count; i++)
                {
                    GameObject rock = StormArt.Rock(isFourfold ? 0.32f : 0.14f);
                    rock.transform.SetParent(show.Root.transform, false);
                    show.Satellites.Add(rock);
                }
            }

            // Crackling lightning arcs for Lightning spells, Triad Lightning, and Fourfold Cataclysm
            if (kind == KindLightning || kind == KindTriadLightning || isFourfold)
            {
                int arcCount = isFourfold ? 8 : kind == KindTriadLightning ? 7 : 3;
                for (int i = 0; i < arcCount; i++)
                {
                    show.Arcs.Add(BuildArc(show.Root.transform));
                    show.NextArc.Add(0f);
                }
            }

            AudioSource source = show.Root.AddComponent<AudioSource>();
            source.clip = WizardSounds.CastLoop(kind);
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 6f;
            source.maxDistance = isFourfold ? 42f : isTriad ? 36f : 26f;
            State.ClassAudio.Apply(source, isFourfold || isTriad ? 0.45f : 0.5f, State.ClassAudio.IsLocalPlayer(player));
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
            show.Root.transform.position = player.transform.position;

            Vector3 left = HandPoint(player, show, 0);
            Vector3 right = HandPoint(player, show, 1);
            Vector3 forward = player.transform.forward;
            bool isTriad = show.Kind >= KindTriadFire && show.Kind <= KindTriadLightning;
            bool isFourfold = show.Kind == KindFourfold;
            Vector3 front = player.transform.position + (Vector3.up * 1.38f) + (forward * (isFourfold ? 1.15f : 0.9f));

            float pulse = 0.85f + (0.3f * Mathf.Sin(Time.time * (isFourfold ? 12f : 8f)));
            for (int side = 0; side < 2; side++)
            {
                Vector3 at = side == 0 ? left : right;
                show.HandLights[side].transform.position = at;
                show.HandLights[side].intensity = (1.1f + (prog * (isFourfold ? 3.2f : isTriad ? 2.4f : 1.1f))) * pulse;
            }

            if (show.Sound != null)
            {
                if (isFourfold)
                {
                    show.Sound.pitch = Mathf.Lerp(0.85f, 1.45f, prog);
                    State.ClassAudio.Apply(show.Sound, Mathf.Lerp(0.45f, 1f, prog), State.ClassAudio.IsLocalPlayer(player));
                }
                else if (isTriad)
                {
                    show.Sound.pitch = Mathf.Lerp(0.95f, 1.45f, prog);
                    State.ClassAudio.Apply(show.Sound, Mathf.Lerp(0.45f, 0.95f, prog), State.ClassAudio.IsLocalPlayer(player));
                }
                else
                {
                    show.Sound.pitch = Mathf.Lerp(0.95f, 1.18f, prog);
                    State.ClassAudio.Apply(show.Sound, Mathf.Lerp(0.42f, 0.68f, prog), State.ClassAudio.IsLocalPlayer(player));
                }
            }

            if (isFourfold)
            {
                UpdateFourfoldCast(player, show, left, right, front, prog, dt);
            }
            else if (isTriad)
            {
                UpdateTriadCast(player, show, left, right, front, prog, dt);
            }
            else
            {
                UpdateStandardCast(player, show, left, right, prog, dt);
            }
        }

        private static void UpdateStandardCast(Player player, CastShow show, Vector3 left, Vector3 right, float prog, float dt)
        {
            Color c1 = PrimaryColor(show.Kind);
            Color c2 = SecondaryColor(show.Kind);
            float rate = Mathf.Lerp(28f, 60f, prog);
            show.CarryA += dt * rate;
            while (show.CarryA >= 1f)
            {
                show.CarryA -= 1f;
                Vector3 hand = Random.value < 0.5f ? left : right;
                Vector3 offset = Random.insideUnitSphere * 0.22f;
                Vector3 vel = show.Kind == KindFire
                    ? (Vector3.up * Random.Range(0.4f, 0.9f)) + (Random.insideUnitSphere * 0.25f)
                    : (Random.insideUnitSphere * 0.35f) + (Vector3.up * 0.2f);
                StormArt.Emit(show.Primary, hand + offset, vel, Random.Range(0.08f, 0.16f), Random.Range(0.25f, 0.55f), Color.Lerp(c1, c2, Random.value));
            }

            // Orbiting tiny pebbles for Earth spells
            if (show.Kind == KindEarth)
            {
                Vector3 mid = (left + right) * 0.5f;
                for (int i = 0; i < show.Satellites.Count; i++)
                {
                    float ang = (Time.time * 4.5f) + (i * Mathf.PI * 2f / show.Satellites.Count);
                    float r = 0.34f + (prog * 0.16f);
                    Vector3 pos = mid + new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang * 1.5f) * 0.14f, Mathf.Sin(ang) * r);
                    show.Satellites[i].transform.position = pos;
                    show.Satellites[i].transform.Rotate(90f * dt, 140f * dt, 60f * dt);
                }
            }

            // Crackling arcs between hands for Lightning spells
            if (show.Kind == KindLightning)
            {
                for (int i = 0; i < show.Arcs.Count; i++)
                {
                    if (Time.time < show.NextArc[i])
                    {
                        continue;
                    }

                    show.NextArc[i] = Time.time + Random.Range(0.04f, 0.09f);
                    DrawJaggedArc(show.Arcs[i], left, right, 0.025f, new Color(0.75f, 0.92f, 1f, 0.95f), 0.12f);
                }
            }
        }

        private static void UpdateTriadCast(Player player, CastShow show, Vector3 left, Vector3 right, Vector3 front, float prog, float dt)
        {
            float scale = Mathf.Lerp(0.24f, 1.15f, prog);
            float pulse = 1f + (0.09f * Mathf.Sin(Time.time * 14f));
            if (show.CoreOrb != null)
            {
                show.CoreOrb.transform.position = front;
                show.CoreOrb.transform.localScale = Vector3.one * (scale * pulse);
                show.CoreOrb.transform.Rotate(55f * dt, 120f * dt, 35f * dt);
            }

            if (show.CoreLight != null)
            {
                show.CoreLight.transform.position = front;
                show.CoreLight.intensity = Mathf.Lerp(1.6f, 7.2f, prog) * (0.9f + (0.18f * Mathf.Sin(Time.time * 16f)));
                show.CoreLight.range = Mathf.Lerp(3.5f, 10f, prog);
            }

            Color c1 = PrimaryColor(show.Kind);
            Color c2 = SecondaryColor(show.Kind);

            // Spiraling elemental vortex drawn from hands and air into the growing orb
            show.CarryA += dt * Mathf.Lerp(55f, 175f, prog);
            while (show.CarryA >= 1f)
            {
                show.CarryA -= 1f;
                Vector3 spawn = Random.value < 0.4f
                    ? (Random.value < 0.5f ? left : right) + (Random.insideUnitSphere * 0.18f)
                    : front + (Random.onUnitSphere * Mathf.Lerp(0.6f, 1.6f, prog));
                Vector3 inward = (front - spawn).normalized * Mathf.Lerp(1.4f, 3.2f, prog);
                Vector3 swirl = Vector3.Cross(inward, Vector3.up).normalized * Mathf.Lerp(0.6f, 1.8f, prog);
                StormArt.Emit(show.Primary, spawn, inward + swirl, Random.Range(0.11f, 0.24f) * (0.7f + prog * 0.7f), Random.Range(0.28f, 0.58f), Color.Lerp(c1, c2, Random.value));
            }

            // Radiant surge radiating off the core
            show.CarryB += dt * Mathf.Lerp(25f, 90f, prog);
            while (show.CarryB >= 1f)
            {
                show.CarryB -= 1f;
                Vector3 dir = Random.onUnitSphere;
                Vector3 vel = show.Kind == KindTriadFire
                    ? (dir * 0.7f) + (Vector3.up * Random.Range(0.8f, 1.8f))
                    : dir * Random.Range(0.5f, 1.4f);
                StormArt.Emit(show.Secondary, front + (dir * scale * 0.45f), vel, Random.Range(0.1f, 0.22f), Random.Range(0.25f, 0.5f), Color.Lerp(c2, Color.white, Random.value * 0.4f));
            }

            // Orbiting icicles for Triad Frost
            if (show.Kind == KindTriadFrost)
            {
                float speed = Mathf.Lerp(2.4f, 7.5f, prog);
                float radius = Mathf.Lerp(0.45f, 1.1f, prog);
                for (int i = 0; i < show.Satellites.Count; i++)
                {
                    float ang = (show.Age * speed) + (i * Mathf.PI * 2f / show.Satellites.Count);
                    Vector3 offset = new Vector3(Mathf.Cos(ang) * radius, Mathf.Sin((ang * 1.5f) + i) * 0.28f, Mathf.Sin(ang) * radius);
                    GameObject shard = show.Satellites[i];
                    shard.transform.position = front + offset;
                    shard.transform.localScale = Vector3.one * Mathf.Lerp(0.75f, 1.45f, prog);
                    shard.transform.rotation = Quaternion.LookRotation((front - shard.transform.position).normalized) * Quaternion.Euler(90f, 0f, show.Age * 160f);
                }
            }

            // Jagged crackling lightning arcs for Triad Lightning
            if (show.Kind == KindTriadLightning)
            {
                for (int i = 0; i < show.Arcs.Count; i++)
                {
                    if (Time.time < show.NextArc[i])
                    {
                        continue;
                    }

                    show.NextArc[i] = Time.time + Random.Range(0.03f, 0.07f);
                    Vector3 a = i == 0 ? left : i == 1 ? right : front + (Random.onUnitSphere * scale * 0.35f);
                    Vector3 b = i < 2 ? front : front + (Random.onUnitSphere * Mathf.Lerp(0.7f, 1.85f, prog));
                    float width = Mathf.Lerp(0.025f, 0.065f, prog);
                    Color col = Random.value < 0.5f ? new Color(0.9f, 0.96f, 1f, 1f) : new Color(0.45f, 0.78f, 1f, 0.95f);
                    DrawJaggedArc(show.Arcs[i], a, b, width, col, Mathf.Lerp(0.12f, 0.32f, prog));
                }
            }
        }

        private static void UpdateFourfoldCast(Player player, CastShow show, Vector3 left, Vector3 right, Vector3 front, float prog, float dt)
        {
            float scale = Mathf.Lerp(0.24f, 1.48f, prog);
            float pulse = 1f + (0.11f * Mathf.Sin(Time.time * 16f));
            if (show.CoreOrb != null)
            {
                show.CoreOrb.transform.position = front;
                show.CoreOrb.transform.localScale = Vector3.one * (scale * pulse);
                show.CoreOrb.transform.Rotate(75f * dt, 150f * dt, 45f * dt);
                if (show.CoreRenderer != null)
                {
                    Color cycle = FourfoldCycleColor(Time.time * 2.2f);
                    show.CoreRenderer.material.color = Color.Lerp(cycle, Color.white, 0.35f + (prog * 0.35f));
                }
            }

            if (show.CoreLight != null)
            {
                show.CoreLight.transform.position = front;
                show.CoreLight.color = FourfoldCycleColor(Time.time * 2.6f);
                show.CoreLight.intensity = Mathf.Lerp(2.0f, 9.5f, prog) * (0.9f + (0.2f * Mathf.Sin(Time.time * 18f)));
                show.CoreLight.range = Mathf.Lerp(4.5f, 14f, prog);
            }

            // Orbiting icicles (first 4) + fractured earth rocks (remaining 5)
            float speed = Mathf.Lerp(2.2f, 8.5f, prog);
            float radius = Mathf.Lerp(0.48f, 1.38f, prog);
            for (int i = 0; i < show.Satellites.Count; i++)
            {
                bool isIce = i < 4;
                int groupIndex = isIce ? i : i - 4;
                int groupCount = isIce ? 4 : Mathf.Max(1, show.Satellites.Count - 4);
                float dir = isIce ? 1f : -1.15f;
                float ang = (show.Age * speed * dir) + (groupIndex * Mathf.PI * 2f / groupCount);
                float r = isIce ? radius : radius * 1.18f;
                float y = isIce ? Mathf.Sin(ang * 1.5f) * 0.38f : Mathf.Cos(ang * 1.3f) * 0.45f;
                Vector3 pos = front + new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                GameObject sat = show.Satellites[i];
                sat.transform.position = pos;
                sat.transform.localScale = Vector3.one * Mathf.Lerp(0.7f, 1.55f, prog);
                sat.transform.Rotate(110f * dt, 175f * dt, 85f * dt);
            }

            // All four elements' particles swirling together into the colossal vortex
            show.CarryA += dt * Mathf.Lerp(90f, 260f, prog);
            while (show.CarryA >= 1f)
            {
                show.CarryA -= 1f;
                int pick = Random.Range(0, 4);
                Color col = pick == 0 ? new Color(1f, 0.42f, 0.08f, 0.95f)       // Fire
                    : pick == 1 ? new Color(0.55f, 0.92f, 1f, 0.92f)             // Frost
                    : pick == 2 ? new Color(0.72f, 0.85f, 1f, 1f)                // Lightning
                    : new Color(0.62f, 0.46f, 0.28f, 0.9f);                      // Earth
                Vector3 spawn = Random.value < 0.35f
                    ? (Random.value < 0.5f ? left : right) + (Random.insideUnitSphere * 0.2f)
                    : front + (Random.onUnitSphere * Mathf.Lerp(0.7f, 2.1f, prog));
                Vector3 inward = (front - spawn).normalized * Mathf.Lerp(1.6f, 3.8f, prog);
                Vector3 swirl = Vector3.Cross(inward, Vector3.up).normalized * Mathf.Lerp(0.9f, 2.4f, prog);
                StormArt.Emit(show.Primary, spawn, inward + swirl, Random.Range(0.12f, 0.28f) * (0.75f + prog * 0.7f), Random.Range(0.3f, 0.65f), col);
            }

            // Blazing outer corona sparks
            show.CarryB += dt * Mathf.Lerp(35f, 120f, prog);
            while (show.CarryB >= 1f)
            {
                show.CarryB -= 1f;
                Vector3 dir = Random.onUnitSphere;
                Color col = FourfoldCycleColor(Random.Range(0f, 6.28f));
                StormArt.Emit(show.Secondary, front + (dir * scale * 0.5f), (dir * Random.Range(0.8f, 2.2f)) + (Vector3.up * 0.6f), Random.Range(0.12f, 0.26f), Random.Range(0.25f, 0.55f), col);
            }

            // 8 crackling lightning arcs leaping between hands, core, and orbiting elements
            for (int i = 0; i < show.Arcs.Count; i++)
            {
                if (Time.time < show.NextArc[i])
                {
                    continue;
                }

                show.NextArc[i] = Time.time + Random.Range(0.025f, 0.065f);
                Vector3 a = i == 0 ? left : i == 1 ? right : front + (Random.onUnitSphere * scale * 0.4f);
                Vector3 b = i < 2
                    ? front
                    : (show.Satellites.Count > 0 && i < 6 ? show.Satellites[i % show.Satellites.Count].transform.position : front + (Random.onUnitSphere * Mathf.Lerp(0.9f, 2.2f, prog)));
                float width = Mathf.Lerp(0.03f, 0.075f, prog);
                Color col = Random.value < 0.5f ? new Color(0.92f, 0.96f, 1f, 1f) : new Color(0.5f, 0.8f, 1f, 0.98f);
                DrawJaggedArc(show.Arcs[i], a, b, width, col, Mathf.Lerp(0.14f, 0.36f, prog));
            }
        }

        private static void SpawnProjection(bool fourfold, string element, Vector3 from, Vector3 to, float radius, System.Action onArrive, bool isLocalPlayer = true)
        {
            GameObject root = new GameObject(fourfold ? "vc_wiz_proj_fourfold" : "vc_wiz_proj_" + element);
            root.transform.position = from;
            Vector3 dir = to - from;
            if (dir.sqrMagnitude > 0.01f)
            {
                root.transform.rotation = Quaternion.LookRotation(dir.normalized);
            }

            float coreScale = fourfold ? 1.55f : 1.15f;
            int kind = fourfold ? KindFourfold : element == "fire" ? KindTriadFire : element == "frost" ? KindTriadFrost : KindTriadLightning;
            Color primary = PrimaryColor(kind);
            Color secondary = SecondaryColor(kind);

            // Oversized radiant core orb
            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "proj_core";
            Collider col = orb.GetComponent<Collider>();
            if (col != null)
            {
                Object.Destroy(col);
            }

            orb.transform.SetParent(root.transform, false);
            orb.transform.localScale = Vector3.one * coreScale;
            Renderer rend = orb.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = OrbMaterial();
                rend.material.color = fourfold ? new Color(1f, 0.96f, 0.88f, 0.95f) : Color.Lerp(primary, Color.white, 0.25f);
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }

            // Thick glowing trail ribbon
            TrailRenderer trail = root.AddComponent<TrailRenderer>();
            trail.time = fourfold ? 0.55f : 0.42f;
            trail.startWidth = fourfold ? 1.65f : 1.15f;
            trail.endWidth = 0.08f;
            trail.sharedMaterial = LineMaterial();
            trail.startColor = primary;
            trail.endColor = new Color(secondary.r, secondary.g, secondary.b, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;

            // Intense moving point light
            Light light = root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = primary;
            light.intensity = fourfold ? 10f : 7f;
            light.range = fourfold ? 15f : 10f;
            light.shadows = LightShadows.None;

            Projection proj = new Projection();
            proj.Root = root;
            proj.Fourfold = fourfold;
            proj.IsLocalPlayer = isLocalPlayer;
            proj.Element = element ?? "fire";
            proj.From = from;
            proj.To = to;
            proj.Radius = Mathf.Max(radius, 4.5f);
            proj.Elapsed = 0f;
            float dist = Vector3.Distance(from, to);
            proj.Duration = Mathf.Clamp(dist / (fourfold ? 34f : 38f), 0.22f, 0.65f);
            proj.Wake = StormArt.Particles(root.transform, "wake", fourfold ? 900 : 500, 0f);
            proj.OnArrive = onArrive;

            // Orbiting satellites flying with the projection
            if (fourfold)
            {
                // Fireball + 3 frost icicles + 4 fractured earth boulders
                GameObject fireSat = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Collider fcol = fireSat.GetComponent<Collider>();
                if (fcol != null)
                {
                    Object.Destroy(fcol);
                }

                fireSat.transform.SetParent(root.transform, false);
                fireSat.transform.localScale = Vector3.one * 0.65f;
                Renderer frend = fireSat.GetComponent<Renderer>();
                if (frend != null)
                {
                    frend.sharedMaterial = OrbMaterial();
                    frend.material.color = new Color(1f, 0.38f, 0.05f, 0.95f);
                }

                proj.Orbiters.Add(fireSat);
                for (int i = 0; i < 3; i++)
                {
                    proj.Orbiters.Add(BuildIcicle(root.transform, 0.55f));
                }

                for (int i = 0; i < 4; i++)
                {
                    GameObject rock = StormArt.Rock(0.45f);
                    rock.transform.SetParent(root.transform, false);
                    proj.Orbiters.Add(rock);
                }

                for (int i = 0; i < 6; i++)
                {
                    proj.Arcs.Add(BuildArc(root.transform));
                }
            }
            else if (element == "frost")
            {
                for (int i = 0; i < 4; i++)
                {
                    proj.Orbiters.Add(BuildIcicle(root.transform, 0.5f));
                }
            }
            else if (element == "lightning")
            {
                for (int i = 0; i < 5; i++)
                {
                    proj.Arcs.Add(BuildArc(root.transform));
                }
            }

            projections.Add(proj);

            // Launch flash + dramatic release audio at caster's hands
            EffectVisuals.Flash(from, fourfold ? "fire" : element, fourfold ? 7f : 5f);
            if (fourfold)
            {
                WizardSounds.Play(WizardSounds.FourfoldRelease(), from, 1f, 48f, isLocalPlayer);
            }
            else
            {
                WizardSounds.Play(WizardSounds.TriadRelease(element), from, 0.95f, 40f, isLocalPlayer);
            }
        }

        private static void TickProjections()
        {
            float dt = Time.deltaTime;
            for (int i = projections.Count - 1; i >= 0; i--)
            {
                Projection p = projections[i];
                if (p.Root == null)
                {
                    projections.RemoveAt(i);
                    continue;
                }

                p.Elapsed += dt;
                float u = Mathf.Clamp01(p.Elapsed / p.Duration);
                Vector3 pos = Vector3.Lerp(p.From, p.To, u);
                p.Root.transform.position = pos;

                // Spiral orbiters around the surging core
                for (int j = 0; j < p.Orbiters.Count; j++)
                {
                    float ang = (p.Elapsed * 14f) + (j * Mathf.PI * 2f / p.Orbiters.Count);
                    float r = p.Fourfold ? 0.95f : 0.65f;
                    Vector3 local = new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r, Mathf.Sin(ang * 0.7f) * 0.35f);
                    p.Orbiters[j].transform.localPosition = local;
                    p.Orbiters[j].transform.Rotate(240f * dt, 300f * dt, 180f * dt);
                }

                // Crackling lightning arcs wrapping the flying wave
                for (int j = 0; j < p.Arcs.Count; j++)
                {
                    Vector3 a = pos + (Random.onUnitSphere * (p.Fourfold ? 0.65f : 0.45f));
                    Vector3 b = pos + (Random.onUnitSphere * (p.Fourfold ? 1.85f : 1.35f));
                    DrawJaggedArc(p.Arcs[j], a, b, p.Fourfold ? 0.075f : 0.06f, new Color(0.85f, 0.95f, 1f, 1f), 0.35f);
                }

                // Continuous particle wake
                p.Carry += dt * (p.Fourfold ? 340f : 200f);
                int kind = p.Fourfold ? KindFourfold : p.Element == "fire" ? KindTriadFire : p.Element == "frost" ? KindTriadFrost : KindTriadLightning;
                while (p.Carry >= 1f)
                {
                    p.Carry -= 1f;
                    Color col = p.Fourfold ? FourfoldCycleColor(Random.Range(0f, 6.28f)) : Color.Lerp(PrimaryColor(kind), SecondaryColor(kind), Random.value);
                    Vector3 offset = Random.insideUnitSphere * (p.Fourfold ? 0.85f : 0.55f);
                    Vector3 vel = (Random.insideUnitSphere * 1.8f) + (Vector3.up * 0.5f);
                    StormArt.Emit(p.Wake, pos + offset, vel, Random.Range(0.22f, 0.48f), Random.Range(0.25f, 0.55f), col);
                }

                if (u >= 1f)
                {
                    DetonateProjection(p);
                    projections.RemoveAt(i);
                }
            }
        }

        private static void DetonateProjection(Projection p)
        {
            Vector3 at = p.To;
            if (p.OnArrive != null)
            {
                p.OnArrive();
            }

            // Huge multi-layered impact burst
            GameObject burstGo = new GameObject(p.Fourfold ? "vc_wiz_fourfold_burst" : "vc_wiz_triad_burst");
            burstGo.transform.position = at;
            ParticleSystem ps = StormArt.Particles(burstGo.transform, "detonation", p.Fourfold ? 600 : 320, 0.35f);
            int count = p.Fourfold ? 240 : 130;
            int kind = p.Fourfold ? KindFourfold : p.Element == "fire" ? KindTriadFire : p.Element == "frost" ? KindTriadFrost : KindTriadLightning;
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.85f + 0.15f;
                float speed = Random.Range(2.5f, p.Fourfold ? 11.5f : 8.5f);
                Color col = p.Fourfold
                    ? FourfoldCycleColor((i / (float)count) * 6.28f)
                    : Color.Lerp(PrimaryColor(kind), SecondaryColor(kind), Random.value);
                StormArt.Emit(ps, at + (Random.insideUnitSphere * 0.6f), dir * speed, Random.Range(0.32f, p.Fourfold ? 0.85f : 0.62f), Random.Range(0.45f, 1.05f), col);
            }

            Light blastLight = burstGo.AddComponent<Light>();
            blastLight.type = LightType.Point;
            blastLight.color = p.Fourfold ? new Color(1f, 0.85f, 0.6f) : PrimaryColor(kind);
            blastLight.intensity = p.Fourfold ? 14f : 10f;
            blastLight.range = p.Radius * 2.4f;
            blastLight.shadows = LightShadows.None;
            Object.Destroy(burstGo, 1.4f);

            if (p.Fourfold)
            {
                WizardSounds.Play(WizardSounds.FourfoldImpact(), at, 1f, 55f, p.IsLocalPlayer);
            }
            else
            {
                WizardSounds.Play(WizardSounds.TriadImpact(p.Element), at, 0.95f, 45f, p.IsLocalPlayer);
            }

            // Let the trail fade briefly while hiding the core
            Object.Destroy(p.Root, 0.45f);
            for (int c = 0; c < p.Root.transform.childCount; c++)
            {
                Transform child = p.Root.transform.GetChild(c);
                if (child.name != "wake")
                {
                    child.gameObject.SetActive(false);
                }
            }
        }

        private static void ClearProjections()
        {
            for (int i = 0; i < projections.Count; i++)
            {
                if (projections[i].Root != null)
                {
                    Object.Destroy(projections[i].Root);
                }
            }

            projections.Clear();
        }

        private static Vector3 HandPoint(Player player, CastShow show, int side)
        {
            if (show.Hands[side] != null)
            {
                return show.Hands[side].position;
            }

            Transform body = player.transform;
            return body.position + (Vector3.up * 1.28f) + (body.forward * 0.42f) + (body.right * (side == 0 ? -0.28f : 0.28f));
        }

        private static GameObject BuildIcicle(Transform parent, float scale)
        {
            GameObject go = new GameObject("icicle");
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = StormArt.Icicle();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = StormArt.Plain();
            mr.material.color = new Color(0.65f, 0.92f, 1f, 0.92f);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static LineRenderer BuildArc(Transform parent)
        {
            GameObject go = new GameObject("arc");
            go.transform.SetParent(parent, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = ArcPoints;
            line.sharedMaterial = LineMaterial();
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 2;
            return line;
        }

        private static void DrawJaggedArc(LineRenderer line, Vector3 from, Vector3 to, float width, Color color, float jitter)
        {
            line.startWidth = width;
            line.endWidth = width * 0.55f;
            line.startColor = color;
            line.endColor = new Color(color.r, color.g, color.b, 0.5f);
            for (int p = 0; p < ArcPoints; p++)
            {
                float u = p / (float)(ArcPoints - 1);
                Vector3 pt = Vector3.Lerp(from, to, u);
                if (p > 0 && p < ArcPoints - 1)
                {
                    pt += Random.insideUnitSphere * jitter;
                }

                line.SetPosition(p, pt);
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

        private static Color PrimaryColor(int kind)
        {
            switch (kind)
            {
                case KindFire:
                case KindTriadFire:
                    return new Color(1f, 0.45f, 0.08f, 0.95f);
                case KindFrost:
                case KindTriadFrost:
                    return new Color(0.45f, 0.88f, 1f, 0.95f);
                case KindLightning:
                case KindTriadLightning:
                    return new Color(0.65f, 0.85f, 1f, 1f);
                case KindEarth:
                    return new Color(0.82f, 0.62f, 0.32f, 0.92f);
                case KindArcane:
                    return new Color(0.88f, 0.62f, 1f, 0.95f);
                case KindFourfold:
                    return new Color(1f, 0.82f, 0.55f, 0.98f);
                default:
                    return new Color(0.55f, 0.8f, 1f, 0.95f);
            }
        }

        private static Color SecondaryColor(int kind)
        {
            switch (kind)
            {
                case KindFire:
                case KindTriadFire:
                    return new Color(1f, 0.85f, 0.25f, 0.95f);
                case KindFrost:
                case KindTriadFrost:
                    return new Color(0.88f, 0.98f, 1f, 0.95f);
                case KindLightning:
                case KindTriadLightning:
                    return new Color(0.95f, 0.98f, 1f, 1f);
                case KindEarth:
                    return new Color(0.55f, 0.42f, 0.24f, 0.9f);
                case KindArcane:
                    return new Color(1f, 0.85f, 0.45f, 0.95f);
                default:
                    return Color.white;
            }
        }

        private static Color FourfoldCycleColor(float phase)
        {
            float m = Mathf.Repeat(phase, 4f);
            if (m < 1f)
            {
                return Color.Lerp(new Color(1f, 0.42f, 0.08f, 0.95f), new Color(0.45f, 0.88f, 1f, 0.95f), m);
            }

            if (m < 2f)
            {
                return Color.Lerp(new Color(0.45f, 0.88f, 1f, 0.95f), new Color(0.75f, 0.85f, 1f, 1f), m - 1f);
            }

            if (m < 3f)
            {
                return Color.Lerp(new Color(0.75f, 0.85f, 1f, 1f), new Color(0.82f, 0.58f, 0.28f, 0.95f), m - 2f);
            }

            return Color.Lerp(new Color(0.82f, 0.58f, 0.28f, 0.95f), new Color(1f, 0.42f, 0.08f, 0.95f), m - 3f);
        }
    }
}
