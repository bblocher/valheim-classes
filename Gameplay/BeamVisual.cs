using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Draws one wizard concentration chain. Earth throws real stone and dirt bits along a faint dusty stream,
    /// frost is an icy core wrapped in cold mist and frost flakes, lightning is a jittering arc,
    /// and fire is a flame stream giving off rising smoke and glowing embers.
    /// </summary>
    public sealed class BeamVisual
    {
        private const int Points = 18;
        private const int EarthChunks = 12;

        private static Material material;
        private static Material rockFallback;
        private static Material dirtFallback;
        private static Material dirtBorrowed;
        private static Material coldBorrowed;
        private static Material smokeBorrowed;
        private static Material mistFallback;
        private static Material flakeFallback;
        private static Material smokeFallback;
        private static Material emberFallback;
        private static Texture2D rockTexture;
        private static Texture2D dirtTexture;
        private static Texture2D cloudTexture;
        private static Texture2D flakeTexture;
        private static Texture2D emberTexture;
        private static Mesh shardMesh;

        private readonly string element;
        private readonly GameObject root;
        private readonly Light glow;
        private readonly List<LineRenderer> strands = new List<LineRenderer>();
        private readonly List<Transform> chunks = new List<Transform>();
        private readonly List<Vector3> chunkSpin = new List<Vector3>();
        private readonly List<float> chunkSize = new List<float>();
        private readonly Vector3[] jag = new Vector3[Points];
        private float nextJag;
        private float lastDraw = -1f;
        private float dustCarry;
        private float mistCarry;
        private float flakeCarry;
        private float smokeCarry;
        private float emberCarry;
        private float flameCarry;
        private float nextImpact;
        private ParticleSystem dust;
        private ParticleSystem impact;
        private ParticleSystem mist;
        private ParticleSystem flakes;
        private ParticleSystem frostCloud;
        private ParticleSystem flame;
        private ParticleSystem smoke;
        private ParticleSystem embers;
        private ParticleSystem targetSmoke;
        private ParticleSystem targetEmbers;

        /// <summary>
        /// Builds the lines for one element.
        /// </summary>
        /// <param name="element">blunt for earth, or frost, lightning, or fire.</param>
        public BeamVisual(string element)
        {
            this.element = element;
            root = new GameObject("vc-beam-" + element);
            GameObject lamp = new GameObject("vc-beam-glow");
            lamp.transform.SetParent(root.transform, false);
            glow = lamp.AddComponent<Light>();
            glow.range = 4f;
            glow.intensity = 1.6f;

            if (element == "frost")
            {
                glow.color = new Color(0.6f, 0.88f, 1f);
                // Crisp icy-blue core with a white heart.
                Strand(0.16f, new Color(0.45f, 0.8f, 1f, 0.35f), new Color(0.55f, 0.85f, 1f, 0.35f));
                Strand(0.05f, new Color(0.97f, 1f, 1f, 1f), new Color(0.85f, 0.96f, 1f, 1f));
                Strand(0.02f, new Color(0.7f, 0.92f, 1f, 0.85f), new Color(0.9f, 0.98f, 1f, 0.85f));
                Strand(0.02f, new Color(0.7f, 0.92f, 1f, 0.85f), new Color(0.9f, 0.98f, 1f, 0.85f));
                BuildFrost();
            }
            else if (element == "lightning")
            {
                glow.color = new Color(0.6f, 0.5f, 1f);
                Strand(0.15f, new Color(0.5f, 0.3f, 1f, 0.45f), new Color(0.6f, 0.5f, 1f, 0.45f));
                Strand(0.045f, new Color(0.85f, 0.95f, 1f, 1f), new Color(0.75f, 0.85f, 1f, 1f));
                Strand(0.025f, new Color(0.7f, 0.65f, 1f, 0.9f), new Color(0.9f, 0.95f, 1f, 0.3f));
                Strand(0.025f, new Color(0.7f, 0.65f, 1f, 0.9f), new Color(0.9f, 0.95f, 1f, 0.3f));
            }
            else if (element == "fire")
            {
                glow.color = new Color(1f, 0.5f, 0.1f);
                // Deep red outer flame, bright orange body, and a yellow-white hot core.
                Strand(0.2f, new Color(0.75f, 0.1f, 0.01f, 0.55f), new Color(0.55f, 0.05f, 0.01f, 0.4f));
                Strand(0.11f, new Color(1f, 0.5f, 0.06f, 0.85f), new Color(1f, 0.35f, 0.03f, 0.75f));
                Strand(0.045f, new Color(1f, 0.97f, 0.75f, 0.95f), new Color(1f, 0.85f, 0.35f, 0.9f));
                BuildFire();
            }
            else
            {
                glow.color = new Color(0.6f, 0.45f, 0.28f);
                glow.intensity = 0.5f;
                // A faint dusty-brown stream; the flying stone and dirt bits carry the look.
                Strand(0.22f, new Color(0.5f, 0.4f, 0.27f, 0.14f), new Color(0.58f, 0.46f, 0.3f, 0.1f));
                BuildEarth();
            }
        }

        /// <summary>
        /// Stretches the chain between two points and animates it for this frame.
        /// </summary>
        /// <param name="from">The caster's end.</param>
        /// <param name="to">The foe's end.</param>
        public void Draw(Vector3 from, Vector3 to)
        {
            if (root == null)
            {
                return;
            }

            Vector3 delta = to - from;
            Vector3 dir = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(side, dir).normalized;
            float time = Time.time;
            float dt = lastDraw < 0f ? 0f : Mathf.Clamp(time - lastDraw, 0f, 0.1f);
            lastDraw = time;

            glow.transform.position = to;
            if (time >= nextJag)
            {
                nextJag = time + (element == "lightning" ? 0.05f : 0.22f);
                for (int i = 0; i < Points; i++)
                {
                    jag[i] = (side * Random.Range(-1f, 1f)) + (up * Random.Range(-1f, 1f));
                }

                if (element == "lightning")
                {
                    glow.intensity = Random.Range(1f, 3f);
                }
            }

            if (element == "frost")
            {
                DrawFrost(from, to, side, up, time);
                EmitFrost(from, to, dir, side, up, dt);
            }
            else if (element == "lightning")
            {
                DrawLightning(from, to, side, up);
            }
            else if (element == "fire")
            {
                DrawFire(from, to, side, up, time);
                EmitFire(from, to, dir, side, dt);
            }
            else
            {
                DrawEarth(from, to, side, up, time);
                EmitEarth(from, to, dir, side, up, dt);
            }
        }

        /// <summary>
        /// Removes the chain and all of its rocks, particles, and lights from the world.
        /// </summary>
        public void Destroy()
        {
            if (root != null)
            {
                Object.Destroy(root);
            }
        }

        private void DrawFrost(Vector3 from, Vector3 to, Vector3 side, Vector3 up, float time)
        {
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                Vector3 at = Vector3.Lerp(from, to, t);
                float turn = (t * 14f) - (time * 2.5f);
                Vector3 coil = ((side * Mathf.Cos(turn)) + (up * Mathf.Sin(turn))) * 0.12f * Mathf.Sin(t * Mathf.PI);
                strands[0].SetPosition(i, at);
                strands[1].SetPosition(i, at);
                strands[2].SetPosition(i, at + coil);
                strands[3].SetPosition(i, at - coil);
            }

            strands[1].widthMultiplier = 0.045f + (0.015f * Mathf.Sin(time * 5f));
        }

        private void DrawLightning(Vector3 from, Vector3 to, Vector3 side, Vector3 up)
        {
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                Vector3 at = Vector3.Lerp(from, to, t) + (jag[i] * 0.3f * Mathf.Sin(t * Mathf.PI));
                strands[0].SetPosition(i, at);
                strands[1].SetPosition(i, at);
            }

            // Two short forks split off the arc.
            for (int fork = 0; fork < 2; fork++)
            {
                int start = 4 + (fork * 7);
                Vector3 at = strands[1].GetPosition(start);
                Vector3 end = at + (jag[start + 2] * 0.6f) + ((to - from).normalized * 0.5f);
                LineRenderer line = strands[2 + fork];
                for (int i = 0; i < Points; i++)
                {
                    float t = i / (Points - 1f);
                    line.SetPosition(i, Vector3.Lerp(at, end, t) + (jag[(i + start) % Points] * 0.09f));
                }
            }
        }

        private void DrawFire(Vector3 from, Vector3 to, Vector3 side, Vector3 up, float time)
        {
            for (int s = 0; s < strands.Count; s++)
            {
                for (int i = 0; i < Points; i++)
                {
                    float t = i / (Points - 1f);
                    float sway = (Mathf.PerlinNoise((t * 5f) - (time * 3f), s * 3.1f) - 0.5f) * 0.55f;
                    float lick = Mathf.PerlinNoise((t * 7f) - (time * 4f), 10f + s) * 0.28f;
                    float ends = Mathf.Sin(t * Mathf.PI);
                    strands[s].SetPosition(i, Vector3.Lerp(from, to, t) + (((side * sway) + (Vector3.up * lick)) * ends));
                }

                strands[s].widthMultiplier = (s == 0 ? 0.2f : s == 1 ? 0.11f : 0.045f) * (0.7f + (0.6f * Mathf.PerlinNoise(time * 9f, s)));
            }

            glow.intensity = 1.4f + (1.4f * Mathf.PerlinNoise(time * 8f, 0.5f));
        }

        private void DrawEarth(Vector3 from, Vector3 to, Vector3 side, Vector3 up, float time)
        {
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                strands[0].SetPosition(i, Vector3.Lerp(from, to, t) + (jag[i] * 0.08f * Mathf.Sin(t * Mathf.PI)));
            }

            // Stone and dirt chunks tumble from the caster toward the foe, spread a little around the stream.
            float length = Vector3.Distance(from, to);
            float speed = 9f / Mathf.Max(length, 1f);
            for (int i = 0; i < chunks.Count; i++)
            {
                Transform chunk = chunks[i];
                if (chunk == null)
                {
                    continue;
                }

                float t = Mathf.Repeat((i / (float)chunks.Count) + (time * speed * 0.12f * (float)chunks.Count * 0.5f), 1f);
                float spread = 0.16f * Mathf.Sin(t * Mathf.PI);
                float angle = (i * 2.4f) + (time * 1.5f);
                Vector3 at = Vector3.Lerp(from, to, t) + (((side * Mathf.Cos(angle)) + (up * Mathf.Sin(angle))) * spread);
                chunk.position = at;
                chunk.Rotate(chunkSpin[i] * Time.deltaTime, Space.World);
                // Chunks shrink away as they strike the foe and grow back in as they leave the caster.
                float fade = Mathf.Clamp01(Mathf.Min(t, 1f - t) * 8f);
                chunk.localScale = Vector3.one * chunkSize[i] * fade;
            }
        }

        // ---------- Earth ----------

        private void BuildEarth()
        {
            string[] donors = { "Stone", "Flint", "Rock_3", "rock4_coast", "MudPile", "Rock_4" };
            List<GameObject> sources = new List<GameObject>();
            if (ZNetScene.instance != null)
            {
                for (int i = 0; i < donors.Length; i++)
                {
                    GameObject prefab = ZNetScene.instance.GetPrefab(donors[i]);
                    if (prefab != null && prefab.GetComponentInChildren<MeshFilter>(true) != null)
                    {
                        sources.Add(prefab);
                    }
                }
            }

            for (int i = 0; i < EarthChunks; i++)
            {
                Transform chunk = null;
                if (sources.Count > 0)
                {
                    chunk = CloneChunk(sources[i % sources.Count], i);
                }

                if (chunk == null)
                {
                    chunk = FallbackChunk(i);
                }

                chunk.SetParent(root.transform, true);
                chunks.Add(chunk);
                chunkSpin.Add(Random.onUnitSphere * Random.Range(180f, 420f));
                chunkSize.Add(Random.Range(0.12f, 0.26f));
                chunk.localScale = Vector3.zero;
            }

            dust = MakeParticles("vc-beam-dirt", DirtMaterial(), 90);
            impact = MakeParticles("vc-beam-dirt-impact", DirtMaterial(), 60);
        }

        // Copies only the mesh and material of a real Valheim rock or dirt prefab, scaled to one meter across.
        private Transform CloneChunk(GameObject prefab, int index)
        {
            GameObject hold = new GameObject("vc-beam-hold");
            hold.SetActive(false);
            GameObject copy = null;
            try
            {
                copy = Object.Instantiate(prefab, hold.transform);
                MeshFilter pick = null;
                MeshRenderer pickRenderer = null;
                float best = -1f;
                foreach (MeshFilter filter in copy.GetComponentsInChildren<MeshFilter>(true))
                {
                    MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
                    if (filter.sharedMesh == null || renderer == null)
                    {
                        continue;
                    }

                    Vector3 size = Vector3.Scale(filter.sharedMesh.bounds.size, filter.transform.lossyScale);
                    float volume = size.x * size.y * size.z;
                    if (volume > best)
                    {
                        best = volume;
                        pick = filter;
                        pickRenderer = renderer;
                    }
                }

                if (pick == null)
                {
                    Object.Destroy(copy);
                    return null;
                }

                GameObject chunk = new GameObject("vc-beam-rock");
                chunk.AddComponent<MeshFilter>().sharedMesh = pick.sharedMesh;
                MeshRenderer mine = chunk.AddComponent<MeshRenderer>();
                mine.sharedMaterials = pickRenderer.sharedMaterials;
                mine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mine.receiveShadows = false;

                // Normalize so every donor ends up about one meter across before the per-chunk size is applied.
                Vector3 extent = Vector3.Scale(pick.sharedMesh.bounds.size, pick.transform.lossyScale);
                float largest = Mathf.Max(extent.x, Mathf.Max(extent.y, extent.z));
                GameObject holder = new GameObject("vc-beam-chunk");
                chunk.transform.SetParent(holder.transform, false);
                Vector3 donorScale = pick.transform.lossyScale;
                float fit = largest > 0.001f ? 1f / largest : 1f;
                chunk.transform.localScale = donorScale * fit;
                chunk.transform.localPosition = -Vector3.Scale(pick.sharedMesh.bounds.center, donorScale) * fit;
                chunk.transform.localRotation = Random.rotation;
                Object.Destroy(copy);
                return holder.transform;
            }
            catch (System.Exception)
            {
                if (copy != null)
                {
                    Object.Destroy(copy);
                }

                return null;
            }
            finally
            {
                Object.Destroy(hold);
            }
        }

        // No rock prefab found: a small lumpy shard painted with a gritty rock or dirt texture.
        private Transform FallbackChunk(int index)
        {
            GameObject holder = new GameObject("vc-beam-chunk");
            GameObject bit = new GameObject("vc-beam-rock");
            bit.transform.SetParent(holder.transform, false);
            bit.AddComponent<MeshFilter>().sharedMesh = ShardMesh();
            MeshRenderer renderer = bit.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = index % 3 == 2 ? DirtFallback() : RockFallback();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            bit.transform.localRotation = Random.rotation;
            return holder.transform;
        }

        private void EmitEarth(Vector3 from, Vector3 to, Vector3 dir, Vector3 side, Vector3 up, float dt)
        {
            float length = Vector3.Distance(from, to);
            if (dust != null)
            {
                dustCarry += dt * 45f;
                while (dustCarry >= 1f)
                {
                    dustCarry -= 1f;
                    float t = Random.Range(0f, 0.25f);
                    ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
                    p.position = Vector3.Lerp(from, to, t) + (Random.insideUnitSphere * 0.12f);
                    p.velocity = (dir * Random.Range(7f, 11f)) + (Random.insideUnitSphere * 0.6f) + (Vector3.down * Random.Range(0f, 0.4f));
                    p.startLifetime = Mathf.Clamp((length * (1f - t)) / 9f, 0.15f, 1.6f) * Random.Range(0.8f, 1.05f);
                    p.startSize = Random.Range(0.06f, 0.2f);
                    p.startColor = Color.Lerp(new Color(0.42f, 0.32f, 0.2f, 0.75f), new Color(0.6f, 0.5f, 0.36f, 0.6f), Random.value);
                    p.rotation = Random.Range(0f, 360f);
                    p.angularVelocity = Random.Range(-240f, 240f);
                    dust.Emit(p, 1);
                }
            }

            if (impact != null && Time.time >= nextImpact)
            {
                nextImpact = Time.time + 0.11f;
                int burst = Random.Range(3, 6);
                for (int i = 0; i < burst; i++)
                {
                    ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
                    Vector3 spray = Random.insideUnitSphere;
                    spray.y = Mathf.Abs(spray.y) * 0.8f;
                    p.position = to + (Random.insideUnitSphere * 0.2f);
                    p.velocity = (spray * Random.Range(0.8f, 2.2f)) - (dir * Random.Range(0.2f, 1f));
                    p.startLifetime = Random.Range(0.35f, 0.7f);
                    p.startSize = Random.Range(0.1f, 0.32f);
                    p.startColor = Color.Lerp(new Color(0.45f, 0.34f, 0.22f, 0.7f), new Color(0.62f, 0.52f, 0.38f, 0.5f), Random.value);
                    p.rotation = Random.Range(0f, 360f);
                    p.angularVelocity = Random.Range(-180f, 180f);
                    impact.Emit(p, 1);
                }
            }
        }

        // ---------- Frost ----------

        private void BuildFrost()
        {
            Material cold = ParticleMaterial(
                new[] { "staff_iceshard_projectile", "vfx_Frost", "fx_Frost", "Frostner", "vfx_cold", "vfx_iceshard_hit" },
                new[] { "smoke", "mist", "fog", "frost", "cold", "snow" },
                null,
                true);
            if (cold != null && coldBorrowed == null)
            {
                coldBorrowed = TexturedCopy("vc-beam-cold-real", cold.mainTexture);
            }

            Material coldMat = coldBorrowed;
            mist = MakeParticles("vc-beam-cold-mist", coldMat != null ? coldMat : MistFallback(), 140);
            frostCloud = MakeParticles("vc-beam-cold-target", coldMat != null ? coldMat : MistFallback(), 80);
            flakes = MakeParticles("vc-beam-frost-flakes", FlakeFallback(), 90);
        }

        private void EmitFrost(Vector3 from, Vector3 to, Vector3 dir, Vector3 side, Vector3 up, float dt)
        {
            if (mist != null)
            {
                mistCarry += dt * 38f;
                while (mistCarry >= 1f)
                {
                    mistCarry -= 1f;
                    float t = Random.Range(0.05f, 1f);
                    Vector3 at = Vector3.Lerp(from, to, t) + (Random.insideUnitSphere * 0.12f);
                    ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
                    p.position = at;
                    // Cold vapor drifts outward and sinks gently off the beam.
                    p.velocity = (Random.insideUnitSphere * 0.25f) + (Vector3.down * Random.Range(0.25f, 0.55f)) + (dir * 0.3f);
                    p.startLifetime = Random.Range(0.9f, 1.6f);
                    p.startSize = Random.Range(0.35f, 0.7f);
                    p.startColor = new Color(0.82f, 0.93f, 1f, Random.Range(0.22f, 0.38f));
                    p.rotation = Random.Range(0f, 360f);
                    p.angularVelocity = Random.Range(-40f, 40f);
                    mist.Emit(p, 1);
                }
            }

            if (frostCloud != null)
            {
                // Swirling cold fog around the freezing foe.
                if (Random.value < dt * 22f)
                {
                    float angle = Random.Range(0f, Mathf.PI * 2f);
                    Vector3 ring = ((side * Mathf.Cos(angle)) + (Vector3.up * Mathf.Sin(angle) * 0.6f)) * Random.Range(0.3f, 0.6f);
                    Vector3 tangent = Vector3.Cross(Vector3.up, ring).normalized;
                    ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
                    p.position = to + ring;
                    p.velocity = (tangent * Random.Range(0.4f, 0.8f)) + (Vector3.down * Random.Range(0.15f, 0.35f));
                    p.startLifetime = Random.Range(1f, 1.7f);
                    p.startSize = Random.Range(0.45f, 0.85f);
                    p.startColor = new Color(0.85f, 0.95f, 1f, Random.Range(0.25f, 0.4f));
                    p.rotation = Random.Range(0f, 360f);
                    p.angularVelocity = Random.Range(-30f, 30f);
                    frostCloud.Emit(p, 1);
                }
            }

            if (flakes != null)
            {
                flakeCarry += dt * 26f;
                while (flakeCarry >= 1f)
                {
                    flakeCarry -= 1f;
                    bool atTarget = Random.value < 0.35f;
                    float t = Random.Range(0.05f, 1f);
                    ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
                    p.position = (atTarget ? to : Vector3.Lerp(from, to, t)) + (Random.insideUnitSphere * (atTarget ? 0.45f : 0.18f));
                    p.velocity = (Random.insideUnitSphere * 0.2f) + (Vector3.down * Random.Range(0.1f, 0.35f)) + (dir * Random.Range(0.2f, 0.8f));
                    p.startLifetime = Random.Range(0.5f, 1f);
                    p.startSize = Random.Range(0.025f, 0.06f);
                    p.startColor = new Color(0.92f, 0.98f, 1f, Random.Range(0.8f, 1f));
                    p.rotation = Random.Range(0f, 360f);
                    p.angularVelocity = Random.Range(-200f, 200f);
                    flakes.Emit(p, 1);
                }
            }
        }

        // ---------- Fire ----------

        private void BuildFire()
        {
            Material flames = ParticleMaterial(
                new[] { "piece_groundtorch", "fire_pit", "bonfire", "hearth", "piece_walltorch", "staff_fireball_projectile" },
                new[] { "flame", "fire" },
                new[] { "smoke", "ember", "spark", "glow" },
                false);
            Material soot = ParticleMaterial(
                new[] { "piece_groundtorch", "fire_pit", "bonfire", "hearth", "piece_walltorch", "smoke" },
                new[] { "smoke" },
                null,
                true);
            if (soot == null)
            {
                soot = SmokeMaterial();
            }

            if (soot != null && smokeBorrowed == null)
            {
                smokeBorrowed = TexturedCopy("vc-beam-smoke-real", soot.mainTexture);
            }

            Material sootMat = smokeBorrowed;
            flame = flames != null ? MakeParticles("vc-beam-flame", flames, 120) : null;
            smoke = MakeParticles("vc-beam-smoke", sootMat != null ? sootMat : SmokeFallback(), 90);
            targetSmoke = MakeParticles("vc-beam-smoke-target", sootMat != null ? sootMat : SmokeFallback(), 60);
            embers = MakeParticles("vc-beam-embers", EmberFallback(), 90);
            targetEmbers = MakeParticles("vc-beam-embers-target", EmberFallback(), 60);
        }

        private void EmitFire(Vector3 from, Vector3 to, Vector3 dir, Vector3 side, float dt)
        {
            if (flame != null)
            {
                flameCarry += dt * 40f;
                while (flameCarry >= 1f)
                {
                    flameCarry -= 1f;
                    float t = Random.Range(0f, 1f);
                    ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
                    p.position = Vector3.Lerp(from, to, t) + (Random.insideUnitSphere * 0.08f);
                    p.velocity = (dir * Random.Range(1.5f, 3f)) + (Vector3.up * Random.Range(0.4f, 1f)) + (side * Random.Range(-0.3f, 0.3f));
                    p.startLifetime = Random.Range(0.25f, 0.45f);
                    p.startSize = Random.Range(0.18f, 0.36f);
                    p.startColor = Color.Lerp(new Color(1f, 0.85f, 0.4f, 0.9f), new Color(1f, 0.45f, 0.08f, 0.85f), Random.value);
                    p.rotation = Random.Range(0f, 360f);
                    flame.Emit(p, 1);
                }
            }

            if (smoke != null)
            {
                smokeCarry += dt * 16f;
                while (smokeCarry >= 1f)
                {
                    smokeCarry -= 1f;
                    float t = Random.Range(0.1f, 1f);
                    ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
                    p.position = Vector3.Lerp(from, to, t) + (Vector3.up * 0.1f) + (Random.insideUnitSphere * 0.08f);
                    p.velocity = (Vector3.up * Random.Range(0.5f, 0.9f)) + (Random.insideUnitSphere * 0.15f) + (dir * 0.3f);
                    p.startLifetime = Random.Range(1.2f, 2f);
                    p.startSize = Random.Range(0.3f, 0.55f);
                    p.startColor = new Color(0.16f, 0.15f, 0.14f, Random.Range(0.28f, 0.42f));
                    p.rotation = Random.Range(0f, 360f);
                    p.angularVelocity = Random.Range(-30f, 30f);
                    smoke.Emit(p, 1);
                }
            }

            if (targetSmoke != null && Random.value < dt * 12f)
            {
                ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
                p.position = to + (Vector3.up * 0.2f) + (Random.insideUnitSphere * 0.25f);
                p.velocity = (Vector3.up * Random.Range(0.6f, 1.1f)) + (Random.insideUnitSphere * 0.2f);
                p.startLifetime = Random.Range(1.4f, 2.2f);
                p.startSize = Random.Range(0.4f, 0.7f);
                p.startColor = new Color(0.14f, 0.13f, 0.12f, Random.Range(0.3f, 0.45f));
                p.rotation = Random.Range(0f, 360f);
                p.angularVelocity = Random.Range(-30f, 30f);
                targetSmoke.Emit(p, 1);
            }

            if (embers != null)
            {
                emberCarry += dt * 22f;
                while (emberCarry >= 1f)
                {
                    emberCarry -= 1f;
                    bool atTarget = Random.value < 0.4f;
                    float t = Random.Range(0.05f, 1f);
                    ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
                    p.position = (atTarget ? to : Vector3.Lerp(from, to, t)) + (Random.insideUnitSphere * 0.12f);
                    p.velocity = (Vector3.up * Random.Range(0.6f, 1.4f)) + (Random.insideUnitSphere * 0.45f) + (dir * Random.Range(0f, 0.6f));
                    p.startLifetime = Random.Range(0.6f, 1.2f);
                    p.startSize = Random.Range(0.025f, 0.055f);
                    p.startColor = Color.Lerp(new Color(1f, 0.8f, 0.3f, 1f), new Color(1f, 0.5f, 0.1f, 1f), Random.value);
                    embers.Emit(p, 1);
                }
            }

            if (targetEmbers != null && Random.value < dt * 10f)
            {
                ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
                p.position = to + (Random.insideUnitSphere * 0.3f);
                p.velocity = (Vector3.up * Random.Range(0.8f, 1.6f)) + (Random.insideUnitSphere * 0.5f);
                p.startLifetime = Random.Range(0.7f, 1.3f);
                p.startSize = Random.Range(0.025f, 0.06f);
                p.startColor = new Color(1f, 0.7f, 0.2f, 1f);
                targetEmbers.Emit(p, 1);
            }
        }

        // ---------- Shared helpers ----------

        private ParticleSystem MakeParticles(string name, Material mat, int max)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            ParticleSystem system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startSpeed = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.gravityModifier = 0f;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;

            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.7f, 0.55f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            AnimationCurve curve = new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.4f, 1f), new Keyframe(1f, 1.25f));
            size.size = new ParticleSystem.MinMaxCurve(1f, curve);

            ParticleSystem.RotationOverLifetimeModule spin = system.rotationOverLifetime;
            spin.enabled = true;

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                if (mat != null)
                {
                    renderer.sharedMaterial = mat;
                }

                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            system.Play();
            return system;
        }

        // Borrows the material of a particle system inside one of the named Valheim prefabs.
        private static Material ParticleMaterial(string[] prefabs, string[] wanted, string[] avoid, bool allowAny)
        {
            if (ZNetScene.instance == null)
            {
                return null;
            }

            Material any = null;
            for (int i = 0; i < prefabs.Length; i++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(prefabs[i]);
                if (prefab == null)
                {
                    continue;
                }

                foreach (ParticleSystem system in prefab.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ParticleSystemRenderer renderer = system != null ? system.GetComponent<ParticleSystemRenderer>() : null;
                    Material mat = renderer != null ? renderer.sharedMaterial : null;
                    if (mat == null || mat.mainTexture == null)
                    {
                        continue;
                    }

                    string name = (system.gameObject.name + " " + mat.name).ToLowerInvariant();
                    bool skip = false;
                    if (avoid != null)
                    {
                        for (int a = 0; a < avoid.Length; a++)
                        {
                            skip |= name.Contains(avoid[a]);
                        }
                    }

                    if (skip)
                    {
                        continue;
                    }

                    for (int w = 0; w < wanted.Length; w++)
                    {
                        if (name.Contains(wanted[w]))
                        {
                            return mat;
                        }
                    }

                    if (any == null)
                    {
                        any = mat;
                    }
                }
            }

            return allowAny ? any : null;
        }

        private static Material SmokeMaterial()
        {
            if (ZNetScene.instance == null)
            {
                return null;
            }

            string[] donors = { "fire_pit", "bonfire", "hearth" };
            for (int i = 0; i < donors.Length; i++)
            {
                GameObject piece = ZNetScene.instance.GetPrefab(donors[i]);
                SmokeSpawner spawner = piece != null ? piece.GetComponentInChildren<SmokeSpawner>(true) : null;
                if (spawner == null || spawner.m_smokePrefab == null)
                {
                    continue;
                }

                foreach (Renderer renderer in spawner.m_smokePrefab.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterial.mainTexture != null)
                    {
                        return renderer.sharedMaterial;
                    }
                }
            }

            return null;
        }

        // Dirt and gravel: the real texture of a Valheim dust or dirt particle, drawn alpha-blended so it stays earthy.
        private static Material DirtMaterial()
        {
            if (dirtBorrowed != null)
            {
                return dirtBorrowed;
            }

            Material donor = ParticleMaterial(
                new[] { "vfx_sledge_hit", "vfx_pickaxe_hit", "sfx_golem_attack", "MudPile", "Rock_3", "rock4_coast", "vfx_HitSparks" },
                new[] { "dust", "dirt", "debris", "rock", "stone", "gravel" },
                new[] { "spark", "fire", "flame" },
                false);
            if (donor == null && ZNetScene.instance != null)
            {
                string[] rocks = { "Stone", "MudPile", "Flint" };
                for (int i = 0; i < rocks.Length && donor == null; i++)
                {
                    GameObject prefab = ZNetScene.instance.GetPrefab(rocks[i]);
                    Renderer renderer = prefab != null ? prefab.GetComponentInChildren<MeshRenderer>(true) : null;
                    if (renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterial.mainTexture != null)
                    {
                        donor = renderer.sharedMaterial;
                    }
                }
            }

            if (donor != null)
            {
                dirtBorrowed = TexturedCopy("vc-beam-dirt-real", donor.mainTexture);
            }

            return dirtBorrowed != null ? dirtBorrowed : DirtFallback();
        }

        // Puts a borrowed game texture on an alpha-blended particle material so tints come out as chosen.
        private static Material TexturedCopy(string name, Texture texture)
        {
            if (texture == null)
            {
                return null;
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Particles/Standard Unlit");
            }

            if (shader == null)
            {
                return null;
            }

            Material copy = new Material(shader);
            copy.name = name;
            copy.color = Color.white;
            copy.mainTexture = texture;
            return copy;
        }

        private static Material FallbackMaterial(string name, Texture2D texture, ref Material slot)
        {
            if (slot != null)
            {
                return slot;
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Particles/Standard Unlit");
            }

            if (shader == null)
            {
                return null;
            }

            slot = new Material(shader);
            slot.name = name;
            slot.color = Color.white;
            if (texture != null)
            {
                slot.mainTexture = texture;
            }

            return slot;
        }

        private static Material RockFallback()
        {
            if (rockTexture == null)
            {
                rockTexture = NoiseTexture("vc-beam-rock-tex", new Color(0.36f, 0.34f, 0.31f), new Color(0.6f, 0.57f, 0.52f), false);
            }

            return FallbackMaterial("vc-beam-rock", rockTexture, ref rockFallback);
        }

        private static Material DirtFallback()
        {
            if (dirtTexture == null)
            {
                dirtTexture = NoiseTexture("vc-beam-dirt-tex", new Color(0.26f, 0.18f, 0.1f), new Color(0.5f, 0.38f, 0.24f), true);
            }

            return FallbackMaterial("vc-beam-dirt", dirtTexture, ref dirtFallback);
        }

        private static Material MistFallback()
        {
            if (cloudTexture == null)
            {
                cloudTexture = CloudTexture("vc-beam-cloud-tex");
            }

            return FallbackMaterial("vc-beam-mist", cloudTexture, ref mistFallback);
        }

        private static Material SmokeFallback()
        {
            if (cloudTexture == null)
            {
                cloudTexture = CloudTexture("vc-beam-cloud-tex");
            }

            return FallbackMaterial("vc-beam-smoke", cloudTexture, ref smokeFallback);
        }

        private static Material FlakeFallback()
        {
            if (flakeTexture == null)
            {
                flakeTexture = FlakeTexture();
            }

            return FallbackMaterial("vc-beam-flake", flakeTexture, ref flakeFallback);
        }

        private static Material EmberFallback()
        {
            if (emberTexture == null)
            {
                emberTexture = EmberTexture();
            }

            return FallbackMaterial("vc-beam-ember", emberTexture, ref emberFallback);
        }

        // A gritty blob with a ragged edge, used when no real rock or dirt texture can be borrowed.
        private static Texture2D NoiseTexture(string name, Color dark, Color light, bool soft)
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = name;
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = ((x + 0.5f) / size) - 0.5f;
                    float dy = ((y + 0.5f) / size) - 0.5f;
                    float r = Mathf.Sqrt((dx * dx) + (dy * dy)) * 2f;
                    float edge = 0.72f + (0.22f * (Mathf.PerlinNoise(x * 0.12f, y * 0.12f) - 0.5f) * 2f);
                    float alpha = Mathf.Clamp01((edge - r) * (soft ? 4f : 12f));
                    float grain = Mathf.PerlinNoise(x * 0.35f, y * 0.35f);
                    float speck = Mathf.PerlinNoise((x * 1.3f) + 7f, (y * 1.3f) + 3f);
                    Color c = Color.Lerp(dark, light, Mathf.Clamp01((grain * 0.7f) + (speck * 0.3f)));
                    c.a = alpha;
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return tex;
        }

        private static Texture2D CloudTexture(string name)
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = name;
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = ((x + 0.5f) / size) - 0.5f;
                    float dy = ((y + 0.5f) / size) - 0.5f;
                    float r = Mathf.Clamp01(Mathf.Sqrt((dx * dx) + (dy * dy)) * 2f);
                    float puff = 0.75f + (0.5f * Mathf.PerlinNoise(x * 0.09f, y * 0.09f));
                    float alpha = Mathf.Pow(1f - r, 1.8f) * puff;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha)));
                }
            }

            tex.Apply();
            return tex;
        }

        private static Texture2D FlakeTexture()
        {
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "vc-beam-flake-tex";
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(((x + 0.5f) / size) - 0.5f) * 2f;
                    float dy = Mathf.Abs(((y + 0.5f) / size) - 0.5f) * 2f;
                    // A small diamond crystal.
                    float d = dx + dy;
                    float alpha = Mathf.Clamp01((0.85f - d) * 5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply();
            return tex;
        }

        private static Texture2D EmberTexture()
        {
            const int size = 16;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "vc-beam-ember-tex";
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = ((x + 0.5f) / size) - 0.5f;
                    float dy = ((y + 0.5f) / size) - 0.5f;
                    float r = Mathf.Clamp01(Mathf.Sqrt((dx * dx) + (dy * dy)) * 2f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(1f - r, 2.5f)));
                }
            }

            tex.Apply();
            return tex;
        }

        // An irregular low-poly rock about one meter across.
        private static Mesh ShardMesh()
        {
            if (shardMesh != null)
            {
                return shardMesh;
            }

            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Mesh source = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(temp);
            Mesh mesh = Object.Instantiate(source);
            mesh.name = "vc-beam-shard";
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = vertices[i];
                float n = Mathf.PerlinNoise((v.x * 2.3f) + 5f, (v.y * 2.3f) + (v.z * 1.7f) + 5f);
                vertices[i] = Vector3.Scale(v * (0.75f + (0.5f * n)), new Vector3(1f, 0.8f, 0.9f));
            }

            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            shardMesh = mesh;
            return shardMesh;
        }

        private LineRenderer Line(string name, float width, Color start, Color end)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            if (material == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    material = new Material(shader);
                }
            }

            if (material != null)
            {
                line.sharedMaterial = material;
            }

            line.widthMultiplier = width;
            line.startColor = start;
            line.endColor = end;
            return line;
        }

        private void Strand(float width, Color start, Color end)
        {
            LineRenderer line = Line("vc-beam-strand", width, start, end);
            line.useWorldSpace = true;
            line.positionCount = Points;
            strands.Add(line);
        }
    }
}
