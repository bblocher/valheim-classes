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
    /// Places one meadows town per world, a short walk from the origin, and keeps that spot free of trees.
    /// Valheim allows one location per zone, so the town is twelve different wooden houses on the rim of a
    /// four-by-four zone block with the inner four zones left as a green. The game spawns each house when
    /// its zone loads. A global key remembers the spot so a later change of this generator does not move it.
    /// </summary>
    internal static class MeadowTown
    {
        private const string KeyName = "vc_town";
        private const float SettleSeconds = 10f;
        private const float ZoneSize = 64f;
        private const float ClearRadius = 130f;
        private const float TowardGreen = 18f;
        private const int Attempts = 160;

        // Rim of a 4x4 block, walking the outside from the southwest corner. The inner 2x2 is the green.
        private static readonly int[] RimX = { 0, 1, 2, 3, 3, 3, 3, 2, 1, 0, 0, 0 };
        private static readonly int[] RimY = { 0, 0, 0, 0, 1, 2, 3, 3, 3, 3, 2, 1 };

        private static readonly string[] Houses =
        {
            "WoodHouse1", "WoodHouse2", "WoodHouse3", "WoodHouse4",
            "WoodHouse5", "WoodHouse6", "WoodHouse7", "WoodHouse8",
            "WoodHouse9", "WoodHouse10", "WoodHouse11", "WoodHouse12"
        };

        private static bool known;
        private static bool hasCenter;
        private static float readyAt = -1f;
        private static Vector3 center;
        private static float clearRadius = ClearRadius;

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
                readyAt = -1f;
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
            if (known)
            {
                return;
            }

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
                    return;
                }

                if (!HousesExist())
                {
                    return;
                }

                Place();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not place the meadows town: " + ex);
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
            int seed = WorldSeed();
            Site site;
            if (!Find(new System.Random(seed), 240f, 480f, 5f, false, out site)
                && !Find(new System.Random(seed), 220f, 800f, 8f, false, out site)
                && !Find(new System.Random(seed), 220f, 900f, 8f, true, out site))
            {
                Debug.LogWarning("Valheim Classes found no open meadows for a town. It will try again the next time this world loads.");
                return;
            }

            center = new Vector3(site.CenterX, 0f, site.CenterZ);
            clearRadius = ClearRadius;
            hasCenter = true;
            int placed = 0;
            for (int i = 0; i < Houses.Length; i++)
            {
                Vector3 spot = HouseSpot(site, i);
                if (ZoneSystem.instance.ZoneHasLocation(spot))
                {
                    continue;
                }

                Vector3 spawned;
                if (!ZoneSystem.instance.SpawnLocationMidGame(Houses[i], spot, out spawned))
                {
                    continue;
                }

                if (ZoneSystem.instance.ZoneHasLocation(spot))
                {
                    placed++;
                }
            }

            // A partial town still locks the spot. A second search must not stack another town on top of it.
            if (placed > 0)
            {
                string text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} {1:0.##} {2:0.##} {3:0.##}",
                    KeyName,
                    site.CenterX,
                    site.CenterZ,
                    ClearRadius);
                ZoneSystem.instance.SetGlobalKey(text);
            }
            else
            {
                hasCenter = false;
            }

            Debug.Log("Valheim Classes placed a meadows town of " + placed + " houses at " + site.CenterX.ToString("0") + ", " + site.CenterZ.ToString("0") + ".");
        }

        private static int WorldSeed()
        {
            long world = ZNet.instance.GetWorldUID();
            if (world == 0L)
            {
                world = 1L;
            }

            return unchecked((int)(world ^ (world >> 32)));
        }

        private struct Site
        {
            public int X;
            public int Y;
            public float CenterX;
            public float CenterZ;
        }

        // Same seed each pass, so the first spot that satisfies a pass is stable for this world.
        private static bool Find(System.Random random, float minDist, float maxDist, float slope, bool allowGenerated, out Site site)
        {
            site = new Site();
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                float angle = (float)(random.NextDouble() * Math.PI * 2.0);
                float range = minDist + (float)random.NextDouble() * (maxDist - minDist);
                float wishX = Mathf.Cos(angle) * range;
                float wishZ = Mathf.Sin(angle) * range;
                int ix = Mathf.RoundToInt(wishX / ZoneSize - 1.5f);
                int iy = Mathf.RoundToInt(wishZ / ZoneSize - 1.5f);
                float cx = (ix + 1.5f) * ZoneSize;
                float cz = (iy + 1.5f) * ZoneSize;
                float dist = Mathf.Sqrt(cx * cx + cz * cz);
                if (dist < minDist || dist > maxDist)
                {
                    continue;
                }

                Site candidate = new Site { X = ix, Y = iy, CenterX = cx, CenterZ = cz };
                if (!BlockFits(candidate, slope, allowGenerated))
                {
                    continue;
                }

                site = candidate;
                return true;
            }

            return false;
        }

        private static bool BlockFits(Site site, float slope, bool allowGenerated)
        {
            for (int dy = 0; dy < 4; dy++)
            {
                for (int dx = 0; dx < 4; dx++)
                {
                    Vector3 zoneCenter = new Vector3((site.X + dx) * ZoneSize, 0f, (site.Y + dy) * ZoneSize);
                    if (!GroundOk(zoneCenter, slope, out _))
                    {
                        return false;
                    }

                    if (ZoneSystem.instance.ZoneHasLocation(zoneCenter) || NearLocation(zoneCenter, 6f))
                    {
                        return false;
                    }

                    bool generated = Generated(zoneCenter);
                    if (generated && (!allowGenerated || PlayerBuilt(zoneCenter)))
                    {
                        return false;
                    }
                }
            }

            for (int i = 0; i < Houses.Length; i++)
            {
                if (!GroundOk(HouseSpot(site, i), slope, out _))
                {
                    return false;
                }
            }

            return true;
        }

        // The house sits inside its own zone, toward the green, so the game's zone clamp keeps it on the inner side.
        private static Vector3 HouseSpot(Site site, int index)
        {
            float zx = (site.X + RimX[index]) * ZoneSize;
            float zz = (site.Y + RimY[index]) * ZoneSize;
            float vx = site.CenterX - zx;
            float vz = site.CenterZ - zz;
            float len = Mathf.Sqrt(vx * vx + vz * vz);
            if (len < 0.01f)
            {
                return new Vector3(zx, 0f, zz);
            }

            return new Vector3(zx + (vx / len) * TowardGreen, 0f, zz + (vz / len) * TowardGreen);
        }

        private static bool GroundOk(Vector3 point, float slope, out float height)
        {
            Color mask;
            height = WorldGenerator.instance.GetHeight(point.x, point.z, out mask);
            float water = ZoneSystem.instance.m_waterLevel;
            // Ashlands lava is written into the height mask. A meadows pad should not sit on it.
            if (mask.a > 0.5f || height - water < 1.2f || WorldGenerator.instance.GetBiome(point.x, point.z) != Heightmap.Biome.Meadows)
            {
                return false;
            }

            float rise = 0f;
            for (int i = 0; i < 8; i++)
            {
                float turn = i * Mathf.PI / 4f;
                float px = point.x + (Mathf.Cos(turn) * 10f);
                float pz = point.z + (Mathf.Sin(turn) * 10f);
                if (WorldGenerator.instance.GetBiome(px, pz) != Heightmap.Biome.Meadows)
                {
                    return false;
                }

                Color side;
                float other = WorldGenerator.instance.GetHeight(px, pz, out side);
                if (other - water < 0.4f)
                {
                    return false;
                }

                rise = Mathf.Max(rise, Mathf.Abs(other - height));
            }

            return rise <= slope;
        }

        private static bool NearLocation(Vector3 point, float extra)
        {
            foreach (ZoneSystem.LocationInstance place in ZoneSystem.instance.GetLocationList())
            {
                float keep = (place.m_location != null ? place.m_location.m_exteriorRadius : 0f) + extra;
                if (Utils.DistanceXZ(point, place.m_position) < keep)
                {
                    return true;
                }
            }

            return false;
        }

        // IsZoneGenerated is private. A missing method reads as fresh ground.
        private static bool Generated(Vector3 point)
        {
            MethodInfo method = AccessTools.Method(typeof(ZoneSystem), "IsZoneGenerated");
            if (method == null)
            {
                return false;
            }

            try
            {
                return (bool)method.Invoke(ZoneSystem.instance, new object[] { ZoneSystem.GetZone(point) });
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Creator is set on pieces a player built. A generated zone with any of those near its center is their camp.
        private static bool PlayerBuilt(Vector3 point)
        {
            MethodInfo find = AccessTools.Method(typeof(ZDOMan), "FindObjects");
            if (find == null || ZDOMan.instance == null)
            {
                return true;
            }

            try
            {
                List<ZDO> list = new List<ZDO>();
                Type index = find.GetParameters()[2].ParameterType.GetGenericArguments()[0];
                object visited = Activator.CreateInstance(typeof(HashSet<>).MakeGenericType(index));
                find.Invoke(ZDOMan.instance, new object[] { ZoneSystem.GetZone(point), list, visited });
                for (int i = 0; i < list.Count; i++)
                {
                    ZDO zdo = list[i];
                    if (zdo != null && zdo.GetLong("creator", 0L) != 0L && Utils.DistanceXZ(zdo.GetPosition(), point) < 48f)
                    {
                        return true;
                    }
                }
            }
            catch (Exception)
            {
                return true;
            }

            return false;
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
