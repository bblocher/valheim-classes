using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Places one meadows town per world, a short walk from the origin. Hillsides and meadows that were
    /// already explored both qualify. Trees and loose rocks are cleared, and each house gets a small level pad.
    /// Valheim allows one location per zone, so the town is twelve different wooden houses on twelve free zones.
    /// The game spawns each house when its zone loads. A global key remembers the spot so a later change of
    /// this generator does not move it.
    /// </summary>
    internal static class MeadowTown
    {
        private const string KeyName = "vc_town";
        private const float SettleSeconds = 10f;
        private const float ZoneSize = 64f;
        private const float MinOrigin = 120f;
        private const float MaxOrigin = 1100f;
        private const float InsetMeters = 16f;
        private const float CliffRise = 12f;
        private const float CampRadius = 40f;
        private const float PadRadius = 12f;
        private const float PadMove = 2.5f;
        private const float PadEdge = 3f;
        private const float HoeLimit = 8f;

        private static readonly string[] Houses =
        {
            "WoodHouse1", "WoodHouse2", "WoodHouse3", "WoodHouse4",
            "WoodHouse5", "WoodHouse6", "WoodHouse7", "WoodHouse8",
            "WoodHouse9", "WoodHouse10", "WoodHouse11", "WoodHouse12"
        };

        private static readonly float[] Reach = { 200f, 280f, 400f, 520f };

        private static bool known;
        private static bool hasCenter;
        private static bool padsSought;
        private static float readyAt = -1f;
        private static float nextFlatten = -1f;
        private static Vector3 center;
        private static float clearRadius = 130f;
        private static int rejectBiome;
        private static int rejectWater;
        private static int rejectCliff;
        private static int rejectLocation;
        private static int rejectPlayer;
        private static bool finderBroken;
        private static readonly List<Vector3> pads = new List<Vector3>();
        private static List<Keep> keeps;

        private struct Plot
        {
            public int X;
            public int Y;
            public float Dist;
            public Vector3 Center;
        }

        private struct Keep
        {
            public float X;
            public float Z;
            public float Radius;
        }

        /// <summary>
        /// Places the town on the server once the world locations exist, and reads the saved spot on a client.
        /// Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            if (ZNet.instance == null || ZoneSystem.instance == null)
            {
                known = false;
                hasCenter = false;
                padsSought = false;
                readyAt = -1f;
                nextFlatten = -1f;
                pads.Clear();
                keeps = null;
                finderBroken = false;
                return;
            }

            if (!ZNet.instance.IsServer())
            {
                if (!hasCenter)
                {
                    ReadSaved();
                }

                return;
            }

            TickServer();
        }

        private static void TickServer()
        {
            if (!known)
            {
                if (WorldGenerator.instance == null || ZDOMan.instance == null || !ZoneSystem.instance.LocationsGenerated)
                {
                    readyAt = -1f;
                    return;
                }

                // Saved keys and the location list are not always in on the first frame LocationsGenerated is true.
                if (readyAt < 0f)
                {
                    readyAt = Time.time + SettleSeconds;
                }

                if (Time.time < readyAt)
                {
                    return;
                }

                known = true;
                try
                {
                    if (ZoneSystem.instance.GetGlobalKey(KeyName))
                    {
                        ReadSaved();
                    }
                    else if (HousesExist())
                    {
                        Place();
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not place the meadows town: " + ex);
                }
            }

            if (!hasCenter || Time.time < nextFlatten)
            {
                return;
            }

            nextFlatten = Time.time + 1.5f;
            try
            {
                FlattenPending();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not flatten the town pads: " + ex.Message);
            }
        }

        // The key is "vc_town x z radius". Any saved key means this world already decided, even if the numbers will not parse.
        private static bool ReadSaved()
        {
            string value;
            if (!ZoneSystem.instance.GetGlobalKey(KeyName, out value) || string.IsNullOrEmpty(value))
            {
                return false;
            }

            string[] parts = value.Split(' ');
            float x;
            float z;
            float radius;
            if (parts.Length < 2
                || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
            {
                return false;
            }

            center = new Vector3(x, 0f, z);
            if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out radius) && radius > 10f)
            {
                clearRadius = radius;
            }

            hasCenter = true;
            return true;
        }

        private static bool HousesExist()
        {
            MethodInfo get = AccessTools.Method(typeof(ZoneSystem), "GetLocation", new Type[] { typeof(string) });
            if (get == null)
            {
                return true;
            }

            for (int i = 0; i < Houses.Length; i++)
            {
                if (get.Invoke(ZoneSystem.instance, new object[] { Houses[i] }) == null)
                {
                    Debug.LogWarning("Valheim Classes town is missing location " + Houses[i] + ".");
                    return false;
                }
            }

            return true;
        }

        private static void Place()
        {
            try
            {
                List<Plot> plots = Collect();
                List<Vector3> spots;
                Vector3 centroid;
                if (plots.Count < Houses.Length || !Pick(plots, out spots, out centroid))
                {
                    Debug.LogWarning(
                        "Valheim Classes found no meadows for a dozen houses between "
                        + MinOrigin.ToString("0", CultureInfo.InvariantCulture)
                        + " m and "
                        + MaxOrigin.ToString("0", CultureInfo.InvariantCulture)
                        + " m from the center. It will try again the next time this world loads. Qualified zones: "
                        + plots.Count
                        + ". Skipped: not meadows "
                        + rejectBiome
                        + ", water "
                        + rejectWater
                        + ", cliff "
                        + rejectCliff
                        + ", location "
                        + rejectLocation
                        + ", camp "
                        + rejectPlayer
                        + ".");
                    return;
                }

                spots.Sort(delegate (Vector3 a, Vector3 b)
                {
                    float aa = Mathf.Atan2(a.z - centroid.z, a.x - centroid.x);
                    float bb = Mathf.Atan2(b.z - centroid.z, b.x - centroid.x);
                    int order = aa.CompareTo(bb);
                    if (order != 0)
                    {
                        return order;
                    }

                    return a.x.CompareTo(b.x);
                });

                pads.Clear();
                int placed = 0;
                for (int i = 0; i < spots.Count && i < Houses.Length; i++)
                {
                    if (ZoneSystem.instance.ZoneHasLocation(spots[i]))
                    {
                        continue;
                    }

                    Vector3 spawned;
                    if (!ZoneSystem.instance.SpawnLocationMidGame(Houses[i], spots[i], out spawned))
                    {
                        continue;
                    }

                    if (!ZoneSystem.instance.ZoneHasLocation(spots[i]))
                    {
                        continue;
                    }

                    placed++;
                    pads.Add(spots[i]);
                }

                // A partial town still locks the spot. A second search must not stack another town on top of it.
                if (placed == 0)
                {
                    pads.Clear();
                    Debug.LogWarning(
                        "Valheim Classes found a meadows cluster at "
                        + centroid.x.ToString("0", CultureInfo.InvariantCulture)
                        + ", "
                        + centroid.z.ToString("0", CultureInfo.InvariantCulture)
                        + " but no house registered. It will try again the next time this world loads.");
                    return;
                }

                float far = 0f;
                for (int i = 0; i < pads.Count; i++)
                {
                    far = Mathf.Max(far, Planar(pads[i], centroid));
                }

                center = new Vector3(centroid.x, 0f, centroid.z);
                clearRadius = Mathf.Clamp(far + 36f, 80f, 320f);
                hasCenter = true;
                padsSought = true;
                string text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} {1:0.##} {2:0.##} {3:0.##}",
                    KeyName,
                    centroid.x,
                    centroid.z,
                    clearRadius);
                ZoneSystem.instance.SetGlobalKey(text);

                int cleared = 0;
                try
                {
                    cleared = ClearClutter();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not clear the town: " + ex.Message);
                }

                float walk = Mathf.Sqrt((centroid.x * centroid.x) + (centroid.z * centroid.z));
                Debug.Log(
                    "Valheim Classes placed a meadows town of "
                    + placed
                    + " houses at "
                    + centroid.x.ToString("0", CultureInfo.InvariantCulture)
                    + ", "
                    + centroid.z.ToString("0", CultureInfo.InvariantCulture)
                    + ", "
                    + walk.ToString("0", CultureInfo.InvariantCulture)
                    + " m from the center. Cleared "
                    + cleared
                    + " trees and rocks.");
            }
            finally
            {
                keeps = null;
            }
        }

        private static List<Plot> Collect()
        {
            rejectBiome = 0;
            rejectWater = 0;
            rejectCliff = 0;
            rejectLocation = 0;
            rejectPlayer = 0;
            keeps = Snapshot();
            List<Plot> plots = new List<Plot>();
            int span = Mathf.CeilToInt(MaxOrigin / ZoneSize);
            for (int y = -span; y <= span; y++)
            {
                for (int x = -span; x <= span; x++)
                {
                    Vector3 at = new Vector3(x * ZoneSize, 0f, y * ZoneSize);
                    float dist = Mathf.Sqrt((at.x * at.x) + (at.z * at.z));
                    if (dist < MinOrigin || dist > MaxOrigin)
                    {
                        continue;
                    }

                    int ground = GroundCode(at);
                    if (ground == 1)
                    {
                        rejectBiome++;
                        continue;
                    }

                    if (ground == 2)
                    {
                        rejectWater++;
                        continue;
                    }

                    if (ground == 3)
                    {
                        rejectCliff++;
                        continue;
                    }

                    if (ZoneSystem.instance.ZoneHasLocation(at) || Near(at, 8f))
                    {
                        rejectLocation++;
                        continue;
                    }

                    if (Generated(at) && PlayerBuilt(at))
                    {
                        rejectPlayer++;
                        continue;
                    }

                    Plot plot = new Plot();
                    plot.X = x;
                    plot.Y = y;
                    plot.Dist = dist;
                    plot.Center = at;
                    plots.Add(plot);
                }
            }

            plots.Sort(delegate (Plot a, Plot b)
            {
                int order = a.Dist.CompareTo(b.Dist);
                if (order != 0)
                {
                    return order;
                }

                if (a.X != b.X)
                {
                    return a.X.CompareTo(b.X);
                }

                return a.Y.CompareTo(b.Y);
            });
            return plots;
        }

        // The closest free zone that has eleven neighbors wins. A tighter group is used when that zone has one.
        private static bool Pick(List<Plot> plots, out List<Vector3> spots, out Vector3 centroid)
        {
            for (int s = 0; s < plots.Count; s++)
            {
                List<Plot> near = new List<Plot>();
                for (int i = 0; i < plots.Count; i++)
                {
                    if (Planar(plots[s].Center, plots[i].Center) <= Reach[Reach.Length - 1])
                    {
                        near.Add(plots[i]);
                    }
                }

                Plot seed = plots[s];
                near.Sort(delegate (Plot a, Plot b)
                {
                    int order = Planar(seed.Center, a.Center).CompareTo(Planar(seed.Center, b.Center));
                    if (order != 0)
                    {
                        return order;
                    }

                    if (a.X != b.X)
                    {
                        return a.X.CompareTo(b.X);
                    }

                    return a.Y.CompareTo(b.Y);
                });

                for (int r = 0; r < Reach.Length; r++)
                {
                    int inside = 0;
                    for (int i = 0; i < near.Count; i++)
                    {
                        if (Planar(seed.Center, near[i].Center) <= Reach[r])
                        {
                            inside++;
                        }
                    }

                    if (inside >= Houses.Length && Lay(near, inside, out spots, out centroid))
                    {
                        return true;
                    }
                }
            }

            spots = null;
            centroid = Vector3.zero;
            return false;
        }

        private static bool Lay(List<Plot> near, int inside, out List<Vector3> spots, out Vector3 centroid)
        {
            spots = null;
            centroid = Vector3.zero;
            int sample = inside < Houses.Length ? inside : Houses.Length;
            Vector3 rough = Vector3.zero;
            for (int i = 0; i < sample; i++)
            {
                rough.x += near[i].Center.x;
                rough.z += near[i].Center.z;
            }

            rough.x /= sample;
            rough.z /= sample;

            List<Plot> chosen = new List<Plot>();
            for (int i = 0; i < inside; i++)
            {
                if (!SpotOk(Inset(near[i].Center, rough, InsetMeters)))
                {
                    continue;
                }

                chosen.Add(near[i]);
                if (chosen.Count == Houses.Length)
                {
                    break;
                }
            }

            if (chosen.Count < Houses.Length)
            {
                return false;
            }

            centroid = Average(chosen);
            List<Vector3> built = new List<Vector3>();
            for (int i = 0; i < chosen.Count; i++)
            {
                Vector3 spot = Inset(chosen[i].Center, centroid, InsetMeters);
                if (!SpotOk(spot))
                {
                    continue;
                }

                built.Add(spot);
            }

            if (built.Count < Houses.Length)
            {
                for (int i = 0; i < inside && built.Count < Houses.Length; i++)
                {
                    bool used = false;
                    for (int c = 0; c < chosen.Count; c++)
                    {
                        if (chosen[c].X == near[i].X && chosen[c].Y == near[i].Y)
                        {
                            used = true;
                            break;
                        }
                    }

                    if (used)
                    {
                        continue;
                    }

                    Vector3 spot = Inset(near[i].Center, centroid, InsetMeters);
                    if (SpotOk(spot))
                    {
                        built.Add(spot);
                    }
                }
            }

            if (built.Count < Houses.Length)
            {
                return false;
            }

            while (built.Count > Houses.Length)
            {
                built.RemoveAt(built.Count - 1);
            }

            spots = built;
            centroid = Vector3.zero;
            for (int i = 0; i < spots.Count; i++)
            {
                centroid.x += spots[i].x;
                centroid.z += spots[i].z;
            }

            centroid.x /= spots.Count;
            centroid.z /= spots.Count;
            return true;
        }

        private static Vector3 Average(List<Plot> plots)
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < plots.Count; i++)
            {
                sum.x += plots[i].Center.x;
                sum.z += plots[i].Center.z;
            }

            sum.x /= plots.Count;
            sum.z /= plots.Count;
            return sum;
        }

        // Pull the house off the zone center toward the green, but stay inside the zone so the game's clamp does not shove it.
        private static Vector3 Inset(Vector3 zoneCenter, Vector3 toward, float meters)
        {
            float vx = toward.x - zoneCenter.x;
            float vz = toward.z - zoneCenter.z;
            float len = Mathf.Sqrt((vx * vx) + (vz * vz));
            if (len < 0.01f)
            {
                return zoneCenter;
            }

            if (meters > len)
            {
                meters = len * 0.5f;
            }

            return new Vector3(zoneCenter.x + ((vx / len) * meters), 0f, zoneCenter.z + ((vz / len) * meters));
        }

        private static bool SpotOk(Vector3 spot)
        {
            if (GroundCode(spot) != 0)
            {
                return false;
            }

            if (ZoneSystem.instance.ZoneHasLocation(spot) || Near(spot, 4f))
            {
                return false;
            }

            return true;
        }

        // 0 is a usable meadows spot, including a hillside. 1 is the wrong biome, 2 is underwater, 3 is a cliff.
        // The height mask is initialized to black, and black's alpha is 1, so alpha is not a lava test here.
        private static int GroundCode(Vector3 point)
        {
            Color mask;
            float height = WorldGenerator.instance.GetHeight(point.x, point.z, out mask);
            if (WorldGenerator.instance.GetBiome(point.x, point.z) != Heightmap.Biome.Meadows)
            {
                return 1;
            }

            if (height - ZoneSystem.instance.m_waterLevel < -0.5f)
            {
                return 2;
            }

            for (int i = 0; i < 4; i++)
            {
                float turn = i * Mathf.PI / 2f;
                Color side;
                float other = WorldGenerator.instance.GetHeight(point.x + (Mathf.Cos(turn) * 8f), point.z + (Mathf.Sin(turn) * 8f), out side);
                if (Mathf.Abs(other - height) > CliffRise)
                {
                    return 3;
                }
            }

            return 0;
        }

        private static List<Keep> Snapshot()
        {
            List<Keep> list = new List<Keep>();
            foreach (ZoneSystem.LocationInstance place in ZoneSystem.instance.GetLocationList())
            {
                Keep keep = new Keep();
                keep.X = place.m_position.x;
                keep.Z = place.m_position.z;
                keep.Radius = place.m_location != null ? place.m_location.m_exteriorRadius : 0f;
                list.Add(keep);
            }

            return list;
        }

        private static bool Near(Vector3 point, float extra)
        {
            if (keeps == null)
            {
                return false;
            }

            for (int i = 0; i < keeps.Count; i++)
            {
                float dx = point.x - keeps[i].X;
                float dz = point.z - keeps[i].Z;
                float keep = keeps[i].Radius + extra;
                if ((dx * dx) + (dz * dz) < keep * keep)
                {
                    return true;
                }
            }

            return false;
        }

        private static float Planar(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt((dx * dx) + (dz * dz));
        }

        // IsZoneGenerated is private. A missing method reads as ground that might already be explored.
        private static bool Generated(Vector3 point)
        {
            MethodInfo method = AccessTools.Method(typeof(ZoneSystem), "IsZoneGenerated");
            if (method == null)
            {
                return true;
            }

            try
            {
                return (bool)method.Invoke(ZoneSystem.instance, new object[] { ZoneSystem.GetZone(point) });
            }
            catch (Exception)
            {
                return true;
            }
        }

        // Creator is set on pieces a player built. A failure to read the zone does not reject it.
        private static bool PlayerBuilt(Vector3 point)
        {
            List<ZDO> list = Zdos(point);
            if (list == null)
            {
                return false;
            }

            for (int i = 0; i < list.Count; i++)
            {
                ZDO zdo = list[i];
                if (zdo != null && zdo.GetLong("creator", 0L) != 0L && Utils.DistanceXZ(zdo.GetPosition(), point) < CampRadius)
                {
                    return true;
                }
            }

            return false;
        }

        private static List<ZDO> Zdos(Vector3 point)
        {
            if (finderBroken || ZDOMan.instance == null)
            {
                return null;
            }

            MethodInfo find = AccessTools.Method(typeof(ZDOMan), "FindObjects");
            if (find == null)
            {
                finderBroken = true;
                return null;
            }

            try
            {
                List<ZDO> list = new List<ZDO>();
                Type index = find.GetParameters()[2].ParameterType.GetGenericArguments()[0];
                object visited = Activator.CreateInstance(typeof(HashSet<>).MakeGenericType(index));
                find.Invoke(ZDOMan.instance, new object[] { ZoneSystem.GetZone(point), list, visited });
                return list;
            }
            catch (Exception ex)
            {
                if (!finderBroken)
                {
                    finderBroken = true;
                    Debug.LogWarning("Valheim Classes could not list objects in a zone (" + ex.GetType().Name + ").");
                }

                return null;
            }
        }

        // Trees, stumps, bushes, and loose rocks only. Ore, player pieces, and pickables stay.
        private static int ClearClutter()
        {
            if (ZNetScene.instance == null)
            {
                return 0;
            }

            int span = Mathf.CeilToInt(clearRadius / ZoneSize) + 1;
            int zx = Mathf.FloorToInt((center.x + 32f) / ZoneSize);
            int zy = Mathf.FloorToInt((center.z + 32f) / ZoneSize);
            HashSet<ZDOID> seen = new HashSet<ZDOID>();
            int cleared = 0;
            for (int y = zy - span; y <= zy + span; y++)
            {
                for (int x = zx - span; x <= zx + span; x++)
                {
                    Vector3 zoneCenter = new Vector3(x * ZoneSize, 0f, y * ZoneSize);
                    if (Utils.DistanceXZ(zoneCenter, center) > clearRadius + ZoneSize)
                    {
                        continue;
                    }

                    List<ZDO> list = Zdos(zoneCenter);
                    if (list == null)
                    {
                        continue;
                    }

                    for (int i = 0; i < list.Count; i++)
                    {
                        ZDO zdo = list[i];
                        if (zdo == null || !seen.Add(zdo.m_uid))
                        {
                            continue;
                        }

                        if (zdo.GetLong("creator", 0L) != 0L)
                        {
                            continue;
                        }

                        Vector3 pos = zdo.GetPosition();
                        if (Utils.DistanceXZ(pos, center) > clearRadius)
                        {
                            continue;
                        }

                        GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                        if (!Clutter(prefab))
                        {
                            continue;
                        }

                        RemoveZdo(zdo);
                        cleared++;
                    }
                }
            }

            return cleared;
        }

        private static bool Clutter(GameObject prefab)
        {
            if (prefab == null)
            {
                return false;
            }

            if (prefab.GetComponent<MineRock>() != null || prefab.GetComponent<MineRock5>() != null)
            {
                return false;
            }

            if (prefab.GetComponent<Pickable>() != null || prefab.GetComponent<Container>() != null || prefab.GetComponent<Piece>() != null)
            {
                return false;
            }

            if (prefab.GetComponent<TreeBase>() != null)
            {
                return true;
            }

            string name = prefab.name;
            if (name.StartsWith("rock", StringComparison.OrdinalIgnoreCase))
            {
                if (name.IndexOf("dolmen", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("vein", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("copper", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("tin", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("silver", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("obsidian", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }

                return true;
            }

            if (name.IndexOf("bush", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("shrub", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("stubbe", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }

        private static void RemoveZdo(ZDO zdo)
        {
            if (ZNetScene.instance == null || ZDOMan.instance == null)
            {
                return;
            }

            zdo.SetOwner(ZDOMan.GetSessionID());
            ZNetView view = ZNetScene.instance.FindInstance(zdo);
            if (view != null)
            {
                ZNetScene.instance.Destroy(view.gameObject);
            }
            else
            {
                ZDOMan.instance.DestroyZDO(zdo);
            }
        }

        private static void FlattenPending()
        {
            if (pads.Count == 0 && !padsSought)
            {
                padsSought = true;
                CollectPads();
            }

            for (int i = pads.Count - 1; i >= 0; i--)
            {
                if (FlattenPad(pads[i]))
                {
                    pads.RemoveAt(i);
                }
            }
        }

        private static void CollectPads()
        {
            foreach (ZoneSystem.LocationInstance place in ZoneSystem.instance.GetLocationList())
            {
                if (place.m_location == null || !HouseName(place.m_location.m_prefabName))
                {
                    continue;
                }

                if (Utils.DistanceXZ(place.m_position, center) > clearRadius + 8f)
                {
                    continue;
                }

                pads.Add(place.m_position);
            }
        }

        private static bool HouseName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            for (int i = 0; i < Houses.Length; i++)
            {
                if (name == Houses[i])
                {
                    return true;
                }
            }

            return false;
        }

        // A loaded heightmap can take a small hoe-style pad. Unloaded ground waits until the player walks there.
        private static bool FlattenPad(Vector3 pad)
        {
            Heightmap map = Heightmap.FindHeightmap(pad);
            if (map == null || map.IsDistantLod)
            {
                return false;
            }

            TerrainComp comp = map.GetAndCreateTerrainCompiler();
            if (comp == null || !Open(comp))
            {
                return false;
            }

            float target;
            if (!map.GetWorldHeight(pad, out target))
            {
                return false;
            }

            bool[] modified = Traverse.Create(comp).Field("m_modifiedHeight").GetValue<bool[]>();
            float[] level = Traverse.Create(comp).Field("m_levelDelta").GetValue<float[]>();
            float[] smooth = Traverse.Create(comp).Field("m_smoothDelta").GetValue<float[]>();
            if (modified == null || level == null || smooth == null)
            {
                return false;
            }

            List<Piece> pieces = new List<Piece>();
            Piece.GetAllPiecesInRadius(pad, PadRadius + 4f, pieces);
            bool changed = false;
            int width = map.m_width;
            int pitch = width + 1;
            Vector3 origin = map.transform.position;
            for (int z = 0; z < pitch; z++)
            {
                for (int x = 0; x < pitch; x++)
                {
                    Vector3 point = new Vector3(origin.x + ((x - (width / 2)) * map.m_scale), origin.y, origin.z + ((z - (width / 2)) * map.m_scale));
                    float distance = Utils.DistanceXZ(point, pad);
                    if (distance > PadRadius || PlayerPiece(point, pieces))
                    {
                        continue;
                    }

                    int index = (z * pitch) + x;
                    if (index < 0 || index >= level.Length || index >= smooth.Length || index >= modified.Length)
                    {
                        continue;
                    }

                    float current = origin.y + map.GetHeight(x, z);
                    float weight = Mathf.Clamp01((PadRadius - distance) / PadEdge);
                    float delta = Mathf.Clamp((target - current) * weight, -PadMove, PadMove);
                    float total = level[index] + smooth[index];
                    float next = Mathf.Clamp(total + delta, -HoeLimit, HoeLimit);
                    float added = next - level[index];
                    if (Mathf.Abs(added) < 0.02f && smooth[index] == 0f)
                    {
                        continue;
                    }

                    level[index] = next;
                    smooth[index] = 0f;
                    modified[index] = true;
                    changed = true;
                }
            }

            if (!changed)
            {
                return true;
            }

            Traverse data = Traverse.Create(comp);
            data.Field("m_operations").SetValue(data.Field("m_operations").GetValue<int>() + 1);
            data.Field("m_lastOpPoint").SetValue(pad);
            data.Field("m_lastOpRadius").SetValue(PadRadius);
            AccessTools.Method(typeof(TerrainComp), "Save").Invoke(comp, new object[] { false });
            map.Poke(0, false);
            return true;
        }

        private static bool PlayerPiece(Vector3 point, List<Piece> pieces)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                Piece piece = pieces[i];
                if (piece != null && piece.IsPlacedByPlayer() && Utils.DistanceXZ(piece.transform.position, point) < 2f)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Open(TerrainComp comp)
        {
            ZNetView view = comp.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return false;
            }

            AccessTools.Method(typeof(TerrainComp), "CheckLoad").Invoke(comp, null);
            view.ClaimOwnership();
            return Traverse.Create(comp).Field("m_initialized").GetValue<bool>();
        }

        // Trees and rocks grow when the zone is first built. The clear follows the saved center so it stays put.
        [HarmonyPatch(typeof(ZoneSystem), "PlaceVegetation")]
        private static class KeepClear
        {
            private static void Prefix(object[] __args)
            {
                if (!hasCenter || __args == null)
                {
                    return;
                }

                Vector3 zoneCenter = Vector3.zero;
                IList areas = null;
                for (int i = 0; i < __args.Length; i++)
                {
                    if (__args[i] is Vector3 point)
                    {
                        zoneCenter = point;
                    }
                    else if (__args[i] is IList list && areas == null)
                    {
                        areas = list;
                    }
                }

                Type area = AccessTools.Inner(typeof(ZoneSystem), "ClearArea");
                if (areas == null || area == null)
                {
                    return;
                }

                if (Mathf.Abs(center.x - zoneCenter.x) < 32f + clearRadius && Mathf.Abs(center.z - zoneCenter.z) < 32f + clearRadius)
                {
                    areas.Add(Activator.CreateInstance(area, center, clearRadius));
                }
            }
        }
    }
}
