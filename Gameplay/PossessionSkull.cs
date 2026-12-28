using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The purple skull that chomps as it circles a possessed creature clockwise, seen from above.
    /// It is only a local picture: copied meshes and primitives, with nothing networked or collidable.
    /// It is not parented to the creature, so it never widens the creature's measured body.
    /// </summary>
    public sealed class PossessionSkull : MonoBehaviour
    {
        // About a little more than one and a third times the width of a real skull, in meters.
        private const float Size = 0.45f;
        private const float DegreesPerSecond = 100f;
        private const float BitesPerSecond = 2.2f;
        private const float OpenDegrees = 40f;
        private const float Margin = 0.45f;

        private static readonly Color Purple = new Color(0.62f, 0.2f, 0.95f, 1f);
        private static readonly Color Dark = new Color(0.34f, 0.08f, 0.55f, 1f);
        private static readonly Color Tooth = new Color(0.88f, 0.7f, 1f, 1f);
        private static Material jawMaterial;
        private static Material toothMaterial;

        private Character target;
        private Transform head;
        private Transform jaw;
        private float angle;

        /// <summary>Builds the skull beside a possessed creature.</summary>
        /// <param name="character">The possessed creature.</param>
        /// <returns>The new picture.</returns>
        public static PossessionSkull Create(Character character)
        {
            GameObject root = new GameObject("vc-possess-skull");
            PossessionSkull skull = root.AddComponent<PossessionSkull>();
            skull.Build(character);
            return skull;
        }

        private void Build(Character character)
        {
            target = character;
            head = new GameObject("head").transform;
            head.SetParent(transform, false);
            Transform bone = CurseSkullBuilder.Build(CurseSkullBuilder.Possessed);
            bone.SetParent(head, false);
            if (!SplitOwnJaw(bone))
            {
                AddJaw(Extent(bone));
            }
            transform.localScale = Vector3.one * Size;

            Light glow = gameObject.AddComponent<Light>();
            glow.color = Purple;
            glow.range = 2.2f;
            glow.intensity = 1.1f;
            glow.shadows = LightShadows.None;
            angle = Random.value * 360f;
            Place();
        }

        // The skull mesh's box in the head's space, so the jaw fits under whatever the trophy looks like.
        private Bounds Extent(Transform bone)
        {
            Bounds all = new Bounds(Vector3.zero, Vector3.one);
            bool any = false;
            foreach (MeshFilter filter in bone.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Matrix4x4 toHead = head.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Bounds mesh = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = toHead.MultiplyPoint3x4(mesh.center + Vector3.Scale(mesh.extents, sign));
                    if (!any)
                    {
                        all = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        all.Encapsulate(point);
                    }
                }
            }

            return all;
        }


        // The skeleton trophy already has its own lower jaw and lower teeth as separate pieces of the skull mesh.
        // Move those pieces onto a hinge at the jaw joint so the chomp uses the skull's jaw, not a box jaw.
        private bool SplitOwnJaw(Transform bone)
        {
            bool split = false;
            MeshFilter[] filters = bone.GetComponentsInChildren<MeshFilter>();
            for (int f = 0; f < filters.Length; f++)
            {
                MeshFilter filter = filters[f];
                Mesh source = filter.sharedMesh;
                if (source == null || !source.isReadable)
                {
                    continue;
                }

                Mesh upper;
                Mesh lower;
                Vector3 hinge;
                if (!SplitJawMesh(source, out upper, out lower, out hinge))
                {
                    continue;
                }

                filter.sharedMesh = upper;
                Transform pivot = new GameObject("jaw").transform;
                pivot.SetParent(filter.transform, false);
                pivot.localPosition = hinge;
                pivot.localRotation = Quaternion.identity;

                GameObject jawMesh = new GameObject("jaw-mesh");
                jawMesh.transform.SetParent(pivot, false);
                jawMesh.transform.localPosition = -hinge;
                jawMesh.transform.localRotation = Quaternion.identity;
                jawMesh.transform.localScale = Vector3.one;
                jawMesh.AddComponent<MeshFilter>().sharedMesh = lower;
                MeshRenderer from = filter.GetComponent<MeshRenderer>();
                MeshRenderer to = jawMesh.AddComponent<MeshRenderer>();
                if (from != null)
                {
                    to.sharedMaterials = from.sharedMaterials;
                    to.shadowCastingMode = from.shadowCastingMode;
                    to.receiveShadows = from.receiveShadows;
                }

                jaw = pivot;
                split = true;
            }

            return split;
        }

        private static bool SplitJawMesh(Mesh source, out Mesh upper, out Mesh lower, out Vector3 hinge)
        {
            upper = null;
            lower = null;
            hinge = Vector3.zero;
            Vector3[] vertices = source.vertices;
            int[] triangles = source.triangles;
            if (vertices == null || triangles == null || vertices.Length < 8 || triangles.Length < 9)
            {
                return false;
            }

            int[] parent = new int[vertices.Length];
            for (int i = 0; i < parent.Length; i++)
            {
                parent[i] = i;
            }

            for (int i = 0; i < triangles.Length; i += 3)
            {
                Union(parent, triangles[i], triangles[i + 1]);
                Union(parent, triangles[i], triangles[i + 2]);
            }

            Dictionary<int, List<int>> groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < vertices.Length; i++)
            {
                int root = Find(parent, i);
                List<int> ids;
                if (!groups.TryGetValue(root, out ids))
                {
                    ids = new List<int>();
                    groups[root] = ids;
                }

                ids.Add(i);
            }

            List<int> cranium = null;
            foreach (KeyValuePair<int, List<int>> pair in groups)
            {
                if (cranium == null || pair.Value.Count > cranium.Count)
                {
                    cranium = pair.Value;
                }
            }

            if (cranium == null)
            {
                return false;
            }

            int axis = -1;
            int sign = 0;
            float best = 0.01f;
            for (int a = 0; a < 3; a++)
            {
                float cmin = float.MaxValue;
                float cmax = float.MinValue;
                float amin = float.MaxValue;
                float amax = float.MinValue;
                for (int i = 0; i < cranium.Count; i++)
                {
                    float v = vertices[cranium[i]][a];
                    if (v < cmin) cmin = v;
                    if (v > cmax) cmax = v;
                }

                for (int i = 0; i < vertices.Length; i++)
                {
                    float v = vertices[i][a];
                    if (v < amin) amin = v;
                    if (v > amax) amax = v;
                }

                float low = cmin - amin;
                float high = amax - cmax;
                if (low > best)
                {
                    best = low;
                    axis = a;
                    sign = -1;
                }

                if (high > best)
                {
                    best = high;
                    axis = a;
                    sign = 1;
                }
            }

            if (axis < 0)
            {
                return false;
            }

            float cranEdge = sign < 0 ? float.MaxValue : float.MinValue;
            for (int i = 0; i < cranium.Count; i++)
            {
                float v = vertices[cranium[i]][axis];
                if (sign < 0)
                {
                    if (v < cranEdge) cranEdge = v;
                }
                else if (v > cranEdge)
                {
                    cranEdge = v;
                }
            }

            HashSet<int> jawRoots = new HashSet<int>();
            foreach (KeyValuePair<int, List<int>> pair in groups)
            {
                if (pair.Value == cranium)
                {
                    continue;
                }

                float edge = sign < 0 ? float.MaxValue : float.MinValue;
                for (int i = 0; i < pair.Value.Count; i++)
                {
                    float v = vertices[pair.Value[i]][axis];
                    if (sign < 0)
                    {
                        if (v < edge) edge = v;
                    }
                    else if (v > edge)
                    {
                        edge = v;
                    }
                }

                bool beyond = sign < 0 ? edge < cranEdge - 0.005f : edge > cranEdge + 0.005f;
                if (beyond)
                {
                    jawRoots.Add(pair.Key);
                }
            }

            if (jawRoots.Count == 0)
            {
                return false;
            }

            List<int> upperTris = new List<int>();
            List<int> lowerTris = new List<int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int root = Find(parent, triangles[i]);
                List<int> dest = jawRoots.Contains(root) ? lowerTris : upperTris;
                dest.Add(triangles[i]);
                dest.Add(triangles[i + 1]);
                dest.Add(triangles[i + 2]);
            }

            if (lowerTris.Count < 3 || upperTris.Count < 3)
            {
                return false;
            }

            upper = CopyMesh(source, upperTris, "vc-possess-skull");
            lower = CopyMesh(source, lowerTris, "vc-possess-jaw");

            // Hinge: the rear, upper end of the jaw, midway between the left and right joints.
            Vector3 sum = Vector3.zero;
            int count = 0;
            float jawTop = sign < 0 ? float.MinValue : float.MaxValue;
            for (int i = 0; i < lowerTris.Count; i++)
            {
                float v = vertices[lowerTris[i]][axis];
                if (sign < 0)
                {
                    if (v > jawTop) jawTop = v;
                }
                else if (v < jawTop)
                {
                    jawTop = v;
                }
            }

            float band = 0.012f;
            List<Vector3> hingeVerts = new List<Vector3>();
            for (int i = 0; i < lowerTris.Count; i++)
            {
                Vector3 v = vertices[lowerTris[i]];
                float along = v[axis];
                bool nearTop = sign < 0 ? along >= jawTop - band : along <= jawTop + band;
                if (nearTop)
                {
                    hingeVerts.Add(v);
                }
            }

            if (hingeVerts.Count == 0)
            {
                return false;
            }

            // Prefer the back of those top jaw vertices, opposite the face.
            float back = 0f;
            for (int i = 0; i < hingeVerts.Count; i++)
            {
                back += hingeVerts[i].z;
            }

            back /= hingeVerts.Count;
            for (int i = 0; i < hingeVerts.Count; i++)
            {
                if (hingeVerts[i].z <= back + 0.01f)
                {
                    sum += hingeVerts[i];
                    count++;
                }
            }

            hinge = count > 0 ? sum / count : hingeVerts[0];
            return true;
        }

        private static Mesh CopyMesh(Mesh source, List<int> triangles, string name)
        {
            Mesh mesh = new Mesh();
            mesh.name = name;
            mesh.vertices = source.vertices;
            if (source.normals != null && source.normals.Length == source.vertexCount)
            {
                mesh.normals = source.normals;
            }

            if (source.uv != null && source.uv.Length == source.vertexCount)
            {
                mesh.uv = source.uv;
            }

            if (source.colors != null && source.colors.Length == source.vertexCount)
            {
                mesh.colors = source.colors;
            }

            mesh.triangles = triangles.ToArray();
            mesh.RecalculateBounds();
            if (mesh.normals == null || mesh.normals.Length != mesh.vertexCount)
            {
                mesh.RecalculateNormals();
            }

            return mesh;
        }

        private static int Find(int[] parent, int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }

            return i;
        }

        private static void Union(int[] parent, int a, int b)
        {
            int ra = Find(parent, a);
            int rb = Find(parent, b);
            if (ra != rb)
            {
                parent[rb] = ra;
            }
        }

        // A hinged lower jaw: two side bones, a chin, and upward teeth.
        private void AddJaw(Bounds skull)
        {
            jaw = new GameObject("jaw").transform;
            jaw.SetParent(head, false);
            jaw.localPosition = new Vector3(skull.center.x, skull.min.y + 0.06f, skull.center.z - (skull.extents.z * 0.35f));
            float half = skull.extents.x * 0.55f;
            float length = skull.extents.z * 1.2f;
            if (jawMaterial == null)
            {
                jawMaterial = Glowing(Dark);
                toothMaterial = Glowing(Tooth);
            }

            for (int side = -1; side <= 1; side += 2)
            {
                Box(new Vector3(side * half, -0.1f, length * 0.5f), new Vector3(0.11f, 0.11f, length), jawMaterial);
                Box(new Vector3(side * half, -0.04f, 0.02f), new Vector3(0.11f, 0.18f, 0.11f), jawMaterial);
                Box(new Vector3(side * half, 0f, length * 0.62f), new Vector3(0.06f, 0.14f, 0.07f), toothMaterial);
            }

            Box(new Vector3(0f, -0.11f, length), new Vector3((half * 2f) + 0.11f, 0.13f, 0.12f), jawMaterial);
            for (int i = 0; i < 4; i++)
            {
                float x = Mathf.Lerp(-half * 0.75f, half * 0.75f, i / 3f);
                Box(new Vector3(x, 0.01f, length), new Vector3(0.07f, 0.14f, 0.06f), toothMaterial);
            }
        }

        private void Box(Vector3 at, Vector3 size, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Collider body = part.GetComponent<Collider>();
            if (body != null)
            {
                DestroyImmediate(body);
            }

            part.transform.SetParent(jaw, false);
            part.transform.localPosition = at;
            part.transform.localScale = size;
            Renderer renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static Material Glowing(Color color)
        {
            Shader shader = Shader.Find("Sprites/Default");
            Material material = new Material(shader != null ? shader : Shader.Find("Custom/Piece"));
            material.color = color;
            return material;
        }

        private void LateUpdate()
        {
            if (target == null || target.IsDead())
            {
                Destroy(gameObject);
                return;
            }

            // Falling angle on the ground plane is clockwise seen from above.
            angle = Mathf.Repeat(angle - (DegreesPerSecond * Time.deltaTime), 360f);
            Place();
        }

        private void Place()
        {
            if (target == null)
            {
                return;
            }

            float radians = angle * Mathf.Deg2Rad;
            Vector3 outward = new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians));
            Vector3 middle = target.transform.position;
            float height = Mathf.Max(0.8f, (target.GetTopPoint().y - middle.y) * 0.6f);
            transform.position = middle + (outward * (target.GetRadius() + Margin)) + (Vector3.up * height);
            // It faces the way it travels, so the bite shows from the side.
            transform.rotation = Quaternion.LookRotation(new Vector3(outward.z, 0f, -outward.x), Vector3.up);

            // Opens slowly, then snaps shut.
            float phase = Mathf.Repeat(Time.time * BitesPerSecond, 1f);
            float open = phase < 0.75f ? Mathf.SmoothStep(0f, 1f, phase / 0.75f) : 1f - Mathf.Clamp01((phase - 0.75f) / 0.1f);
            if (jaw != null)
            {
                jaw.localRotation = Quaternion.Euler(open * OpenDegrees, 0f, 0f);
            }
            head.localRotation = Quaternion.Euler(open * -12f, 0f, 0f);
        }
    }
}
