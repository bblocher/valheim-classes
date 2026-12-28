using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Local-only pieces shared by the storm visuals: soft particle systems, meshes, and materials.
    /// Nothing here is a networked object.
    /// </summary>
    internal static class StormArt
    {
        private static Material soft;
        private static Material plain;
        private static Mesh icicle;
        private static Mesh boulder;

        internal static Material Soft()
        {
            if (soft == null)
            {
                const int size = 64;
                Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                texture.wrapMode = TextureWrapMode.Clamp;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - (size * 0.5f)) / (size * 0.5f);
                        float dy = (y - (size * 0.5f)) / (size * 0.5f);
                        float alpha = Mathf.Clamp01(1f - Mathf.Sqrt((dx * dx) + (dy * dy)));
                        texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * alpha * (3f - (2f * alpha))));
                    }
                }

                texture.Apply();
                soft = new Material(Shader.Find("Sprites/Default"));
                soft.mainTexture = texture;
            }

            return soft;
        }

        internal static Material Plain()
        {
            if (plain == null)
            {
                plain = new Material(Shader.Find("Sprites/Default"));
            }

            return plain;
        }

        // How bright unlit snow, smoke, and dust should look under the current sky.
        internal static float SkyLight()
        {
            return Mathf.Clamp(RenderSettings.ambientLight.grayscale * 1.8f, 0.35f, 1f);
        }

        internal static ParticleSystem Particles(Transform parent, string name, int max, float gravity)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            ParticleSystem system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.8f, 0.65f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);
            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Soft();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            system.Play();
            return system;
        }

        internal static void Emit(ParticleSystem system, Vector3 at, Vector3 velocity, float size, float life, Color color)
        {
            if (system == null)
            {
                return;
            }

            ParticleSystem.EmitParams one = new ParticleSystem.EmitParams();
            one.position = at;
            one.velocity = velocity;
            one.startSize = size;
            one.startLifetime = life;
            one.startColor = color;
            system.Emit(one, 1);
        }

        internal static Mesh Icicle()
        {
            if (icicle == null)
            {
                const int sides = 7;
                Vector3[] points = new Vector3[sides + 2];
                Color[] colors = new Color[sides + 2];
                int[] triangles = new int[sides * 6];
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * Mathf.PI * 2f / sides;
                    points[i] = new Vector3(Mathf.Cos(angle) * 0.16f, 0.35f, Mathf.Sin(angle) * 0.16f);
                    colors[i] = new Color(0.55f + (0.3f * (i % 2)), 0.82f, 1f, 0.92f);
                    int next = (i + 1) % sides;
                    int t = i * 6;
                    triangles[t] = i;
                    triangles[t + 1] = next;
                    triangles[t + 2] = sides;
                    triangles[t + 3] = next;
                    triangles[t + 4] = i;
                    triangles[t + 5] = sides + 1;
                }

                points[sides] = new Vector3(0f, -0.9f, 0f);
                colors[sides] = new Color(0.95f, 0.99f, 1f, 1f);
                points[sides + 1] = new Vector3(0f, 0.5f, 0f);
                colors[sides + 1] = new Color(0.45f, 0.65f, 0.9f, 0.9f);
                icicle = new Mesh();
                icicle.vertices = points;
                icicle.colors = colors;
                icicle.triangles = triangles;
                icicle.RecalculateBounds();
            }

            return icicle;
        }

        // A falling rock wearing the game's own stone item model, or a plain sphere when that is missing.
        internal static GameObject Rock(float size)
        {
            Mesh mesh = null;
            Material[] looks = null;
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Stone") : null;
            if (prefab != null)
            {
                MeshFilter filter = prefab.GetComponentInChildren<MeshFilter>(true);
                MeshRenderer donor = filter != null ? filter.GetComponent<MeshRenderer>() : null;
                if (donor != null)
                {
                    mesh = filter.sharedMesh;
                    looks = donor.sharedMaterials;
                }
            }

            GameObject rock;
            if (mesh != null)
            {
                rock = new GameObject("vc-storm-rock");
                rock.AddComponent<MeshFilter>().sharedMesh = mesh;
                rock.AddComponent<MeshRenderer>().sharedMaterials = looks;
            }
            else
            {
                if (boulder == null)
                {
                    GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    boulder = ball.GetComponent<MeshFilter>().sharedMesh;
                    Object.Destroy(ball);
                }

                mesh = boulder;
                rock = new GameObject("vc-storm-rock");
                rock.AddComponent<MeshFilter>().sharedMesh = mesh;
                Material grey = new Material(Plain());
                grey.color = new Color(0.32f, 0.3f, 0.28f, 1f);
                rock.AddComponent<MeshRenderer>().sharedMaterial = grey;
            }

            float widest = Mathf.Max(0.01f, Mathf.Max(mesh.bounds.size.x, Mathf.Max(mesh.bounds.size.y, mesh.bounds.size.z)));
            rock.transform.localScale = Vector3.one * (size / widest);
            return rock;
        }
    }

    /// <summary>
    /// One icicle, boulder, or meteor on its way down.
    /// </summary>
    internal sealed class StormFall
    {
        private GameObject body;
        private Vector3 from;
        private Vector3 to;
        private Vector3 spin;
        private float started;
        private float seconds;
        private float nextTrail;
        private string kind;

        internal static StormFall Create(string kind, Vector3 point, float seconds)
        {
            StormFall fall = new StormFall();
            fall.kind = kind;
            fall.to = point;
            fall.seconds = seconds;
            fall.started = Time.time;
            float high = kind == "meteor" ? 40f : 28f;
            float side = kind == "meteor" ? 14f : kind == "avalanche" ? 7f : 1.5f;
            fall.from = point + new Vector3(side, high, side * 0.4f);
            if (kind == "blizzard")
            {
                fall.body = new GameObject("vc-storm-icicle");
                fall.body.AddComponent<MeshFilter>().sharedMesh = StormArt.Icicle();
                fall.body.AddComponent<MeshRenderer>().sharedMaterial = StormArt.Plain();
                fall.body.transform.localScale = Vector3.one * Random.Range(0.8f, 1.4f);
                fall.body.transform.rotation = Quaternion.FromToRotation(Vector3.up, (fall.from - fall.to).normalized);
            }
            else
            {
                fall.body = StormArt.Rock(kind == "meteor" ? Random.Range(1.3f, 2f) : Random.Range(0.7f, 1.6f));
                fall.body.transform.rotation = Random.rotation;
                fall.spin = Random.onUnitSphere * Random.Range(90f, 260f);
            }

            fall.body.transform.position = fall.from;
            return fall;
        }

        internal void Move(StormScene scene)
        {
            if (body == null)
            {
                return;
            }

            float along = Mathf.Clamp01((Time.time - started) / seconds);
            Vector3 at = Vector3.Lerp(from, to, along * (0.35f + (0.65f * along)));
            body.transform.position = at;
            if (spin.sqrMagnitude > 0f)
            {
                body.transform.Rotate(spin * Time.deltaTime, Space.World);
            }

            if (Time.time >= nextTrail)
            {
                nextTrail = Time.time + 0.03f;
                scene.Trail(kind, at);
            }
        }

        internal void Destroy()
        {
            if (body != null)
            {
                Object.Destroy(body);
                body = null;
            }
        }
    }

    /// <summary>
    /// Everything one storm draws: impacts, trails, dust, bolts, falling snow or embers, smoke, and ground snow.
    /// </summary>
    internal sealed class StormScene
    {
        private readonly bool isLocalPlayer;
        private readonly string kind;
        private readonly Vector3 center;
        private readonly float radius;
        private readonly GameObject root;
        private readonly AudioSource loopAudio;
        private readonly ParticleSystem puffs;
        private readonly ParticleSystem sparks;
        private readonly ParticleSystem air;
        private readonly List<Vector3> snowPoints = new List<Vector3>();
        private readonly List<float> snowDepth = new List<float>();
        private Mesh snow;
        private float owedAir;
        private float owedSmoke;
        private float nextSnow;

        internal StormScene(string kind, Vector3 center, float radius, bool isLocalPlayer)
        {
            this.isLocalPlayer = isLocalPlayer;
            this.kind = kind;
            this.center = center;
            this.radius = radius;
            root = new GameObject("vc-storm-" + kind);
            puffs = StormArt.Particles(root.transform, "puffs", 1500, -0.01f);
            sparks = StormArt.Particles(root.transform, "sparks", 1500, 0.6f);
            air = StormArt.Particles(root.transform, "air", 5000, 0f);
            if (kind == "blizzard")
            {
                BuildSnow();
            }

            loopAudio = WizardSounds.AttachLoop(root.transform, "vc-storm-audio", WizardSounds.StormLoop(kind), radius + 4f, radius + 42f);
            if (loopAudio != null)
            {
                loopAudio.transform.position = center + (Vector3.up * 2f);
            }
        }

        internal void Trail(string fallKind, Vector3 at)
        {
            float light = StormArt.SkyLight();
            if (fallKind == "meteor")
            {
                for (int i = 0; i < 3; i++)
                {
                    StormArt.Emit(sparks, at + (Random.insideUnitSphere * 0.6f), Random.insideUnitSphere + (Vector3.up * 1.5f), Random.Range(1.1f, 2.2f), Random.Range(0.25f, 0.55f), Color.Lerp(new Color(1f, 0.25f, 0.02f, 0.95f), new Color(1f, 0.8f, 0.2f, 0.95f), Random.value));
                }

                StormArt.Emit(puffs, at, Random.insideUnitSphere * 0.5f, Random.Range(1.4f, 2.6f), Random.Range(1.5f, 2.5f), new Color(0.09f, 0.07f, 0.06f, 0.6f));
            }
            else if (fallKind == "avalanche" && Random.value < 0.5f)
            {
                StormArt.Emit(puffs, at, Random.insideUnitSphere * 0.4f, Random.Range(0.8f, 1.6f), Random.Range(0.8f, 1.6f), new Color(0.5f * light, 0.43f * light, 0.33f * light, 0.4f));
            }
            else if (fallKind == "blizzard" && Random.value < 0.35f)
            {
                StormArt.Emit(puffs, at, Vector3.zero, Random.Range(0.25f, 0.5f), 0.6f, new Color(0.85f * light, 0.92f * light, light, 0.6f));
            }
        }

        internal void Impact(Vector3 point, float rate)
        {
            float light = StormArt.SkyLight();
            float surge = rate * rate * rate;
            if (kind == "lightningstorm")
            {
                Bolt(point, 0.45f, true);
                EffectVisuals.Impact(point, "lightning", isLocalPlayer);
                return;
            }

            if (kind == "avalanche")
            {
                EffectVisuals.Impact(point, "blunt", isLocalPlayer);
                // The dust thickens as the slide goes on.
                int clouds = Mathf.RoundToInt(5f * surge);
                for (int i = 0; i < clouds; i++)
                {
                    Vector2 out2 = Random.insideUnitCircle;
                    Vector3 drift = new Vector3(out2.x, Random.Range(0.08f, 0.45f), out2.y) * Random.Range(1.5f, 4.5f);
                    StormArt.Emit(puffs, point + (Vector3.up * 0.4f), drift, Random.Range(1.8f, 4.5f), Random.Range(3f, 6f), new Color(0.55f * light, 0.47f * light, 0.36f * light, 0.38f));
                }

                Chips(point, new Color(0.3f * light, 0.26f * light, 0.2f * light, 1f), 10);
            }
            else if (kind == "blizzard")
            {
                EffectVisuals.Impact(point, "frost", isLocalPlayer);
                Chips(point, new Color(0.75f * light, 0.9f * light, light, 1f), 14);
                StormArt.Emit(puffs, point, Vector3.up * 0.5f, 2.2f, 1.5f, new Color(0.9f * light, 0.94f * light, light, 0.45f));
            }
            else
            {
                EffectVisuals.Impact(point, "fire", isLocalPlayer);
                EffectVisuals.Flash(point + Vector3.up, "fire", 10f);
                Chips(point, new Color(1f, 0.5f, 0.1f, 1f), 18);
                for (int i = 0; i < 6; i++)
                {
                    StormArt.Emit(sparks, point + (Random.insideUnitSphere * 1.2f), Vector3.up * Random.Range(1f, 3f), Random.Range(1.2f, 2.6f), Random.Range(0.4f, 1f), new Color(1f, 0.4f, 0.05f, 0.9f));
                    StormArt.Emit(puffs, point + (Random.insideUnitSphere * 1.5f), Vector3.up * Random.Range(0.4f, 1.4f), Random.Range(2.5f, 5f), Random.Range(4f, 7f), new Color(0.08f, 0.06f, 0.05f, 0.55f));
                }
            }
        }

        internal void AmbientBolt()
        {
            Player local = Player.m_localPlayer;
            Vector3 around = local != null && Random.value < 0.5f ? local.transform.position : center;
            Vector2 way = Random.insideUnitCircle.normalized;
            float away = Random.Range(radius + 5f, radius + 40f);
            Bolt(around + new Vector3(way.x * away, 0f, way.y * away), 0.25f, false);
        }

        internal void Tick(float rate, float elapsed)
        {
            if (loopAudio != null)
            {
                float ramp = Mathf.Clamp01(elapsed / 0.4f);
                float intensity = Mathf.Lerp(1f, 1.65f, Mathf.Clamp01(rate - 1f));
                State.ClassAudio.Apply(loopAudio, Mathf.Clamp01(0.32f * intensity * ramp), isLocalPlayer);
                loopAudio.pitch = 0.97f + (0.04f * Mathf.Sin(elapsed * 1.4f)) + (0.04f * Mathf.Clamp01(rate - 1f));
            }

            float light = StormArt.SkyLight();
            Player local = Player.m_localPlayer;
            Vector3 viewer = local != null ? local.transform.position : center;
            bool near = (viewer - center).sqrMagnitude < 8100f;
            Vector3 wind = new Vector3(5f, 0f, 2f);
            if (kind == "blizzard")
            {
                owedAir += Time.deltaTime * 450f * rate;
                while (owedAir >= 1f)
                {
                    owedAir -= 1f;
                    Vector3 at = (near && Random.value < 0.75f ? viewer : center) + new Vector3(Random.Range(-22f, 22f), Random.Range(1f, 13f), Random.Range(-22f, 22f));
                    StormArt.Emit(air, at - (wind * 0.8f), wind + new Vector3(Random.Range(-1f, 1f), Random.Range(-4.5f, -2.5f), Random.Range(-1f, 1f)), Random.Range(0.06f, 0.17f), Random.Range(1.8f, 3f), new Color(0.95f * light, 0.97f * light, light, 0.95f));
                }

                GrowSnow(elapsed, light);
            }
            else if (kind == "meteor")
            {
                owedAir += Time.deltaTime * 90f * rate;
                while (owedAir >= 1f)
                {
                    owedAir -= 1f;
                    Vector3 at = (near && Random.value < 0.6f ? viewer : center) + new Vector3(Random.Range(-20f, 20f), Random.Range(3f, 14f), Random.Range(-20f, 20f));
                    StormArt.Emit(air, at, new Vector3(Random.Range(-0.8f, 0.8f), Random.Range(-2.2f, -0.8f), Random.Range(-0.8f, 0.8f)), Random.Range(0.06f, 0.16f), Random.Range(2.5f, 5f), Color.Lerp(new Color(1f, 0.3f, 0.02f, 1f), new Color(1f, 0.75f, 0.25f, 1f), Random.value));
                }

                owedSmoke += Time.deltaTime * 7f * rate;
                while (owedSmoke >= 1f)
                {
                    owedSmoke -= 1f;
                    Vector3 at = (near && Random.value < 0.5f ? viewer : center) + new Vector3(Random.Range(-22f, 22f), Random.Range(1f, 8f), Random.Range(-22f, 22f));
                    StormArt.Emit(puffs, at, new Vector3(Random.Range(0.3f, 1.2f), Random.Range(0.05f, 0.35f), Random.Range(-0.3f, 0.6f)), Random.Range(4f, 9f), Random.Range(6f, 10f), new Color(0.1f, 0.08f, 0.07f, 0.28f));
                }
            }
            else if (kind == "avalanche")
            {
                owedSmoke += Time.deltaTime * 5f * rate * rate * rate;
                while (owedSmoke >= 1f)
                {
                    owedSmoke -= 1f;
                    Vector2 spot = Random.insideUnitCircle * radius;
                    Vector3 at = center + new Vector3(spot.x, 0.5f, spot.y);
                    Vector3 drift = new Vector3(spot.x * 0.25f, Random.Range(0.2f, 0.9f), spot.y * 0.25f);
                    StormArt.Emit(puffs, at, drift, Random.Range(2f, 5f), Random.Range(3f, 6f), new Color(0.55f * light, 0.47f * light, 0.36f * light, 0.26f));
                }
            }
        }

        internal void Destroy()
        {
            WizardSounds.FadeOutAndDestroy(loopAudio, 0.35f);
            if (root != null)
            {
                Object.Destroy(root);
            }

            if (snow != null)
            {
                Object.Destroy(snow);
            }
        }

        // A jagged crackling arc from one struck creature to the next one the lightning jumps to.
        internal void Arc(Vector3 from, Vector3 to)
        {
            if (root == null)
            {
                return;
            }

            Vector3 span = to - from;
            float length = span.magnitude;
            int steps = Mathf.Clamp(Mathf.RoundToInt(length * 1.5f), 4, 12);
            Vector3 side = Vector3.Cross(span.normalized, Vector3.up);
            if (side.sqrMagnitude < 0.01f)
            {
                side = Vector3.right;
            }

            side.Normalize();
            Vector3[] path = new Vector3[steps];
            for (int i = 0; i < steps; i++)
            {
                float along = i / (float)(steps - 1);
                Vector3 at = Vector3.Lerp(from, to, along);
                if (i > 0 && i < steps - 1)
                {
                    float swing = Mathf.Sin(along * Mathf.PI) * 0.6f;
                    at += (side * Random.Range(-swing, swing)) + (Vector3.up * Random.Range(-swing, swing) * 0.6f);
                }

                path[i] = at;
            }

            Line(path, 0.32f, new Color(0.4f, 0.55f, 1f, 0.4f));
            Line(path, 0.1f, new Color(0.92f, 0.96f, 1f, 1f));
            GameObject flash = new GameObject("vc-storm-arc-flash");
            flash.transform.SetParent(root.transform, false);
            flash.transform.position = to;
            Light light = flash.AddComponent<Light>();
            light.color = new Color(0.72f, 0.82f, 1f);
            light.range = 8f;
            light.intensity = 3f;
            Object.Destroy(flash, 0.14f);
        }

        private void Chips(Vector3 point, Color color, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 throwAt = Random.onUnitSphere;
                throwAt.y = Mathf.Abs(throwAt.y) + 0.4f;
                StormArt.Emit(sparks, point + (Vector3.up * 0.2f), throwAt * Random.Range(2f, 6f), Random.Range(0.1f, 0.28f), Random.Range(0.6f, 1.2f), color);
            }
        }

        // A jagged bolt from the clouds to the point, with a fork and a bright flash.
        private void Bolt(Vector3 point, float width, bool direct)
        {
            const int steps = 14;
            Vector3 top = point + new Vector3(Random.Range(-6f, 6f), 45f, Random.Range(-6f, 6f));
            Vector3[] path = new Vector3[steps];
            for (int i = 0; i < steps; i++)
            {
                float along = i / (float)(steps - 1);
                Vector3 at = Vector3.Lerp(top, point, along);
                if (i > 0 && i < steps - 1)
                {
                    at += new Vector3(Random.Range(-1.4f, 1.4f), Random.Range(-0.6f, 0.6f), Random.Range(-1.4f, 1.4f));
                }

                path[i] = at;
            }

            Line(path, width * 2.6f, new Color(0.4f, 0.55f, 1f, 0.35f));
            Line(path, width * 0.7f, new Color(0.92f, 0.96f, 1f, 1f));
            int fork = Random.Range(3, 9);
            Vector3 tip = path[fork] + new Vector3(Random.Range(-7f, 7f), Random.Range(-9f, -4f), Random.Range(-7f, 7f));
            Line(new[] { path[fork], Vector3.Lerp(path[fork], tip, 0.5f) + Random.insideUnitSphere, tip }, width * 0.4f, new Color(0.75f, 0.85f, 1f, 0.9f));
            GameObject flash = new GameObject("vc-storm-flash");
            flash.transform.SetParent(root.transform, false);
            flash.transform.position = point + (Vector3.up * (direct ? 2f : 14f));
            Light light = flash.AddComponent<Light>();
            light.color = new Color(0.72f, 0.82f, 1f);
            light.range = direct ? 26f : 60f;
            light.intensity = direct ? 6f : 3f;
            Object.Destroy(flash, 0.14f);
            if (direct)
            {
                Chips(point, new Color(0.7f, 0.85f, 1f, 1f), 12);
            }
        }

        private void Line(Vector3[] path, float width, Color color)
        {
            GameObject go = new GameObject("vc-storm-bolt");
            go.transform.SetParent(root.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = StormArt.Plain();
            line.useWorldSpace = true;
            line.positionCount = path.Length;
            line.SetPositions(path);
            line.startWidth = width;
            line.endWidth = width * 0.6f;
            line.startColor = color;
            line.endColor = color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Object.Destroy(go, 0.22f);
        }

        // A snow blanket draped over the ground under the storm. It is only a mesh, so removing it restores the ground.
        private void BuildSnow()
        {
            const float step = 0.75f;
            float reach = radius + 3f;
            int across = Mathf.CeilToInt(reach * 2f / step) + 1;
            Vector3[] points = new Vector3[across * across];
            bool[] on = new bool[points.Length];
            int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
            for (int z = 0; z < across; z++)
            {
                for (int x = 0; x < across; x++)
                {
                    int i = (z * across) + x;
                    Vector3 at = center + new Vector3(-reach + (x * step), 0f, -reach + (z * step));
                    RaycastHit hit;
                    if (Physics.Raycast(at + (Vector3.up * 12f), Vector3.down, out hit, 30f, mask, QueryTriggerInteraction.Ignore))
                    {
                        at.y = hit.point.y;
                        on[i] = true;
                    }

                    points[i] = at + (Vector3.up * 0.07f);
                    float edge = reach - new Vector2(at.x - center.x, at.z - center.z).magnitude;
                    float drift = Mathf.PerlinNoise(at.x * 0.45f, at.z * 0.45f);
                    float depth = Mathf.Clamp01((edge / 3f) + ((drift - 0.5f) * 0.8f));
                    snowPoints.Add(points[i]);
                    snowDepth.Add(on[i] ? depth * (0.82f + (0.18f * drift)) : 0f);
                }
            }

            List<int> triangles = new List<int>();
            for (int z = 0; z < across - 1; z++)
            {
                for (int x = 0; x < across - 1; x++)
                {
                    int a = (z * across) + x;
                    Triangle(triangles, points, on, a, a + across, a + 1);
                    Triangle(triangles, points, on, a + 1, a + across, a + across + 1);
                }
            }

            GameObject go = new GameObject("vc-storm-snow");
            go.transform.SetParent(root.transform, false);
            snow = new Mesh();
            snow.vertices = points;
            snow.colors = new Color[points.Length];
            snow.triangles = triangles.ToArray();
            snow.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = snow;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = StormArt.Plain();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static void Triangle(List<int> triangles, Vector3[] points, bool[] on, int a, int b, int c)
        {
            float low = Mathf.Min(points[a].y, Mathf.Min(points[b].y, points[c].y));
            float high = Mathf.Max(points[a].y, Mathf.Max(points[b].y, points[c].y));
            if (!on[a] || !on[b] || !on[c] || high - low > 1.5f)
            {
                return;
            }

            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        private void GrowSnow(float elapsed, float light)
        {
            if (snow == null || Time.time < nextSnow)
            {
                return;
            }

            nextSnow = Time.time + 0.2f;
            float cover = Mathf.Clamp01(elapsed / 8f);
            Color[] colors = new Color[snowPoints.Count];
            for (int i = 0; i < colors.Length; i++)
            {
                float shade = light * (0.9f + (0.1f * Mathf.PerlinNoise(snowPoints[i].x * 1.3f, snowPoints[i].z * 1.3f)));
                colors[i] = new Color(0.9f * shade, 0.93f * shade, 0.98f * shade, snowDepth[i] * cover);
            }

            snow.colors = colors;
        }
    }
}
