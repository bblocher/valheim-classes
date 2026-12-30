using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// A vertex-colored mesh rebuilt every frame from world-space shapes, for Paladin light and slash effects.
    /// The object it draws on stays at the world origin.
    /// </summary>
    internal sealed class HolyMesh
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<int> triangles = new List<int>();
        private readonly Mesh mesh;
        private readonly Material material;
        internal Vector3 Eye;
        internal Vector3 Right = Vector3.right;
        internal Vector3 Up = Vector3.up;

        internal HolyMesh(GameObject host)
        {
            host.transform.position = Vector3.zero;
            host.transform.rotation = Quaternion.identity;
            mesh = new Mesh();
            mesh.name = host.name;
            mesh.MarkDynamic();
            HolyPaladinEffects.Surface(host, mesh, out material);
        }

        internal void Clear()
        {
            vertices.Clear();
            colors.Clear();
            triangles.Clear();
            Camera camera = Camera.main;
            if (camera != null)
            {
                Eye = camera.transform.position;
                Right = camera.transform.right;
                Up = camera.transform.up;
            }
        }

        internal void Apply()
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        internal void Dispose()
        {
            Object.Destroy(mesh);
            if (material != null)
            {
                Object.Destroy(material);
            }
        }

        internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
        {
            int i = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            colors.Add(ca); colors.Add(cb); colors.Add(cc); colors.Add(cd);
            triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
        }

        internal void Tri(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
        {
            int i = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            colors.Add(ca); colors.Add(cb); colors.Add(cc);
            triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
        }

        internal static Color A(Color c, float alpha)
        {
            c.a = Mathf.Clamp01(alpha);
            return c;
        }

        private Vector3 Across(Vector3 from, Vector3 to)
        {
            Vector3 side = Vector3.Cross(to - from, Eye - ((from + to) * 0.5f));
            return side.sqrMagnitude > 1e-6f ? side.normalized : Right;
        }

        /// <summary>A camera-facing band with a solid middle and soft edges. solid is the share of the half width kept opaque.</summary>
        internal void Beam(Vector3 from, Vector3 to, float w0, float w1, float solid, Color c0, Color c1)
        {
            Vector3 s = Across(from, to);
            Color e0 = A(c0, 0f), e1 = A(c1, 0f);
            Quad(from - (s * w0), to - (s * w1), to - (s * w1 * solid), from - (s * w0 * solid), e0, e1, c1, c0);
            if (solid > 0f)
            {
                Quad(from - (s * w0 * solid), to - (s * w1 * solid), to + (s * w1 * solid), from + (s * w0 * solid), c0, c1, c1, c0);
            }

            Quad(from + (s * w0 * solid), to + (s * w1 * solid), to + (s * w1), from + (s * w0), c0, c1, e1, e0);
        }

        /// <summary>A round glow in the plane of x and y, solid out to the given share of its radius.</summary>
        internal void Disc(Vector3 at, Vector3 x, Vector3 y, float radius, float solid, Color c)
        {
            const int n = 28;
            Color edge = A(c, 0f);
            Vector3 last = x;
            for (int i = 1; i <= n; i++)
            {
                float t = i * Mathf.PI * 2f / n;
                Vector3 d = (x * Mathf.Cos(t)) + (y * Mathf.Sin(t));
                if (solid > 0f)
                {
                    Tri(at, at + (last * radius * solid), at + (d * radius * solid), c, c, c);
                }

                Quad(at + (last * radius * solid), at + (d * radius * solid), at + (d * radius), at + (last * radius), c, c, edge, edge);
                last = d;
            }
        }

        /// <summary>A soft-edged ring in the plane of x and y.</summary>
        internal void Ring(Vector3 at, Vector3 x, Vector3 y, float radius, float width, Color c)
        {
            const int n = 40;
            Color edge = A(c, 0f);
            float inner = Mathf.Max(0f, radius - width);
            Vector3 last = x;
            for (int i = 1; i <= n; i++)
            {
                float t = i * Mathf.PI * 2f / n;
                Vector3 d = (x * Mathf.Cos(t)) + (y * Mathf.Sin(t));
                Quad(at + (last * inner), at + (d * inner), at + (d * radius), at + (last * radius), edge, edge, c, c);
                Quad(at + (last * radius), at + (d * radius), at + (d * (radius + (width * 0.4f))), at + (last * (radius + (width * 0.4f))), c, c, edge, edge);
                last = d;
            }
        }

        /// <summary>A tapered streak of light.</summary>
        internal void Shard(Vector3 from, Vector3 to, float width, Color c)
        {
            Vector3 s = Across(from, to) * width;
            Vector3 mid = Vector3.Lerp(from, to, 0.35f);
            Color edge = A(c, c.a * 0.25f);
            Tri(from, mid + s, mid, edge, edge, c);
            Tri(from, mid, mid - s, edge, c, edge);
            Tri(mid, mid + s, to, c, edge, edge);
            Tri(mid, to, mid - s, c, edge, edge);
        }
    }

    /// <summary>
    /// The impact of Paladin light on a target: a white flash, a sunburst of rays, expanding shockwave rings,
    /// large flying shards of light, and a point light. For Divine Light it also draws the beam from the paladin's hand.
    /// </summary>
    internal sealed class HolyBlast : MonoBehaviour
    {
        private const float Travel = 0.07f;
        private const float Hold = 0.4f;
        private const float BeamFade = 0.25f;
        private const float BlastLife = 0.85f;
        private const int Shards = 26;

        private static AudioClip lightSound;
        private static AudioClip smiteSound;

        private readonly Vector3[] dirs = new Vector3[Shards];
        private readonly float[] speeds = new float[Shards];
        private readonly float[] lengths = new float[Shards];
        private HolyMesh mesh;
        private Light glow;
        private bool beam;
        private bool landed;
        private bool local;
        private Player caster;
        private Transform hand;
        private Character target;
        private Vector3 from;
        private Vector3 at;
        private Vector3 ground;
        private float size = 1f;
        private float age;
        private Color tint;

        /// <summary>Fires the Divine Light beam from the caster's hand and bursts on the target.</summary>
        internal static void DivineLight(Player caster, Vector3 from, Character target, Vector3 ground, float size, bool local)
        {
            HolyBlast fx = Make("vc-divine-light-beam", ground, target, size, local);
            fx.beam = true;
            fx.tint = new Color(0.86f, 0.93f, 1f);
            fx.caster = caster;
            fx.from = from;
            if (caster != null)
            {
                VisEquipment vis = caster.GetComponent<VisEquipment>();
                fx.hand = vis != null ? (vis.m_leftHand != null ? vis.m_leftHand : vis.m_rightHand) : null;
            }

            fx.Ready();
        }

        /// <summary>The heavy golden impact where Divine Smite connects.</summary>
        internal static void Smite(Vector3 ground, bool local)
        {
            HolyBlast fx = Make("vc-smite-impact", ground, null, 1.15f, local);
            fx.tint = new Color(1f, 0.74f, 0.25f);
            fx.Ready();
        }

        private static HolyBlast Make(string name, Vector3 ground, Character target, float size, bool local)
        {
            GameObject root = new GameObject(name);
            HolyBlast fx = root.AddComponent<HolyBlast>();
            fx.mesh = new HolyMesh(root);
            fx.target = target;
            fx.ground = ground;
            fx.at = target != null ? target.GetCenterPoint() : ground + (Vector3.up * 1.1f);
            fx.size = size;
            fx.local = local;
            return fx;
        }

        private void Ready()
        {
            for (int i = 0; i < Shards; i++)
            {
                Vector3 d = Random.onUnitSphere;
                d.y = beam ? d.y * 0.8f : Mathf.Abs(d.y) * 0.9f;
                dirs[i] = d.normalized;
                speeds[i] = Random.Range(2.2f, 4.6f);
                lengths[i] = Random.Range(0.6f, 1.3f);
            }

            GameObject lamp = new GameObject("vc-holy-flash");
            lamp.transform.SetParent(transform, false);
            lamp.transform.position = at;
            glow = lamp.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = Color.Lerp(tint, Color.white, 0.3f);
            glow.range = 14f * size;
            glow.intensity = 0f;
            glow.shadows = LightShadows.None;
            LateUpdate();
        }

        private void Land()
        {
            landed = true;
            if (beam)
            {
                Sound(LightSound(), at, 0.9f);
                WildSounds.GameFor(at, 1.1f, 0.8f, local, "sfx_perfectblock", "sfx_metal_shield_blocked");
            }
            else
            {
                Sound(SmiteSound(), at, 1f);
                WildSounds.GameFor(at, 0.9f, 1f, local, "sfx_sledge_hit", "sfx_troll_attack_hit", "sfx_stonegolem_attack_hit");
                WildSounds.GameFor(at, 0.85f, 0.9f, local, "sfx_sword_hit", "sfx_metal_shield_blocked");
            }
        }

        private void Sound(AudioClip clip, Vector3 point, float volume)
        {
            if (State.ClassAudio.ScaleFor(local) <= 0.0001f)
            {
                return;
            }

            GameObject host = new GameObject("vc-holy-sound");
            host.transform.position = point;
            AudioSource source = WildSounds.Play(host, clip, volume, false, local);
            source.dopplerLevel = 0f;
            Destroy(host, clip.length + 0.2f);
        }

        private static float Out(float t)
        {
            t = 1f - Mathf.Clamp01(t);
            return 1f - (t * t * t);
        }

        private void LateUpdate()
        {
            if (mesh == null)
            {
                return;
            }

            age += Time.deltaTime;
            float t = beam ? age - Travel : age;
            if (t >= BlastLife)
            {
                Destroy(gameObject);
                return;
            }

            if (target != null && !target.IsDead())
            {
                at = target.GetCenterPoint();
                ground = target.transform.position;
            }

            if (hand != null && caster != null)
            {
                from = hand.position;
            }

            if (t >= 0f && !landed)
            {
                Land();
            }

            mesh.Clear();
            if (beam)
            {
                DrawBeam();
            }

            if (t >= 0f)
            {
                DrawBlast(t);
                glow.transform.position = at;
                glow.intensity = 12f * Mathf.Exp(-t * 5f);
            }

            mesh.Apply();
        }

        private void DrawBeam()
        {
            float strength = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Hold, Hold + BeamFade, age));
            if (strength <= 0f)
            {
                return;
            }

            Vector3 end = Vector3.Lerp(from, at, Mathf.Clamp01(age / Travel));
            float pulse = 1f + (0.08f * Mathf.Sin(age * 40f));
            float w = pulse * (0.45f + (0.55f * strength)) * (1f + (0.5f * Mathf.Exp(-age * 12f)));
            Color gold = new Color(1f, 0.9f, 0.62f);
            mesh.Beam(from, end, 0.55f * w, 0.85f * w, 0f, HolyMesh.A(gold, 0.45f * strength), HolyMesh.A(gold, 0.5f * strength));
            mesh.Beam(from, end, 0.26f * w, 0.42f * w, 0.4f, HolyMesh.A(tint, 0.8f * strength), HolyMesh.A(tint, 0.85f * strength));
            mesh.Beam(from, end, 0.12f * w, 0.2f * w, 0.7f, HolyMesh.A(Color.white, strength), HolyMesh.A(Color.white, strength));
            mesh.Disc(from, mesh.Right, mesh.Up, 0.7f * w, 0.15f, HolyMesh.A(gold, 0.7f * strength));
            mesh.Disc(from, mesh.Right, mesh.Up, 0.3f * w, 0.4f, HolyMesh.A(Color.white, strength));
        }

        private void DrawBlast(float t)
        {
            float life = t / BlastLife;
            float fade = 1f - Mathf.SmoothStep(0f, 1f, life);
            float flash = 1f - Mathf.Clamp01(t / 0.35f);
            Vector3 toEye = mesh.Eye - at;
            // Pulled toward the viewer so the target's body does not hide the flash.
            Vector3 front = at + (toEye.normalized * Mathf.Min(0.9f * size, toEye.magnitude * 0.5f));
            Vector3 x = mesh.Right, y = mesh.Up;
            Color halo = beam ? new Color(1f, 0.92f, 0.7f) : tint;

            Vector3 floor = ground + (Vector3.up * 0.12f);
            mesh.Disc(floor, Vector3.right, Vector3.forward, (1.5f + (2f * Out(life))) * size, 0.2f, HolyMesh.A(halo, 0.6f * fade));
            mesh.Ring(floor, Vector3.right, Vector3.forward, (0.6f + (4.2f * Out(life * 1.3f))) * size, 0.9f * size, HolyMesh.A(halo, 0.9f * fade));

            if (!beam)
            {
                // A solid pillar slamming down from the sky.
                float drop = Mathf.Clamp01(t / 0.06f);
                Vector3 top = ground + (Vector3.up * 18f);
                Vector3 bottom = Vector3.Lerp(top, ground, drop);
                float w = (0.5f + (0.5f * fade)) * (1f + (0.6f * flash));
                mesh.Beam(top, bottom, 1.5f * w, 1.7f * w, 0f, HolyMesh.A(tint, 0.1f * fade), HolyMesh.A(tint, 0.6f * fade));
                mesh.Beam(top, bottom, 0.6f * w, 0.75f * w, 0.5f, HolyMesh.A(new Color(1f, 0.9f, 0.55f), 0.3f * fade), HolyMesh.A(new Color(1f, 0.9f, 0.55f), 0.9f * fade));
                mesh.Beam(top, bottom, 0.28f * w, 0.36f * w, 0.7f, HolyMesh.A(Color.white, 0.4f * fade), HolyMesh.A(Color.white, fade));
            }

            mesh.Disc(front, x, y, (2.2f + (1.6f * Out(t / 0.3f))) * size, 0.1f, HolyMesh.A(halo, 0.75f * fade));

            // Sunburst rays.
            int rays = beam ? 14 : 10;
            float reach = (1.2f + (2.4f * Out(t / 0.25f))) * size;
            for (int i = 0; i < rays; i++)
            {
                float a = (i * Mathf.PI * 2f / rays) + (t * 0.6f);
                Vector3 d = (x * Mathf.Cos(a)) + (y * Mathf.Sin(a));
                float len = reach * (i % 2 == 0 ? 1f : 0.62f);
                mesh.Shard(front, front + (d * len), 0.2f * size, HolyMesh.A(Color.Lerp(tint, Color.white, 0.6f), fade));
            }

            mesh.Ring(front, x, y, (0.5f + (3.4f * Out(t / 0.55f))) * size, 0.7f * size, HolyMesh.A(Color.Lerp(tint, Color.white, 0.5f), 0.95f * (1f - Mathf.Clamp01(t / 0.6f))));
            if (t > 0.1f)
            {
                float u = (t - 0.1f) / 0.6f;
                mesh.Ring(front, x, y, (0.4f + (2.6f * Out(u))) * size, 0.45f * size, HolyMesh.A(halo, 0.8f * (1f - Mathf.Clamp01(u))));
            }

            float fly = Out(life);
            for (int i = 0; i < Shards; i++)
            {
                Vector3 head = at + (dirs[i] * (0.4f + (speeds[i] * fly)) * size);
                if (!beam)
                {
                    head.y -= 1.5f * life * life;
                }

                Vector3 tail = head - (dirs[i] * lengths[i] * size * (0.4f + (0.6f * fade)));
                mesh.Shard(tail, head, 0.11f * size, HolyMesh.A(Color.Lerp(tint, Color.white, 0.5f), fade));
            }

            mesh.Disc(front, x, y, (1.3f + (0.8f * flash)) * size, 0.45f, HolyMesh.A(Color.white, Mathf.Max(flash, fade * 0.5f)));
        }

        private static AudioClip LightSound()
        {
            if (lightSound == null)
            {
                lightSound = Impact("vc_divine_light_blast", 1.5f, 110f, new[] { 587.33f, 880f, 1174.66f, 1479.98f, 1760f }, 3.2f);
            }

            return lightSound;
        }

        private static AudioClip SmiteSound()
        {
            if (smiteSound == null)
            {
                smiteSound = Impact("vc_divine_smite_impact", 1.8f, 70f, new[] { 196f, 293.66f, 392f, 493.88f, 587.33f }, 2.4f);
            }

            return smiteSound;
        }

        // A falling low thump and a burst of filtered noise under a ringing major chord.
        private static AudioClip Impact(string name, float seconds, float low, float[] notes, float decay)
        {
            System.Random random = new System.Random(notes.Length + (int)low);
            float noise = 0f;
            float phase = 0f;
            const float step = 1f / 22050f;
            return ArcaneSounds.Make(name, seconds, t =>
            {
                float white = (float)((random.NextDouble() * 2.0) - 1.0);
                noise += (white - noise) * Mathf.Lerp(0.08f, 0.5f, Mathf.Exp(-t * 10f));
                phase += 2f * Mathf.PI * low * (0.5f + (1.5f * Mathf.Exp(-t * 14f))) * step;
                float sample = (Mathf.Sin(phase) * 0.75f * Mathf.Exp(-t * 6f)) + (noise * 0.7f * Mathf.Exp(-t * 11f));
                float ring = Mathf.Exp(-t * decay) * Mathf.Clamp01(t / 0.01f);
                for (int i = 0; i < notes.Length; i++)
                {
                    float p = 2f * Mathf.PI * notes[i] * t;
                    sample += ring * (Mathf.Sin(p) + (0.3f * Mathf.Sin(p * 2.01f))) * 0.09f;
                }

                float edge = Mathf.Clamp01(t / 0.004f) * Mathf.Clamp01((seconds - t) / 0.3f);
                return (float)System.Math.Tanh(sample * 1.4f) * 0.85f * edge;
            });
        }

        private void OnDestroy()
        {
            if (mesh != null)
            {
                mesh.Dispose();
                mesh = null;
            }
        }
    }
}
