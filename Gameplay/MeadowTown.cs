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
    /// Places one compact meadows hamlet per world. Houses are built from wood pieces (floors, walls,
    /// doors, and thatch), because the game's WoodHouse locations are ruined shells and only one location
    /// is allowed in each 64 m zone. A global key remembers the spot. <c>vc_hamlet</c> remembers that the
    /// pieces were placed, so a later load does not stack a second town. The wide clear stored on
    /// <c>vc_town</c> is ignored. Vegetation is kept off the hamlet only.
    /// </summary>
    internal static class MeadowTown
    {
        private const string TownKey = "vc_town";
        private const string HamletKey = "vc_hamlet";
        private const float SettleSeconds = 5f;
        private const float ZoneSize = 64f;
        private const float MinOrigin = 120f;
        private const float MaxOrigin = 1100f;
        private const float CliffRise = 12f;
        private const float CampRadius = 40f;
        private const float PadMove = 2.5f;
        private const float PadEdge = 3f;
        private const float HoeLimit = 8f;
        private const float KeepRadius = 26f;
        private const float DryMargin = 2.5f;
        private const float WetReach = 200f;
        private const float RuinReach = 600f;
        private const float ClearMargin = 3f;
        private const long CreatorId = 1L;
        private const int KindFloor = 0;
        private const int KindWall = 1;
        private const int KindRoof = 2;

        private static readonly string[] OldHouses =
        {
            "WoodHouse1", "WoodHouse2", "WoodHouse3", "WoodHouse4",
            "WoodHouse5", "WoodHouse6", "WoodHouse7", "WoodHouse8",
            "WoodHouse9", "WoodHouse10", "WoodHouse11", "WoodHouse12"
        };

        private static bool known;
        private static bool hasCenter;
        private static bool hamlet;
        private static bool building;
        private static float readyAt = -1f;
        private static float nextFlatten = -1f;
        private static float nextReport;
        private static bool quiet;
        private static string holdReason = "";
        private static Vector3 center;
        private static int droppedRuins;
        private static int rejectBiome;
        private static int rejectWater;
        private static int rejectCliff;
        private static int rejectLocation;
        private static int rejectPlayer;
        private static bool finderBroken;
        private static HousePlan[] layout;
        private static readonly List<Pad> pads = new List<Pad>();
        private static readonly List<WearNTear> floors = new List<WearNTear>();
        private static readonly List<WearNTear> walls = new List<WearNTear>();
        private static readonly List<WearNTear> roofPieces = new List<WearNTear>();
        private static List<Keep> keeps;

        private struct HousePlan
        {
            public float X;
            public float Z;
            public int TilesX;
            public int TilesZ;
            public bool OpenFront;
        }

        private struct Pad
        {
            public Vector3 At;
            public float Radius;
            public float Height;
            public bool Ready;
        }

        private struct Keep
        {
            public float X;
            public float Z;
            public float Radius;
        }

        private struct Fit
        {
            public bool Ok;
            public Vector3 Center;
            public Vector3 Size;
            public float Bottom;
            public float Top;
            public Vector3 LowAnchor;
            public Vector3 Peak;
            public int Axis;
            public int HighSign;
            public float Rise;
        }

        /// <summary>
        /// Places the hamlet on the server once the world locations exist, and reads the saved spot on a client.
        /// Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            if (ZNet.instance == null || ZoneSystem.instance == null)
            {
                known = false;
                hasCenter = false;
                hamlet = false;
                building = false;
                readyAt = -1f;
                nextFlatten = -1f;
                nextReport = 0f;
                quiet = false;
                droppedRuins = 0;
                pads.Clear();
                floors.Clear();
                walls.Clear();
                roofPieces.Clear();
                keeps = null;
                finderBroken = false;
                return;
            }

            if (!ZNet.instance.IsServer())
            {
                if (!hasCenter)
                {
                    hasCenter = ReadKey(HamletKey) || ReadKey(TownKey);
                }

                Report("this peer is not the server");
                return;
            }

            TickServer();
        }

        // One line every 10 seconds until the houses exist, so a stall is visible in the log.
        private static void Report(string reason)
        {
            if (quiet || Time.time < nextReport)
            {
                return;
            }

            nextReport = Time.time + 10f;
            string worldName = "unknown";
            World world = ZNet.instance.GetWorld();
            if (world != null && !string.IsNullOrEmpty(world.m_name))
            {
                worldName = world.m_name;
            }

            Player player = Player.m_localPlayer;
            string where = "none";
            if (player != null)
            {
                where = player.transform.position.x.ToString("0", CultureInfo.InvariantCulture)
                    + ","
                    + player.transform.position.z.ToString("0", CultureInfo.InvariantCulture);
            }

            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "Valheim Classes town: world {0}, server {1}, locations {2}, player {3}, center {4:0},{5:0}, townKey '{6}', hamletKey '{7}', reason {8}.",
                worldName,
                ZNet.instance.IsServer(),
                ZoneSystem.instance.LocationsGenerated,
                where,
                center.x,
                center.z,
                KeyText(TownKey),
                KeyText(HamletKey),
                reason));
            if (hamlet)
            {
                quiet = true;
            }
        }

        private static string KeyText(string key)
        {
            string value;
            if (!ZoneSystem.instance.GetGlobalKey(key, out value) || value == null)
            {
                return "";
            }

            return value;
        }

        private static void TickServer()
        {
            if (!known)
            {
                if (ZDOMan.instance == null)
                {
                    Report("zone objects are not loaded");
                    return;
                }

                // A saved world can leave LocationsGenerated false after the keys are already loaded.
                if (!ZoneSystem.instance.LocationsGenerated && Player.m_localPlayer == null)
                {
                    Report("locations are not ready and there is no player");
                    return;
                }

                // Saved keys are not always in on the first frame LocationsGenerated is true.
                if (readyAt < 0f)
                {
                    readyAt = Time.time + SettleSeconds;
                    Report("waiting for the saved keys");
                    return;
                }

                if (Time.time < readyAt)
                {
                    Report("waiting for the saved keys");
                    return;
                }

                known = true;
                try
                {
                    Begin();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not start the meadows town: " + ex);
                }
            }

            if (hamlet)
            {
                Report("hamlet key is set");
                return;
            }

            if (!hasCenter || building)
            {
                Report(hasCenter ? "the build already ran" : "no town center was chosen");
                return;
            }

            if (Time.time < nextFlatten)
            {
                return;
            }

            nextFlatten = Time.time + 1.5f;
            try
            {
                if (PadsReady())
                {
                    Build();
                }
                else
                {
                    Report(string.IsNullOrEmpty(holdReason) ? "ground is not ready" : holdReason);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not build the meadows town: " + ex.Message);
            }
        }

        // vc_hamlet means the pieces are already down. vc_town is only the saved center; its old radius is not a clear.
        // A saved center in the water is forgotten. The houses there are removed and a dry meadows spot is chosen.
        private static void Begin()
        {
            bool haveKey = ZoneSystem.instance.GetGlobalKey(HamletKey) || ZoneSystem.instance.GetGlobalKey(TownKey);
            if (haveKey)
            {
                if (!ReadKey(HamletKey) && !ReadKey(TownKey))
                {
                    hamlet = true;
                    Report("hamlet key is set but the coordinates did not parse");
                    return;
                }

                hasCenter = true;
                if (WorldGenerator.instance == null)
                {
                    known = false;
                    readyAt = Time.time + 2f;
                    Report("no ground height at the town");
                    return;
                }

                if (!SpotDry(center))
                {
                    Vector3 wet = center;
                    int removed = RemoveWetBuildings(wet);
                    ZoneSystem.instance.RemoveGlobalKey(HamletKey);
                    ZoneSystem.instance.RemoveGlobalKey(TownKey);
                    hasCenter = false;
                    Debug.Log(string.Format(
                        CultureInfo.InvariantCulture,
                        "Valheim Classes saved hamlet at {0:0}, {1:0} is in the water. Removed {2} buildings there.",
                        wet.x,
                        wet.z,
                        removed));
                }
                else if (ZoneSystem.instance.GetGlobalKey(HamletKey))
                {
                    int floors = FloorsNear(center);
                    if (floors < 0)
                    {
                        known = false;
                        readyAt = Time.time + 2f;
                        Report("hamlet key is set and the zone could not be counted");
                        return;
                    }

                    if (floors >= 8)
                    {
                        hamlet = true;
                        Report("hamlet already has " + floors.ToString(CultureInfo.InvariantCulture) + " wood floors");
                        return;
                    }

                    Debug.LogWarning(
                        "Valheim Classes hamlet key is set but only "
                        + floors.ToString(CultureInfo.InvariantCulture)
                        + " wood floors are near the saved spot. Building the houses.");
                }
            }

            if (!hasCenter)
            {
                Vector3 spot;
                if (!FindSite(out spot))
                {
                    return;
                }

                center = spot;
                hasCenter = true;
                ZoneSystem.instance.SetGlobalKey(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} {1:0.##} {2:0.##} {3:0.##}",
                    TownKey,
                    spot.x,
                    spot.z,
                    KeepRadius));
            }

            PreparePads();
            droppedRuins = DropRuins();
            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "Valheim Classes will build a meadows hamlet at {0:0}, {1:0}.",
                center.x,
                center.z));
        }

        private static bool ReadKey(string key)
        {
            string value;
            if (!ZoneSystem.instance.GetGlobalKey(key, out value) || string.IsNullOrEmpty(value))
            {
                return false;
            }

            string[] parts = value.Split(' ');
            float x;
            float z;
            if (parts.Length < 2
                || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
            {
                return false;
            }

            center = new Vector3(x, 0f, z);
            return true;
        }

        // Twelve houses around a green. Offsets are meters from the saved center. Tile counts are 2 m floors.
        // The open workshop faces the green and has no wall on that side.
        private static HousePlan[] Layout()
        {
            if (layout != null)
            {
                return layout;
            }

            layout = new HousePlan[12];
            layout[0] = House(0f, 6f, 4, 4, false);
            layout[1] = House(-10f, 6f, 2, 3, false);
            layout[2] = House(10f, 6f, 2, 3, false);
            layout[3] = House(-11f, 14f, 4, 2, true);
            layout[4] = House(11f, 14f, 4, 2, false);
            layout[5] = House(0f, 16f, 2, 2, false);
            layout[6] = House(0f, -6f, 2, 4, false);
            layout[7] = House(-12f, -6f, 2, 2, false);
            layout[8] = House(12f, -6f, 2, 2, false);
            layout[9] = House(-18f, 2f, 2, 3, false);
            layout[10] = House(18f, 2f, 2, 3, false);
            layout[11] = House(0f, -16f, 2, 3, false);
            return layout;
        }

        private static HousePlan House(float x, float z, int tilesX, int tilesZ, bool openFront)
        {
            HousePlan plan = new HousePlan();
            plan.X = x;
            plan.Z = z;
            plan.TilesX = tilesX;
            plan.TilesZ = tilesZ;
            plan.OpenFront = openFront;
            return plan;
        }

        private static void PreparePads()
        {
            pads.Clear();
            HousePlan[] houses = Layout();
            for (int i = 0; i < houses.Length; i++)
            {
                Pad pad = new Pad();
                pad.At = new Vector3(center.x + houses[i].X, 0f, center.z + houses[i].Z);
                float w = houses[i].TilesX * 2f;
                float d = houses[i].TilesZ * 2f;
                pad.Radius = (Mathf.Sqrt((w * w) + (d * d)) * 0.5f) + 1.5f;
                pads.Add(pad);
            }
        }

        private static bool PadsReady()
        {
            if (pads.Count == 0)
            {
                return false;
            }

            bool all = true;
            for (int i = 0; i < pads.Count; i++)
            {
                Pad pad = pads[i];
                if (!pad.Ready)
                {
                    float height;
                    if (GroundY(pad.At, out height))
                    {
                        FlattenPad(pad.At, pad.Radius);
                        pad.Height = height;
                        pad.Ready = true;
                        pads[i] = pad;
                    }
                    else
                    {
                        holdReason = PlayerNear()
                            ? "no ground height at the town"
                            : "player is not within 80 m of the town";
                    }
                }

                if (!pads[i].Ready)
                {
                    all = false;
                }
            }

            if (!all && string.IsNullOrEmpty(holdReason))
            {
                holdReason = "ground is not ready";
            }

            return all;
        }

        // Wood floors already saved near the center. -1 means the zone list could not be read.
        private static int FloorsNear(Vector3 point)
        {
            if (ZNetScene.instance == null)
            {
                return -1;
            }

            List<ZDO> list = Zdos(point);
            if (list == null)
            {
                return -1;
            }

            int count = 0;
            for (int i = 0; i < list.Count; i++)
            {
                ZDO zdo = list[i];
                if (zdo == null || Utils.DistanceXZ(zdo.GetPosition(), point) > 30f)
                {
                    continue;
                }

                GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                if (prefab != null && prefab.name == "wood_floor")
                {
                    count++;
                }
            }

            return count;
        }

        // The first heightmap that contains a point can be the distant lod. Houses need the loaded zone.
        private static Heightmap LoadedMap(Vector3 point)
        {
            List<Heightmap> found = new List<Heightmap>();
            Heightmap.FindHeightmap(point, 0f, found);
            for (int i = 0; i < found.Count; i++)
            {
                Heightmap map = found[i];
                if (map != null && !map.IsDistantLod)
                {
                    return map;
                }
            }

            return null;
        }

        // A loaded zone uses its real height. Standing in the clearing still gets a height when that zone is not compiled.
        private static bool GroundY(Vector3 pad, out float height)
        {
            height = 0f;
            Heightmap map = LoadedMap(pad);
            if (map != null && map.GetWorldHeight(pad, out height))
            {
                return true;
            }

            if (PlayerNear() && WorldGenerator.instance != null)
            {
                Color mask;
                height = WorldGenerator.instance.GetHeight(pad.x, pad.z, out mask);
                return true;
            }

            if (PlayerNear() && Player.m_localPlayer != null)
            {
                height = Player.m_localPlayer.transform.position.y;
                return true;
            }

            return false;
        }

        private static bool PlayerNear()
        {
            Player player = Player.m_localPlayer;
            if (player == null)
            {
                return false;
            }

            return Utils.DistanceXZ(player.transform.position, center) <= 80f;
        }

        private static void Build()
        {
            if (building || hamlet)
            {
                return;
            }

            if (ZNetScene.instance == null)
            {
                return;
            }

            GameObject floorPrefab = Prefab("wood_floor");
            GameObject wallPrefab = Prefab("woodwall");
            if (floorPrefab == null || wallPrefab == null)
            {
                building = true;
                Debug.LogWarning("Valheim Classes is missing wood_floor or woodwall, so the town was not built.");
                return;
            }

            building = true;
            int count = 0;
            int cleared = 0;
            int weak = 0;
            try
            {
                Fit floorFit = Measure(floorPrefab, true, false);
                Fit wallFit = Measure(wallPrefab, false, false);
                GameObject doorPrefab = Prefab("wood_door");
                Fit doorFit = Measure(doorPrefab, false, false);
                GameObject roofPrefab = Prefab("wood_roof");
                Fit roofFit = Measure(roofPrefab, false, true);
                GameObject ridgePrefab = Prefab("wood_roof_top");
                Fit ridgeFit = Measure(ridgePrefab, false, true);
                GameObject gablePrefab = Prefab("wood_wall_roof");
                Fit gableFit = Measure(gablePrefab, false, true);
                GameObject benchPrefab = Prefab("piece_workbench");
                Fit benchFit = Measure(benchPrefab, false, false);
                if (!floorFit.Ok || !wallFit.Ok)
                {
                    Debug.LogWarning("Valheim Classes could not measure the wood pieces, so the town was not built.");
                    return;
                }

                Debug.Log(string.Format(
                    CultureInfo.InvariantCulture,
                    "Valheim Classes wood pieces: floor {0:0.00} by {1:0.00}, wall height {2:0.00}, roof axis {3} high {4} rise {5:0.00} size {6:0.00} by {7:0.00}.",
                    floorFit.Size.x,
                    floorFit.Size.z,
                    wallFit.Top - wallFit.Bottom,
                    roofFit.Axis,
                    roofFit.HighSign,
                    roofFit.Rise,
                    roofFit.Size.x,
                    roofFit.Size.z));

                cleared = ClearAround();
                HousePlan[] houses = Layout();
                for (int i = 0; i < houses.Length && i < pads.Count; i++)
                {
                    count += Raise(houses[i], pads[i].Height, floorPrefab, floorFit, wallPrefab, wallFit, doorPrefab, doorFit, roofPrefab, roofFit, ridgePrefab, ridgeFit, gablePrefab, gableFit, benchPrefab, benchFit);
                }

                weak = Brace();
            }
            finally
            {
                floors.Clear();
                walls.Clear();
                roofPieces.Clear();
                if (count > 0)
                {
                    ZoneSystem.instance.SetGlobalKey(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} {1:0.##} {2:0.##}",
                        HamletKey,
                        center.x,
                        center.z));
                    hamlet = true;
                    float walk = Mathf.Sqrt((center.x * center.x) + (center.z * center.z));
                    Debug.Log(
                        "Valheim Classes built a meadows hamlet of "
                        + Layout().Length
                        + " wood houses ("
                        + count
                        + " pieces) at "
                        + center.x.ToString("0", CultureInfo.InvariantCulture)
                        + ", "
                        + center.z.ToString("0", CultureInfo.InvariantCulture)
                        + ", "
                        + walk.ToString("0", CultureInfo.InvariantCulture)
                        + " m from the center. Removed "
                        + droppedRuins
                        + " unplaced ruined houses. Cleared "
                        + cleared
                        + " trees and rocks beside the houses. Pieces with weak support: "
                        + weak
                        + ".");
                }
            }
        }

        private static int Raise(
            HousePlan plan,
            float groundY,
            GameObject floorPrefab,
            Fit floorFit,
            GameObject wallPrefab,
            Fit wallFit,
            GameObject doorPrefab,
            Fit doorFit,
            GameObject roofPrefab,
            Fit roofFit,
            GameObject ridgePrefab,
            Fit ridgeFit,
            GameObject gablePrefab,
            Fit gableFit,
            GameObject benchPrefab,
            Fit benchFit)
        {
            int count = 0;
            Vector3 origin = new Vector3(center.x + plan.X, groundY, center.z + plan.Z);
            float halfW = plan.TilesX;
            float halfD = plan.TilesZ;
            for (int z = 0; z < plan.TilesZ; z++)
            {
                for (int x = 0; x < plan.TilesX; x++)
                {
                    Vector3 at = origin;
                    at.x += -halfW + 1f + (2f * x);
                    at.z += -halfD + 1f + (2f * z);
                    at.y = groundY;
                    if (PlaceUpright(floorPrefab, floorFit, at, Quaternion.identity, KindFloor))
                    {
                        count++;
                    }
                }
            }

            int doorSide = TownSide(plan.X, plan.Z);
            count += Side(origin, groundY, 0, halfW, halfD, plan.TilesX, doorSide, plan.OpenFront, wallPrefab, wallFit, doorPrefab, doorFit);
            count += Side(origin, groundY, 1, halfW, halfD, plan.TilesX, doorSide, plan.OpenFront, wallPrefab, wallFit, doorPrefab, doorFit);
            count += Side(origin, groundY, 2, halfW, halfD, plan.TilesZ, doorSide, plan.OpenFront, wallPrefab, wallFit, doorPrefab, doorFit);
            count += Side(origin, groundY, 3, halfW, halfD, plan.TilesZ, doorSide, plan.OpenFront, wallPrefab, wallFit, doorPrefab, doorFit);

            float wallH = wallFit.Top - wallFit.Bottom;
            if (wallH < 1.2f || wallH > 2.8f)
            {
                wallH = 2f;
            }

            count += Roof(plan, origin, groundY + wallH, roofPrefab, roofFit, ridgePrefab, ridgeFit, gablePrefab, gableFit);

            if (plan.OpenFront && benchPrefab != null && benchFit.Ok)
            {
                Vector3 face = Outward(doorSide);
                Vector3 at = origin - (face * 1.2f);
                at.y = groundY;
                if (PlaceUpright(benchPrefab, benchFit, at, Quaternion.LookRotation(face, Vector3.up), KindFloor))
                {
                    count++;
                }
            }

            return count;
        }

        // side 0 is +Z, 1 is -Z, 2 is +X, 3 is -X. The door replaces the middle piece of the side that faces the green.
        private static int Side(
            Vector3 origin,
            float groundY,
            int side,
            float halfW,
            float halfD,
            int tiles,
            int doorSide,
            bool openFront,
            GameObject wallPrefab,
            Fit wallFit,
            GameObject doorPrefab,
            Fit doorFit)
        {
            int count = 0;
            float halfAlong = side <= 1 ? halfW : halfD;
            bool opening = side == doorSide;
            if (opening && openFront)
            {
                return 0;
            }

            Vector3 outward = Outward(side);
            Quaternion rot = Quaternion.LookRotation(outward, Vector3.up);
            for (int i = 0; i < tiles; i++)
            {
                float along = -halfAlong + 1f + (2f * i);
                Vector3 point = origin;
                if (side <= 1)
                {
                    point.x += along;
                    point.z += side == 0 ? halfD : -halfD;
                }
                else
                {
                    point.z += along;
                    point.x += side == 2 ? halfW : -halfW;
                }

                point.y = groundY;
                bool door = opening && i == (tiles / 2) && doorPrefab != null && doorFit.Ok;
                if (door)
                {
                    if (PlaceUpright(doorPrefab, doorFit, point, rot, KindWall))
                    {
                        count++;
                    }
                }
                else if (PlaceUpright(wallPrefab, wallFit, point, rot, KindWall))
                {
                    count++;
                }
            }

            return count;
        }

        // Slope the shorter side when it is 4 m or 8 m, so a 6 m wall is the ridge and not a broken roof run.
        private static int Roof(
            HousePlan plan,
            Vector3 origin,
            float wallTop,
            GameObject roofPrefab,
            Fit roofFit,
            GameObject ridgePrefab,
            Fit ridgeFit,
            GameObject gablePrefab,
            Fit gableFit)
        {
            if (roofPrefab == null || !roofFit.Ok || roofFit.Axis < 0 || roofFit.Rise < 0.25f)
            {
                return 0;
            }

            bool slopeZ = SlopeAlongZ(plan);
            int spanTiles = slopeZ ? plan.TilesZ : plan.TilesX;
            int alongTiles = slopeZ ? plan.TilesX : plan.TilesZ;
            if (spanTiles != 2 && spanTiles != 4)
            {
                return 0;
            }

            int count = 0;
            int rows = spanTiles / 2;
            float halfSpan = spanTiles;
            float halfAlong = alongTiles;
            float rise = roofFit.Rise;
            if (rise > 1.6f)
            {
                rise = 0.98f;
            }

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 toward = slopeZ ? new Vector3(0f, 0f, -side) : new Vector3(-side, 0f, 0f);
                for (int row = 0; row < rows; row++)
                {
                    float lowDist = halfSpan - (row * 2f);
                    float y = wallTop + (row * rise) - 0.05f;
                    for (int a = 0; a < alongTiles; a++)
                    {
                        float along = -halfAlong + 1f + (2f * a);
                        Vector3 eave = origin;
                        if (slopeZ)
                        {
                            eave.x += along;
                            eave.z += side * lowDist;
                        }
                        else
                        {
                            eave.z += along;
                            eave.x += side * lowDist;
                        }

                        eave += toward * 0.06f;
                        eave.y = y;
                        if (PlaceSlope(roofPrefab, roofFit, eave, toward, true))
                        {
                            count++;
                        }
                    }

                    if (gablePrefab != null && gableFit.Ok && gableFit.Axis >= 0)
                    {
                        for (int end = -1; end <= 1; end += 2)
                        {
                            Vector3 gable = origin;
                            if (slopeZ)
                            {
                                gable.x += end * halfAlong;
                                gable.z += side * lowDist;
                            }
                            else
                            {
                                gable.z += end * halfAlong;
                                gable.x += side * lowDist;
                            }

                            gable += toward * 0.02f;
                            gable.y = y;
                            if (PlaceSlope(gablePrefab, gableFit, gable, toward, false))
                            {
                                count++;
                            }
                        }
                    }
                }
            }

            if (ridgePrefab != null && ridgeFit.Ok)
            {
                float y = wallTop + (rows * rise);
                Vector3 along = slopeZ ? Vector3.right : Vector3.forward;
                for (int a = 0; a < alongTiles; a++)
                {
                    float alongPos = -halfAlong + 1f + (2f * a);
                    Vector3 at = origin;
                    if (slopeZ)
                    {
                        at.x += alongPos;
                    }
                    else
                    {
                        at.z += alongPos;
                    }

                    at.y = y;
                    if (PlaceRidge(ridgePrefab, ridgeFit, at, along))
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        private static bool SlopeAlongZ(HousePlan plan)
        {
            bool z = plan.TilesZ == 2 || plan.TilesZ == 4;
            bool x = plan.TilesX == 2 || plan.TilesX == 4;
            if (z && x)
            {
                return plan.TilesZ <= plan.TilesX;
            }

            return z;
        }

        // House offset points at the green. The door goes on that side.
        private static int TownSide(float x, float z)
        {
            if (Mathf.Abs(x) >= Mathf.Abs(z))
            {
                return x >= 0f ? 3 : 2;
            }

            return z >= 0f ? 1 : 0;
        }

        private static Vector3 Outward(int side)
        {
            if (side == 0)
            {
                return Vector3.forward;
            }

            if (side == 1)
            {
                return Vector3.back;
            }

            if (side == 2)
            {
                return Vector3.right;
            }

            return Vector3.left;
        }

        private static GameObject Prefab(string name)
        {
            if (ZNetScene.instance == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            return ZNetScene.instance.GetPrefab(name);
        }

        // deck puts the collider center on the anchor (floors). Walls use the collider bottom. slope reads the mesh.
        private static Fit Measure(GameObject prefab, bool deck, bool slope)
        {
            Fit fit = new Fit();
            fit.Axis = -2;
            if (prefab == null)
            {
                return fit;
            }

            Transform root = prefab.transform;
            bool any = false;
            Bounds box = new Bounds(Vector3.zero, Vector3.zero);
            Collider[] cols = prefab.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                Collider col = cols[i];
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                if (SkipVisual(col.gameObject.name))
                {
                    continue;
                }

                BoxCollider boxCol = col as BoxCollider;
                if (boxCol != null)
                {
                    AddLocal(root, boxCol.transform, new Bounds(boxCol.center, boxCol.size), ref any, ref box);
                    continue;
                }

                MeshCollider meshCol = col as MeshCollider;
                if (meshCol != null && meshCol.sharedMesh != null)
                {
                    AddLocal(root, meshCol.transform, meshCol.sharedMesh.bounds, ref any, ref box);
                    continue;
                }

                AddWorld(root, col.bounds, ref any, ref box);
            }

            if (!any)
            {
                return fit;
            }

            fit.Ok = true;
            fit.Center = box.center;
            fit.Size = box.size;
            fit.Bottom = box.min.y;
            fit.Top = box.max.y;
            fit.Peak = new Vector3(box.center.x, box.max.y, box.center.z);
            if (deck)
            {
                fit.LowAnchor = box.center;
            }
            else
            {
                fit.LowAnchor = new Vector3(box.center.x, box.min.y, box.center.z);
            }

            if (slope)
            {
                ReadSlope(prefab, root, ref fit);
            }

            return fit;
        }

        // Worn, broken, and snow meshes sit in the same prefab and would pull the measured eave off the real piece.
        private static bool SkipVisual(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            return name.IndexOf("worn", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("broken", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("snow", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("damage", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void AddLocal(Transform root, Transform space, Bounds local, ref bool any, ref Bounds box)
        {
            Vector3 c = local.center;
            Vector3 e = local.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + new Vector3(
                    (i & 1) == 0 ? -e.x : e.x,
                    (i & 2) == 0 ? -e.y : e.y,
                    (i & 4) == 0 ? -e.z : e.z);
                AddPoint(root.InverseTransformPoint(space.TransformPoint(corner)), ref any, ref box);
            }
        }

        private static void AddWorld(Transform root, Bounds world, ref bool any, ref Bounds box)
        {
            Vector3 c = world.center;
            Vector3 e = world.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + new Vector3(
                    (i & 1) == 0 ? -e.x : e.x,
                    (i & 2) == 0 ? -e.y : e.y,
                    (i & 4) == 0 ? -e.z : e.z);
                AddPoint(root.InverseTransformPoint(corner), ref any, ref box);
            }
        }

        private static void AddPoint(Vector3 point, ref bool any, ref Bounds box)
        {
            if (!any)
            {
                box = new Bounds(point, Vector3.zero);
                any = true;
                return;
            }

            box.Encapsulate(point);
        }

        // The high half of the mesh says which local side is the ridge. A cap whose high and low averages meet is a ridge piece.
        private static void ReadSlope(GameObject prefab, Transform root, ref Fit fit)
        {
            List<Vector3> verts = new List<Vector3>();
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter filter = filters[i];
                if (filter == null || filter.sharedMesh == null || SkipVisual(filter.gameObject.name))
                {
                    continue;
                }

                Vector3[] source = filter.sharedMesh.vertices;
                for (int v = 0; v < source.Length; v++)
                {
                    Vector3 at = root.InverseTransformPoint(filter.transform.TransformPoint(source[v]));
                    verts.Add(at);
                    if (at.y < minY)
                    {
                        minY = at.y;
                    }

                    if (at.y > maxY)
                    {
                        maxY = at.y;
                    }
                }
            }

            if (verts.Count < 12 || maxY - minY < 0.2f)
            {
                return;
            }

            float mid = (minY + maxY) * 0.5f;
            Vector3 high = Vector3.zero;
            Vector3 low = Vector3.zero;
            int highCount = 0;
            int lowCount = 0;
            float lowMinX = float.MaxValue;
            float lowMaxX = float.MinValue;
            float lowMinZ = float.MaxValue;
            float lowMaxZ = float.MinValue;
            float highMinX = float.MaxValue;
            float highMaxX = float.MinValue;
            float highMinZ = float.MaxValue;
            float highMaxZ = float.MinValue;
            Vector3 peak = Vector3.zero;
            int peakCount = 0;
            float peakCut = maxY - 0.15f;
            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 at = verts[i];
                if (at.y >= peakCut)
                {
                    peak += at;
                    peakCount++;
                }

                if (at.y >= mid)
                {
                    high += at;
                    highCount++;
                    if (at.x < highMinX)
                    {
                        highMinX = at.x;
                    }

                    if (at.x > highMaxX)
                    {
                        highMaxX = at.x;
                    }

                    if (at.z < highMinZ)
                    {
                        highMinZ = at.z;
                    }

                    if (at.z > highMaxZ)
                    {
                        highMaxZ = at.z;
                    }
                }
                else
                {
                    low += at;
                    lowCount++;
                    if (at.x < lowMinX)
                    {
                        lowMinX = at.x;
                    }

                    if (at.x > lowMaxX)
                    {
                        lowMaxX = at.x;
                    }

                    if (at.z < lowMinZ)
                    {
                        lowMinZ = at.z;
                    }

                    if (at.z > lowMaxZ)
                    {
                        lowMaxZ = at.z;
                    }
                }
            }

            if (highCount == 0 || lowCount == 0)
            {
                return;
            }

            high /= highCount;
            low /= lowCount;
            if (peakCount > 0)
            {
                fit.Peak = peak / peakCount;
            }

            float dx = Mathf.Abs(high.x - low.x);
            float dz = Mathf.Abs(high.z - low.z);
            if (dx < 0.25f && dz < 0.25f)
            {
                fit.Axis = -1;
                fit.LowAnchor = fit.Peak;
                fit.Rise = maxY - minY;
                return;
            }

            bool useZ = dz >= dx;
            fit.Axis = useZ ? 2 : 0;
            fit.HighSign = useZ ? (high.z >= low.z ? 1 : -1) : (high.x >= low.x ? 1 : -1);
            float lowEdge = fit.HighSign > 0
                ? (useZ ? lowMinZ : lowMinX)
                : (useZ ? lowMaxZ : lowMaxX);
            float highEdge = fit.HighSign > 0
                ? (useZ ? highMaxZ : highMaxX)
                : (useZ ? highMinZ : highMinX);
            Vector3 edgeSum = Vector3.zero;
            int edgeCount = 0;
            float highY = 0f;
            int highEdgeCount = 0;
            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 at = verts[i];
                float axis = useZ ? at.z : at.x;
                if (Mathf.Abs(axis - lowEdge) <= 0.3f && at.y <= mid + 0.05f)
                {
                    edgeSum += at;
                    edgeCount++;
                }

                if (Mathf.Abs(axis - highEdge) <= 0.3f && at.y >= mid - 0.05f)
                {
                    highY += at.y;
                    highEdgeCount++;
                }
            }

            if (edgeCount > 0)
            {
                fit.LowAnchor = edgeSum / edgeCount;
            }

            float highAverage = highEdgeCount > 0 ? highY / highEdgeCount : maxY;
            fit.Rise = highAverage - fit.LowAnchor.y;
            if (fit.Rise < 0.2f)
            {
                fit.Axis = -2;
            }
        }

        private static bool PlaceUpright(GameObject prefab, Fit fit, Vector3 anchorWorld, Quaternion rot, int kind)
        {
            if (prefab == null || !fit.Ok)
            {
                return false;
            }

            return PlacePiece(prefab, anchorWorld - (rot * fit.LowAnchor), rot, kind);
        }

        // LowAnchor is the eave. towardRidge is the horizontal direction the high side has to face.
        // turnGrain yaws the thatch a quarter turn so the straw runs down the slope instead of along the eave.
        private static bool PlaceSlope(GameObject prefab, Fit fit, Vector3 eave, Vector3 towardRidge, bool turnGrain)
        {
            if (prefab == null || !fit.Ok || fit.Axis < 0)
            {
                return false;
            }

            Vector3 want = towardRidge;
            want.y = 0f;
            if (want.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            want.Normalize();
            Vector3 forward;
            if (fit.Axis == 2)
            {
                forward = fit.HighSign > 0 ? want : -want;
            }
            else
            {
                Vector3 wantX = fit.HighSign > 0 ? want : -want;
                forward = Vector3.Cross(wantX, Vector3.up);
            }

            if (forward.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            Quaternion rot = Quaternion.LookRotation(forward.normalized, Vector3.up);
            if (!turnGrain)
            {
                return PlacePiece(prefab, eave - (rot * fit.LowAnchor), rot, KindRoof);
            }

            rot = rot * Quaternion.Euler(0f, 90f, 0f);
            Vector3 seat = new Vector3(fit.Center.x, fit.Bottom, fit.Center.z);
            Vector3 at = eave + (want * 1f);
            at.y = eave.y;
            return PlacePiece(prefab, at - (rot * seat), rot, KindRoof);
        }

        private static bool PlaceRidge(GameObject prefab, Fit fit, Vector3 peakAt, Vector3 alongRidge)
        {
            if (prefab == null || !fit.Ok)
            {
                return false;
            }

            Vector3 along = alongRidge;
            along.y = 0f;
            if (along.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            along.Normalize();
            Quaternion rot;
            if (fit.Size.x >= fit.Size.z)
            {
                rot = Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up);
            }
            else
            {
                rot = Quaternion.LookRotation(along, Vector3.up);
            }

            Vector3 anchor = new Vector3(fit.Center.x, fit.Top, fit.Center.z);
            return PlacePiece(prefab, peakAt - (rot * anchor), rot, KindRoof);
        }

        private static bool PlacePiece(GameObject prefab, Vector3 pos, Quaternion rot, int kind)
        {
            GameObject go = UnityEngine.Object.Instantiate(prefab, pos, rot);
            if (go == null)
            {
                return false;
            }

            ZNetView view = go.GetComponent<ZNetView>();
            if (view != null && view.IsValid())
            {
                ZDO zdo = view.GetZDO();
                if (zdo != null)
                {
                    zdo.SetPosition(pos);
                    zdo.SetRotation(rot);
                }
            }

            Piece piece = go.GetComponent<Piece>();
            if (piece != null)
            {
                piece.SetCreator(CreatorId, default(Splatform.PlatformUserID));
            }

            WearNTear wear = go.GetComponent<WearNTear>();
            if (wear != null)
            {
                if (kind == KindFloor)
                {
                    floors.Add(wear);
                }
                else if (kind == KindWall)
                {
                    walls.Add(wear);
                }
                else
                {
                    roofPieces.Add(wear);
                }
            }

            return true;
        }

        // Floors first so the walls and roofs read ground support from them. A second pass lets the inner roof see the outer one.
        private static int Brace()
        {
            Physics.SyncTransforms();
            BraceList(floors);
            BraceList(walls);
            BraceList(roofPieces);
            BraceList(floors);
            BraceList(walls);
            BraceList(roofPieces);
            return Weak(floors) + Weak(walls) + Weak(roofPieces);
        }

        private static void BraceList(List<WearNTear> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                WearNTear wear = list[i];
                if (wear != null)
                {
                    wear.UpdateSupport();
                }
            }
        }

        private static int Weak(List<WearNTear> list)
        {
            int weak = 0;
            for (int i = 0; i < list.Count; i++)
            {
                WearNTear wear = list[i];
                if (wear != null && !wear.HaveSupport())
                {
                    weak++;
                }
            }

            return weak;
        }

        // Only registrations that have not spawned yet. Houses the player can already see stay where they are.
        private static int DropRuins()
        {
            Dictionary<Vector2s, ZoneSystem.LocationInstance> map = ZoneSystem.instance.m_locationInstances;
            if (map == null)
            {
                return 0;
            }

            List<Vector2s> drop = new List<Vector2s>();
            foreach (KeyValuePair<Vector2s, ZoneSystem.LocationInstance> pair in map)
            {
                ZoneSystem.LocationInstance place = pair.Value;
                if (place.m_placed || place.m_location == null || !OldHouse(place.m_location.m_prefabName))
                {
                    continue;
                }

                if (Utils.DistanceXZ(place.m_position, center) > RuinReach)
                {
                    continue;
                }

                drop.Add(pair.Key);
            }

            for (int i = 0; i < drop.Count; i++)
            {
                map.Remove(drop[i]);
            }

            return drop.Count;
        }

        private static bool OldHouse(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            for (int i = 0; i < OldHouses.Length; i++)
            {
                if (name == OldHouses[i])
                {
                    return true;
                }
            }

            return false;
        }

        private static bool FindSite(out Vector3 spot)
        {
            spot = Vector3.zero;
            rejectBiome = 0;
            rejectWater = 0;
            rejectCliff = 0;
            rejectLocation = 0;
            rejectPlayer = 0;
            keeps = Snapshot();
            float best = float.MaxValue;
            bool found = false;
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

                    if (!SpotDry(at))
                    {
                        rejectWater++;
                        continue;
                    }

                    if (ZoneSystem.instance.ZoneHasLocation(at) || Near(at, 24f))
                    {
                        rejectLocation++;
                        continue;
                    }

                    if (Generated(at) && PlayerBuilt(at))
                    {
                        rejectPlayer++;
                        continue;
                    }

                    if (dist < best)
                    {
                        best = dist;
                        spot = at;
                        found = true;
                    }
                }
            }

            keeps = null;
            if (!found)
            {
                Debug.LogWarning(
                    "Valheim Classes found no meadows for a town between "
                    + MinOrigin.ToString("0", CultureInfo.InvariantCulture)
                    + " m and "
                    + MaxOrigin.ToString("0", CultureInfo.InvariantCulture)
                    + " m from the center. It will try again the next time this world loads. Skipped: not meadows "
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
            }

            return found;
        }

        // The center and every house pad have to sit at least DryMargin above the sea. A floor already in the lake counts too.
        private static bool SpotDry(Vector3 spot)
        {
            if (UnderWater(spot) || PiecesInWater(spot))
            {
                return false;
            }

            HousePlan[] houses = Layout();
            for (int i = 0; i < houses.Length; i++)
            {
                if (UnderWater(new Vector3(spot.x + houses[i].X, 0f, spot.z + houses[i].Z)))
                {
                    return false;
                }
            }

            return true;
        }

        // Generator height under the point. Beaches and shallows are wet, so the floor stays out of the lake.
        private static bool UnderWater(Vector3 point)
        {
            if (WorldGenerator.instance == null || ZoneSystem.instance == null)
            {
                return false;
            }

            Color mask;
            float height = WorldGenerator.instance.GetHeight(point.x, point.z, out mask);
            return height - ZoneSystem.instance.m_waterLevel < DryMargin;
        }

        // A wood piece or ruined house whose saved height is in the water means this spot is the lake town.
        private static bool PiecesInWater(Vector3 spot)
        {
            if (ZoneSystem.instance == null)
            {
                return false;
            }

            List<ZDO> list = Zdos(spot);
            if (list == null)
            {
                return false;
            }

            float limit = ZoneSystem.instance.m_waterLevel + DryMargin;
            for (int i = 0; i < list.Count; i++)
            {
                ZDO zdo = list[i];
                if (zdo == null || Utils.DistanceXZ(zdo.GetPosition(), spot) > 48f)
                {
                    continue;
                }

                GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
                if (prefab == null || (!OurPiece(prefab.name) && !OldHouse(prefab.name)))
                {
                    continue;
                }

                float y = zdo.GetPosition().y;
                if (y > 1f && y < limit)
                {
                    return true;
                }
            }

            return false;
        }

        // Removes this mod's wood pieces and ruined WoodHouse shells that are standing in the water around the old center.
        private static int RemoveWetBuildings(Vector3 at)
        {
            if (ZNetScene.instance == null || ZDOMan.instance == null)
            {
                return 0;
            }

            int removed = 0;
            int bands = Mathf.CeilToInt(WetReach / ZoneSize) + 1;
            int zx = Mathf.FloorToInt((at.x + 32f) / ZoneSize);
            int zy = Mathf.FloorToInt((at.z + 32f) / ZoneSize);
            HashSet<ZDOID> seen = new HashSet<ZDOID>();
            for (int y = zy - bands; y <= zy + bands; y++)
            {
                for (int x = zx - bands; x <= zx + bands; x++)
                {
                    List<ZDO> list = Zdos(new Vector3(x * ZoneSize, 0f, y * ZoneSize));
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

                        Vector3 pos = zdo.GetPosition();
                        if (Utils.DistanceXZ(pos, at) > WetReach || !StandingInWater(pos))
                        {
                            continue;
                        }

                        GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                        if (prefab == null)
                        {
                            continue;
                        }

                        if (OldHouse(prefab.name) || (OurPiece(prefab.name) && OurCreator(zdo)))
                        {
                            RemoveZdo(zdo);
                            removed++;
                        }
                    }
                }
            }

            return removed;
        }

        // Saved piece height below the dry line, or generator ground under the point.
        private static bool StandingInWater(Vector3 pos)
        {
            if (ZoneSystem.instance == null)
            {
                return false;
            }

            float limit = ZoneSystem.instance.m_waterLevel + DryMargin;
            if (pos.y > 1f && pos.y < limit)
            {
                return true;
            }

            return UnderWater(pos);
        }

        private static bool OurCreator(ZDO zdo)
        {
            long creator = zdo.GetLong("creator", 0L);
            return creator == 0L || creator == CreatorId;
        }

        private static bool OurPiece(string name)
        {
            return name == "wood_floor"
                || name == "woodwall"
                || name == "wood_door"
                || name == "wood_roof"
                || name == "wood_roof_top"
                || name == "wood_wall_roof"
                || name == "piece_workbench";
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

            if (height - ZoneSystem.instance.m_waterLevel < DryMargin)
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

        // A few meters around each house, once. The old town radius cleared hundreds of meters and is not used.
        private static int ClearAround()
        {
            if (ZNetScene.instance == null)
            {
                return 0;
            }

            HousePlan[] houses = Layout();
            HashSet<ZDOID> seen = new HashSet<ZDOID>();
            int cleared = 0;
            for (int h = 0; h < houses.Length; h++)
            {
                Vector3 at = new Vector3(center.x + houses[h].X, 0f, center.z + houses[h].Z);
                float w = houses[h].TilesX * 2f;
                float d = houses[h].TilesZ * 2f;
                float radius = (Mathf.Sqrt((w * w) + (d * d)) * 0.5f) + ClearMargin;
                int zx = Mathf.FloorToInt((at.x + 32f) / ZoneSize);
                int zy = Mathf.FloorToInt((at.z + 32f) / ZoneSize);
                for (int y = zy - 1; y <= zy + 1; y++)
                {
                    for (int x = zx - 1; x <= zx + 1; x++)
                    {
                        List<ZDO> list = Zdos(new Vector3(x * ZoneSize, 0f, y * ZoneSize));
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

                            if (Utils.DistanceXZ(zdo.GetPosition(), at) > radius)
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

        // A loaded compiler can take a small hoe-style pad. A missing compiler must not block the houses.
        private static void FlattenPad(Vector3 pad, float radius)
        {
            Heightmap map = LoadedMap(pad);
            if (map == null)
            {
                return;
            }

            float target;
            if (!map.GetWorldHeight(pad, out target))
            {
                return;
            }

            TerrainComp comp = TerrainComp.FindTerrainCompiler(map.transform.position);
            if (comp == null || !Open(comp))
            {
                return;
            }
            bool[] modified = Traverse.Create(comp).Field("m_modifiedHeight").GetValue<bool[]>();
            float[] level = Traverse.Create(comp).Field("m_levelDelta").GetValue<float[]>();
            float[] smooth = Traverse.Create(comp).Field("m_smoothDelta").GetValue<float[]>();
            if (modified == null || level == null || smooth == null)
            {
                return;
            }

            List<Piece> pieces = new List<Piece>();
            Piece.GetAllPiecesInRadius(pad, radius + 4f, pieces);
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
                    if (distance > radius || PlayerPiece(point, pieces))
                    {
                        continue;
                    }

                    int index = (z * pitch) + x;
                    if (index < 0 || index >= level.Length || index >= smooth.Length || index >= modified.Length)
                    {
                        continue;
                    }

                    float current = origin.y + map.GetHeight(x, z);
                    float weight = Mathf.Clamp01((radius - distance) / PadEdge);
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
                return;
            }

            Traverse data = Traverse.Create(comp);
            data.Field("m_operations").SetValue(data.Field("m_operations").GetValue<int>() + 1);
            data.Field("m_lastOpPoint").SetValue(pad);
            data.Field("m_lastOpRadius").SetValue(radius);
            AccessTools.Method(typeof(TerrainComp), "Save").Invoke(comp, new object[] { false });
            map.Poke(0, false);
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

        // New trees are kept off the hamlet. The saved town radius from the ruined-house pass is not applied.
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

                if (Mathf.Abs(center.x - zoneCenter.x) < 32f + KeepRadius && Mathf.Abs(center.z - zoneCenter.z) < 32f + KeepRadius)
                {
                    areas.Add(Activator.CreateInstance(area, center, KeepRadius));
                }
            }
        }
    }
}
