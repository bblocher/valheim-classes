using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Loads compact binary vertex-animation clips (.vca, magic "VCVA" v1) baked from
    /// Quaternius CC0 skinned GLB animations and interpolates positions, normals, and
    /// view-dependent ghostly Fresnel vertex colors at runtime.
    /// </summary>
    internal static class CelestialVertexAnim
    {
        internal sealed class Clip
        {
            public string Name;
            public int VertexCount;
            public int TriCount;
            public int FrameCount;
            public float Duration;
            public bool Loop;
            public int[] Triangles;
            public Vector2[] Uvs;
            public Vector3[][] FrameVerts;
            public Vector3[][] FrameNorms;
            public Bounds Bounds;
        }

        internal sealed class HorseClipSet
        {
            public Clip Gallop;
            public Clip Walk;
            public Clip Idle;
            public Clip Attack;
        }

        internal sealed class KnightClipSet
        {
            public Clip Ride;
            public Clip Attack;
        }

        private static readonly Dictionary<string, Clip> Cache = new Dictionary<string, Clip>(StringComparer.Ordinal);
        private static HorseClipSet cachedHorse;
        private static bool horseAttempted;
        private static KnightClipSet cachedKnight;
        private static bool knightAttempted;

        internal static HorseClipSet LoadHorseClips()
        {
            if (horseAttempted)
            {
                return cachedHorse;
            }

            horseAttempted = true;
            Clip gallop = LoadClip("celestial_horse_gallop.vca");
            Clip walk = LoadClip("celestial_horse_walk.vca");
            Clip idle = LoadClip("celestial_horse_idle.vca");
            Clip attack = LoadClip("celestial_horse_attack.vca");

            if (gallop == null || walk == null || idle == null)
            {
                Debug.LogWarning("Valheim Classes: horse vertex-animation clips incomplete; falling back to rigid horse model.");
                cachedHorse = null;
                return null;
            }

            cachedHorse = new HorseClipSet
            {
                Gallop = gallop,
                Walk = walk,
                Idle = idle,
                Attack = attack ?? idle,
            };
            Debug.Log("Valheim Classes: celestial horse vertex clips loaded (gallop=" + gallop.FrameCount
                + "f walk=" + walk.FrameCount + "f idle=" + idle.FrameCount + "f attack=" + cachedHorse.Attack.FrameCount + "f)");
            return cachedHorse;
        }

        internal static KnightClipSet LoadKnightClips()
        {
            if (knightAttempted)
            {
                return cachedKnight;
            }

            knightAttempted = true;
            Clip ride = LoadClip("celestial_knight_ride.vca");
            Clip attack = LoadClip("celestial_knight_attack.vca");

            if (ride == null || attack == null)
            {
                Debug.LogWarning("Valheim Classes: knight vertex-animation clips incomplete; falling back to rigid knight model.");
                cachedKnight = null;
                return null;
            }

            cachedKnight = new KnightClipSet
            {
                Ride = ride,
                Attack = attack,
            };
            Debug.Log("Valheim Classes: celestial knight vertex clips loaded (ride=" + ride.FrameCount
                + "f attack=" + attack.FrameCount + "f)");
            return cachedKnight;
        }

        internal static Clip LoadClip(string fileName)
        {
            if (Cache.TryGetValue(fileName, out Clip existing))
            {
                return existing;
            }

            string rel = Path.Combine("models", fileName);
            string path = CelestialAssetPaths.Find(rel);
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogWarning("Valheim Classes: missing vertex animation clip " + fileName + ". Searched: " + CelestialAssetPaths.DescribeSearch(rel));
                Cache[fileName] = null;
                return null;
            }

            try
            {
                Clip clip = ReadVca(path, fileName);
                Cache[fileName] = clip;
                return clip;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes: failed to load " + fileName + ": " + ex.Message);
                Cache[fileName] = null;
                return null;
            }
        }

        internal static Clip ReadVca(string path, string name)
        {
            using (FileStream fs = File.OpenRead(path))
            using (BinaryReader br = new BinaryReader(fs))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != (byte)'V' || magic[1] != (byte)'C' || magic[2] != (byte)'V' || magic[3] != (byte)'A')
                {
                    throw new InvalidDataException("Invalid VCVA magic");
                }

                int version = br.ReadInt32();
                if (version != 1)
                {
                    throw new InvalidDataException("Unsupported VCVA version " + version);
                }

                int vCount = br.ReadInt32();
                int triCount = br.ReadInt32();
                int frameCount = br.ReadInt32();
                float duration = br.ReadSingle();
                bool loop = br.ReadByte() != 0;

                float minX = br.ReadSingle();
                float minY = br.ReadSingle();
                float minZ = br.ReadSingle();
                float maxX = br.ReadSingle();
                float maxY = br.ReadSingle();
                float maxZ = br.ReadSingle();
                float spanX = maxX - minX;
                float spanY = maxY - minY;
                float spanZ = maxZ - minZ;

                int idxCount = triCount * 3;
                int[] tris = new int[idxCount];
                byte[] triBytes = br.ReadBytes(idxCount * 4);
                Buffer.BlockCopy(triBytes, 0, tris, 0, triBytes.Length);

                Vector2[] uvs = new Vector2[vCount];
                byte[] uvBytes = br.ReadBytes(vCount * 8);
                for (int i = 0; i < vCount; i++)
                {
                    float u = BitConverter.ToSingle(uvBytes, i * 8);
                    float v = BitConverter.ToSingle(uvBytes, i * 8 + 4);
                    uvs[i] = new Vector2(u, v);
                }

                Vector3[][] fVerts = new Vector3[frameCount][];
                Vector3[][] fNorms = new Vector3[frameCount][];
                int posByteLen = vCount * 6;
                int nrmByteLen = vCount * 3;
                const float InvPos = 1f / 32767f;
                const float InvNrm = 1f / 127f;

                for (int fi = 0; fi < frameCount; fi++)
                {
                    byte[] pb = br.ReadBytes(posByteLen);
                    byte[] nb = br.ReadBytes(nrmByteLen);
                    Vector3[] vs = new Vector3[vCount];
                    Vector3[] ns = new Vector3[vCount];

                    for (int vi = 0; vi < vCount; vi++)
                    {
                        int po = vi * 6;
                        short qx = (short)(pb[po] | (pb[po + 1] << 8));
                        short qy = (short)(pb[po + 2] | (pb[po + 3] << 8));
                        short qz = (short)(pb[po + 4] | (pb[po + 5] << 8));
                        vs[vi] = new Vector3(
                            minX + (qx * InvPos * 0.5f + 0.5f) * spanX,
                            minY + (qy * InvPos * 0.5f + 0.5f) * spanY,
                            minZ + (qz * InvPos * 0.5f + 0.5f) * spanZ);

                        int no = vi * 3;
                        ns[vi] = new Vector3(
                            ((sbyte)nb[no]) * InvNrm,
                            ((sbyte)nb[no + 1]) * InvNrm,
                            ((sbyte)nb[no + 2]) * InvNrm);
                    }

                    fVerts[fi] = vs;
                    fNorms[fi] = ns;
                }

                Bounds bounds = new Bounds();
                bounds.SetMinMax(new Vector3(minX, minY, minZ), new Vector3(maxX, maxY, maxZ));

                return new Clip
                {
                    Name = name,
                    VertexCount = vCount,
                    TriCount = triCount,
                    FrameCount = frameCount,
                    Duration = Mathf.Max(0.1f, duration),
                    Loop = loop,
                    Triangles = tris,
                    Uvs = uvs,
                    FrameVerts = fVerts,
                    FrameNorms = fNorms,
                    Bounds = bounds,
                };
            }
        }

        internal static void SampleInto(Clip clip, float normalizedTime, Vector3[] outVerts, Vector3[] outNorms)
        {
            if (clip == null || clip.FrameCount <= 0)
            {
                return;
            }

            int fc = clip.FrameCount;
            int f0;
            int f1;
            float frac;

            if (clip.Loop)
            {
                float u = normalizedTime - Mathf.Floor(normalizedTime);
                float pos = u * fc;
                f0 = ((int)pos) % fc;
                f1 = (f0 + 1) % fc;
                frac = pos - Mathf.Floor(pos);
            }
            else
            {
                float u = Mathf.Clamp01(normalizedTime);
                float pos = u * (fc - 1);
                f0 = Mathf.Min(fc - 1, (int)pos);
                f1 = Mathf.Min(fc - 1, f0 + 1);
                frac = pos - f0;
            }

            Vector3[] va = clip.FrameVerts[f0];
            Vector3[] vb = clip.FrameVerts[f1];
            Vector3[] na = clip.FrameNorms[f0];
            Vector3[] nb = clip.FrameNorms[f1];
            int count = clip.VertexCount;
            float inv = 1f - frac;

            for (int i = 0; i < count; i++)
            {
                Vector3 a = va[i];
                Vector3 b = vb[i];
                outVerts[i] = new Vector3(a.x * inv + b.x * frac, a.y * inv + b.y * frac, a.z * inv + b.z * frac);

                Vector3 n0 = na[i];
                Vector3 n1 = nb[i];
                outNorms[i] = new Vector3(n0.x * inv + n1.x * frac, n0.y * inv + n1.y * frac, n0.z * inv + n1.z * frac);
            }
        }

        /// <summary>
        /// Computes view-dependent per-vertex Fresnel rim glow so the mesh reads as a
        /// mostly transparent ghostly silhouette (core alpha ~0.16, bright rim outline ~0.82).
        /// </summary>
        internal static void ApplyGhostlyFresnel(
            Vector3[] localVerts,
            Vector3[] localNorms,
            Color32[] outColors,
            Vector3 localCamPos,
            Color coreTint,
            Color rimTint,
            float coreAlpha,
            float rimAlpha,
            float fade)
        {
            int count = localVerts.Length;
            float cx = localCamPos.x;
            float cy = localCamPos.y;
            float cz = localCamPos.z;

            for (int i = 0; i < count; i++)
            {
                Vector3 v = localVerts[i];
                Vector3 n = localNorms[i];
                float dx = cx - v.x;
                float dy = cy - v.y;
                float dz = cz - v.z;
                float lenSq = dx * dx + dy * dy + dz * dz;
                float ndotv = 0.5f;
                if (lenSq > 0.00001f)
                {
                    float invLen = 1f / Mathf.Sqrt(lenSq);
                    float dot = (n.x * dx + n.y * dy + n.z * dz) * invLen;
                    ndotv = dot < 0f ? -dot : dot;
                    if (ndotv > 1f) ndotv = 1f;
                }

                float oneMinus = 1f - ndotv;
                float rim = oneMinus * oneMinus; // crisp Fresnel rim silhouette

                float r = coreTint.r + (rimTint.r - coreTint.r) * rim;
                float g = coreTint.g + (rimTint.g - coreTint.g) * rim;
                float b = coreTint.b + (rimTint.b - coreTint.b) * rim;
                float a = (coreAlpha + (rimAlpha - coreAlpha) * rim) * fade;

                outColors[i] = new Color32(
                    (byte)Mathf.Clamp((int)(r * 255f), 0, 255),
                    (byte)Mathf.Clamp((int)(g * 255f), 0, 255),
                    (byte)Mathf.Clamp((int)(b * 255f), 0, 255),
                    (byte)Mathf.Clamp((int)(a * 255f), 0, 255));
            }
        }
    }
}
