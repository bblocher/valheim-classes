using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Loads the custom CC0 Quaternius armored knight mesh (models/celestial_knight.obj)
    /// from disk at runtime into separable articulated body parts (torso, head, arm_l + shield,
    /// arm_r + sword, leg_l, leg_r) for procedural combat and gallop animations.
    /// Zero vanilla creature or humanoid prefabs are used.
    /// </summary>
    internal static class CelestialKnightLoader
    {
        internal sealed class KnightRig
        {
            internal GameObject Root;
            internal Transform Torso;
            internal Transform Head;
            internal Transform ArmL;
            internal Transform ArmR;
            internal Transform LegL;
            internal Transform LegR;
            internal Transform Sword;
            internal Transform Shield;
            internal readonly List<MeshRenderer> Renderers = new List<MeshRenderer>();
        }

        private static Dictionary<string, Mesh> cachedMeshes;
        private static Dictionary<string, Vector3> cachedPivots;
        private static bool loadAttempted;
        private static Texture2D cachedSkinTex;
        private static bool texAttempted;

        // Exact shoulder / neck / hip pivots in models/celestial_knight.obj space
        private static readonly Dictionary<string, Vector3> ExplicitPivots = new Dictionary<string, Vector3>
        {
            { "torso", new Vector3(0f, 1.50f, 0.05f) },
            { "head",  new Vector3(0f, 2.02f, 0.05f) },
            { "arm_l", new Vector3(-0.20f, 1.84f, 0.05f) },
            { "arm_r", new Vector3( 0.20f, 1.84f, 0.05f) },
            { "leg_l", new Vector3(-0.12f, 1.48f, 0.05f) },
            { "leg_r", new Vector3( 0.12f, 1.48f, 0.05f) },
        };

        internal static Texture2D LoadCelestialSkinTexture()
        {
            if (texAttempted)
            {
                return cachedSkinTex;
            }

            texAttempted = true;
            string path = CelestialAssetPaths.Find(Path.Combine("textures", "celestial_skin.png"));
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogWarning("Valheim Classes: missing celestial skin texture. Searched: " + CelestialAssetPaths.DescribeSearch(Path.Combine("textures", "celestial_skin.png")));
                return null;
            }

            try
            {
                byte[] data = File.ReadAllBytes(path);
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                System.Reflection.MethodInfo loadImg = typeof(ImageConversion).GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
                if (loadImg != null && (bool)loadImg.Invoke(null, new object[] { tex, data, false }))
                {
                    tex.wrapMode = TextureWrapMode.Repeat;
                    tex.filterMode = FilterMode.Bilinear;
                    cachedSkinTex = tex;
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: failed to load celestial skin texture: " + ex.Message);
            }

            return cachedSkinTex;
        }

        internal static KnightRig BuildKnight(Transform parent, Material mat)
        {
            EnsureLoaded();
            if (cachedMeshes == null || cachedMeshes.Count == 0)
            {
                return null;
            }

            KnightRig rig = new KnightRig();
            rig.Root = new GameObject("CelestialKnightRider");
            rig.Root.transform.SetParent(parent, false);
            rig.Root.transform.localPosition = Vector3.zero;
            rig.Root.transform.localRotation = Quaternion.identity;

            rig.Torso = MakePart(rig.Root.transform, "torso", mat, rig.Renderers);
            rig.Head = MakePart(rig.Torso != null ? rig.Torso : rig.Root.transform, "head", mat, rig.Renderers);
            rig.ArmL = MakePart(rig.Torso != null ? rig.Torso : rig.Root.transform, "arm_l", mat, rig.Renderers);
            rig.ArmR = MakePart(rig.Torso != null ? rig.Torso : rig.Root.transform, "arm_r", mat, rig.Renderers);
            rig.LegL = MakePart(rig.Root.transform, "leg_l", mat, rig.Renderers);
            rig.LegR = MakePart(rig.Root.transform, "leg_r", mat, rig.Renderers);

            // Attach sword to right arm and shield to left arm so swings and blocks move them cleanly!
            rig.Sword = MakePart(rig.ArmR != null ? rig.ArmR : rig.Root.transform, "sword", mat, rig.Renderers);
            rig.Shield = MakePart(rig.ArmL != null ? rig.ArmL : rig.Root.transform, "shield", mat, rig.Renderers);

            return rig;
        }

        private static Transform MakePart(Transform parent, string name, Material mat, List<MeshRenderer> renderers)
        {
            if (!cachedMeshes.TryGetValue(name, out Mesh mesh) || mesh == null)
            {
                return null;
            }

            Vector3 pivot = cachedPivots.TryGetValue(name, out Vector3 p) ? p : Vector3.zero;
            Vector3 parentWorldPivot = Vector3.zero;
            if (parent != null && cachedPivots.TryGetValue(parent.name, out Vector3 pp))
            {
                parentWorldPivot = pp;
            }

            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pivot - parentWorldPivot;
            go.transform.localRotation = Quaternion.identity;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            renderers.Add(mr);
            return go.transform;
        }

        private static void EnsureLoaded()
        {
            if (loadAttempted)
            {
                return;
            }

            loadAttempted = true;
            string path = CelestialAssetPaths.Find(Path.Combine("models", "celestial_knight.obj"));
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogWarning("Valheim Classes: missing knight model celestial_knight.obj. Searched: " + CelestialAssetPaths.DescribeSearch(Path.Combine("models", "celestial_knight.obj")));
                return;
            }

            try
            {
                LoadKnightFile(path);
            }
            catch (System.Exception ex)
            {
                cachedMeshes = null;
                Debug.LogWarning("Valheim Classes: failed to load celestial_knight.obj: " + ex.Message);
            }
        }

        private static void LoadKnightFile(string path)
        {
            List<Vector3> verts = new List<Vector3>(4096);
            List<Vector3> norms = new List<Vector3>(4096);
            Dictionary<string, List<int[]>> groups = new Dictionary<string, List<int[]>>();
            string current = "torso";
            groups[current] = new List<int[]>();

            CultureInfo inv = CultureInfo.InvariantCulture;
            using (StreamReader reader = new StreamReader(path))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length < 2)
                    {
                        continue;
                    }

                    if (line[0] == 'v' && line[1] == ' ')
                    {
                        string[] p = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length >= 4)
                        {
                            verts.Add(new Vector3(
                                float.Parse(p[1], inv),
                                float.Parse(p[2], inv),
                                float.Parse(p[3], inv)));
                        }
                    }
                    else if (line[0] == 'v' && line[1] == 'n' && line[2] == ' ')
                    {
                        string[] p = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length >= 4)
                        {
                            norms.Add(new Vector3(
                                float.Parse(p[1], inv),
                                float.Parse(p[2], inv),
                                float.Parse(p[3], inv)));
                        }
                    }
                    else if (line[0] == 'g' && line[1] == ' ')
                    {
                        current = line.Substring(2).Trim();
                        if (!groups.ContainsKey(current))
                        {
                            groups[current] = new List<int[]>();
                        }
                    }
                    else if (line[0] == 'f' && line[1] == ' ')
                    {
                        string[] p = line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length < 4)
                        {
                            continue;
                        }

                        int[] vi = new int[p.Length - 1];
                        int[] ni = new int[p.Length - 1];
                        for (int i = 1; i < p.Length; i++)
                        {
                            string[] tok = p[i].Split('/');
                            vi[i - 1] = int.Parse(tok[0], inv) - 1;
                            ni[i - 1] = tok.Length >= 3 && tok[2].Length > 0 ? int.Parse(tok[2], inv) - 1 : -1;
                        }

                        List<int[]> tris = groups[current];
                        for (int i = 1; i < vi.Length - 1; i++)
                        {
                            tris.Add(new[] { vi[0], ni[0], vi[i], ni[i], vi[i + 1], ni[i + 1] });
                        }
                    }
                }
            }

            cachedMeshes = new Dictionary<string, Mesh>();
            cachedPivots = new Dictionary<string, Vector3>();

            foreach (KeyValuePair<string, List<int[]>> kv in groups)
            {
                if (kv.Value.Count == 0)
                {
                    continue;
                }

                // Compute pivot: explicit anatomical pivot if defined, otherwise mesh centroid
                Vector3 pivot;
                if (!ExplicitPivots.TryGetValue(kv.Key, out pivot))
                {
                    Vector3 sum = Vector3.zero;
                    int cnt = 0;
                    foreach (int[] f in kv.Value)
                    {
                        sum += verts[f[0]] + verts[f[2]] + verts[f[4]];
                        cnt += 3;
                    }
                    pivot = cnt > 0 ? sum / cnt : Vector3.zero;
                }

                cachedPivots[kv.Key] = pivot;

                List<Vector3> outV = new List<Vector3>(kv.Value.Count * 3);
                List<Vector3> outN = new List<Vector3>(kv.Value.Count * 3);
                List<Vector2> outUv = new List<Vector2>(kv.Value.Count * 3);
                int[] outT = new int[kv.Value.Count * 3];
                Dictionary<long, int> map = new Dictionary<long, int>();

                int ti = 0;
                foreach (int[] f in kv.Value)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        int vIdx = f[k * 2];
                        int nIdx = f[k * 2 + 1];
                        long key = ((long)vIdx << 32) | (uint)(nIdx + 1);
                        if (!map.TryGetValue(key, out int idx))
                        {
                            idx = outV.Count;
                            map[key] = idx;
                            Vector3 pos = verts[vIdx] - pivot;
                            outV.Add(pos);
                            Vector3 nrm = (nIdx >= 0 && nIdx < norms.Count) ? norms[nIdx].normalized : Vector3.up;
                            outN.Add(nrm);
                            // Generate clean planar/cylindrical UVs for the celestial skin texture
                            outUv.Add(new Vector2(pos.x * 0.7f + pos.z * 0.7f + 0.5f, pos.y * 0.7f + 0.5f));
                        }

                        outT[ti++] = idx;
                    }
                }

                Mesh m = new Mesh();
                m.name = "CelestialKnight_" + kv.Key;
                m.vertices = outV.ToArray();
                m.normals = outN.ToArray();
                m.uv = outUv.ToArray();
                HorseObjLoader.ReverseWinding(outT);
                m.triangles = outT;
                m.RecalculateBounds();
                cachedMeshes[kv.Key] = m;
            }

            Debug.Log("Valheim Classes: celestial knight model loaded from " + path + " parts " + cachedMeshes.Count);
        }
    }
}
