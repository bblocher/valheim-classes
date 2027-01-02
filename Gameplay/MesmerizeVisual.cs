using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>Shows sleeping creatures to the caster and to other clients that can see them.</summary>
    internal static class MesmerizeVisual
    {
        private const string Rpc = "VC_MesmerizeVisual";
        private static ZRoutedRpc listening;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, float>(Rpc, OnRpc);
        }

        internal static MesmerizeSleepIndicator Find(Character target)
        {
            if (target == null)
            {
                return null;
            }

            MesmerizeSleepIndicator[] all = target.GetComponentsInChildren<MesmerizeSleepIndicator>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && !all[i].Ended)
                {
                    return all[i];
                }
            }

            return null;
        }

        internal static void Attach(Character target)
        {
            if (target == null || target.IsDead())
            {
                return;
            }

            ClassStatus sleep = Statuses.Find(target, "vc_sleep");
            if (sleep == null)
            {
                return;
            }

            float seconds = Mathf.Max(0.1f, sleep.m_ttl - sleep.m_time);
            try
            {
                Create(target, seconds, false);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not show Mesmerize visual: " + ex);
            }

            Broadcast(target, seconds);
        }

        internal static void End(Character target)
        {
            MesmerizeSleepIndicator indicator = Find(target);
            if (indicator != null && !indicator.Remote)
            {
                indicator.Finish();
            }
        }

        internal static void Broadcast(Character target, float seconds)
        {
            try
            {
                if (target == null || ZRoutedRpc.instance == null)
                {
                    return;
                }

                Register();
                ZDOID id = target.GetZDOID();
                if (!id.IsNone())
                {
                    ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, seconds);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not share Mesmerize visual: " + ex.Message);
            }
        }

        private static void OnRpc(long sender, ZDOID id, float seconds)
        {
            if ((ZNet.instance != null && (sender == ZNet.GetUID() || ZNet.instance.IsDedicated())) || ZNetScene.instance == null)
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Character target = go != null ? go.GetComponent<Character>() : null;
            if (target == null)
            {
                return;
            }

            if (seconds <= 0f)
            {
                MesmerizeSleepIndicator indicator = Find(target);
                if (indicator != null && indicator.Remote)
                {
                    indicator.Finish();
                }

                return;
            }

            if (!target.IsDead())
            {
                Create(target, seconds, true);
            }
        }

        private static void Create(Character target, float seconds, bool remote)
        {
            if ((ZNet.instance != null && ZNet.instance.IsDedicated())
                || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return;
            }

            MesmerizeSleepIndicator existing = Find(target);
            if (existing != null)
            {
                if (existing.Remote && !remote)
                {
                    existing.Remote = false;
                }

                existing.Remaining = seconds;
                return;
            }

            GameObject go = new GameObject("vc_mesmerize_zzz");
            go.layer = 0;
            go.transform.SetParent(target.transform, false);
            MesmerizeSleepIndicator indicator = go.AddComponent<MesmerizeSleepIndicator>();
            try
            {
                indicator.Init(target, seconds, remote);
            }
            catch
            {
                indicator.Ended = true;
                go.SetActive(false);
                Object.Destroy(go);
                throw;
            }
        }

        private static bool Valid(Font font)
        {
            return font != null && font.material != null && font.material.shader != null;
        }

        internal static Font FindFont()
        {
            GUIManager gui = GUIManager.Instance;
            if (gui != null)
            {
                if (Valid(gui.AveriaSerifBold))
                {
                    return gui.AveriaSerifBold;
                }

                if (Valid(gui.AveriaSerif))
                {
                    return gui.AveriaSerif;
                }
            }

            Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
            Font any = null;
            for (int i = 0; i < fonts.Length; i++)
            {
                if (!Valid(fonts[i]))
                {
                    continue;
                }

                if (fonts[i].name.IndexOf("Averia", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return fonts[i];
                }

                if (any == null)
                {
                    any = fonts[i];
                }
            }

            if (any != null)
            {
                return any;
            }

            try
            {
                Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return Valid(builtin) ? builtin : null;
            }
            catch (System.Exception)
            {
                return null;
            }
        }
    }

    internal sealed class MesmerizeSleepIndicator : MonoBehaviour
    {
        private static readonly string[] Prefabs = { "vfx_Potion_eitr_minor", "vfx_ghost_spawn", "vfx_Cold" };
        private readonly List<Material> materials = new List<Material>();
        private Character target;
        private Font font;
        private TextMesh label;
        private TextMesh shadow;
        private GameObject mist;
        private Mesh fallbackMesh;
        internal bool Ended;
        internal bool Remote;
        internal float Remaining;

        internal void Init(Character who, float seconds, bool remote)
        {
            target = who;
            Remaining = seconds;
            Remote = remote;
            Position();

            int mistCount = 0;
            string source = "none";
            try
            {
                mistCount = BuildMist(out source);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not create Mesmerize mist: " + ex.Message);
            }

            BuildText();
            Position();
            NormalizeText();
            Debug.Log("Valheim Classes: Mesmerize visual on " + who.name
                + "; parent=" + transform.parent.name
                + "; height above target=" + (transform.position.y - who.transform.position.y).ToString("0.00")
                + "; font=" + (font != null ? font.name : "generated letters")
                + "; text material=" + (label != null ? label.GetComponent<MeshRenderer>().sharedMaterial.name : (fallbackMesh != null ? "generated" : "none"))
                + "; mist=" + source + "; mist renderers=" + mistCount
                + "; seconds=" + seconds.ToString("0.0"));
        }

        private TextMesh AddText(string objectName, Color color, Vector3 offset)
        {
            GameObject go = new GameObject(objectName);
            go.layer = 0;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = offset;
            TextMesh text = go.AddComponent<TextMesh>();
            text.font = font;
            text.fontSize = 64;
            text.fontStyle = FontStyle.Bold;
            text.characterSize = 0.10f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.richText = false;
            text.text = "Zzz";
            text.color = color;
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null)
            {
                renderer = go.AddComponent<MeshRenderer>();
            }

            renderer.sharedMaterial = font.material;
            renderer.enabled = true;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return text;
        }

        private void BuildText()
        {
            font = MesmerizeVisual.FindFont();
            if (font != null)
            {
                // Front of a TextMesh faces opposite its forward axis.
                shadow = AddText("vc_zzz_shadow", new Color(0.08f, 0.03f, 0.16f, 0.95f), new Vector3(0.035f, -0.035f, 0.015f));
                label = AddText("vc_zzz_text", new Color(0.96f, 0.91f, 1f, 1f), Vector3.zero);
                label.GetComponent<MeshRenderer>().sortingOrder = 100;
                shadow.GetComponent<MeshRenderer>().sortingOrder = 99;
                return;
            }

            // Draw the same letters directly if the game has no usable font.
            Material donor = null;
            if (mist != null)
            {
                foreach (ParticleSystemRenderer pr in mist.GetComponentsInChildren<ParticleSystemRenderer>(true))
                {
                    if (pr.enabled && pr.sharedMaterial != null)
                    {
                        donor = pr.sharedMaterial;
                        break;
                    }
                }
            }

            if (donor == null)
            {
                Debug.LogWarning("Valheim Classes: Mesmerize has no font or material for its text.");
                return;
            }

            Material mat = new Material(donor);
            Color bright = new Color(0.95f, 0.88f, 1f, 1f);
            if (mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", Texture2D.whiteTexture);
            }
            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", bright);
            }
            if (mat.HasProperty("_TintColor"))
            {
                mat.SetColor("_TintColor", bright);
            }
            materials.Add(mat);

            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();
            float x = -0.65f;
            for (int i = 0; i < 3; i++)
            {
                float size = 0.58f - (i * 0.14f);
                Vector2 a = new Vector2(x, size * 0.5f);
                Vector2 b = new Vector2(x + size, size * 0.5f);
                Vector2 c = new Vector2(x, -size * 0.5f);
                Vector2 d = new Vector2(x + size, -size * 0.5f);
                Stroke(vertices, triangles, a, b, 0.09f);
                Stroke(vertices, triangles, b, c, 0.09f);
                Stroke(vertices, triangles, c, d, 0.09f);
                x += size + 0.09f;
            }

            fallbackMesh = new Mesh();
            fallbackMesh.name = "vc_zzz";
            fallbackMesh.SetVertices(vertices);
            fallbackMesh.SetTriangles(triangles, 0);
            Vector2[] uv = new Vector2[vertices.Count];
            Color[] colors = new Color[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                uv[i] = new Vector2(0.5f, 0.5f);
                colors[i] = bright;
            }
            fallbackMesh.uv = uv;
            fallbackMesh.colors = colors;
            fallbackMesh.RecalculateNormals();
            fallbackMesh.RecalculateBounds();
            GameObject go = new GameObject("vc_zzz_text");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = fallbackMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static void Stroke(List<Vector3> vertices, List<int> triangles, Vector2 from, Vector2 to, float width)
        {
            Vector2 direction = (to - from).normalized;
            Vector2 normal = new Vector2(-direction.y, direction.x) * (width * 0.5f);
            int n = vertices.Count;
            vertices.Add(from - normal);
            vertices.Add(from + normal);
            vertices.Add(to + normal);
            vertices.Add(to - normal);
            triangles.AddRange(new int[] { n, n + 1, n + 2, n, n + 2, n + 3, n + 2, n + 1, n, n + 3, n + 2, n });
        }

        private int BuildMist(out string source)
        {
            source = "none";
            if (ZNetScene.instance == null)
            {
                Debug.LogWarning("Valheim Classes: ZNetScene is unavailable for Mesmerize mist.");
                return 0;
            }

            for (int p = 0; p < Prefabs.Length; p++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(Prefabs[p]);
                if (prefab == null)
                {
                    continue;
                }

                GameObject hold = new GameObject("vc_mesmerize_mist_hold");
                hold.SetActive(false);
                GameObject copy = null;
                try
                {
                    // Strip networking and timed destruction before Awake can run.
                    copy = Instantiate(prefab, hold.transform, false);
                    copy.name = "vc_sleep_mist";
                    Component[] parts = copy.GetComponentsInChildren<Component>(true);
                    for (int i = parts.Length - 1; i >= 0; i--)
                    {
                        Component part = parts[i];
                        if (part == null || part is Transform || part is ParticleSystem || part is ParticleSystemRenderer)
                        {
                            continue;
                        }
                        DestroyImmediate(part);
                    }

                    ParticleSystem[] systems = copy.GetComponentsInChildren<ParticleSystem>(true);
                    Material donor = null;
                    foreach (ParticleSystem ps in systems)
                    {
                        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
                        if (pr != null && pr.sharedMaterial != null && pr.sharedMaterial.shader != null)
                        {
                            if (donor == null || ps.name == "soft cloud")
                            {
                                donor = pr.sharedMaterial;
                            }
                        }
                    }

                    if (donor == null)
                    {
                        continue;
                    }

                    // The flare's material is unlit, so the mist stays visible at night.
                    Material unlit = null;
                    foreach (ParticleSystem ps in systems)
                    {
                        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
                        if (ps.name == "flare" && pr != null && pr.sharedMaterial != null && pr.sharedMaterial.shader != null)
                        {
                            unlit = pr.sharedMaterial;
                        }
                    }

                    int count = 0;
                    List<ParticleSystem> used = new List<ParticleSystem>();
                    foreach (ParticleSystem ps in systems)
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
                        bool choose = ps.name == "soft cloud" || ps.name == "flakes";
                        if (Prefabs[p] != "vfx_Potion_eitr_minor")
                        {
                            choose = pr != null && pr.sharedMaterial != null && pr.sharedMaterial.shader != null;
                        }

                        if (!choose || pr == null)
                        {
                            if (pr != null)
                            {
                                pr.enabled = false;
                            }
                            ParticleSystem.EmissionModule off = ps.emission;
                            off.enabled = false;
                            continue;
                        }

                        bool cloud = ps.name == "soft cloud" || (Prefabs[p] != "vfx_Potion_eitr_minor" && count == 0);
                        Material original = pr.sharedMaterial != null && pr.sharedMaterial.shader != null ? pr.sharedMaterial : donor;
                        Material mat;
                        if (cloud && unlit != null && unlit.HasProperty("_MainTex") && original.HasProperty("_MainTex"))
                        {
                            mat = new Material(unlit);
                            if (original.GetTexture("_MainTex") != null)
                            {
                                mat.SetTexture("_MainTex", original.GetTexture("_MainTex"));
                            }
                            if (mat.HasProperty("_TintColor"))
                            {
                                mat.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
                            }
                        }
                        else
                        {
                            mat = new Material(original);
                        }
                        materials.Add(mat);
                        pr.sharedMaterials = new Material[] { mat };
                        pr.enabled = true;
                        pr.renderMode = ParticleSystemRenderMode.Billboard;
                        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        pr.receiveShadows = false;
                        pr.maxParticleSize = 1f;
                        ps.gameObject.SetActive(true);
                        for (Transform t = ps.transform; t != null && t != hold.transform; t = t.parent)
                        {
                            t.gameObject.SetActive(true);
                            t.gameObject.layer = 0;
                        }

                        ps.transform.localPosition = Vector3.zero;
                        ps.transform.localRotation = Quaternion.identity;
                        ps.transform.localScale = Vector3.one;
                        if (ps.transform.parent != copy.transform)
                        {
                            ps.transform.SetParent(copy.transform, false);
                            ps.transform.localPosition = Vector3.zero;
                        }

                        ParticleSystem.MainModule main = ps.main;
                        main.loop = true;
                        main.duration = 2f;
                        main.startDelay = 0f;
                        main.playOnAwake = false;
                        main.stopAction = ParticleSystemStopAction.None;
                        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                        main.simulationSpace = ParticleSystemSimulationSpace.Local;
                        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, cloud ? 0.15f : 0.25f);
                        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 1.8f);
                        main.startSize3D = false;
                        main.startSize = new ParticleSystem.MinMaxCurve(cloud ? 0.55f : 0.18f, cloud ? 0.85f : 0.28f);
                        main.startColor = cloud ? new Color(0.76f, 0.62f, 1f, 0.78f) : new Color(0.90f, 0.82f, 1f, 1f);
                        main.gravityModifier = -0.04f;
                        main.maxParticles = 48;

                        ParticleSystem.EmissionModule emission = ps.emission;
                        emission.enabled = true;
                        emission.SetBursts(new ParticleSystem.Burst[0]);
                        emission.rateOverDistance = 0f;
                        emission.rateOverTime = cloud ? 10f : 6f;

                        ParticleSystem.ShapeModule shape = ps.shape;
                        shape.enabled = true;
                        shape.shapeType = ParticleSystemShapeType.Sphere;
                        shape.radius = 0.55f;

                        ParticleSystem.ColorOverLifetimeModule colors = ps.colorOverLifetime;
                        colors.enabled = true;
                        Gradient gradient = new Gradient();
                        gradient.SetKeys(
                            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                            new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
                        colors.color = new ParticleSystem.MinMaxGradient(gradient);

                        ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
                        velocity.enabled = false;
                        ParticleSystem.ForceOverLifetimeModule force = ps.forceOverLifetime;
                        force.enabled = false;
                        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
                        size.enabled = false;
                        ParticleSystem.TrailModule trails = ps.trails;
                        trails.enabled = false;
                        ParticleSystem.SubEmittersModule sub = ps.subEmitters;
                        sub.enabled = false;
                        ParticleSystem.CollisionModule collision = ps.collision;
                        collision.enabled = false;
                        ParticleSystem.ExternalForcesModule external = ps.externalForces;
                        external.enabled = false;

                        used.Add(ps);
                        count++;
                    }

                    if (count == 0)
                    {
                        continue;
                    }

                    copy.transform.SetParent(transform, false);
                    copy.transform.localPosition = new Vector3(0f, -0.65f, 0.12f);
                    copy.transform.localRotation = Quaternion.identity;
                    copy.transform.localScale = Vector3.one;
                    copy.SetActive(true);
                    mist = copy;
                    foreach (ParticleSystem ps in used)
                    {
                        ps.Play(false);
                        ps.Emit(3);
                    }
                    source = Prefabs[p];
                    copy = null;
                    return count;
                }
                finally
                {
                    if (copy != null)
                    {
                        DestroyImmediate(copy);
                    }
                    DestroyImmediate(hold);
                }
            }

            Debug.LogWarning("Valheim Classes: no vanilla Mesmerize mist prefab with a material was found.");
            return 0;
        }

        private void Position()
        {
            if (target == null)
            {
                return;
            }

            Vector3 origin = target.transform.position;
            Vector3 above = origin + (Vector3.up * 2f);
            CapsuleCollider collider = target.GetCollider();
            if (collider != null && collider.enabled)
            {
                Bounds bounds = collider.bounds;
                above = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            }
            else
            {
                above = target.GetTopPoint();
            }

            try
            {
                float head = target.GetHeadPoint().y + 0.25f;
                if (head > above.y && head < above.y + 3f)
                {
                    above.y = head;
                }
            }
            catch (System.Exception)
            {
                // Creatures without a head bone use the top of their collider.
            }

            Camera cam = Camera.main;
            if (cam == null && GameCamera.instance != null)
            {
                cam = GameCamera.instance.GetComponent<Camera>();
            }

            float bob = Mathf.Sin(Time.time * 2.4f) * 0.14f;
            above.y += 0.65f + bob;
            float distanceScale = 1f;
            if (cam != null)
            {
                Vector3 toward = cam.transform.position - above;
                float distance = toward.magnitude;
                distanceScale = Mathf.Clamp(distance / 12f, 1f, 2.2f);
                if (distance > 0.01f)
                {
                    // Move slightly toward the viewer to keep wide creatures from hiding the letters.
                    toward /= distance;
                    float forward = collider != null ? Mathf.Clamp(collider.bounds.extents.magnitude * 0.5f, 0.2f, 1.5f) : 0.2f;
                    above += new Vector3(toward.x, 0f, toward.z) * forward;
                }
                transform.rotation = cam.transform.rotation;
            }

            transform.position = above;
            Vector3 parentScale = target.transform.lossyScale;
            transform.localScale = new Vector3(
                distanceScale / Mathf.Max(0.001f, Mathf.Abs(parentScale.x)),
                distanceScale / Mathf.Max(0.001f, Mathf.Abs(parentScale.y)),
                distanceScale / Mathf.Max(0.001f, Mathf.Abs(parentScale.z)));
        }

        private void LateUpdate()
        {
            if (Ended)
            {
                return;
            }

            if (target == null || target.IsDead())
            {
                Finish();
                return;
            }

            if (Remote)
            {
                Remaining -= Time.deltaTime;
                // Remote expiry allows a little time for a refresh message.
                if (Remaining <= -1f)
                {
                    Finish();
                    return;
                }
            }
            else if (!Statuses.Has(target, "vc_sleep"))
            {
                Finish();
                return;
            }

            if (font != null && font.material != null)
            {
                if (label != null)
                {
                    MeshRenderer renderer = label.GetComponent<MeshRenderer>();
                    if (renderer.sharedMaterial != font.material)
                    {
                        renderer.sharedMaterial = font.material;
                    }
                }
                if (shadow != null)
                {
                    MeshRenderer renderer = shadow.GetComponent<MeshRenderer>();
                    if (renderer.sharedMaterial != font.material)
                    {
                        renderer.sharedMaterial = font.material;
                    }
                }
            }

            NormalizeText();
            Position();
        }

        // TextMesh size depends on the font. Scale it to a consistent, readable height once its mesh exists.
        private void NormalizeText()
        {
            if (label == null)
            {
                return;
            }

            MeshFilter filter = label.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null)
            {
                return;
            }

            Bounds bounds = filter.sharedMesh.bounds;
            float height = bounds.size.y;
            if (height <= 0.001f || bounds.size.x <= 0.001f)
            {
                return;
            }

            float scale = Mathf.Min(0.55f / height, 1.8f / bounds.size.x);
            Vector3 size = Vector3.one * scale;
            label.transform.localScale = size;
            if (shadow != null)
            {
                shadow.transform.localScale = size;
            }
        }

        internal void Finish()
        {
            if (Ended)
            {
                return;
            }

            Ended = true;
            if (!Remote && target != null)
            {
                MesmerizeVisual.Broadcast(target, 0f);
            }
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (!Ended && !Remote && target != null)
            {
                MesmerizeVisual.Broadcast(target, 0f);
            }
            Ended = true;
            for (int i = 0; i < materials.Count; i++)
            {
                if (materials[i] != null)
                {
                    Destroy(materials[i]);
                }
            }
            materials.Clear();
            if (fallbackMesh != null)
            {
                Destroy(fallbackMesh);
            }
        }
    }
}
