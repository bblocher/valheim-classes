using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Turn Undead visuals, synced to every client, built from vanilla Valheim effects:
    /// a burst of wraith/ghost smoke and a spirit-summon swirl ring at the target, a looming
    /// semi-transparent copy of the vanilla Wraith's own mesh rising above it with dark smoke
    /// pouring off it, then blue ghost fire (vanilla blue burning flames) clinging to the undead
    /// plus dark smoke and embers trailing it for the fear duration.
    /// </summary>
    internal static class TurnUndeadVfx
    {
        private const string Rpc = "VC_TurnUndeadVfx";
        private static ZRoutedRpc listening;

        /// <summary>Registers the Turn Undead visual RPC on the current routed RPC instance.</summary>
        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, Vector3, float>(Rpc, OnVfxRpc);
        }

        /// <summary>
        /// Shows the Turn Undead effect on this client and broadcasts it to all other clients.
        /// </summary>
        /// <param name="target">The undead creature that was turned.</param>
        /// <param name="duration">Fear duration in seconds.</param>
        internal static void Broadcast(Character target, float duration)
        {
            if (target == null)
            {
                return;
            }

            Register();
            ZDOID id = target.GetZDOID();
            Vector3 pos = target.transform.position;
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, pos, duration);
                return;
            }

            Spawn(id, pos, duration);
        }

        private static void OnVfxRpc(long sender, ZDOID id, Vector3 pos, float duration)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            Spawn(id, pos, duration);
        }

        private static void Spawn(ZDOID id, Vector3 pos, float duration)
        {
            Transform follow = null;
            if (ZNetScene.instance != null && !id.IsNone())
            {
                GameObject inst = ZNetScene.instance.FindInstance(id);
                if (inst != null)
                {
                    follow = inst.transform;
                    pos = inst.transform.position;
                }
            }

            GameObject go = new GameObject("vc_turn_undead_vfx");
            go.transform.position = pos;
            TurnUndeadHaunt haunt = go.AddComponent<TurnUndeadHaunt>();
            haunt.Init(follow, pos, Mathf.Clamp(duration, 2f, 14f));
            ClericSummons.PlaySfx(pos + Vector3.up * 2f, false, 1f, "sfx_wraith_alerted", "sfx_ghost_alert", "sfx_draugr_alerted", "sfx_ghost_attack");
        }


        /// <summary>
        /// Builds a dark translucent material for the Wraith mesh.
        /// </summary>
        /// <param name="source">The Wraith renderer material whose textures are kept.</param>
        /// <returns>A new material, or a clone of the source if the Ghost material is unavailable.</returns>
        internal static Material MakeSpectralMaterial(Material source)
        {
            // Unlit alpha blending keeps a dark silhouette readable in daylight and at night.
            Material m = ClericSummons.CreateGhostlySilhouetteMaterial(new Color(0.17f, 0.18f, 0.23f, 0.94f));
            if (m == null && source != null)
            {
                m = new Material(source);
                if (m.HasProperty("_Color"))
                {
                    m.SetColor("_Color", new Color(0.25f, 0.25f, 0.3f, 1f));
                }
            }

            if (m != null)
            {
                m.renderQueue = 3000;
            }

            return m;
        }

        /// <summary>
        /// Recolors a vanilla flame effect to cold blue-black ghost fire. Some of the blue burning
        /// prefab's flame layers fade from red to yellow, which would read as ordinary fire.
        /// </summary>
        /// <param name="fire">The spawned flame effect.</param>
        internal static void TintColdGhostFire(GameObject fire)
        {
            foreach (ParticleSystem ps in fire.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = ps.main;
                Color start = main.startColor.color;
                bool glow = start.b > start.r + 0.3f;
                main.startColor = new Color(0.05f, 0.08f, 0.18f, Mathf.Min(start.a, 0.35f));

                ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
                if (col.enabled)
                {
                    Gradient g = new Gradient();
                    g.SetKeys(
                        new[]
                        {
                            new GradientColorKey(new Color(0.06f, 0.09f, 0.20f), 0f),
                            new GradientColorKey(new Color(0.03f, 0.04f, 0.10f), 0.55f),
                            new GradientColorKey(new Color(0.02f, 0.02f, 0.06f), 1f),
                        },
                        new[]
                        {
                            new GradientAlphaKey(0f, 0f),
                            new GradientAlphaKey(0.28f, 0.18f),
                            new GradientAlphaKey(0f, 1f),
                        });
                    col.color = new ParticleSystem.MinMaxGradient(g);
                }
            }

            foreach (Light l in fire.GetComponentsInChildren<Light>(true))
            {
                l.color = new Color(0.04f, 0.06f, 0.12f);
                l.intensity *= 0.05f;
            }
        }

        /// <summary>
        /// Copies the Wraith's looping dark smoke particle emitters onto a parent transform.
        /// </summary>
        /// <param name="wraithPrefab">The vanilla Wraith prefab.</param>
        /// <param name="parent">Transform the smoke follows.</param>
        /// <param name="scale">Scale multiplier for the smoke.</param>
        /// <returns>The smoke container, or null.</returns>
        internal static GameObject CopyWraithSmoke(GameObject wraithPrefab, Transform parent, float scale)
        {
            if (wraithPrefab == null || parent == null)
            {
                return null;
            }

            GameObject container = new GameObject("vc_turn_undead_smoke");
            container.transform.SetParent(parent, false);
            container.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            int copied = 0;
            foreach (ParticleSystem ps in wraithPrefab.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps == null || !ps.gameObject.name.StartsWith("evil_smoke"))
                {
                    continue;
                }

                GameObject copy = Object.Instantiate(ps.gameObject, container.transform, false);
                StripGameplayComponents(copy);
                copy.name = "vc_" + ps.gameObject.name;
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localScale = copy.transform.localScale * scale;
                foreach (ParticleSystem c in copy.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ParticleSystem.MainModule main = c.main;
                    main.loop = true;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    c.Play(true);
                }

                copied++;
                if (copied >= 3)
                {
                    break;
                }
            }

            if (copied == 0)
            {
                Object.Destroy(container);
                return null;
            }

            return container;
        }

        /// <summary>
        /// Instantiates a vanilla effect prefab for local display only: network views, audio and
        /// camera shake are removed so it neither syncs separately nor plays its own sounds.
        /// </summary>
        /// <param name="names">Prefab names to try in order.</param>
        /// <param name="pos">World position.</param>
        /// <param name="rot">World rotation.</param>
        /// <param name="scale">Uniform scale multiplier.</param>
        /// <param name="keepSeconds">Seconds before the instance is destroyed; 0 leaves it alone.</param>
        /// <returns>The spawned instance, or null if no prefab was found.</returns>
        internal static GameObject SpawnVanilla(string[] names, Vector3 pos, Quaternion rot, float scale, float keepSeconds)
        {
            if (ZNetScene.instance == null)
            {
                return null;
            }

            GameObject prefab = null;
            for (int i = 0; i < names.Length && prefab == null; i++)
            {
                prefab = ZNetScene.instance.GetPrefab(names[i]);
            }

            if (prefab == null)
            {
                return null;
            }

            // Instantiate inactive so ZNetView/TimedDestruction/CamShaker never wake up and register.
            bool wasActive = prefab.activeSelf;
            prefab.SetActive(false);
            GameObject go = Object.Instantiate(prefab, pos, rot);
            prefab.SetActive(wasActive);
            foreach (ZNetView nv in go.GetComponentsInChildren<ZNetView>(true))
            {
                Object.Destroy(nv);
            }

            foreach (ZSyncTransform zs in go.GetComponentsInChildren<ZSyncTransform>(true))
            {
                Object.Destroy(zs);
            }

            foreach (CamShaker shake in go.GetComponentsInChildren<CamShaker>(true))
            {
                shake.enabled = false;
                Object.Destroy(shake);
            }

            StripGameplayComponents(go);

            foreach (TimedDestruction td in go.GetComponentsInChildren<TimedDestruction>(true))
            {
                if (keepSeconds > 0f)
                {
                    td.m_timeout = Mathf.Max(td.m_timeout, keepSeconds);
                }
                else
                {
                    // Persistent attached effects live until the haunt stops them.
                    td.enabled = false;
                    Object.Destroy(td);
                }
            }

            if (scale > 0f && Mathf.Abs(scale - 1f) > 0.001f)
            {
                go.transform.localScale = go.transform.localScale * scale;
            }

            go.SetActive(true);
            DimBrightLayers(go, true);

            if (keepSeconds > 0f)
            {
                Object.Destroy(go, keepSeconds);
            }

            return go;
        }

        /// <summary>
        /// Removes gameplay components from a borrowed vanilla effect so the copy is display-only.
        /// Keeps renderers, particle systems and audio. Drops network views, colliders, rigidbodies,
        /// AI, and any terrain or clutter component that would clear grass while the effect exists.
        /// </summary>
        internal static void StripGameplayComponents(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            {
                c.enabled = false;
                Object.Destroy(c);
            }

            foreach (Rigidbody rb in go.GetComponentsInChildren<Rigidbody>(true))
            {
                rb.isKinematic = true;
                Object.Destroy(rb);
            }

            foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null)
                {
                    continue;
                }

                string n = mb.GetType().Name;
                if (n == "ZNetView" || n == "ZSyncTransform" || n == "ZSyncAnimation"
                    || n == "MonsterAI" || n == "AnimalAI" || n == "BaseAI" || n == "Character"
                    || n == "Humanoid" || n == "CharacterDrop" || n == "TerrainModifier" || n == "TerrainOp"
                    || n.IndexOf("Clutter", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    mb.enabled = false;
                    Object.Destroy(mb);
                }
            }
        }

        /// <summary>Turns off bright flare, spark and ground-shockwave layers on a borrowed effect.</summary>
        internal static void DimBrightLayers(GameObject go, bool hideGroundRings)
        {
            if (go == null)
            {
                return;
            }

            foreach (Light l in go.GetComponentsInChildren<Light>(true))
            {
                l.intensity *= 0.08f;
                l.range *= 0.45f;
                l.color = new Color(0.08f, 0.12f, 0.22f);
            }

            foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                string n = ps.gameObject.name.ToLowerInvariant();
                bool bright = n.Contains("flare") || n.Contains("spark") || n.Contains("sparc") || n.Contains("glow");
                bool ground = hideGroundRings && (n.Contains("shockwave") || n == "dust");
                if (bright || ground)
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
                    if (pr != null)
                    {
                        pr.enabled = false;
                    }

                    continue;
                }

                ParticleSystem.MainModule main = ps.main;
                Color c = main.startColor.color;
                main.startColor = new Color(c.r * 0.22f, c.g * 0.25f, c.b * 0.32f, Mathf.Min(c.a, 0.45f));
            }
        }

    }

    /// <summary>Drives one Turn Undead haunt: vanilla burst, looming wraith apparition, then clinging ghost fire.</summary>
    internal sealed class TurnUndeadHaunt : MonoBehaviour
    {
        private const float LoomTime = 1.6f;
        private const float FadeTime = 0.6f;
        private Transform follow;
        private Vector3 lastPos;
        private float age;
        private float duration;
        private float targetHeight = 1.8f;
        private GameObject apparition;
        private readonly List<Material> apparitionMats = new List<Material>();
        private readonly List<Color> apparitionColors = new List<Color>();
        private GameObject ghostFire;
        private GameObject smokeTrail;
        private bool flamesStarted;
        private Light glow;

        /// <summary>Starts the haunt.</summary>
        /// <param name="target">Transform of the turned undead, or null to stay at the cast position.</param>
        /// <param name="pos">World position of the target at cast time.</param>
        /// <param name="fearSeconds">Fear duration in seconds.</param>
        internal void Init(Transform target, Vector3 pos, float fearSeconds)
        {
            follow = target;
            lastPos = pos;
            duration = fearSeconds;
            if (target != null)
            {
                Character c = target.GetComponent<Character>();
                if (c != null)
                {
                    targetHeight = Mathf.Max(1.2f, c.GetTopPoint().y - target.position.y);
                }
            }

            // Dark energy burst: vanilla wraith death smoke plus ghost spawn smoke, and a spirit swirl ring at the feet.
            // Dark energy burst: ethereal shadow smoke, the Wraith's own black smoke burst, a dark shockwave ring
            // at the feet, and black tendrils with cold cyan sparks. Death effects with blood/corpse bits are avoided.
            TurnUndeadVfx.SpawnVanilla(new[] { "vfx_ShadowPerson_death", "vfx_ShadowPerson_hit" }, pos + Vector3.up * 0.9f, Quaternion.identity, 1.6f, 5f);
            TurnUndeadVfx.SpawnVanilla(new[] { "vfx_wraith_hit", "vfx_ghost_hit" }, pos + Vector3.up * 1.0f, Quaternion.identity, 2.2f, 4f);
            // Ground summon rings are omitted: their horizontal shockwaves covered the grass for the cast.
            // Bright cyan tendril sparks are omitted so the dark wraith stays readable.

            BuildApparition();

            GameObject lightGo = new GameObject("vc_turn_undead_glow");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = Vector3.up * (targetHeight + 1.5f);
            glow = lightGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.05f, 0.07f, 0.12f);
            glow.range = 4f;
            glow.intensity = 0f;
            glow.shadows = LightShadows.None;
        }

        private Mesh apparitionMesh;

        private void BuildApparition()
        {
            if (ZNetScene.instance == null)
            {
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab("Wraith");
            if (prefab == null)
            {
                return;
            }

            SkinnedMeshRenderer body = null;
            foreach (SkinnedMeshRenderer smr in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // Only the hooded body: the Wraith's chains and other small parts are not part of the apparition.
                if (smr != null && smr.sharedMesh != null && smr.name == "wraith")
                {
                    body = smr;
                    break;
                }
            }

            if (body == null)
            {
                return;
            }

            Mesh mesh = null;
            try
            {
                mesh = SkinBody(prefab.transform, body);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: could not build Turn Undead wraith: " + ex.Message);
            }

            if (mesh == null)
            {
                return;
            }

            Material m = TurnUndeadVfx.MakeSpectralMaterial(body.sharedMaterial);
            if (m == null)
            {
                Destroy(mesh);
                return;
            }

            apparition = new GameObject("vc_turn_undead_wraith");
            apparition.transform.SetParent(transform, false);
            apparitionMesh = mesh;
            GameObject part = new GameObject("vc_wraith_body");
            part.transform.SetParent(apparition.transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = part.AddComponent<MeshRenderer>();
            Material[] mats = new Material[mesh.subMeshCount];
            for (int i = 0; i < mats.Length; i++)
            {
                mats[i] = m;
            }

            mr.sharedMaterials = mats;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            apparitionMats.Add(m);
            apparitionColors.Add(m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);

            // Dark smoke at the base, independent of the normalized body's scale.
            smokeTrail = TurnUndeadVfx.CopyWraithSmoke(prefab, transform, 1f);
            if (smokeTrail != null)
            {
                smokeTrail.transform.localPosition = Vector3.up * 0.3f;
            }
        }

        // Skin directly into the Wraith root's coordinates. BakeMesh without useScale already includes
        // each renderer's scale; applying that scale again made the body (60x) enormous.
        internal static Mesh SkinBody(Transform root, SkinnedMeshRenderer smr)
        {
            Mesh source = smr.sharedMesh;
            if (source == null || !source.isReadable)
            {
                return null;
            }

            Vector3[] vertices = source.vertices;
            BoneWeight[] weights = source.boneWeights;
            Matrix4x4[] binds = source.bindposes;
            Transform[] bones = smr.bones;
            Matrix4x4 toRoot = root.worldToLocalMatrix;
            int count = Mathf.Min(binds.Length, bones.Length);
            Matrix4x4[] skin = new Matrix4x4[count];
            for (int i = 0; i < count; i++)
            {
                skin[i] = bones[i] != null ? toRoot * bones[i].localToWorldMatrix * binds[i] : Matrix4x4.identity;
            }

            if (vertices.Length == 0)
            {
                return null;
            }

            Vector3[] result = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = vertices[i];
                if (weights.Length == vertices.Length && count > 0)
                {
                    BoneWeight w = weights[i];
                    result[i] = SkinPoint(skin, w.boneIndex0, w.weight0, v)
                        + SkinPoint(skin, w.boneIndex1, w.weight1, v)
                        + SkinPoint(skin, w.boneIndex2, w.weight2, v)
                        + SkinPoint(skin, w.boneIndex3, w.weight3, v);
                }
                else
                {
                    result[i] = (toRoot * smr.transform.localToWorldMatrix).MultiplyPoint3x4(v);
                }
            }

            Bounds bounds = new Bounds(result[0], Vector3.zero);
            for (int i = 1; i < result.Length; i++)
            {
                bounds.Encapsulate(result[i]);
            }

            float height = Mathf.Max(0.01f, bounds.size.y);
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = new Vector3(
                    (result[i].x - bounds.center.x) / height,
                    (result[i].y - bounds.min.y) / height,
                    (result[i].z - bounds.center.z) / height);
            }

            Mesh mesh = new Mesh();
            mesh.name = "vc_turn_undead_wraith_body";
            mesh.indexFormat = source.indexFormat;
            mesh.vertices = result;
            mesh.subMeshCount = source.subMeshCount;
            for (int i = 0; i < source.subMeshCount; i++)
            {
                mesh.SetTriangles(source.GetTriangles(i), i);
            }

            mesh.RecalculateNormals();
            Vector3[] normals = mesh.normals;
            Color[] colors = new Color[result.Length];
            for (int i = 0; i < result.Length; i++)
            {
                // Subtle unlit shading defines the hood and shoulders without adding any glow.
                float light = Mathf.Abs(normals[i].z) * 0.28f + Mathf.Max(0f, normals[i].y) * 0.22f;
                float shade = 0.72f + light;
                float fade = Mathf.Lerp(0.65f, 1f, Mathf.Clamp01(result[i].y / 0.25f));
                colors[i] = new Color(shade, shade, shade, fade);
            }

            mesh.colors = colors;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 SkinPoint(Matrix4x4[] skin, int index, float weight, Vector3 v)
        {
            if (weight <= 0f || index < 0 || index >= skin.Length)
            {
                return Vector3.zero;
            }

            return skin[index].MultiplyPoint3x4(v) * weight;
        }

        private void StartFlames()
        {
            flamesStarted = true;
            Vector3 at = lastPos + Vector3.up * (targetHeight * 0.45f);
            ghostFire = TurnUndeadVfx.SpawnVanilla(new[] { "vfx_Burning_blue", "vfx_Cold" }, at, Quaternion.identity, 0.45f, 0f);
            if (ghostFire != null)
            {
                TurnUndeadVfx.TintColdGhostFire(ghostFire);
                if (follow != null)
                {
                    ghostFire.transform.SetParent(follow, true);
                }
            }

            smokeTrailFlee = TurnUndeadVfx.SpawnVanilla(new[] { "vfx_ghost_spawn" }, lastPos + Vector3.up * 0.6f, Quaternion.identity, 0.9f, 0f);
            if (smokeTrailFlee != null && follow != null)
            {
                smokeTrailFlee.transform.SetParent(follow, true);
            }
        }

        private GameObject smokeTrailFlee;

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (follow != null)
            {
                lastPos = follow.position;
            }

            transform.position = lastPos;

            if (apparition != null)
            {
                float end = duration + FadeTime;
                if (age <= end)
                {
                    float u = Mathf.Clamp01(age / LoomTime);
                    float rise = Mathf.SmoothStep(0f, 1f, u);
                    float scale = targetHeight * Mathf.Lerp(1.2f, 1.8f, Mathf.Sqrt(u));
                    float alpha = age < 0.25f ? age / 0.25f : 1f;
                    if (age > duration)
                    {
                        alpha = 1f - Mathf.Clamp01((age - duration) / FadeTime);
                    }

                    Camera viewer = Camera.main;
                    Vector3 behind = viewer != null ? lastPos - viewer.transform.position : (follow != null ? -follow.forward : Vector3.back);
                    behind.y = 0f;
                    if (behind.sqrMagnitude < 0.01f) behind = Vector3.back;
                    behind.Normalize();
                    apparition.transform.position = lastPos + behind * Mathf.Max(0.9f, targetHeight * 0.65f)
                        + Vector3.up * (targetHeight * Mathf.Lerp(0f, 0.35f, rise) + 0.04f * Mathf.Sin(age * 3f));
                    apparition.transform.localScale = Vector3.one * scale;
                    Camera cam = Camera.main;
                    Vector3 face = follow != null ? follow.forward : Vector3.forward;
                    if (cam != null)
                    {
                        Vector3 toCam = cam.transform.position - apparition.transform.position;
                        toCam.y = 0f;
                        if (toCam.sqrMagnitude > 0.01f)
                        {
                            face = toCam.normalized;
                        }
                    }

                    apparition.transform.rotation = Quaternion.LookRotation(face, Vector3.up) * Quaternion.Euler(8f, 0f, 0f);
                    SetApparitionAlpha(Mathf.Clamp01(alpha));
                }
                else
                {
                    Destroy(apparition);
                    apparition = null;
                    StopAttached(smokeTrail);
                    smokeTrail = null;
                }
            }

            if (glow != null)
            {
                float g = age < LoomTime ? Mathf.Clamp01(age / 0.3f) * 0.15f : 0.05f;
                if (age > duration)
                {
                    g = 0f;
                }

                glow.intensity = g;
                glow.transform.position = lastPos + Vector3.up * (targetHeight + 1.2f);
            }

            if (!flamesStarted && age >= LoomTime * 0.75f)
            {
                StartFlames();
            }

            if (age > duration)
            {
                StopAttached(ghostFire);
                StopAttached(smokeTrailFlee);
                ghostFire = null;
                smokeTrailFlee = null;
            }

            if (age > duration + 2.5f)
            {
                Destroy(gameObject);
            }
        }

        private static void StopAttached(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            foreach (Light l in go.GetComponentsInChildren<Light>(true))
            {
                l.enabled = false;
            }

            go.transform.SetParent(null, true);
            Destroy(go, 2f);
        }

        private void SetApparitionAlpha(float alpha)
        {
            for (int i = 0; i < apparitionMats.Count; i++)
            {
                Material m = apparitionMats[i];
                if (m == null)
                {
                    continue;
                }

                Color c = apparitionColors[i];
                c.a = apparitionColors[i].a * Mathf.Clamp01(alpha);
                if (m.HasProperty("_Color"))
                {
                    m.SetColor("_Color", c);
                }
            }
        }

        private void OnDestroy()
        {
            if (apparition != null)
            {
                Destroy(apparition);
            }

            if (smokeTrail != null)
            {
                Destroy(smokeTrail);
            }

            if (apparitionMesh != null)
            {
                Destroy(apparitionMesh);
            }

            StopAttached(ghostFire);
            StopAttached(smokeTrailFlee);
            for (int i = 0; i < apparitionMats.Count; i++)
            {
                if (apparitionMats[i] != null)
                {
                    Destroy(apparitionMats[i]);
                }
            }
        }
    }
}
