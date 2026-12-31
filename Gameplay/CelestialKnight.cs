using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Hidden IDestructible target on the Celestial Knight so hostile MonsterAI creatures can lock
    /// onto and swing at the knight via StaticTarget without instantiating any vanilla creature prefab.
    /// </summary>
    internal sealed class CelestialKnightTarget : MonoBehaviour, IDestructible
    {
        internal float MaxHp = 450f;
        internal float Hp = 450f;
        internal CelestialKnightController Controller;

        public void Damage(HitData hit)
        {
            if (hit == null || Hp <= 0f)
            {
                return;
            }

            float total = hit.GetTotalDamage();
            if (total > 0f)
            {
                Hp = Mathf.Max(0f, Hp - total);
                EffectVisuals.Flash(transform.position + Vector3.up * 1.4f, "gold", 1.8f);
                if (Hp <= 0f && Controller != null)
                {
                    Controller.TriggerEarlyDeparture();
                }
            }
        }

        public DestructibleType GetDestructibleType()
        {
            return DestructibleType.Character;
        }
    }

    /// <summary>
    /// Fully custom Celestial Knight MonoBehaviour (zero vanilla creature, humanoid, or AI prefab).
    /// Plays baked Quaternius CC0 vertex-animation clips (.vca) for horse (gallop/walk/idle/rear)
    /// and seated armored knight (ride/mounted sword cleave), with view-dependent ghostly Fresnel
    /// transparency, drifting mist trail, footfall-synced CC0 hoofbeats, Public Domain horse neigh,
    /// 12 m MonsterAI taunt onto its own StaticTarget+IDestructible collider, real HitData spirit
    /// damage, and automatic fallback to 0.3.378 rigid OBJ parts if any clip is missing.
    /// </summary>
    internal sealed class CelestialKnightController : MonoBehaviour
    {
        private static readonly FieldInfo MonsterTargetCreature = AccessTools.Field(typeof(MonsterAI), "m_targetCreature");
        private static readonly FieldInfo MonsterTargetStatic = AccessTools.Field(typeof(MonsterAI), "m_targetStatic");
        private static readonly MethodInfo BaseAiAlertMethod = AccessTools.Method(typeof(BaseAI), "Alert");

        private static Texture2D cachedMistTex;

        private Player owner;
        private ZDOID ownerId;
        private int ownerKey;
        private bool authoritative;

        private float duration;
        private float elapsed;
        private float damage;
        private bool departed;

        // Baked vertex-animation state (primary path)
        private CelestialVertexAnim.HorseClipSet horseClips;
        private CelestialVertexAnim.KnightClipSet knightClips;
        private Mesh horseDynMesh;
        private Mesh knightDynMesh;
        private Vector3[] horseVerts;
        private Vector3[] horseNorms;
        private Color32[] horseColors;
        private Vector3[] knightVerts;
        private Vector3[] knightNorms;
        private Color32[] knightColors;
        private bool useVertexAnim;

        // Rigid OBJ fallback state (0.3.378 path)
        private HorseObjLoader.HorseRig horse;
        private CelestialKnightLoader.KnightRig knight;
        private Transform riderPivot;

        private readonly List<Material> instanceMats = new List<Material>();
        private Light glowLight;
        private ParticleSystem mistPs;
        private float mistCarry;
        private bool mistLogged;
        private string mistMatDesc = "none";
        private bool hoofFrontToggle;
        private static Texture cachedVanillaMistTex;
        private static bool vanillaMistSearched;
        private GameObject arrivalBeam;
        private Material beamMat;
        private StaticTarget staticTarget;
        private CelestialKnightTarget destructible;

        // Ride-in & combat state
        private bool ridingIn = true;
        private Vector3 rideStart;
        private Vector3 rideEnd;
        private float rideElapsed;
        private const float RideDuration = 1.45f;

        private float horseCyclePhase;
        private float knightCyclePhase;
        private float gallopPhase;
        private float tauntWait;
        private float whinnyWait;
        private float attackCooldown;
        private float swingElapsed = -1f;
        private bool swingHitApplied;
        private const float SwingDuration = 0.68f;
        private Character currentTarget;

        private static readonly Color HorseCoreTint = new Color(0.66f, 0.84f, 1.0f, 1f);
        private static readonly Color HorseRimTint = new Color(0.92f, 0.97f, 1.0f, 1f);
        private static readonly Color KnightCoreTint = new Color(0.74f, 0.88f, 1.0f, 1f);
        private static readonly Color KnightRimTint = new Color(1.0f, 0.96f, 0.84f, 1f);
        private const float CoreAlpha = 0.06f;
        private const float RimAlpha = 0.42f;
        private const float BaseLightIntensity = 0.75f;

        internal void Begin(Player caster, ZDOID casterId, int key, Vector3 spawnPos, Vector3 rallyPos, float dur, float dmg, float hp, bool isAuthoritative)
        {
            owner = caster;
            ownerId = casterId;
            ownerKey = key;
            authoritative = isAuthoritative;
            duration = Mathf.Max(4f, dur);
            damage = Mathf.Max(10f, dmg);
            whinnyWait = UnityEngine.Random.Range(14f, 20f);

            rideStart = SnapGroundInstant(spawnPos);
            rideEnd = SnapGroundInstant(rallyPos);
            transform.position = rideStart;
            Vector3 flat = rideEnd - rideStart;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
            }

            // Build hidden collider + StaticTarget + IDestructible so MonsterAI can target the knight directly
            CapsuleCollider col = gameObject.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.35f, 0.05f);
            col.radius = 0.85f;
            col.height = 2.6f;
            col.isTrigger = false;

            staticTarget = gameObject.AddComponent<StaticTarget>();
            staticTarget.m_primaryTarget = true;
            staticTarget.m_randomTarget = false;

            destructible = gameObject.AddComponent<CelestialKnightTarget>();
            destructible.MaxHp = Mathf.Max(150f, hp);
            destructible.Hp = destructible.MaxHp;
            destructible.Controller = this;

            try
            {
                BuildVisuals();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: celestial knight visuals failed: " + ex.Message);
                BuildFallbackVisuals();
            }

            try
            {
                SpawnArrivalColumn(rideStart);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: celestial knight arrival column failed: " + ex.Message);
            }

            try
            {
                CelestialKnightAudio.PlayArrive(rideStart, rideEnd);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: celestial knight arrival sound failed: " + ex.Message);
            }

            Debug.Log("Valheim Classes: celestial knight spawn position " + rideStart.ToString("F2")
                + " rally " + rideEnd.ToString("F2")
                + " authoritative " + authoritative
                + " vertexAnim " + useVertexAnim
                + " horse " + (useVertexAnim || horse != null)
                + " knight " + (useVertexAnim || knight != null));
        }

        internal void TriggerEarlyDeparture()
        {
            if (departed)
            {
                return;
            }

            float remaining = duration - elapsed;
            if (remaining > 1.25f)
            {
                elapsed = duration - 1.2f;
            }
        }

        private void BuildVisuals()
        {
            Material ghostMat = ClericSummons.CreateGhostlySilhouetteMaterial(Color.white);
            if (ghostMat != null)
            {
                instanceMats.Add(ghostMat);
            }

            // Primary path: baked Quaternius vertex-animation clips (.vca)
            horseClips = CelestialVertexAnim.LoadHorseClips();
            knightClips = CelestialVertexAnim.LoadKnightClips();

            if (ghostMat != null && horseClips != null && knightClips != null)
            {
                useVertexAnim = true;
                horseDynMesh = CreateAnimMeshObject("vc_celestial_horse_anim", horseClips.Gallop, ghostMat, out horseVerts, out horseNorms, out horseColors);
                knightDynMesh = CreateAnimMeshObject("vc_celestial_knight_anim", knightClips.Ride, ghostMat, out knightVerts, out knightNorms, out knightColors);
                UpdateVertexAnimations(0f, 0f, 0.05f);
                Debug.Log("Valheim Classes: celestial knight using vertex-animation clips (horseVerts="
                    + horseClips.Gallop.VertexCount + " knightVerts=" + knightClips.Ride.VertexCount + ")");
                Debug.Log("Valheim Classes: celestial knight visual path: VCA clips");
            }
            else
            {
                // Fallback path: 0.3.378 rigid OBJ parts with ghostly translucent material
                useVertexAnim = false;
                Material fallbackHorseMat = ClericSummons.CreateGhostlySilhouetteMaterial(new Color(0.75f, 0.89f, 1.0f, 0.28f));
                Material fallbackKnightMat = ClericSummons.CreateGhostlySilhouetteMaterial(new Color(0.86f, 0.93f, 1.0f, 0.32f));
                if (fallbackHorseMat != null) instanceMats.Add(fallbackHorseMat);
                if (fallbackKnightMat != null) instanceMats.Add(fallbackKnightMat);

                horse = HorseObjLoader.BuildHorse(transform, fallbackHorseMat);

                GameObject pivotGo = new GameObject("RiderPivot");
                pivotGo.transform.SetParent(transform, false);
                pivotGo.transform.localPosition = Vector3.zero;
                pivotGo.transform.localRotation = Quaternion.identity;
                riderPivot = pivotGo.transform;

                knight = CelestialKnightLoader.BuildKnight(riderPivot, fallbackKnightMat);

                int horseParts = CountHorseParts(horse);
                int knightParts = knight != null ? knight.Renderers.Count : 0;
                Debug.Log("Valheim Classes: celestial knight visual path: rigid fallback");
                Debug.Log("Valheim Classes: celestial knight rigid fallback load horse=" + (horse != null && horseParts > 0)
                    + " horseParts=" + horseParts
                    + " knight=" + (knight != null && knightParts > 0)
                    + " knightParts=" + knightParts);

                if (fallbackHorseMat == null || fallbackKnightMat == null || horse == null || horseParts == 0 || knight == null || knightParts == 0)
                {
                    Debug.LogWarning("Valheim Classes: celestial knight model incomplete (horseParts=" + horseParts + ", knightParts=" + knightParts + "); adding a visible fallback.");
                    BuildFallbackVisuals();
                }
            }

            // Soft spectral blue-white point light (subtle so it never washes the silhouette to solid white)
            GameObject lightGo = new GameObject("CelestialLight");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.0f, 0.1f);
            glowLight = lightGo.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(0.76f, 0.90f, 1.0f, 1f);
            glowLight.range = 8f;
            glowLight.intensity = 0f;

            BuildMistTrail();
            BuildTrailingMotes();
        }

        private Mesh CreateAnimMeshObject(
            string name,
            CelestialVertexAnim.Clip initialClip,
            Material mat,
            out Vector3[] verts,
            out Vector3[] norms,
            out Color32[] colors)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            verts = new Vector3[initialClip.VertexCount];
            norms = new Vector3[initialClip.VertexCount];
            colors = new Color32[initialClip.VertexCount];
            CelestialVertexAnim.SampleInto(initialClip, 0f, verts, norms);

            Mesh mesh = new Mesh();
            mesh.name = name;
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = initialClip.Uvs;
            mesh.triangles = initialClip.Triangles;
            mesh.colors32 = colors;
            mesh.bounds = initialClip.Bounds;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mesh;
        }

        private static Texture2D GetMistTexture()
        {
            if (cachedMistTex != null)
            {
                return cachedMistTex;
            }

            const int Size = 64;
            Texture2D tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[Size * Size];
            float half = (Size - 1) * 0.5f;

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r2 = dx * dx + dy * dy;
                    // Smooth wispy Gaussian puff with soft edge falloff
                    float a = r2 >= 1f ? 0f : Mathf.Exp(-3.2f * r2) * (1f - r2);
                    byte ab = (byte)Mathf.Clamp((int)(a * 255f), 0, 255);
                    pixels[y * Size + x] = new Color32(230, 244, 255, ab);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            cachedMistTex = tex;
            return cachedMistTex;
        }

        private static Texture BorrowVanillaMistTexture()
        {
            if (vanillaMistSearched)
            {
                return cachedVanillaMistTex;
            }

            vanillaMistSearched = true;
            if (ZNetScene.instance == null)
            {
                return null;
            }

            string[] prefabs = { "vfx_Frost", "vfx_cold", "staff_iceshard_projectile", "fire_pit", "piece_groundtorch", "bonfire", "hearth" };
            string[] hints = { "smoke", "mist", "fog", "frost", "cold", "cloud" };

            for (int i = 0; i < prefabs.Length; i++)
            {
                GameObject pf = ZNetScene.instance.GetPrefab(prefabs[i]);
                if (pf == null)
                {
                    continue;
                }

                ParticleSystemRenderer[] rends = pf.GetComponentsInChildren<ParticleSystemRenderer>(true);
                for (int r = 0; r < rends.Length; r++)
                {
                    Material m = rends[r] != null ? rends[r].sharedMaterial : null;
                    if (m == null || m.mainTexture == null)
                    {
                        continue;
                    }

                    string nm = (rends[r].name + " " + m.name + " " + m.mainTexture.name).ToLowerInvariant();
                    for (int h = 0; h < hints.Length; h++)
                    {
                        if (nm.IndexOf(hints[h]) >= 0)
                        {
                            cachedVanillaMistTex = m.mainTexture;
                            Debug.Log("Valheim Classes: borrowed vanilla mist texture " + m.mainTexture.name + " from " + prefabs[i]);
                            return cachedVanillaMistTex;
                        }
                    }
                }
            }

            return null;
        }

        private void BuildMistTrail()
        {
            GameObject psGo = new GameObject("CelestialMistTrail");
            psGo.transform.SetParent(transform, false);
            psGo.transform.localPosition = Vector3.zero;

            mistPs = psGo.AddComponent<ParticleSystem>();
            mistPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = mistPs.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.03f;
            main.maxParticles = 180;

            ParticleSystem.EmissionModule em = mistPs.emission;
            em.enabled = false;

            ParticleSystem.SizeOverLifetimeModule sol = mistPs.sizeOverLifetime;
            sol.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 0.65f);
            sizeCurve.AddKey(0.45f, 1.25f);
            sizeCurve.AddKey(1f, 1.70f);
            sol.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            ParticleSystem.ColorOverLifetimeModule col = mistPs.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.84f, 0.94f, 1.0f), 0f), new GradientColorKey(new Color(0.72f, 0.86f, 0.98f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(0.55f, 0.65f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            ParticleSystemRenderer r = psGo.GetComponent<ParticleSystemRenderer>();
            if (r != null)
            {
                Texture tex = BorrowVanillaMistTexture() ?? GetMistTexture();
                Shader s = Shader.Find("Sprites/Default") ?? Shader.Find("Particles/Standard Unlit");
                if (s != null)
                {
                    Material pm = new Material(s);
                    pm.name = "vc_celestial_mist";
                    pm.mainTexture = tex;
                    pm.color = Color.white;
                    r.sharedMaterial = pm;
                    r.renderMode = ParticleSystemRenderMode.Billboard;
                    r.sortingFudge = -1f;
                    instanceMats.Add(pm);
                    mistMatDesc = (tex != null ? tex.name : "procedural") + " shader=" + s.name;
                }
            }

            mistPs.Play();
        }

        private void EmitMist(float dt, float moveSpeed, float fade)
        {
            if (mistPs == null || fade < 0.05f)
            {
                return;
            }

            float rate = moveSpeed > 1.2f ? 32f : 12f;
            mistCarry += dt * rate;
            while (mistCarry >= 1f)
            {
                mistCarry -= 1f;
                Vector3 localOffset = new Vector3(
                    UnityEngine.Random.Range(-0.55f, 0.55f),
                    UnityEngine.Random.Range(0.18f, 1.25f),
                    UnityEngine.Random.Range(-1.05f, 0.95f));
                Vector3 worldPos = transform.TransformPoint(localOffset);

                ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams();
                ep.position = worldPos;
                ep.velocity = (-transform.forward * (0.25f + moveSpeed * 0.06f))
                    + new Vector3(UnityEngine.Random.Range(-0.28f, 0.28f), UnityEngine.Random.Range(0.05f, 0.28f), UnityEngine.Random.Range(-0.28f, 0.28f));
                ep.startLifetime = UnityEngine.Random.Range(1.5f, 2.3f);
                ep.startSize = UnityEngine.Random.Range(0.90f, 1.65f);
                ep.startColor = new Color(0.80f, 0.92f, 1.0f, UnityEngine.Random.Range(0.42f, 0.56f) * fade);
                ep.rotation = UnityEngine.Random.Range(0f, 360f);
                ep.angularVelocity = UnityEngine.Random.Range(-32f, 32f);
                mistPs.Emit(ep, 1);
            }

            if (!mistLogged && elapsed >= 1.0f)
            {
                mistLogged = true;
                Debug.Log("Valheim Classes: celestial knight mist active particles=" + mistPs.particleCount + " tex=" + mistMatDesc);
            }
        }

        private void BuildTrailingMotes()
        {
            GameObject psGo = new GameObject("CelestialMotes");
            psGo.transform.SetParent(transform, false);
            psGo.transform.localPosition = new Vector3(0f, 1.15f, -0.1f);

            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.84f, 0.94f, 1.0f, 0.65f),
                new Color(1.0f, 0.94f, 0.76f, 0.55f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.16f;
            main.maxParticles = 36;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 12f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.95f;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.88f, 0.96f, 1f), 0f), new GradientColorKey(new Color(1f, 0.92f, 0.72f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.25f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            ParticleSystemRenderer r = psGo.GetComponent<ParticleSystemRenderer>();
            if (r != null)
            {
                Shader s = Shader.Find("Sprites/Default") ?? Shader.Find("Particles/Standard Unlit");
                if (s != null)
                {
                    Material pm = new Material(s);
                    pm.mainTexture = GetMistTexture();
                    pm.color = Color.white;
                    r.sharedMaterial = pm;
                    instanceMats.Add(pm);
                }
            }
        }

        private void SpawnArrivalColumn(Vector3 pos)
        {
            arrivalBeam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arrivalBeam.name = "CelestialArrivalColumn";
            Collider c = arrivalBeam.GetComponent<Collider>();
            if (c != null)
            {
                Destroy(c);
            }

            arrivalBeam.transform.position = pos + Vector3.up * 4.5f;
            arrivalBeam.transform.localScale = new Vector3(1.55f, 4.5f, 1.55f);
            beamMat = ClericSummons.CreateGhostlySilhouetteMaterial(new Color(0.82f, 0.93f, 1.0f, 0.34f));
            MeshRenderer mr = arrivalBeam.GetComponent<MeshRenderer>();
            if (mr != null && beamMat != null)
            {
                mr.sharedMaterial = beamMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            elapsed += dt;

            // Update arrival column of light (fades out over 1.2 s)
            if (arrivalBeam != null)
            {
                float beamT = elapsed / 1.2f;
                if (beamT >= 1f)
                {
                    Destroy(arrivalBeam);
                    arrivalBeam = null;
                    if (beamMat != null)
                    {
                        Destroy(beamMat);
                        beamMat = null;
                    }
                }
                else if (beamMat != null)
                {
                    float a = 0.34f * (1f - beamT);
                    arrivalBeam.transform.localScale = new Vector3(1.55f * (1f - 0.35f * beamT), 4.5f, 1.55f * (1f - 0.35f * beamT));
                    if (beamMat.HasProperty("_Color"))
                    {
                        beamMat.SetColor("_Color", new Color(0.82f, 0.93f, 1.0f, a));
                    }
                }
            }

            // Fade-in (first 0.7 s) and fade-out (final 1.2 s)
            float fade = 1f;
            if (elapsed < 0.7f)
            {
                fade = Mathf.Clamp01(elapsed / 0.7f);
            }
            else if (elapsed >= duration - 1.2f)
            {
                if (!departed)
                {
                    departed = true;
                    CelestialKnightAudio.PlayDepart(transform.position);
                    EffectVisuals.Flash(transform.position + Vector3.up * 1.4f, "gold", 2.8f);
                }

                fade = Mathf.Clamp01((duration - elapsed) / 1.2f);
            }

            if (elapsed >= duration)
            {
                Destroy(gameObject);
                return;
            }

            float moveSpeed = 0f;
            if (ridingIn)
            {
                rideElapsed += dt;
                float t = Mathf.Clamp01(rideElapsed / RideDuration);
                float smooth = t * t * (3f - 2f * t);
                Vector3 nextPos = Vector3.Lerp(rideStart, rideEnd, smooth);
                nextPos = SnapGround(nextPos, dt);
                Vector3 step = nextPos - transform.position;
                moveSpeed = step.magnitude / Mathf.Max(0.001f, dt);
                transform.position = nextPos;
                step.y = 0f;
                if (step.sqrMagnitude > 0.0001f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(step.normalized, Vector3.up), dt * 10f);
                }

                if (t >= 1f)
                {
                    ridingIn = false;
                    PerformTauntPulse();
                    tauntWait = 2.5f;
                }
            }
            else
            {
                moveSpeed = UpdateCombatMovement(dt);
            }

            EmitMist(dt, moveSpeed, fade);

            // Occasional combat horse neigh (no continuous mystical sound)
            if (!ridingIn && !departed)
            {
                whinnyWait -= dt;
                if (whinnyWait <= 0f && currentTarget != null)
                {
                    CelestialKnightAudio.PlayWhinny(transform.position + Vector3.up * 1.8f, 0.85f);
                    whinnyWait = UnityEngine.Random.Range(16f, 24f);
                }
            }

            if (useVertexAnim)
            {
                UpdateVertexAnimations(dt, moveSpeed, fade);
            }
            else
            {
                ApplyRigidFade(fade);
                AnimateMountAndRiderRigid(dt, moveSpeed);
            }

            UpdateSlopePitch(dt);

            if (glowLight != null)
            {
                float shimmer = 0.90f + 0.12f * Mathf.Sin(elapsed * 3.8f);
                glowLight.intensity = BaseLightIntensity * fade * shimmer;
            }
        }

        private void UpdateVertexAnimations(float dt, float moveSpeed, float fade)
        {
            bool attacking = swingElapsed >= 0f;
            bool galloping = !attacking && (ridingIn || moveSpeed >= 5.2f);
            bool trotting = !attacking && !galloping && moveSpeed >= 0.8f;

            // Advance horse animation phase and trigger footfall-synced hoofbeats
            CelestialVertexAnim.Clip horseClip;
            float horseU;
            if (attacking)
            {
                horseClip = horseClips.Attack;
                horseU = Mathf.Clamp01(swingElapsed / SwingDuration);
            }
            else if (galloping)
            {
                horseClip = horseClips.Gallop;
                float prev = horseCyclePhase;
                float rate = Mathf.Clamp(moveSpeed / 5.4f, 1.15f, 2.0f) / horseClip.Duration;
                horseCyclePhase = (horseCyclePhase + dt * rate) % 1f;
                horseU = horseCyclePhase;
                // Authentic 3-beat gallop cadence + suspension silence
                if (Crossed(prev, horseCyclePhase, 0.08f) || Crossed(prev, horseCyclePhase, 0.24f) || Crossed(prev, horseCyclePhase, 0.44f))
                {
                    hoofFrontToggle = !hoofFrontToggle; CelestialKnightAudio.PlayHoofStep(transform.position, true, hoofFrontToggle);
                }
            }
            else if (trotting)
            {
                horseClip = horseClips.Walk;
                float prev = horseCyclePhase;
                float rate = Mathf.Clamp(moveSpeed / 2.6f, 0.75f, 1.75f) / horseClip.Duration;
                horseCyclePhase = (horseCyclePhase + dt * rate) % 1f;
                horseU = horseCyclePhase;
                // Clean 2-beat trot cadence
                if (Crossed(prev, horseCyclePhase, 0.12f) || Crossed(prev, horseCyclePhase, 0.62f))
                {
                    hoofFrontToggle = !hoofFrontToggle; CelestialKnightAudio.PlayHoofStep(transform.position, false, hoofFrontToggle);
                }
            }
            else
            {
                horseClip = horseClips.Idle;
                horseCyclePhase = (horseCyclePhase + dt / horseClip.Duration) % 1f;
                horseU = horseCyclePhase;
            }

            // Advance knight animation phase
            CelestialVertexAnim.Clip knightClip;
            float knightU;
            if (attacking)
            {
                knightClip = knightClips.Attack;
                knightU = Mathf.Clamp01(swingElapsed / SwingDuration);
            }
            else
            {
                knightClip = knightClips.Ride;
                knightCyclePhase = (knightCyclePhase + dt / knightClip.Duration) % 1f;
                knightU = knightCyclePhase;
            }

            // Interpolate vertices & normals
            CelestialVertexAnim.SampleInto(horseClip, horseU, horseVerts, horseNorms);
            CelestialVertexAnim.SampleInto(knightClip, knightU, knightVerts, knightNorms);

            // Compute view-dependent ghostly Fresnel rim glow in local space
            Camera cam = Camera.main;
            Vector3 localCam = cam != null
                ? transform.InverseTransformPoint(cam.transform.position)
                : new Vector3(0f, 2f, 6f);
            float shimmer = 0.92f + 0.08f * Mathf.Sin(elapsed * 3.5f);
            float effFade = Mathf.Clamp01(fade * shimmer);

            CelestialVertexAnim.ApplyGhostlyFresnel(
                horseVerts, horseNorms, horseColors, localCam,
                HorseCoreTint, HorseRimTint, CoreAlpha, RimAlpha, effFade);
            CelestialVertexAnim.ApplyGhostlyFresnel(
                knightVerts, knightNorms, knightColors, localCam,
                KnightCoreTint, KnightRimTint, CoreAlpha + 0.01f, RimAlpha + 0.03f, effFade);

            horseDynMesh.vertices = horseVerts;
            horseDynMesh.normals = horseNorms;
            horseDynMesh.colors32 = horseColors;

            knightDynMesh.vertices = knightVerts;
            knightDynMesh.normals = knightNorms;
            knightDynMesh.colors32 = knightColors;
        }

        private static bool Crossed(float prev, float curr, float mark)
        {
            if (prev <= curr)
            {
                return prev < mark && curr >= mark;
            }

            // Wrapped past 1.0 -> 0.0
            return prev < mark || curr >= mark;
        }

        private float UpdateCombatMovement(float dt)
        {
            tauntWait -= dt;
            if (tauntWait <= 0f)
            {
                tauntWait = 2.5f;
                PerformTauntPulse();
            }

            if (attackCooldown > 0f)
            {
                attackCooldown -= dt;
            }

            // Update active mounted sword cleave
            if (swingElapsed >= 0f)
            {
                swingElapsed += dt;
                if (!swingHitApplied && swingElapsed >= SwingDuration * 0.42f)
                {
                    swingHitApplied = true;
                    ApplySwordHit();
                }

                if (swingElapsed >= SwingDuration)
                {
                    swingElapsed = -1f;
                }
            }

            // Resolve owner if needed
            if (owner == null)
            {
                owner = ClericSummons.FindPlayerById(ownerId);
            }

            Vector3 anchor = owner != null ? owner.transform.position : transform.position;
            currentTarget = FindNearestEnemy(transform.position, anchor, 18f);

            Vector3 goal;
            float desiredDist;
            float maxSpeed;

            if (currentTarget != null)
            {
                goal = currentTarget.transform.position;
                desiredDist = 2.6f;
                maxSpeed = 9.5f;
            }
            else
            {
                // Patrol / escort beside the Cleric at a gentle trot
                float angle = elapsed * 0.75f;
                goal = anchor + new Vector3(Mathf.Cos(angle) * 3.6f, 0f, Mathf.Sin(angle) * 3.6f);
                desiredDist = 0.6f;
                maxSpeed = 4.6f;
            }

            Vector3 toGoal = goal - transform.position;
            toGoal.y = 0f;
            float dist = toGoal.magnitude;
            float speed = 0f;

            if (dist > 0.1f)
            {
                Quaternion wantRot = Quaternion.LookRotation(toGoal.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, wantRot, dt * 8f);
            }

            if (dist > desiredDist)
            {
                speed = Mathf.Min(maxSpeed, (dist - desiredDist) * 4.2f + 2.0f);
                Vector3 nextPos = transform.position + toGoal.normalized * (speed * dt);
                transform.position = SnapGround(nextPos, dt);
            }

            // Start sword swing when in melee range of an enemy
            if (currentTarget != null && dist <= 3.4f && attackCooldown <= 0f && swingElapsed < 0f)
            {
                swingElapsed = 0f;
                swingHitApplied = false;
                attackCooldown = 1.40f;
                CelestialKnightAudio.PlaySwordSwing(transform.position + Vector3.up * 1.8f);
            }

            return speed;
        }

        private void PerformTauntPulse()
        {
            // No continuous mystical sound loop on taunt pulses — visual pulse only
            EffectVisuals.Flash(transform.position + Vector3.up * 1.1f, "gold", 2.4f);

            if (!authoritative || staticTarget == null)
            {
                Debug.Log("Valheim Classes: celestial knight taunt skipped authoritative=" + authoritative + " targets 0");
                return;
            }

            List<Character> all = Character.GetAllCharacters();
            float rSq = ClericSummons.KnightTauntRadius * ClericSummons.KnightTauntRadius;
            int taunted = 0;
            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c.IsDead() || c.IsPlayer() || c.IsTamed())
                {
                    continue;
                }

                if ((c.transform.position - transform.position).sqrMagnitude > rSq)
                {
                    continue;
                }

                MonsterAI ai = c.GetComponent<MonsterAI>();
                if (ai == null)
                {
                    continue;
                }

                // Force MonsterAI onto the Celestial Knight's StaticTarget + IDestructible collider
                MonsterTargetCreature?.SetValue(ai, null);
                MonsterTargetStatic?.SetValue(ai, staticTarget);
                ai.SetAggravated(true, BaseAI.AggravatedReason.Damage);
                BaseAiAlertMethod?.Invoke(ai, null);
                taunted++;
            }

            Debug.Log("Valheim Classes: celestial knight taunted " + taunted + " targets at " + transform.position.ToString("F2"));
        }

        private void ApplySwordHit()
        {
            if (!authoritative)
            {
                return;
            }

            Vector3 strikeCenter = transform.position + transform.forward * 2.0f + Vector3.up * 1.3f;
            List<Character> all = Character.GetAllCharacters();
            bool hitAny = false;
            float cleaveSq = 2.8f * 2.8f;

            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c.IsDead() || c.IsPlayer() || c.IsTamed())
                {
                    continue;
                }

                if ((c.transform.position - strikeCenter).sqrMagnitude > cleaveSq)
                {
                    continue;
                }

                HitData hit = new HitData();
                hit.m_damage.m_spirit = damage;
                hit.m_damage.m_slash = damage * 0.25f;
                hit.m_point = c.GetCenterPoint();
                hit.m_dir = (c.transform.position - transform.position).normalized;
                hit.m_pushForce = 3.5f;
                hit.m_attacker = ownerId;
                hit.m_hitType = HitData.HitType.PlayerHit;
                c.Damage(hit);
                EffectVisuals.Flash(c.GetCenterPoint(), "spirit", 2.0f);
                hitAny = true;
            }

            if (hitAny)
            {
                CelestialKnightAudio.PlaySwordHit(strikeCenter);
            }
        }

        private static Character FindNearestEnemy(Vector3 from, Vector3 anchor, float maxRange)
        {
            List<Character> all = Character.GetAllCharacters();
            Character best = null;
            float bestDist = maxRange * maxRange;
            float anchorMaxSq = (maxRange + 6f) * (maxRange + 6f);

            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c.IsDead() || c.IsPlayer() || c.IsTamed())
                {
                    continue;
                }

                if ((c.transform.position - anchor).sqrMagnitude > anchorMaxSq)
                {
                    continue;
                }

                float d = (c.transform.position - from).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }

            return best;
        }

        private void AnimateMountAndRiderRigid(float dt, float speed)
        {
            bool moving = speed > 0.8f;
            float strideRate = moving ? Mathf.Clamp(speed * 1.45f, 4.5f, 13.5f) : 1.6f;
            float prev = (gallopPhase / (Mathf.PI * 2f)) % 1f;
            gallopPhase += dt * strideRate;
            float curr = (gallopPhase / (Mathf.PI * 2f)) % 1f;

            if (moving && (Crossed(prev, curr, 0.15f) || Crossed(prev, curr, 0.65f)))
            {
                hoofFrontToggle = !hoofFrontToggle; CelestialKnightAudio.PlayHoofStep(transform.position, speed >= 5.2f, hoofFrontToggle);
            }

            float swingAmp = moving ? Mathf.Clamp(speed * 4.5f, 16f, 40f) : 2.5f;
            float bob = moving ? Mathf.Sin(gallopPhase * 2f) * 0.08f : Mathf.Sin(gallopPhase) * 0.02f;
            float bodyPitch = moving ? Mathf.Cos(gallopPhase * 2f) * 5.5f : 0f;

            if (horse != null)
            {
                if (horse.Body != null)
                {
                    horse.Body.localPosition = new Vector3(0f, bob, 0f);
                    horse.Body.localRotation = Quaternion.Euler(bodyPitch, 0f, 0f);
                }

                float fl = Mathf.Sin(gallopPhase) * swingAmp;
                float fr = Mathf.Sin(gallopPhase + 0.55f) * swingAmp;
                float bl = Mathf.Sin(gallopPhase + Mathf.PI) * swingAmp;
                float br = Mathf.Sin(gallopPhase + Mathf.PI + 0.55f) * swingAmp;

                if (horse.LegFL != null) horse.LegFL.localRotation = Quaternion.Euler(fl, 0f, 0f);
                if (horse.LegFR != null) horse.LegFR.localRotation = Quaternion.Euler(fr, 0f, 0f);
                if (horse.LegBL != null) horse.LegBL.localRotation = Quaternion.Euler(bl, 0f, 0f);
                if (horse.LegBR != null) horse.LegBR.localRotation = Quaternion.Euler(br, 0f, 0f);
            }

            if (riderPivot != null)
            {
                riderPivot.localPosition = new Vector3(0f, bob * 1.05f, 0f);
                riderPivot.localRotation = Quaternion.Euler(bodyPitch * 0.55f + (ridingIn ? 8f : 0f), 0f, 0f);
            }

            if (knight != null && knight.ArmR != null)
            {
                if (swingElapsed >= 0f)
                {
                    float u = Mathf.Clamp01(swingElapsed / SwingDuration);
                    float pitch = u < 0.30f ? Mathf.Lerp(-20f, -110f, u / 0.30f) : Mathf.Lerp(-110f, 55f, (u - 0.30f) / 0.70f);
                    knight.ArmR.localRotation = Quaternion.Euler(pitch, -18f, 0f);
                }
                else
                {
                    knight.ArmR.localRotation = Quaternion.Euler(-20f, -12f, 0f);
                }
            }
        }

        private void ApplyRigidFade(float fade)
        {
            for (int i = 0; i < instanceMats.Count; i++)
            {
                Material m = instanceMats[i];
                if (m != null && m.HasProperty("_Color"))
                {
                    Color c = m.GetColor("_Color");
                    c.a = 0.14f * fade;
                    m.SetColor("_Color", c);
                }
            }
        }

        private static bool snapRejectLogged;
        private const float MaxSnapJump = 1.5f;
        private const float RejectSnapCorrection = 2f;
        private const float GroundFollowRate = 10f;
        private Transform slopePivot;
        private float slopePitch;
        private bool slopePivotReady;

        /// <summary>Terrain height only (ZoneSystem terrain ray mask), never trees, rocks, roofs or the knight itself.</summary>
        private static bool TerrainHeight(Vector3 pos, out float height)
        {
            height = pos.y;
            if (ZoneSystem.instance == null)
            {
                return false;
            }

            return ZoneSystem.instance.GetGroundHeight(pos, out height);
        }

        private Vector3 SnapGroundInstant(Vector3 pos)
        {
            if (TerrainHeight(pos, out float h))
            {
                pos.y = h;
            }

            return pos;
        }

        private Vector3 SnapGround(Vector3 pos, float dt)
        {
            // Terrain only: the old all-layer raycast took the highest solid hit, so tree canopies,
            // rocks and roofs lifted the knight into the air (and it looked like it vanished).
            if (!TerrainHeight(pos, out float target))
            {
                pos.y = transform.position.y;
                return pos;
            }

            float current = transform.position.y;
            float correction = target - current;
            if (correction > RejectSnapCorrection)
            {
                // Never jump upward by more than 2 m in one snap; ease up at the capped rate instead.
                if (!snapRejectLogged)
                {
                    snapRejectLogged = true;
                    Debug.Log("Valheim Classes: celestial knight rejected ground snap correction of " + correction.ToString("F2") + " m (terrain " + target.ToString("F2") + ", knight " + current.ToString("F2") + ")");
                }
            }

            // Smooth toward the terrain, limited by a climb rate and a hard per-frame cap.
            float smoothed = Mathf.Lerp(current, target, 1f - Mathf.Exp(-GroundFollowRate * dt));
            float maxStep = Mathf.Min(MaxSnapJump, Mathf.Max(0.05f, 14f * dt));
            float delta = Mathf.Clamp(smoothed - current, -maxStep, maxStep);
            // A rejected correction still eases back, but never faster than the cap, so it cannot pop.
            pos.y = current + delta;
            return pos;
        }

        private void UpdateSlopePitch(float dt)
        {
            if (!slopePivotReady)
            {
                slopePivotReady = true;
                GameObject pivot = new GameObject("vc_celestial_slope_pivot");
                pivot.transform.SetParent(transform, false);
                slopePivot = pivot.transform;
            }

            // Keep every visual under the pivot so the collider and root stay upright.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child != slopePivot)
                {
                    child.SetParent(slopePivot, true);
                }
            }

            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            float want = 0f;
            if (fwd.sqrMagnitude > 0.001f)
            {
                fwd.Normalize();
                Vector3 front = transform.position + fwd * 1.1f;
                Vector3 back = transform.position - fwd * 1.1f;
                if (TerrainHeight(front, out float hf) && TerrainHeight(back, out float hb))
                {
                    want = -Mathf.Atan2(hf - hb, 2.2f) * Mathf.Rad2Deg;
                    want = Mathf.Clamp(want, -22f, 22f);
                }
            }

            slopePitch = Mathf.Lerp(slopePitch, want, 1f - Mathf.Exp(-6f * dt));
            slopePivot.localRotation = Quaternion.Euler(slopePitch, 0f, 0f);
        }

        private static int CountHorseParts(HorseObjLoader.HorseRig rig)
        {
            if (rig == null)
            {
                return 0;
            }

            int n = 0;
            if (rig.Body != null) n++;
            if (rig.LegFL != null) n++;
            if (rig.LegFR != null) n++;
            if (rig.LegBL != null) n++;
            if (rig.LegBR != null) n++;
            return n;
        }

        private void BuildFallbackVisuals()
        {
            if (transform.Find("vc_celestial_fallback") != null)
            {
                return;
            }

            GameObject root = new GameObject("vc_celestial_fallback");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = Vector3.zero;

            Material mat = ClericSummons.CreateGhostlySilhouetteMaterial(new Color(0.76f, 0.90f, 1.0f, 0.35f));
            if (mat != null)
            {
                instanceMats.Add(mat);
            }

            MakeFallbackPart(root.transform, PrimitiveType.Capsule, "fallback_horse", new Vector3(0f, 1.15f, 0.1f), new Vector3(0.9f, 0.7f, 1.8f), Quaternion.Euler(90f, 0f, 0f), mat);
            MakeFallbackPart(root.transform, PrimitiveType.Capsule, "fallback_rider", new Vector3(0f, 2.15f, 0.05f), new Vector3(0.55f, 0.7f, 0.45f), Quaternion.identity, mat);
            MakeFallbackPart(root.transform, PrimitiveType.Cube, "fallback_sword", new Vector3(0.45f, 2.35f, 0.35f), new Vector3(0.12f, 1.1f, 0.12f), Quaternion.identity, mat);
            Debug.Log("Valheim Classes: celestial knight fallback visual spawned at " + transform.position.ToString("F2"));
        }

        private static void MakeFallbackPart(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 scale, Quaternion rot, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                Object.Destroy(col);
            }

            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void OnDestroy()
        {
            ClericSummons.ForgetKnight(ownerKey, this);
            if (horseDynMesh != null)
            {
                Destroy(horseDynMesh);
            }

            if (knightDynMesh != null)
            {
                Destroy(knightDynMesh);
            }

            if (arrivalBeam != null)
            {
                Destroy(arrivalBeam);
            }

            if (beamMat != null)
            {
                Destroy(beamMat);
            }

            for (int i = 0; i < instanceMats.Count; i++)
            {
                if (instanceMats[i] != null)
                {
                    Destroy(instanceMats[i]);
                }
            }

            instanceMats.Clear();
        }
    }
}
