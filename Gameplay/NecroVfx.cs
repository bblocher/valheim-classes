using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    // Shared materials, meshes, and cast gestures for the Necromancer's visuals.
    internal static class NecroVfx
    {
        internal static Material Skin(Texture texture, int queue)
        {
            Shader shader = Shader.Find("Sprites/Default");
            Material material = new Material(shader != null ? shader : Shader.Find("Unlit/Color"));
            if (texture != null)
            {
                material.mainTexture = texture;
            }

            material.renderQueue = queue;
            return material;
        }

        internal static Material Dot(Color color, int queue)
        {
            Material material = Skin(SoftSprite.DotTexture(), queue);
            material.color = color;
            return material;
        }

        // Seamless streaks along u, so scrolling the coordinates reads as running liquid.
        internal static Texture2D FlowTexture()
        {
            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Repeat;
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size * Mathf.PI * 2f;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size * Mathf.PI * 2f;
                    float wave = Mathf.Sin((u * 2f) + (Mathf.Sin(v * 2f) * 2f)) + Mathf.Sin((u * 3f) - (v * 3f)) + (0.6f * Mathf.Sin((u * 5f) + (v * 4f)));
                    float level = Mathf.Clamp01(0.5f + (wave * 0.22f));
                    float shade = Mathf.Lerp(0.55f, 1f, level);
                    texture.SetPixel(x, y, new Color(shade, shade, shade, Mathf.Lerp(0.7f, 1f, level)));
                }
            }

            texture.Apply();
            return texture;
        }

        internal static LineRenderer Line(Transform parent, Material material)
        {
            GameObject go = new GameObject("vc-necro-line");
            go.transform.SetParent(parent, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = material;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        // Turns to the crosshair and plays a vanilla cast clip. The clip is synced to other players.
        // With no attack in progress the clip's hit events do nothing, and the spell never waits for it.
        internal static void Gesture(Player player, string trigger)
        {
            if (player == null || player.IsDead() || player.IsSitting() || player.IsAttached() || player.IsRiding()
                || player.IsSwimming() || player.InDodge() || player.InAttack() || player.IsStaggering())
            {
                return;
            }

            ZSyncAnimation anim = player.GetZAnim();
            if (anim == null)
            {
                return;
            }

            player.transform.rotation = player.GetLookYaw();
            anim.SetTrigger(trigger);
        }

        internal static Vector3 HandPoint(Player player)
        {
            Animator animator = GameRefs.AnimatorOf(player);
            if (animator != null && animator.isHuman)
            {
                Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                if (hand != null)
                {
                    return hand.position;
                }
            }

            return player.transform.position + (Vector3.up * 1.3f) + (player.transform.forward * 0.4f);
        }
    }

    // A rebuilt-every-frame mesh of joined rows: tubes and twisted ribbons.
    internal sealed class NecroRibbonMesh
    {
        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();
        private readonly Mesh mesh;
        private readonly Transform body;
        private Vector3 origin;

        internal NecroRibbonMesh(Transform parent, string name, Material material)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            body = go.transform;
            mesh = new Mesh();
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void Begin(Vector3 at)
        {
            origin = at;
            points.Clear();
            colors.Clear();
            uvs.Clear();
            triangles.Clear();
        }

        internal void Add(Vector3 world, Color color, Vector2 uv)
        {
            points.Add(world - origin);
            colors.Add(color);
            uvs.Add(uv);
        }

        // Joins the newest row of this many points to the row before it.
        internal void Join(int row)
        {
            int start = points.Count - (row * 2);
            for (int i = 0; i < row - 1; i++)
            {
                int a = start + i;
                int b = a + row;
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(a + 1);
                triangles.Add(a + 1);
                triangles.Add(b);
                triangles.Add(b + 1);
            }
        }

        internal void End()
        {
            body.position = origin;
            body.rotation = Quaternion.identity;
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        internal void Release()
        {
            Object.Destroy(mesh);
        }
    }

    // Loose drops that fly, fall, shrink, and expire.
    internal sealed class NecroDrops
    {
        private sealed class Drop
        {
            public Transform Body;
            public Vector3 Speed;
            public float Age;
            public float Life;
            public float Size;
            public float Fall;
        }

        private readonly List<Drop> drops = new List<Drop>();

        internal int Count
        {
            get { return drops.Count; }
        }

        internal void Add(Transform parent, Material material, Vector3 at, Vector3 speed, float size, float fall, float life)
        {
            Drop drop = new Drop();
            drop.Body = SoftSprite.Shared(parent, material, size);
            drop.Body.position = at;
            drop.Speed = speed;
            drop.Size = size;
            drop.Fall = fall;
            drop.Life = life;
            SoftSprite.Face(drop.Body);
            drops.Add(drop);
        }

        internal void Tick(float dt)
        {
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                Drop drop = drops[i];
                drop.Age += dt;
                if (drop.Age >= drop.Life)
                {
                    Object.Destroy(drop.Body.gameObject);
                    drops.RemoveAt(i);
                    continue;
                }

                drop.Speed += Vector3.down * (drop.Fall * dt);
                drop.Body.position += drop.Speed * dt;
                drop.Body.localScale = Vector3.one * (drop.Size * (1f - (0.7f * (drop.Age / drop.Life))));
                SoftSprite.Face(drop.Body);
            }
        }
    }

    // Lifetap: strands and drops of blood torn out of the foe that arc into the caster's chest.
    internal sealed class BloodSiphon : MonoBehaviour
    {
        private const int Strands = 6;
        private const int Points = 22;
        private const int Beads = 30;
        private const float Travel = 0.55f;
        private const float Life = 0.9f;

        private readonly LineRenderer[] strands = new LineRenderer[Strands];
        private readonly Vector3[] wounds = new Vector3[Strands];
        private readonly Vector3[] bends = new Vector3[Strands];
        private readonly List<Transform> beads = new List<Transform>();
        private readonly List<Material> materials = new List<Material>();
        private Character from;
        private Player to;
        private Vector3 source;
        private Vector3 sink;
        private float age;
        private bool absorbed;
        private bool hand;
        private float delay;

        internal static void Launch(Character foe, Player caster)
        {
            Launch(foe, caster, false);
        }

        // With toHand the blood first bursts out of the foe, then streams into the caster's outstretched hand.
        internal static void Launch(Character foe, Player caster, bool toHand)
        {
            if (foe == null || caster == null)
            {
                return;
            }

            BloodSiphon siphon = new GameObject("vc-blood-siphon").AddComponent<BloodSiphon>();
            siphon.from = foe;
            siphon.to = caster;
            siphon.source = foe.GetCenterPoint();
            siphon.hand = toHand;
            siphon.delay = toHand ? 0.16f : 0f;
            siphon.sink = siphon.Sink(caster);
            siphon.Build();
            if (toHand)
            {
                Puff.Burst(siphon.source, new Color(0.78f, 0.02f, 0.03f, 0.95f), 28, 0.09f, 0f, 3.4f, 0.6f, 5f, 0.5f);
                Puff.Burst(siphon.source, new Color(0.4f, 0f, 0.015f, 0.7f), 14, 0.2f, 1.4f, 1.8f, 0.3f, 1.5f, 0.45f);
            }
        }

        private static Vector3 Chest(Player player)
        {
            return player.transform.position + (Vector3.up * 1.2f) + (player.transform.forward * 0.18f);
        }

        private Vector3 Sink(Player caster)
        {
            if (!hand)
            {
                return Chest(caster);
            }

            VampiricThrust thrust = caster.GetComponent<VampiricThrust>();
            Vector3 posed;
            return thrust != null && thrust.TryHandPoint(out posed) ? posed : NecroVfx.HandPoint(caster);
        }

        private void Build()
        {
            Material line = NecroVfx.Skin(null, 3001);
            Material dark = NecroVfx.Dot(new Color(0.38f, 0f, 0.015f, 0.95f), 3002);
            Material red = NecroVfx.Dot(new Color(0.85f, 0.03f, 0.03f, 0.95f), 3003);
            materials.Add(line);
            materials.Add(dark);
            materials.Add(red);
            for (int s = 0; s < Strands; s++)
            {
                LineRenderer strand = NecroVfx.Line(transform, line);
                strand.positionCount = Points;
                strand.widthCurve = new AnimationCurve(new Keyframe(0f, 0.008f), new Keyframe(0.75f, 0.075f), new Keyframe(1f, 0.035f));
                strand.startColor = new Color(0.3f, 0f, 0.01f, 0.5f);
                strand.endColor = new Color(0.72f, 0.02f, 0.03f, 0.95f);
                strand.enabled = false;
                strands[s] = strand;
                wounds[s] = Random.insideUnitSphere * 0.3f;
                Vector3 bend = Random.insideUnitSphere * 0.9f;
                bend.y = Mathf.Abs(bend.y) + 0.25f;
                bends[s] = bend;
            }

            for (int i = 0; i < Beads; i++)
            {
                Transform bead = SoftSprite.Shared(transform, i % 3 == 0 ? red : dark, 0.07f);
                bead.gameObject.SetActive(false);
                beads.Add(bead);
            }

            Puff.Burst(source, new Color(0.5f, 0.01f, 0.02f, 0.55f), 12, 0.22f, 1.6f, 0.9f, 0.3f, 0.6f, 0.6f);
            Puff.Burst(source, new Color(0.75f, 0.03f, 0.03f, 0.9f), 14, 0.07f, 0f, 2.2f, 0.8f, 6f, 0.45f);
            // Lifetap's siphon (not Vampiric Touch, which passes toHand) keeps a small light instead of flooding the scene.
            if (hand)
            {
                EffectVisuals.Flash(source, "blood", 2.5f);
            }
            else
            {
                EffectVisuals.Flash(source, "blood", 1.1f, 0.65f);
            }
        }

        // A curve from the wound, bowing out, into the caster.
        private Vector3 Along(int strand, float t)
        {
            Vector3 a = source + wounds[strand];
            Vector3 b = sink;
            Vector3 c = Vector3.Lerp(a, b, 0.4f) + (bends[strand] * Mathf.Min(1.4f, 0.25f + (Vector3.Distance(a, b) * 0.12f)));
            float k = 1f - t;
            return (a * (k * k)) + (c * (2f * k * t)) + (b * (t * t));
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= Life + delay)
            {
                Destroy(gameObject);
                return;
            }

            if (from != null)
            {
                source = from.GetCenterPoint();
            }

            if (to != null)
            {
                sink = Sink(to);
            }

            float flow = age - delay;
            for (int s = 0; s < Strands; s++)
            {
                float head = (flow - (s * 0.035f)) / Travel;
                float tail = head - 0.6f;
                bool show = head > 0f && tail < 1f;
                strands[s].enabled = show;
                if (!show)
                {
                    continue;
                }

                for (int i = 0; i < Points; i++)
                {
                    float t = Mathf.Clamp01(Mathf.Lerp(tail, head, i / (float)(Points - 1)));
                    Vector3 ripple = Vector3.up * (Mathf.Sin((t * 18f) - (age * 24f) + s) * 0.035f * Mathf.Sin(Mathf.PI * t));
                    strands[s].SetPosition(i, Along(s, t) + ripple);
                }
            }

            for (int i = 0; i < beads.Count; i++)
            {
                float t = (flow - (i * 0.009f)) / Travel;
                bool show = t > 0f && t < 1f;
                beads[i].gameObject.SetActive(show);
                if (!show)
                {
                    continue;
                }

                Vector3 jitter = new Vector3(Mathf.Sin((i * 1.7f) + (age * 13f)), Mathf.Cos((i * 2.3f) + (age * 11f)), Mathf.Sin(i * 3.1f)) * (0.09f * Mathf.Sin(Mathf.PI * t));
                beads[i].position = Along(i % Strands, t * t * (3f - (2f * t))) + jitter;
                beads[i].localScale = Vector3.one * (0.045f + (0.055f * Mathf.Repeat(i * 0.43f, 1f)));
                SoftSprite.Face(beads[i]);
            }

            if (!absorbed && flow >= Travel * 0.85f && to != null)
            {
                absorbed = true;
                if (hand)
                {
                    EffectVisuals.Flash(sink, "blood", 3f);
                }
                else
                {
                    EffectVisuals.Flash(sink, "blood", 1.2f, 0.65f);
                }
                Puff.Burst(sink, new Color(0.8f, 0.02f, 0.03f, 0.55f), 9, 0.2f, 0.8f, 0.45f, 0.25f, 0f, 0.35f);
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < materials.Count; i++)
            {
                Destroy(materials[i]);
            }
        }
    }

    // Infect: a wobbling glob of sickly ooze that leaves the caster's hand, homes on the foe, and splatters.
    internal sealed class OozeShot : MonoBehaviour
    {
        private const int Rows = 12;
        private const int Sides = 16;

        private readonly List<Material> materials = new List<Material>();
        private readonly NecroDrops drops = new NecroDrops();
        private NecroRibbonMesh slime;
        private NecroRibbonMesh heart;
        private Material drip;
        private Material toxic;
        private Material mist;
        private Light glow;
        private Player from;
        private Character to;
        private Vector3 start;
        private Vector3 aim;
        private float windup = 0.22f;
        private float flight;
        private float age;
        private float nextDrip;
        private bool launched;
        private bool splattered;

        internal static void Launch(Player caster, Character foe)
        {
            if (caster == null || foe == null)
            {
                return;
            }

            OozeShot shot = new GameObject("vc-infect-ooze").AddComponent<OozeShot>();
            shot.from = caster;
            shot.to = foe;
            shot.aim = foe.GetCenterPoint();
        }

        private void Awake()
        {
            Material outer = NecroVfx.Skin(null, 3002);
            Material inner = NecroVfx.Skin(null, 3001);
            drip = NecroVfx.Dot(new Color(0.34f, 0.66f, 0.04f, 0.95f), 3003);
            toxic = NecroVfx.Dot(new Color(0.7f, 1f, 0.18f, 0.95f), 3004);
            mist = NecroVfx.Dot(new Color(0.3f, 0.52f, 0.06f, 0.3f), 3000);
            materials.Add(outer);
            materials.Add(inner);
            materials.Add(drip);
            materials.Add(toxic);
            materials.Add(mist);
            slime = new NecroRibbonMesh(transform, "vc-ooze-slime", outer);
            heart = new NecroRibbonMesh(transform, "vc-ooze-core", inner);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            drops.Tick(dt);
            if (splattered)
            {
                if (drops.Count == 0)
                {
                    Destroy(gameObject);
                }

                return;
            }

            if (to != null)
            {
                aim = to.GetCenterPoint();
            }

            if (!launched)
            {
                if (age < windup)
                {
                    return;
                }

                if (from == null)
                {
                    Destroy(gameObject);
                    return;
                }

                launched = true;
                age = windup;
                start = NecroVfx.HandPoint(from);
                flight = Mathf.Clamp(Vector3.Distance(start, aim) / 24f, 0.2f, 0.75f);
                GameObject light = new GameObject("vc-ooze-light");
                light.transform.SetParent(transform, false);
                glow = light.AddComponent<Light>();
                glow.color = new Color(0.55f, 1f, 0.15f);
                glow.range = 3.5f;
                glow.intensity = 1.6f;
            }

            float u = Mathf.Clamp01((age - windup) / flight);
            Vector3 at = At(u);
            Vector3 way = At(Mathf.Min(1f, u + 0.05f)) - At(Mathf.Max(0f, u - 0.05f));
            way = way.sqrMagnitude > 0.0001f ? way.normalized : Vector3.forward;
            Blob(slime, at, way, 0.21f, 0.24f, new Color(0.22f, 0.5f, 0.02f, 0.68f), new Color(0.62f, 0.88f, 0.2f, 0.78f));
            Blob(heart, at, way, 0.095f, 0.12f, new Color(0.55f, 0.9f, 0.05f, 0.95f), new Color(0.9f, 1f, 0.45f, 1f));
            glow.transform.position = at;
            while (age >= nextDrip)
            {
                nextDrip = Mathf.Max(nextDrip, age - 0.05f) + 0.018f;
                Vector3 offset = Random.insideUnitSphere * 0.17f;
                drops.Add(transform, Random.value < 0.25f ? toxic : drip, at + offset, (way * 1.5f) + (Random.insideUnitSphere * 0.5f), Random.Range(0.05f, 0.11f), 7f, 0.5f);
                if (Random.value < 0.45f)
                {
                    drops.Add(transform, mist, at - (way * 0.15f), Random.insideUnitSphere * 0.25f, Random.Range(0.25f, 0.4f), 0f, 0.4f);
                }
            }

            if (u >= 1f)
            {
                Splatter(at, way);
            }
        }

        private Vector3 At(float u)
        {
            float arc = Mathf.Min(1.1f, Vector3.Distance(start, aim) * 0.07f);
            return Vector3.Lerp(start, aim, u) + (Vector3.up * (arc * 4f * u * (1f - u)));
        }

        // A sphere stretched along its flight, with slow bulges crawling over it and a lit top.
        private void Blob(NecroRibbonMesh mesh, Vector3 at, Vector3 way, float radius, float wobble, Color dark, Color lit)
        {
            Quaternion turn = Quaternion.LookRotation(way, Mathf.Abs(way.y) > 0.95f ? Vector3.right : Vector3.up);
            mesh.Begin(at);
            for (int r = 0; r <= Rows; r++)
            {
                float lat = (r / (float)Rows) * Mathf.PI;
                for (int s = 0; s <= Sides; s++)
                {
                    float lon = (s % Sides) / (float)Sides * Mathf.PI * 2f;
                    Vector3 normal = new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Sin(lat) * Mathf.Sin(lon), Mathf.Cos(lat));
                    float bulge = 1f + (wobble * Mathf.Sin((normal.x * 4f) + (age * 19f)) * Mathf.Sin((normal.y * 5f) - (age * 15f))) + (wobble * 0.6f * Mathf.Sin((normal.z * 6f) + (age * 23f)));
                    Vector3 local = normal * (radius * bulge);
                    local.z *= normal.z < 0f ? 1.7f : 1.1f;
                    Vector3 world = at + (turn * local);
                    float light = Mathf.Clamp01(0.45f + (0.55f * (turn * normal).y));
                    mesh.Add(world, Color.Lerp(dark, lit, light * light), Vector2.zero);
                }

                if (r > 0)
                {
                    mesh.Join(Sides + 1);
                }
            }

            mesh.End();
        }

        private void Splatter(Vector3 at, Vector3 way)
        {
            splattered = true;
            NecromancerSounds.Broadcast(NecromancerSounds.KindInfectHit, at, 0.84f, 32f);
            slime.Begin(at);
            slime.End();
            heart.Begin(at);
            heart.End();
            if (glow != null)
            {
                Destroy(glow.gameObject);
            }

            for (int i = 0; i < 38; i++)
            {
                Vector3 speed = (Random.onUnitSphere * Random.Range(1f, 3.4f)) + (Vector3.up * 1.2f) - (way * 0.8f);
                drops.Add(transform, i % 4 == 0 ? toxic : drip, at + (Random.insideUnitSphere * 0.15f), speed, Random.Range(0.06f, 0.17f), 9f, Random.Range(0.45f, 0.8f));
            }

            for (int i = 0; i < 9; i++)
            {
                drops.Add(transform, mist, at + (Random.insideUnitSphere * 0.3f), Random.insideUnitSphere * 0.6f, Random.Range(0.45f, 0.75f), -0.3f, 0.75f);
            }

            EffectVisuals.Flash(at, "poison", 3.5f);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < materials.Count; i++)
            {
                Destroy(materials[i]);
            }

            slime.Release();
            heart.Release();
        }
    }
}
