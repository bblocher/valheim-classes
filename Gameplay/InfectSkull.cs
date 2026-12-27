using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Shows the ooze covered skull that floats over an infected creature. Every client builds it from the creature's synced Infect state.
    /// </summary>
    internal static class InfectSkulls
    {
        private const float ScanGap = 0.2f;

        private static readonly Dictionary<int, InfectSkull> skulls = new Dictionary<int, InfectSkull>();
        private static float nextScan;

        /// <summary>
        /// Gives every newly infected creature its skull.
        /// </summary>
        internal static void Tick()
        {
            if (Player.m_localPlayer == null || Time.time < nextScan)
            {
                return;
            }

            nextScan = Time.time + ScanGap;
            List<Character> creatures = Character.GetAllCharacters();
            for (int i = 0; i < creatures.Count; i++)
            {
                Character creature = creatures[i];
                if (creature == null || creature is Player || creature.IsDead() || Infect.Stacks(creature) <= 0)
                {
                    continue;
                }

                int id = creature.GetInstanceID();
                InfectSkull skull;
                if (skulls.TryGetValue(id, out skull) && skull != null)
                {
                    continue;
                }

                skull = new GameObject("vc-infect-skull").AddComponent<InfectSkull>();
                skull.Begin(creature);
                skulls[id] = skull;
            }
        }
    }

    /// <summary>
    /// One pale skull capped in acid green ooze, bobbing over the middle of an infected creature.
    /// The skull grows and the ooze runs further down with each stack, by less each time.
    /// </summary>
    internal sealed class InfectSkull : MonoBehaviour
    {
        private const float FirstSize = 0.5f;
        private const float FullSize = 0.95f;
        private const float FirstDrip = 0.18f;
        private const float FullDrip = 0.75f;
        private const float ReadGap = 0.1f;
        private const float Gap = 0.15f;
        private const int Sides = 40;
        private const int Rings = 9;
        private const int Points = 8;

        // Where the strands hang from, in degrees around the skull. 0 is the face.
        private static readonly float[] Angles = { 38f, 112f, 168f, 222f, 318f };
        private static readonly float[] Lengths = { 0.7f, 1f, 0.8f, 0.95f, 0.6f };

        private readonly List<Material> materials = new List<Material>();
        private readonly NecroDrops drops = new NecroDrops();
        private readonly LineRenderer[] strands = new LineRenderer[5];
        private readonly Transform[] beads = new Transform[5];
        private readonly float[] nextDrop = new float[5];
        private readonly Vector3[] anchors = new Vector3[5];
        private Character target;
        private Transform skull;
        private Material drip;
        private Material toxic;
        private Mesh cap;
        private Light glow;
        private bool hasHead;
        private float growth;
        private float wanted;
        private float nextRead;
        private bool gone;

        /// <summary>
        /// Starts following one infected creature.
        /// </summary>
        /// <param name="creature">The creature the skull floats over.</param>
        internal void Begin(Character creature)
        {
            target = creature;
            try
            {
                creature.GetHeadPoint();
                hasHead = true;
            }
            catch (System.Exception)
            {
                // Creatures without a head bone use the top of their collider.
                hasHead = false;
            }

            Build();
            Read();
            growth = wanted;
            Place();
        }

        private void Build()
        {
            drip = NecroVfx.Dot(new Color(0.5f, 0.95f, 0.04f, 0.95f), 3003);
            toxic = NecroVfx.Dot(new Color(0.85f, 1f, 0.25f, 0.95f), 3004);
            Material ooze = NecroVfx.Skin(null, 3001);
            materials.Add(drip);
            materials.Add(toxic);
            materials.Add(ooze);

            skull = new GameObject("skull").transform;
            skull.SetParent(transform, false);
            Vector3 size;
            if (!CurseSkullBuilder.CopySkull(skull, Bone, out size))
            {
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(ball.GetComponent<Collider>());
                ball.transform.SetParent(skull, false);
                Material pale = NecroVfx.Skin(null, 2999);
                pale.color = new Color(0.85f, 0.86f, 0.68f, 1f);
                materials.Add(pale);
                ball.GetComponent<MeshRenderer>().sharedMaterial = pale;
            }

            Vector3 half = size * 0.54f;
            BuildCap(half, ooze);
            for (int i = 0; i < strands.Length; i++)
            {
                anchors[i] = OnSkull(half, Angles[i] * Mathf.Deg2Rad, Edge(Angles[i] * Mathf.Deg2Rad));
                strands[i] = NecroVfx.Line(transform, ooze);
                strands[i].positionCount = Points;
                strands[i].numCapVertices = 4;
                strands[i].startColor = new Color(0.45f, 0.85f, 0.03f, 0.95f);
                strands[i].endColor = new Color(0.75f, 1f, 0.15f, 0.9f);
                strands[i].widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.55f, 0.35f), new Keyframe(1f, 0.55f));
                beads[i] = SoftSprite.Shared(transform, i % 2 == 0 ? drip : toxic, 0.1f);
                nextDrop[i] = Time.time + Random.Range(0.2f, 1f);
            }

            // Wet highlights on the crown.
            for (int i = 0; i < 3; i++)
            {
                Transform shine = SoftSprite.Shared(skull, toxic, 0.13f - (0.025f * i));
                shine.localPosition = OnSkull(half * 1.04f, (-35f + (55f * i)) * Mathf.Deg2Rad, (28f + (7f * i)) * Mathf.Deg2Rad);
            }

            glow = gameObject.AddComponent<Light>();
            glow.color = new Color(0.55f, 1f, 0.1f);
            glow.range = 2.5f;
            glow.intensity = 0.9f;
        }

        // The trophy's own surface, bleached so it reads as bone under the ooze and not as a tinted Curse skull.
        private Material Bone(Material source)
        {
            Material material = source != null ? new Material(source) : NecroVfx.Skin(null, 2999);
            materials.Add(material);
            if (material.HasProperty("_Color"))
            {
                material.color = new Color(0.88f, 0.9f, 0.7f, 1f);
            }

            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", new Color(0.2f, 0.23f, 0.12f, 1f));
            }

            return material;
        }

        // How far down from the crown the ooze reaches at one angle: short over the eyes, long and ragged elsewhere.
        private static float Edge(float around)
        {
            float back = 0.5f - (0.5f * Mathf.Cos(around));
            float ragged = (0.16f * Mathf.Sin((around * 7f) + 1.3f)) + (0.1f * Mathf.Sin((around * 4f) - 0.4f));
            float tongue = Mathf.Pow(Mathf.Max(0f, Mathf.Sin((around * 5f) + 0.7f)), 6f) * 0.34f;
            return Mathf.Lerp(0.85f, 1.8f, back) + ragged + (tongue * Mathf.Lerp(0.5f, 1f, back));
        }

        private static Vector3 OnSkull(Vector3 half, float around, float down)
        {
            return new Vector3(half.x * Mathf.Sin(down) * Mathf.Sin(around), half.y * Mathf.Cos(down), half.z * Mathf.Sin(down) * Mathf.Cos(around));
        }

        // A lumpy shell of ooze over the crown, lying on the skull and ending in a ragged, running edge.
        private void BuildCap(Vector3 half, Material material)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Color> colors = new List<Color>();
            List<int> triangles = new List<int>();
            Color top = new Color(0.72f, 1f, 0.12f, 0.94f);
            Color rim = new Color(0.25f, 0.62f, 0.02f, 0.92f);
            for (int r = 0; r <= Rings; r++)
            {
                float t = r / (float)Rings;
                for (int s = 0; s <= Sides; s++)
                {
                    float around = (s % Sides) / (float)Sides * Mathf.PI * 2f;
                    float down = Edge(around) * t;
                    float lump = 1.03f + (0.05f * Mathf.Sin((around * 6f) + (down * 7f))) + (r == Rings ? 0.05f : 0f);
                    vertices.Add(OnSkull(half * lump, around, down));
                    float streak = 0.82f + (0.18f * Mathf.Sin((around * 9f) + (down * 3f)));
                    Color color = Color.Lerp(top, rim, t) * streak;
                    color.a = 0.93f;
                    colors.Add(color);
                }
            }

            // The face always points at the viewer and this shader keeps no depth, so the back columns are drawn first.
            List<int> columns = new List<int>();
            for (int s = 0; s < Sides; s++)
            {
                columns.Add(s);
            }

            columns.Sort((left, right) => Mathf.Cos((left + 0.5f) / Sides * Mathf.PI * 2f).CompareTo(Mathf.Cos((right + 0.5f) / Sides * Mathf.PI * 2f)));
            foreach (int s in columns)
            {
                for (int r = 1; r <= Rings; r++)
                {
                    int a = ((r - 1) * (Sides + 1)) + s;
                    int b = a + Sides + 1;
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(a + 1);
                    triangles.Add(a + 1);
                    triangles.Add(b);
                    triangles.Add(b + 1);
                }
            }

            cap = new Mesh();
            cap.SetVertices(vertices);
            cap.SetColors(colors);
            cap.SetUVs(0, new Vector2[vertices.Count]);
            cap.SetTriangles(triangles, 0);
            cap.RecalculateBounds();

            GameObject go = new GameObject("ooze");
            go.transform.SetParent(skull, false);
            go.AddComponent<MeshFilter>().sharedMesh = cap;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;
        }

        private bool Read()
        {
            nextRead = Time.time + ReadGap;
            int stacks = Infect.Stacks(target);
            if (stacks <= 0)
            {
                return false;
            }

            // 0 at one stack, then 0.5, 0.75, 0.875: the same curve as the damage.
            wanted = Infect.Multiplier(stacks) - 1f;
            return true;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            drops.Tick(dt);
            if (!gone && (target == null || target.IsDead() || (Time.time >= nextRead && !Read())))
            {
                Destroy(gameObject);
                gone = true;
                return;
            }

            if (gone)
            {
                return;
            }

            growth = Mathf.MoveTowards(growth, wanted, dt * 1.5f);
            Place();
        }

        private void Place()
        {
            float size = Mathf.Lerp(FirstSize, FullSize, growth);
            float length = Mathf.Lerp(FirstDrip, FullDrip, growth);
            float top = target.GetTopPoint().y;
            if (hasHead)
            {
                top = Mathf.Max(top, target.GetHeadPoint().y + 0.25f);
            }

            Vector3 middle = target.transform.position;
            float bob = Mathf.Sin(Time.time * 2.2f) * 0.06f;
            Vector3 at = new Vector3(middle.x, top + 0.2f + (size * 0.5f) + (length * 0.8f) + bob, middle.z);
            transform.position = at;

            // The face turns toward whoever is looking, so it always reads as a skull.
            Camera camera = Camera.main;
            if (camera != null)
            {
                Vector3 toward = camera.transform.position - at;
                toward.y = 0f;
                if (toward.sqrMagnitude > 0.01f)
                {
                    skull.rotation = Quaternion.LookRotation(toward.normalized, Vector3.up);
                }
            }

            skull.localScale = Vector3.one * size;
            float width = size * 0.11f;
            for (int i = 0; i < strands.Length; i++)
            {
                // Each strand slowly stretches and springs back at its own pace.
                float stretch = 0.75f + (0.25f * Mathf.Sin((Time.time * (1.4f + (0.23f * i))) + (i * 1.7f)));
                Vector3 from = skull.TransformPoint(anchors[i]);
                Vector3 tip = from + (Vector3.down * (length * Lengths[i] * stretch));
                strands[i].widthMultiplier = width;
                for (int p = 0; p < Points; p++)
                {
                    strands[i].SetPosition(p, Vector3.Lerp(from, tip, p / (float)(Points - 1)));
                }

                beads[i].position = tip;
                beads[i].localScale = Vector3.one * (size * 0.17f);
                SoftSprite.Face(beads[i]);
                if (Time.time >= nextDrop[i])
                {
                    // A fatter load falls longer, so the ooze drips further with more stacks.
                    nextDrop[i] = Time.time + Random.Range(0.6f, 1.4f) - (0.3f * growth);
                    drops.Add(transform, drip, tip, Vector3.down * 0.2f, size * 0.12f, 4f, 0.3f + (length * 0.5f));
                }
            }

            foreach (Transform child in skull)
            {
                if (child.name == "vc-soft")
                {
                    SoftSprite.Face(child);
                }
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < materials.Count; i++)
            {
                Destroy(materials[i]);
            }

            if (cap != null)
            {
                Destroy(cap);
            }
        }
    }
}
