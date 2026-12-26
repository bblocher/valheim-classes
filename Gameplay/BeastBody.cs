using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    // Builds the Beastlord's own creatures out of Valheim's: the snow leopard from the wolf, and the Primal Behemoth
    // from a bear carrying parts of all five animals. Everything added here is a bare transform or renderer under the
    // creature's own bones, so it animates with the body, has no collider or network record, and dies with it.
    // Numbers are in the space of each creature's prefab: +z forward, +y up.
    internal static class BeastBody
    {
        private const string Added = "vc_part";

        private static readonly Vector3[] TailPath =
        {
            // The root starts inside the rump, so the tail joins the body with no gap.
            new Vector3(0f, 0.92f, -0.40f), new Vector3(0f, 0.93f, -0.66f), new Vector3(0f, 0.90f, -0.86f), new Vector3(0f, 0.78f, -1.08f),
            new Vector3(0f, 0.62f, -1.30f), new Vector3(0f, 0.50f, -1.52f), new Vector3(0f, 0.47f, -1.74f),
            new Vector3(0f, 0.53f, -1.93f), new Vector3(0f, 0.66f, -2.05f), new Vector3(0f, 0.80f, -2.08f)
        };

        private static readonly float[] TailRadius = { 0.15f, 0.115f, 0.125f, 0.135f, 0.145f, 0.15f, 0.152f, 0.148f, 0.13f, 0.085f };
        private static readonly string[] HeadBones = { "Head", "Jaw", "Tongue", "Eye L", "Eye R", "L Cheek", "R Cheek", "L Ear", "R Ear" };

        private static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

        /// <summary>
        /// Turns a freshly spawned wolf into a snow leopard: cat head, heavy legs and paws, a long thick tail, and a painted coat.
        /// </summary>
        /// <param name="go">The creature.</param>
        /// <param name="prefab">Its wolf prefab, read for the rest pose.</param>
        internal static void Leopard(GameObject go, GameObject prefab)
        {
            SkinnedMeshRenderer body = Renderer(go, "M");
            SkinnedMeshRenderer source = Renderer(prefab, "M");
            if (body == null || source == null)
            {
                return;
            }

            Mesh cat = CatMesh(prefab, source);
            Material coat = Coat(source.sharedMaterial);
            if (cat != null)
            {
                body.sharedMesh = cat;
            }

            body.sharedMaterial = coat;

            // The long tail hangs from the wolf's own tail bones, so it swings with them.
            string[] names = { "Tail", "Tail1", "Tail2", "Tail3" };
            Transform[] bones = new Transform[names.Length];
            Matrix4x4[] binds = new Matrix4x4[names.Length];
            float[] along = new float[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                bones[i] = Find(go.transform, names[i]);
                Transform rest = Find(prefab.transform, names[i]);
                if (bones[i] == null || rest == null)
                {
                    return;
                }

                binds[i] = Rest(prefab, rest).inverse;
                along[i] = Rest(prefab, rest).GetColumn(3).z;
            }

            Mesh mesh = TailMesh();
            if (mesh == null)
            {
                return;
            }

            Vector3[] points = mesh.vertices;
            BoneWeight[] weights = new BoneWeight[points.Length];
            for (int v = 0; v < points.Length; v++)
            {
                int low = 0;
                while (low < names.Length - 2 && points[v].z < along[low + 1])
                {
                    low++;
                }

                float blend = Mathf.Clamp01(Mathf.InverseLerp(along[low], along[low + 1], points[v].z));
                weights[v].boneIndex0 = low;
                weights[v].weight0 = 1f - blend;
                weights[v].boneIndex1 = low + 1;
                weights[v].weight1 = blend;
            }

            Mesh skinned = UnityEngine.Object.Instantiate(mesh);
            skinned.boneWeights = weights;
            skinned.bindposes = binds;
            Skin(bones[0], "tail", skinned, bones, TailMaterial(source.sharedMaterial));
        }

        /// <summary>
        /// Builds the Primal Behemoth on a freshly spawned bear: a wolf head, snow leopard and Asksvin heads on the
        /// shoulders, a lox mane, horns, a glowing back ridge, a leopard tail, and spotted hindquarters.
        /// </summary>
        /// <param name="go">The creature.</param>
        /// <param name="prefab">Its bear prefab, read for the rest pose.</param>
        internal static void Chimera(GameObject go, GameObject prefab)
        {
            ZNetScene scene = ZNetScene.instance;
            GameObject wolf = scene != null ? scene.GetPrefab("Wolf") : null;
            GameObject lox = scene != null ? scene.GetPrefab("Lox") : null;
            GameObject asksvin = scene != null ? scene.GetPrefab("Asksvin") : null;
            if (wolf == null || lox == null || asksvin == null)
            {
                return;
            }

            // The bear's own head shrinks away into its neck. Its bones still move, and the new heads ride them.
            HideHead(go);
            SkinnedMeshRenderer wolfBody = Renderer(wolf, "M");
            if (wolfBody != null)
            {
                Material dark = Tinted("wolfhead", wolfBody.sharedMaterial, new Color(0.66f, 0.58f, 0.52f, 1f));
                Graft(go, prefab, wolf, "M", Keep("Neck", HeadBones), "Neck", new Vector3(0f, 1.78f, 1.00f), Vector3.zero, 2.3f,
                    null, new[] { dark }, delegate (string bone) { return bone == "Jaw" || bone == "Tongue" ? "Jaw" : bone == "Neck" ? "Neck" : "Head"; });

                // Snow leopard head, looking out from the left shoulder.
                Graft(go, prefab, wolf, "M", Keep("Neck", HeadBones), "Neck", new Vector3(-0.66f, 1.88f, 0.90f), new Vector3(-3f, -30f, 8f), 1.9f,
                    CatMesh(wolf, wolfBody), new[] { Coat(wolfBody.sharedMaterial) }, delegate (string bone) { return "Chest"; });
            }

            // Asksvin head and neck from the right shoulder.
            Graft(go, prefab, asksvin, "LavaNeck.001", new[] { "Neck1", "Neck2", "Head", "Jaw", "Waddle" }, "Neck1", new Vector3(0.60f, 1.96f, 0.84f),
                new Vector3(-30f, 30f, -4f), 0.86f, null, null, delegate (string bone) { return "Chest"; });

            // The lox's shaggy mane over the shoulders.
            Graft(go, prefab, lox, "Furr1", new[] { "Hair", "Neck", "Spine2", "Shoulder.l", "Shoulder.r" }, "Spine2", new Vector3(0f, 1.98f, 0.30f),
                new Vector3(4f, 0f, 0f), 0.70f, null, null, delegate (string bone) { return "Chest"; });

            SkinnedMeshRenderer asksvinBody = Renderer(asksvin, "LavaNeck.001");
            if (asksvinBody != null)
            {
                Ridge(go, prefab, asksvinBody.sharedMaterial);
            }

            if (wolfBody != null)
            {
                Horns(go, prefab, wolfBody.sharedMaterial);
                Mesh tail = TailMesh();
                if (tail != null)
                {
                    Matrix4x4 place = Matrix4x4.Translate(new Vector3(0f, 1.66f, -1.55f)) * Matrix4x4.Scale(Vector3.one * 1.75f) * Matrix4x4.Translate(-TailPath[0]);
                    Rigid(go, prefab, "Tail", "tail", tail, TailMaterial(wolfBody.sharedMaterial), place);
                }
            }

            SpotBear(go, prefab);
            go.AddComponent<BehemothAura>();
        }

        private static string[] Keep(string first, string[] rest)
        {
            string[] all = new string[rest.Length + 1];
            all[0] = first;
            Array.Copy(rest, 0, all, 1, rest.Length);
            return all;
        }

        private static void HideHead(GameObject go)
        {
            Transform neck = Find(go.transform, "Neck");
            if (neck == null)
            {
                return;
            }

            Transform sink = Child(neck, "sink");
            sink.localScale = Vector3.zero;
            SkinnedMeshRenderer[] renderers = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Transform[] bones = renderers[r].bones;
                bool changed = false;
                for (int i = 0; i < bones.Length; i++)
                {
                    string name = bones[i] != null ? bones[i].name : string.Empty;
                    if (name == "Head" || name == "Jaw" || name == "Nose" || name == "Ear.L" || name == "Ear.R")
                    {
                        bones[i] = sink;
                        changed = true;
                    }
                }

                if (changed)
                {
                    renderers[r].bones = bones;
                }
            }
        }

        // Draws only the wanted part of a donor's skin. Its kept bones are copied, at rest, under the host's bones;
        // every other bone becomes a point at the root of the part, so the rest of the donor folds away inside it.
        private static void Graft(GameObject go, GameObject prefab, GameObject donor, string meshName, string[] keep, string anchor,
            Vector3 target, Vector3 euler, float scale, Mesh mesh, Material[] skin, Func<string, string> hostFor)
        {
            SkinnedMeshRenderer source = Renderer(donor, meshName);
            Transform root = source != null ? Find(donor.transform, anchor) : null;
            if (root == null)
            {
                return;
            }

            Matrix4x4 place = Matrix4x4.TRS(target, Quaternion.Euler(euler), Vector3.one * scale)
                * Matrix4x4.Translate(-(Vector3)Rest(donor, root).GetColumn(3));
            Transform anchorHost = Find(go.transform, hostFor(anchor));
            Transform anchorRest = Find(prefab.transform, hostFor(anchor));
            if (anchorHost == null || anchorRest == null)
            {
                return;
            }

            Transform sink = Child(anchorHost, "sink");
            sink.localPosition = Rest(prefab, anchorRest).inverse.MultiplyPoint3x4(target);
            sink.localScale = Vector3.zero;

            Transform[] from = source.bones;
            Transform[] bones = new Transform[from.Length];
            for (int i = 0; i < from.Length; i++)
            {
                bones[i] = sink;
                if (from[i] == null || Array.IndexOf(keep, from[i].name) < 0)
                {
                    continue;
                }

                string hostName = hostFor(from[i].name);
                Transform host = Find(go.transform, hostName);
                Transform rest = Find(prefab.transform, hostName);
                if (host == null || rest == null)
                {
                    continue;
                }

                Transform bone = Child(host, from[i].name);
                Set(bone, Rest(prefab, rest).inverse * place * Rest(donor, from[i]));
                bones[i] = bone;
            }

            SkinnedMeshRenderer added = Skin(anchorHost, meshName, mesh != null ? mesh : source.sharedMesh, bones, source.sharedMaterial);
            added.sharedMaterials = skin != null ? skin : source.sharedMaterials;
        }

        // Obsidian-green plates with lit tips down the spine, wearing the Asksvin's hide.
        private static void Ridge(GameObject go, GameObject prefab, Material hide)
        {
            string[] host = { "Chest", "Spine_02", "Spine_02", "Spine_01", "Hip", "Hip" };
            float[] back = { 0f, -0.36f, -0.72f, -1.08f, -1.42f, -1.72f };
            // Sunk a little into the back so each plate grows out of the hide instead of sitting on it.
            float[] top = { 2.29f, 2.18f, 2.09f, 2.06f, 1.93f, 1.93f };
            float[] high = { 0.55f, 0.66f, 0.70f, 0.60f, 0.46f, 0.34f };
            Material glow = WizardSpire.Glow();
            for (int i = 0; i < host.Length; i++)
            {
                Vector3 foot = new Vector3(0f, top[i], back[i]);
                Matrix4x4 here = Matrix4x4.Translate(foot);
                Rigid(go, prefab, host[i], "plate", Plate(high[i], Color.white), hide, here);
                if (glow != null)
                {
                    Vector3 tip = new Vector3(0f, high[i] * 0.8f, -high[i] * 0.36f);
                    Rigid(go, prefab, host[i], "plate-tip", Plate(high[i] * 0.24f, new Color(0.35f, 0.95f, 0.9f, 1f)), glow, Matrix4x4.Translate(foot + tip));
                }
            }
        }

        private static Mesh Plate(float h, Color color)
        {
            float w = h * 0.22f;
            float l = h * 0.55f;
            Vector3[] corner =
            {
                new Vector3(-w, 0f, 0f), new Vector3(0f, 0f, l * 0.6f), new Vector3(w, 0f, 0f), new Vector3(0f, 0f, -l * 0.6f), new Vector3(0f, h, -h * 0.45f)
            };
            Vector2[] map = { new Vector2(0.2f, 0.2f), new Vector2(0.5f, 0.45f), new Vector2(0.8f, 0.2f), new Vector2(0.5f, 0.05f), new Vector2(0.5f, 0.7f) };
            int[] faces = { 0, 1, 4, 1, 2, 4, 2, 3, 4, 3, 0, 4 };
            List<Vector3> points = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<Color> colors = new List<Color>();
            List<int> tris = new List<int>();
            for (int i = 0; i < faces.Length; i++)
            {
                points.Add(corner[faces[i]]);
                uv.Add(map[faces[i]]);
                colors.Add(color);
                tris.Add(i);
            }

            return Build(points, uv, tris, colors);
        }

        // Two long ivory horns sweeping out and up behind the wolf's head.
        private static void Horns(GameObject go, GameObject prefab, Material source)
        {
            Material ivory;
            if (!materials.TryGetValue("horn", out ivory) || ivory == null)
            {
                Texture2D bone = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                bone.SetPixel(0, 0, new Color(0.84f, 0.78f, 0.67f, 1f));
                bone.Apply();
                ivory = Painted("horn", source, bone);
                if (ivory.HasProperty("_BumpMap"))
                {
                    ivory.SetTexture("_BumpMap", null);
                }
            }

            const int rings = 14;
            const int sides = 8;
            const float size = 1.05f;
            for (int side = -1; side <= 1; side += 2)
            {
                List<Vector3> centers = new List<Vector3>();
                for (int k = 0; k < rings; k++)
                {
                    float t = k / (float)(rings - 1);
                    centers.Add(size * new Vector3(side * ((0.75f * t) - (0.35f * t * t)), (0.08f * t) + (0.95f * t * t) - (0.2f * t * t * t),
                        (-0.42f * Mathf.Sin(t * 2.6f)) + (0.28f * t * t * t)));
                }

                float[] radius = new float[rings];
                for (int k = 0; k < rings; k++)
                {
                    radius[k] = (size * 0.12f * Mathf.Pow(1f - (k / (float)(rings - 1)), 0.8f)) + 0.004f;
                }

                Rigid(go, prefab, "Head", "horn", Tube(centers, radius, sides), ivory, Matrix4x4.Translate(new Vector3(side * 0.30f, 2.20f, 1.62f)));
            }
        }

        private static Mesh Tube(List<Vector3> centers, float[] radius, int sides)
        {
            List<Vector3> points = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<int> tris = new List<int>();
            int rings = centers.Count;
            for (int k = 0; k < rings; k++)
            {
                Vector3 along = (centers[Mathf.Min(k + 1, rings - 1)] - centers[Mathf.Max(k - 1, 0)]).normalized;
                Vector3 first = Vector3.Cross(along, Mathf.Abs(along.x) > 0.9f ? Vector3.forward : Vector3.right).normalized;
                Vector3 second = Vector3.Cross(along, first);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    points.Add(centers[k] + (((Mathf.Cos(a) * first) + (Mathf.Sin(a) * second)) * radius[k]));
                    uv.Add(new Vector2(s / (float)sides, k / (float)(rings - 1)));
                }
            }

            for (int k = 0; k < rings - 1; k++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int a = (k * (sides + 1)) + s;
                    int b = a + sides + 1;
                    Face(points, tris, centers[k], a, a + 1, b);
                    Face(points, tris, centers[k], a + 1, b + 1, b);
                }
            }

            int tip = points.Count;
            Vector3 end = (centers[rings - 1] - centers[rings - 2]).normalized;
            points.Add(centers[rings - 1] + (end * radius[rings - 1] * 0.9f));
            uv.Add(new Vector2(0.5f, 1f));
            for (int s = 0; s < sides; s++)
            {
                int a = ((rings - 1) * (sides + 1)) + s;
                Face(points, tris, centers[rings - 2], a, a + 1, tip);
            }

            return Build(points, uv, tris, null);
        }

        // Winds each face so it shows from outside the tube.
        private static void Face(List<Vector3> points, List<int> tris, Vector3 inside, int a, int b, int c)
        {
            Vector3 normal = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
            bool outward = Vector3.Dot(normal, ((points[a] + points[b] + points[c]) / 3f) - inside) >= 0f;
            tris.Add(a);
            tris.Add(outward ? b : c);
            tris.Add(outward ? c : b);
        }

        private static Mesh Build(List<Vector3> points, List<Vector2> uv, List<int> tris, List<Color> colors)
        {
            Mesh mesh = new Mesh();
            mesh.name = Added;
            mesh.SetVertices(points);
            mesh.SetUVs(0, uv);
            if (colors != null)
            {
                mesh.SetColors(colors);
            }

            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh TailMesh()
        {
            Mesh cached;
            if (meshes.TryGetValue("tail", out cached) && cached != null)
            {
                return cached;
            }

            const int rings = 30;
            List<Vector3> centers = new List<Vector3>();
            float[] radius = new float[rings];
            int last = TailPath.Length - 1;
            for (int k = 0; k < rings; k++)
            {
                float s = k / (float)(rings - 1) * last;
                int i = Mathf.Min((int)s, last - 1);
                float t = s - i;
                Vector3 p0 = TailPath[Mathf.Max(i - 1, 0)];
                Vector3 p1 = TailPath[i];
                Vector3 p2 = TailPath[i + 1];
                Vector3 p3 = TailPath[Mathf.Min(i + 2, last)];
                centers.Add(0.5f * ((2f * p1) + ((p2 - p0) * t) + (((2f * p0) - (5f * p1) + (4f * p2) - p3) * t * t) + (((3f * p1) - p0 - (3f * p2) + p3) * t * t * t)));
                radius[k] = Mathf.Lerp(TailRadius[i], TailRadius[i + 1], t);
            }

            Mesh mesh = Tube(centers, radius, 12);
            meshes["tail"] = mesh;
            return mesh;
        }

        // The wolf's own skin, reshaped at rest into a cat: short muzzle, small round ears, thick legs and paws,
        // and the bushy wolf tail drawn in so the long one covers it.
        private static Mesh CatMesh(GameObject prefab, SkinnedMeshRenderer source)
        {
            Mesh cached;
            if (meshes.TryGetValue("cat", out cached) && cached != null)
            {
                return cached;
            }

            Mesh wolf = source.sharedMesh;
            if (wolf == null || !wolf.isReadable)
            {
                return null;
            }

            Transform[] bones = source.bones;
            Matrix4x4[] binds = wolf.bindposes;
            BoneWeight[] weights = wolf.boneWeights;
            Vector3[] points = wolf.vertices;
            if (bones.Length != binds.Length || weights.Length != points.Length)
            {
                return null;
            }

            Matrix4x4[] pose = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                pose[i] = Rest(prefab, bones[i]) * binds[i];
            }

            Matrix4x4[] skin = new Matrix4x4[points.Length];
            Vector3[] at = new Vector3[points.Length];
            for (int v = 0; v < points.Length; v++)
            {
                BoneWeight w = weights[v];
                Matrix4x4 m = new Matrix4x4();
                for (int e = 0; e < 16; e++)
                {
                    m[e] = (pose[w.boneIndex0][e] * w.weight0) + (pose[w.boneIndex1][e] * w.weight1)
                        + (pose[w.boneIndex2][e] * w.weight2) + (pose[w.boneIndex3][e] * w.weight3);
                }

                skin[v] = m;
                at[v] = m.MultiplyPoint3x4(points[v]);
            }

            Vector3 head = Joint(prefab, "Head");
            float muzzle = head.z + 0.13f;
            float[] onHead = Weigh(bones, weights, HeadBones);
            for (int v = 0; v < at.Length; v++)
            {
                at[v].z -= onHead[v] * Mathf.Max(0f, at[v].z - muzzle) * 0.52f;
                at[v].x *= 1f + (onHead[v] * (0.14f + (0.10f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(muzzle, muzzle + 0.2f, at[v].z)))));
            }

            string[] ears = { "L Ear", "R Ear" };
            for (int e = 0; e < ears.Length; e++)
            {
                float[] onEar = Weigh(bones, weights, ears[e]);
                Vector3 foot = Joint(prefab, ears[e]);
                for (int v = 0; v < at.Length; v++)
                {
                    Vector3 d = at[v] - foot;
                    at[v] += onEar[v] * (Vector3.Scale(d, new Vector3(1.2f, 0.42f, 1.05f)) - d);
                }
            }

            string[] sides = { "L", "R" };
            float[] thick = { 1.18f, 1.38f, 1.42f };
            for (int s = 0; s < sides.Length; s++)
            {
                string[][] chains =
                {
                    new[] { " UpperArm", " Forearm", " Hand", " Hand_end" },
                    new[] { " Calf", " HorseLink", " Foot", " Foot_end" }
                };
                for (int c = 0; c < chains.Length; c++)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        float[] on = Weigh(bones, weights, sides[s] + chains[c][k]);
                        Vector3 a = Joint(prefab, sides[s] + chains[c][k]);
                        Vector3 ab = Joint(prefab, sides[s] + chains[c][k + 1]) - a;
                        for (int v = 0; v < at.Length; v++)
                        {
                            float t = Mathf.Clamp01(Vector3.Dot(at[v] - a, ab) / (ab.sqrMagnitude + 0.000000001f));
                            Vector3 d = at[v] - (a + (ab * t));
                            d.y = 0f;
                            at[v] += d * (on[v] * (thick[k] - 1f));
                        }
                    }
                }
            }

            float[] bush = Weigh(bones, weights, "Tail1", "Tail2", "Tail3");
            float[] base_ = Weigh(bones, weights, "Tail");
            Vector3 root = Joint(prefab, "Tail");
            float level = Joint(prefab, "Tail1").y;
            for (int v = 0; v < at.Length; v++)
            {
                float pull = Mathf.Clamp01(bush[v] + (0.6f * base_[v] * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.2f, root.z - at[v].z))));
                Vector3 axis = new Vector3(0f, level, Mathf.Max(at[v].z, root.z - 0.25f));
                at[v] += (axis - at[v]) * (pull * 0.93f);
                points[v] = skin[v].inverse.MultiplyPoint3x4(at[v]);
            }

            Mesh cat = UnityEngine.Object.Instantiate(wolf);
            cat.name = "vc_snow_leopard";
            cat.vertices = points;
            cat.RecalculateBounds();
            meshes["cat"] = cat;
            return cat;
        }

        private static float[] Weigh(Transform[] bones, BoneWeight[] weights, params string[] names)
        {
            bool[] wanted = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                wanted[i] = bones[i] != null && Array.IndexOf(names, bones[i].name) >= 0;
            }

            float[] total = new float[weights.Length];
            for (int v = 0; v < weights.Length; v++)
            {
                BoneWeight w = weights[v];
                total[v] = (wanted[w.boneIndex0] ? w.weight0 : 0f) + (wanted[w.boneIndex1] ? w.weight1 : 0f)
                    + (wanted[w.boneIndex2] ? w.weight2 : 0f) + (wanted[w.boneIndex3] ? w.weight3 : 0f);
            }

            return total;
        }

        private static Vector3 Joint(GameObject prefab, string name)
        {
            Transform bone = Find(prefab.transform, name);
            return bone != null ? (Vector3)Rest(prefab, bone).GetColumn(3) : Vector3.zero;
        }

        // Where a transform sits inside its prefab, before any animation.
        private static Matrix4x4 Rest(GameObject prefab, Transform t)
        {
            return prefab.transform.worldToLocalMatrix * t.localToWorldMatrix;
        }

        // Every bone here is scaled evenly, so position, turn, and size carry the whole placement.
        private static void Set(Transform t, Matrix4x4 m)
        {
            t.localPosition = m.GetColumn(3);
            t.localRotation = Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1));
            t.localScale = new Vector3(((Vector3)m.GetColumn(0)).magnitude, ((Vector3)m.GetColumn(1)).magnitude, ((Vector3)m.GetColumn(2)).magnitude);
        }

        // The creature's own bones only. Added pieces carry a prefix, so nothing looking for "Head" finds them.
        private static Transform Find(Transform root, string name)
        {
            if (root.name == name)
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = Find(root.GetChild(i), name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static Transform Child(Transform parent, string name)
        {
            GameObject child = new GameObject(Added + "-" + name);
            child.layer = parent.gameObject.layer;
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        private static SkinnedMeshRenderer Skin(Transform parent, string name, Mesh mesh, Transform[] bones, Material material)
        {
            SkinnedMeshRenderer added = Child(parent, name).gameObject.AddComponent<SkinnedMeshRenderer>();
            added.sharedMesh = mesh;
            added.bones = bones;
            added.rootBone = bones[0];
            added.sharedMaterial = material;
            added.updateWhenOffscreen = true;
            return added;
        }

        private static void Rigid(GameObject go, GameObject prefab, string bone, string name, Mesh mesh, Material material, Matrix4x4 place)
        {
            Transform host = Find(go.transform, bone);
            Transform rest = Find(prefab.transform, bone);
            if (host == null || rest == null)
            {
                return;
            }

            Transform part = Child(host, name);
            Set(part, Rest(prefab, rest).inverse * place);
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static SkinnedMeshRenderer Renderer(GameObject go, string name)
        {
            SkinnedMeshRenderer[] all = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == name)
                {
                    return all[i];
                }
            }

            return null;
        }

        private static Material Painted(string key, Material source, Texture texture)
        {
            Material made = new Material(source);
            made.name = "vc_" + key;
            made.mainTexture = texture;
            if (made.HasProperty("_Color"))
            {
                made.color = Color.white;
            }

            if (made.HasProperty("_EmissionColor"))
            {
                made.SetColor("_EmissionColor", Color.black);
            }

            materials[key] = made;
            return made;
        }

        private static Material Coat(Material source)
        {
            Material made;
            if (materials.TryGetValue("coat", out made) && made != null)
            {
                return made;
            }

            Texture2D fur = Load("snowleopard_coat");
            return fur != null ? Painted("coat", source, fur) : source;
        }

        private static Material TailMaterial(Material source)
        {
            Material made;
            if (materials.TryGetValue("tail", out made) && made != null)
            {
                return made;
            }

            Texture2D fur = Load("snowleopard_tail");
            if (fur == null)
            {
                return source;
            }

            made = Painted("tail", source, fur);
            if (made.HasProperty("_BumpMap"))
            {
                made.SetTexture("_BumpMap", null);
            }

            return made;
        }

        private static Material Tinted(string key, Material source, Color tint)
        {
            Material made;
            if (materials.TryGetValue(key, out made) && made != null)
            {
                return made;
            }

            made = new Material(source);
            made.name = "vc_" + key;
            if (made.HasProperty("_Color"))
            {
                made.color = tint;
            }

            materials[key] = made;
            return made;
        }

        // Snow leopard rosettes laid over the bear's own hide on the hindquarters.
        private static void SpotBear(GameObject go, GameObject prefab)
        {
            SkinnedMeshRenderer body = Renderer(go, "Asora");
            if (body == null || body.sharedMaterial == null || body.sharedMaterial.mainTexture == null)
            {
                return;
            }

            Material made;
            if (!materials.TryGetValue("bear", out made) || made == null)
            {
                Texture2D spots = Load("chimera_spots");
                if (spots == null)
                {
                    return;
                }

                // The game's texture cannot be read directly, so copy it through the graphics card.
                const int size = 512;
                RenderTexture copy = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
                RenderTexture before = RenderTexture.active;
                Graphics.Blit(body.sharedMaterial.mainTexture, copy);
                RenderTexture.active = copy;
                Texture2D hide = new Texture2D(size, size, TextureFormat.RGBA32, true);
                hide.ReadPixels(new Rect(0f, 0f, size, size), 0, 0);
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(copy);
                Color[] pixels = hide.GetPixels();
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        Color over = spots.GetPixelBilinear((x + 0.5f) / size, (y + 0.5f) / size);
                        Color under = pixels[(y * size) + x];
                        float light = 0.55f + ((under.r + under.g + under.b) / 3f);
                        pixels[(y * size) + x] = new Color(Mathf.Lerp(under.r, over.r * light, over.a), Mathf.Lerp(under.g, over.g * light, over.a),
                            Mathf.Lerp(under.b, over.b * light, over.a), under.a);
                    }
                }

                hide.SetPixels(pixels);
                hide.filterMode = FilterMode.Point;
                hide.Apply(true);
                made = new Material(body.sharedMaterial);
                made.name = "vc_bear";
                made.mainTexture = hide;
                materials["bear"] = made;
            }

            body.sharedMaterial = made;
        }

        private static Texture2D Load(string name)
        {
            Texture2D texture;
            if (textures.TryGetValue(name, out texture) && texture != null)
            {
                return texture;
            }

            string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string path = Path.Combine(folder ?? string.Empty, "textures", name + ".png");
            if (!File.Exists(path))
            {
                return null;
            }

            texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!SkillIcons.TryLoadImage(texture, File.ReadAllBytes(path)))
            {
                return null;
            }

            texture.name = name;
            textures[name] = texture;
            return texture;
        }
    }

    // A slow drift of embers around the Primal Behemoth and a low light. It lives on the creature and goes with it.
    internal sealed class BehemothAura : MonoBehaviour
    {
        private const int Motes = 14;

        private readonly List<LineRenderer> motes = new List<LineRenderer>();
        private GameObject root;

        private void Start()
        {
            Material material = WizardSpire.Glow();
            if (material == null)
            {
                return;
            }

            root = new GameObject("vc_part-aura");
            root.transform.SetParent(transform, false);
            for (int i = 0; i < Motes; i++)
            {
                GameObject go = new GameObject("vc_part-ember");
                go.transform.SetParent(root.transform, false);
                LineRenderer line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = material;
                line.positionCount = 2;
                line.widthMultiplier = 0.07f;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                motes.Add(line);
            }

            Light glow = root.AddComponent<Light>();
            glow.color = new Color(1f, 0.55f, 0.2f);
            glow.range = 6f;
            glow.intensity = 1.1f;
        }

        private void Update()
        {
            for (int i = 0; i < motes.Count; i++)
            {
                float climb = Mathf.Repeat((Time.time * 0.3f) + (i / (float)Motes), 1f);
                float angle = (i * 2.4f) + (Time.time * 0.5f);
                Vector3 at = transform.position + new Vector3(Mathf.Cos(angle) * 2.1f, 0.3f + (3.2f * climb), Mathf.Sin(angle) * 2.1f);
                motes[i].SetPosition(0, at);
                motes[i].SetPosition(1, at + (Vector3.up * 0.14f));
                Color color = new Color(1f, 0.45f + (0.3f * climb), 0.15f, Mathf.Sin(Mathf.PI * climb) * 0.8f);
                motes[i].startColor = color;
                motes[i].endColor = color;
            }

            if (root != null)
            {
                root.transform.position = transform.position + (Vector3.up * 2f);
            }
        }
    }
}
