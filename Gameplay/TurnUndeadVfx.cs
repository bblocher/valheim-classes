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

        private static Material ghostTemplate;
        private static bool ghostTemplateTried;

        /// <summary>
        /// Builds a translucent spectral material for the Wraith mesh: the vanilla Ghost's transparent
        /// material with the Wraith's own textures, tinted cold blue.
        /// </summary>
        /// <param name="source">The Wraith renderer material whose textures are kept.</param>
        /// <returns>A new material, or a clone of the source if the Ghost material is unavailable.</returns>
        internal static Material MakeSpectralMaterial(Material source)
        {
            if (!ghostTemplateTried)
            {
                ghostTemplateTried = true;
                GameObject ghost = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Ghost") : null;
                if (ghost != null)
                {
                    foreach (Renderer r in ghost.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("Ghost_mat"))
                        {
                            ghostTemplate = r.sharedMaterial;
                            break;
                        }
                    }
                }
            }

            if (source == null && ghostTemplate == null)
            {
                return null;
            }

            Material m = ghostTemplate != null ? new Material(ghostTemplate) : new Material(source);
            if (ghostTemplate != null && source != null)
            {
                if (source.HasProperty("_MainTex") && m.HasProperty("_MainTex"))
                {
                    m.SetTexture("_MainTex", source.GetTexture("_MainTex"));
                }

                if (source.HasProperty("_BumpMap") && m.HasProperty("_BumpMap"))
                {
                    m.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
                }
            }

            Color tint = new Color(0.55f, 0.72f, 1f, 0.8f);
            if (m.HasProperty("_Color"))
            {
                m.SetColor("_Color", tint);
            }

            if (m.HasProperty("_EmissionColor"))
            {
                m.SetColor("_EmissionColor", new Color(0.35f, 0.6f, 1.1f, 1f));
            }

            m.renderQueue = 3000;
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
                main.startColor = glow ? new Color(0.25f, 0.55f, 1f, start.a) : new Color(0.35f, 0.6f, 1f, start.a);

                ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
                if (col.enabled)
                {
                    Gradient g = new Gradient();
                    g.SetKeys(
                        new[]
                        {
                            new GradientColorKey(new Color(0.45f, 0.75f, 1f), 0f),
                            new GradientColorKey(new Color(0.12f, 0.2f, 0.55f), 0.55f),
                            new GradientColorKey(new Color(0.02f, 0.02f, 0.06f), 1f),
                        },
                        new[]
                        {
                            new GradientAlphaKey(0f, 0f),
                            new GradientAlphaKey(0.9f, 0.18f),
                            new GradientAlphaKey(0f, 1f),
                        });
                    col.color = new ParticleSystem.MinMaxGradient(g);
                }
            }

            foreach (Light l in fire.GetComponentsInChildren<Light>(true))
            {
                l.color = new Color(0.3f, 0.55f, 1f);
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

            foreach (AudioSource a in go.GetComponentsInChildren<AudioSource>(true))
            {
                a.Stop();
                a.enabled = false;
                Object.Destroy(a);
            }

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

            if (keepSeconds > 0f)
            {
                Object.Destroy(go, keepSeconds);
            }

            return go;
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
            TurnUndeadVfx.SpawnVanilla(new[] { "fx_summon_start" }, pos + Vector3.up * 0.05f, Quaternion.identity, 0.32f, 4f);
            TurnUndeadVfx.SpawnVanilla(new[] { "fx_frozenking_tendrils_summoning" }, pos + Vector3.up * 0.1f, Quaternion.identity, 0.55f, 5f);

            BuildApparition();

            GameObject lightGo = new GameObject("vc_turn_undead_glow");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = Vector3.up * (targetHeight + 1.5f);
            glow = lightGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.35f, 0.55f, 1f);
            glow.range = 9f;
            glow.intensity = 0f;
            glow.shadows = LightShadows.None;
        }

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

            apparition = new GameObject("vc_turn_undead_wraith");
            apparition.transform.SetParent(transform, false);
            int baked = 0;
            SkinnedMeshRenderer[] smrs = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Transform root = prefab.transform;
            foreach (SkinnedMeshRenderer smr in smrs)
            {
                if (smr == null || smr.sharedMesh == null)
                {
                    continue;
                }

                Mesh mesh = new Mesh();
                try
                {
                    smr.BakeMesh(mesh);
                }
                catch (System.Exception)
                {
                    Destroy(mesh);
                    continue;
                }

                if (mesh.vertexCount == 0)
                {
                    Destroy(mesh);
                    continue;
                }

                GameObject part = new GameObject("vc_wraith_" + smr.name);
                part.transform.SetParent(apparition.transform, false);
                // Place the baked part where it sits relative to the Wraith root.
                Matrix4x4 rel = root.worldToLocalMatrix * smr.transform.localToWorldMatrix;
                part.transform.localPosition = rel.GetColumn(3);
                part.transform.localRotation = rel.rotation;
                part.transform.localScale = rel.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = part.AddComponent<MeshRenderer>();
                Material[] src = smr.sharedMaterials;
                Material[] mats = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    // The Wraith's own material is cutout and ignores alpha, so draw its texture through the
                    // vanilla Ghost's transparent material (alpha blended, emissive) for a see-through apparition.
                    Material m = TurnUndeadVfx.MakeSpectralMaterial(src[i]);
                    mats[i] = m;
                    if (m != null)
                    {
                        Color c = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                        apparitionMats.Add(m);
                        apparitionColors.Add(c);
                    }
                }

                mr.sharedMaterials = mats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                baked++;
            }

            if (baked == 0)
            {
                Destroy(apparition);
                apparition = null;
                return;
            }

            // Flowing dark smoke: the looping evil_smoke emitters copied from the vanilla Wraith itself.
            smokeTrail = TurnUndeadVfx.CopyWraithSmoke(prefab, apparition.transform, 1f);
        }

        private void StartFlames()
        {
            flamesStarted = true;
            Vector3 at = lastPos + Vector3.up * (targetHeight * 0.45f);
            ghostFire = TurnUndeadVfx.SpawnVanilla(new[] { "vfx_Burning_blue", "vfx_Cold" }, at, Quaternion.identity, 1.1f, 0f);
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
                float end = LoomTime + FadeTime;
                if (age <= end)
                {
                    float u = Mathf.Clamp01(age / LoomTime);
                    float rise = Mathf.SmoothStep(0f, 1f, u);
                    float scale = Mathf.Lerp(1.2f, 2.6f, Mathf.Sqrt(u));
                    float alpha = age < 0.25f ? age / 0.25f : 1f;
                    if (age > LoomTime)
                    {
                        alpha = 1f - Mathf.Clamp01((age - LoomTime) / FadeTime);
                    }

                    apparition.transform.position = lastPos + Vector3.up * (targetHeight * 0.35f + 1.6f * rise + 0.08f * Mathf.Sin(age * 3f));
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

                    apparition.transform.rotation = Quaternion.LookRotation(face, Vector3.up) * Quaternion.Euler(12f, 0f, 0f);
                    SetApparitionAlpha(Mathf.Lerp(0.25f, 0.78f, alpha) * (alpha > 0f ? 1f : 0f));
                }
                else
                {
                    Destroy(apparition);
                    apparition = null;
                }
            }

            if (glow != null)
            {
                float g = age < LoomTime ? Mathf.Clamp01(age / 0.3f) * 2.2f : Mathf.Max(0.6f, 2.2f * (1f - (age - LoomTime) / 1.5f));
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
