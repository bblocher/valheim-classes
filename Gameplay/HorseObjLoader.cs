using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Loads the loose CC0 horse OBJ mesh (models/celestial_horse.obj) at runtime
    /// with separable body and four leg groups for procedural galloping.
    /// </summary>
    internal static class HorseObjLoader
    {
        internal sealed class PartData
        {
            public Mesh Mesh;
            public Vector3 Pivot;
        }

        internal sealed class HorseMeshSet
        {
            public PartData Body;
            public PartData LegFL;
            public PartData LegFR;
            public PartData LegBL;
            public PartData LegBR;
        }

        internal sealed class HorseRig
        {
            public Transform Root;
            public Transform Body;
            public Transform LegFL;
            public Transform LegFR;
            public Transform LegBL;
            public Transform LegBR;
        }

        private static HorseMeshSet cached;
        private static bool attempted;

        internal static HorseMeshSet Load()
        {
            if (attempted)
            {
                return cached;
            }

            attempted = true;
            try
            {
                string path = CelestialAssetPaths.Find(Path.Combine("models", "celestial_horse.obj"));
                if (string.IsNullOrEmpty(path))
                {
                    Debug.LogWarning("Valheim Classes: missing horse model celestial_horse.obj. Searched: " + CelestialAssetPaths.DescribeSearch(Path.Combine("models", "celestial_horse.obj")));
                    return null;
                }

                cached = ParseObj(path);
                int parts = 0;
                if (cached != null)
                {
                    if (cached.Body != null && cached.Body.Mesh != null) parts++;
                    if (cached.LegFL != null && cached.LegFL.Mesh != null) parts++;
                    if (cached.LegFR != null && cached.LegFR.Mesh != null) parts++;
                    if (cached.LegBL != null && cached.LegBL.Mesh != null) parts++;
                    if (cached.LegBR != null && cached.LegBR.Mesh != null) parts++;
                }

                Debug.Log("Valheim Classes: celestial horse model loaded from " + path + " parts " + parts);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes: failed to load celestial_horse.obj: " + ex.Message);
                cached = null;
            }

            return cached;
        }

        internal static HorseRig BuildHorse(Transform parent, Material mat)
        {
            HorseMeshSet set = Load();
            if (set == null || set.Body == null || set.Body.Mesh == null)
            {
                return null;
            }

            GameObject root = new GameObject("vc_celestial_horse");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            HorseRig rig = new HorseRig();
            rig.Root = root.transform;
            rig.Body = MakePart(root.transform, "body", set.Body, mat);
            rig.LegFL = MakePart(rig.Body != null ? rig.Body : root.transform, "leg_fl", set.LegFL, mat);
            rig.LegFR = MakePart(rig.Body != null ? rig.Body : root.transform, "leg_fr", set.LegFR, mat);
            rig.LegBL = MakePart(rig.Body != null ? rig.Body : root.transform, "leg_bl", set.LegBL, mat);
            rig.LegBR = MakePart(rig.Body != null ? rig.Body : root.transform, "leg_br", set.LegBR, mat);
            return rig;
        }

        private static Transform MakePart(Transform parent, string name, PartData part, Material mat)
        {
            if (part == null || part.Mesh == null)
            {
                return null;
            }

            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = part.Pivot;
            go.transform.localRotation = Quaternion.identity;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = part.Mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private struct FaceCorner
        {
            public int V;
            public int N;
        }

        private static HorseMeshSet ParseObj(string path)
        {
            List<Vector3> verts = new List<Vector3>(4500);
            List<Vector3> norms = new List<Vector3>(4500);
            Dictionary<string, List<FaceCorner>> groups = new Dictionary<string, List<FaceCorner>>(StringComparer.Ordinal);
            string current = "body";
            groups[current] = new List<FaceCorner>();

            using (StreamReader reader = new StreamReader(path))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length < 2 || line[0] == '#')
                    {
                        continue;
                    }

                    if (line.StartsWith("v ", StringComparison.Ordinal))
                    {
                        string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 4)
                        {
                            verts.Add(new Vector3(ParseF(parts[1]), ParseF(parts[2]), ParseF(parts[3])));
                        }
                    }
                    else if (line.StartsWith("vn ", StringComparison.Ordinal))
                    {
                        string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 4)
                        {
                            norms.Add(new Vector3(ParseF(parts[1]), ParseF(parts[2]), ParseF(parts[3])));
                        }
                    }
                    else if (line.StartsWith("g ", StringComparison.Ordinal))
                    {
                        current = line.Substring(2).Trim();
                        if (string.IsNullOrEmpty(current))
                        {
                            current = "body";
                        }

                        if (!groups.ContainsKey(current))
                        {
                            groups[current] = new List<FaceCorner>();
                        }
                    }
                    else if (line.StartsWith("f ", StringComparison.Ordinal))
                    {
                        string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 4)
                        {
                            continue;
                        }

                        List<FaceCorner> list = groups[current];
                        FaceCorner c0 = ParseCorner(parts[1], verts.Count, norms.Count);
                        for (int i = 2; i + 1 < parts.Length; i++)
                        {
                            FaceCorner c1 = ParseCorner(parts[i], verts.Count, norms.Count);
                            FaceCorner c2 = ParseCorner(parts[i + 1], verts.Count, norms.Count);
                            list.Add(c0);
                            list.Add(c1);
                            list.Add(c2);
                        }
                    }
                }
            }

            HorseMeshSet set = new HorseMeshSet();
            set.Body = BuildPart("body", groups, verts, norms, false, 0f);
            set.LegFL = BuildPart("leg_fl", groups, verts, norms, true, 0.14f);
            set.LegFR = BuildPart("leg_fr", groups, verts, norms, true, 0.14f);
            set.LegBL = BuildPart("leg_bl", groups, verts, norms, true, 0.28f);
            set.LegBR = BuildPart("leg_br", groups, verts, norms, true, 0.28f);
            return set;
        }

        private static PartData BuildPart(
            string name,
            Dictionary<string, List<FaceCorner>> groups,
            List<Vector3> verts,
            List<Vector3> norms,
            bool useTopPivot,
            float pivotInsetY)
        {
            List<FaceCorner> corners;
            if (!groups.TryGetValue(name, out corners) || corners.Count < 3)
            {
                return null;
            }

            Vector3 pivot = Vector3.zero;
            if (useTopPivot)
            {
                float minX = float.MaxValue, maxX = float.MinValue;
                float maxY = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                for (int i = 0; i < corners.Count; i++)
                {
                    Vector3 v = verts[corners[i].V];
                    if (v.x < minX) minX = v.x;
                    if (v.x > maxX) maxX = v.x;
                    if (v.y > maxY) maxY = v.y;
                    if (v.z < minZ) minZ = v.z;
                    if (v.z > maxZ) maxZ = v.z;
                }

                pivot = new Vector3((minX + maxX) * 0.5f, maxY - pivotInsetY, (minZ + maxZ) * 0.5f);
            }

            Dictionary<long, int> map = new Dictionary<long, int>(corners.Count);
            List<Vector3> outV = new List<Vector3>(corners.Count);
            List<Vector3> outN = new List<Vector3>(corners.Count);
            int[] tris = new int[corners.Count];
            bool hasNorms = norms.Count > 0;

            for (int i = 0; i < corners.Count; i++)
            {
                FaceCorner c = corners[i];
                long key = (((long)c.V) << 32) | (uint)(c.N + 1);
                int idx;
                if (!map.TryGetValue(key, out idx))
                {
                    idx = outV.Count;
                    map[key] = idx;
                    outV.Add(verts[c.V] - pivot);
                    if (hasNorms && c.N >= 0 && c.N < norms.Count)
                    {
                        outN.Add(norms[c.N]);
                    }
                    else
                    {
                        outN.Add(Vector3.up);
                    }
                }

                tris[i] = idx;
            }

            Mesh mesh = new Mesh();
            mesh.name = "vc_horse_" + name;
            mesh.SetVertices(outV);
            if (hasNorms)
            {
                mesh.SetNormals(outN);
            }

            ReverseWinding(tris);
            mesh.SetTriangles(tris, 0);
            if (!hasNorms)
            {
                mesh.RecalculateNormals();
            }

            mesh.RecalculateBounds();
            return new PartData { Mesh = mesh, Pivot = pivot };
        }

        internal static void ReverseWinding(int[] tris)
        {
            if (tris == null)
            {
                return;
            }

            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int tmp = tris[i + 1];
                tris[i + 1] = tris[i + 2];
                tris[i + 2] = tmp;
            }
        }

        private static FaceCorner ParseCorner(string token, int vCount, int nCount)
        {
            string[] seg = token.Split('/');
            int v = int.Parse(seg[0], CultureInfo.InvariantCulture);
            v = v < 0 ? vCount + v : v - 1;
            int n = -1;
            if (seg.Length >= 3 && !string.IsNullOrEmpty(seg[2]))
            {
                n = int.Parse(seg[2], CultureInfo.InvariantCulture);
                n = n < 0 ? nCount + n : n - 1;
            }

            return new FaceCorner { V = v, N = n };
        }

        private static float ParseF(string s)
        {
            return float.Parse(s, CultureInfo.InvariantCulture);
        }
    }
}
