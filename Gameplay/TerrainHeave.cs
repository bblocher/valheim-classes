using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Heaves the ground into ridges and pits through the game's terrain compilers, then settles it again.
    /// Only the caster's client edits terrain, and the game shares the change with everyone.
    /// </summary>
    public static class TerrainHeave
    {
        private const float Cell = 2f;
        private const float MinHeight = 1f;
        private const float MaxHeight = 2.2f;
        private const float Footing = 1.5f;
        private const float PieceGap = 1.5f;
        private const float Limit = 8f;

        private sealed class Change
        {
            public Vector3 At;
            public float Ends;
            public float Radius;
            public Vector3 Center;
            public readonly Dictionary<int, float> Added = new Dictionary<int, float>();
            public readonly List<int> Fresh = new List<int>();
        }

        private static readonly List<Change> changes = new List<Change>();
        private static int warded;
        private static int sited;
        private static int built;
        private static int stood;

        /// <summary>
        /// Raises and dips the ground in a circle. Ground under buildings, inside wards the caster cannot use,
        /// inside no-build world locations, under a player's feet, and inside dungeons is left alone.
        /// </summary>
        /// <param name="center">The middle of the circle.</param>
        /// <param name="radius">The radius in meters.</param>
        /// <param name="seconds">How long before the ground settles back.</param>
        public static void Raise(Vector3 center, float radius, float seconds)
        {
            if (center.y > 3000f)
            {
                return;
            }

            List<Heightmap> maps = new List<Heightmap>();
            Heightmap.FindHeightmap(center, radius, maps);
            List<Piece> pieces = new List<Piece>();
            Piece.GetAllPiecesInRadius(center, radius + 40f, pieces);
            pieces.RemoveAll(delegate (Piece piece) { return piece == null || !piece.IsPlacedByPlayer(); });
            float seed = Random.Range(0f, 1000f);
            int moved = 0;
            warded = sited = built = stood = 0;
            for (int i = 0; i < maps.Count; i++)
            {
                Heightmap map = maps[i];
                if (map == null || map.IsDistantLod)
                {
                    continue;
                }

                TerrainComp comp = map.GetAndCreateTerrainCompiler();
                if (comp == null || !Open(comp))
                {
                    continue;
                }

                Change change = new Change();
                change.At = map.transform.position;
                change.Ends = Time.time + seconds;
                change.Center = center;
                change.Radius = radius;
                Shape(comp, map, change, pieces, seed);
                if (change.Added.Count > 0)
                {
                    moved += change.Added.Count;
                    changes.Add(change);
                    Publish(comp, map, center, radius);
                }
            }

            string summary = "heaved " + moved + " ground points on " + maps.Count + " patches; left alone: ward " + warded
                + ", location " + sited + ", building " + built + ", player " + stood;
            ZLog.Log("Difficult Terrain " + summary);
            SkillAudit.Detail(summary);
            if (moved == 0 && Player.m_localPlayer != null)
            {
                Player.m_localPlayer.Message(MessageHud.MessageType.Center, "The ground here cannot be broken.");
            }
        }

        /// <summary>
        /// Settles any ground whose time is up. A patch that has unloaded settles when it is next loaded.
        /// </summary>
        public static void Tick()
        {
            for (int i = changes.Count - 1; i >= 0; i--)
            {
                if (Time.time >= changes[i].Ends && Settle(changes[i]))
                {
                    changes.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Settles everything still heaved, for leaving the world.
        /// </summary>
        public static void SettleAll()
        {
            for (int i = changes.Count - 1; i >= 0; i--)
            {
                Settle(changes[i]);
            }

            changes.Clear();
        }

        private static void Shape(TerrainComp comp, Heightmap map, Change change, List<Piece> pieces, float seed)
        {
            bool[] modified = Traverse.Create(comp).Field("m_modifiedHeight").GetValue<bool[]>();
            float[] level = Traverse.Create(comp).Field("m_levelDelta").GetValue<float[]>();
            if (modified == null || level == null)
            {
                return;
            }

            int width = map.m_width;
            int pitch = width + 1;
            Vector3 origin = map.transform.position;
            for (int z = 0; z < pitch; z++)
            {
                for (int x = 0; x < pitch; x++)
                {
                    // Vertex positions come from the world, so two patches agree along their shared edge.
                    Vector3 point = new Vector3(origin.x + ((x - (width / 2)) * map.m_scale), change.Center.y, origin.z + ((z - (width / 2)) * map.m_scale));
                    float distance = Utils.DistanceXZ(point, change.Center);
                    if (distance > change.Radius || Protected(point, pieces))
                    {
                        continue;
                    }

                    int index = (z * pitch) + x;
                    float delta = Height(point, seed) * Mathf.Clamp01((change.Radius - distance) / Cell);
                    float next = Mathf.Clamp(level[index] + delta, -Limit, Limit);
                    float added = next - level[index];
                    if (Mathf.Abs(added) < 0.01f)
                    {
                        continue;
                    }

                    if (!modified[index])
                    {
                        change.Fresh.Add(index);
                    }

                    level[index] = next;
                    modified[index] = true;
                    change.Added[index] = added;
                }
            }
        }

        // A checkerboard of two meter blocks, up then down, each a different height.
        private static float Height(Vector3 point, float seed)
        {
            int x = Mathf.FloorToInt(point.x / Cell);
            int z = Mathf.FloorToInt(point.z / Cell);
            float sign = ((x + z) & 1) == 0 ? 1f : -1f;
            float noise = Mathf.Abs(Mathf.Sin((x * 12.9898f) + (z * 78.233f) + seed) * 43758.5453f);
            return sign * Mathf.Lerp(MinHeight, MaxHeight, noise - Mathf.Floor(noise));
        }

        private static bool Protected(Vector3 point, List<Piece> pieces)
        {
            // The same ground a hoe may not touch: other players' wards and no-build locations.
            if (!PrivateArea.CheckAccess(point, 0f, false, true))
            {
                warded++;
                return true;
            }

            if (Location.IsInsideNoBuildLocation(point))
            {
                sited++;
                return true;
            }

            List<Player> players = GameRefs.Players;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != null && Utils.DistanceXZ(players[i].transform.position, point) < Footing)
                {
                    stood++;
                    return true;
                }
            }

            for (int i = 0; i < pieces.Count; i++)
            {
                if (Utils.DistanceXZ(pieces[i].transform.position, point) < PieceGap)
                {
                    built++;
                    return true;
                }
            }

            return false;
        }

        // Takes ownership and reads the newest saved terrain before editing it.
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

        private static void Publish(TerrainComp comp, Heightmap map, Vector3 center, float radius)
        {
            Traverse data = Traverse.Create(comp);
            data.Field("m_operations").SetValue(data.Field("m_operations").GetValue<int>() + 1);
            data.Field("m_lastOpPoint").SetValue(center);
            data.Field("m_lastOpRadius").SetValue(radius);
            AccessTools.Method(typeof(TerrainComp), "Save").Invoke(comp, new object[] { false });
            map.Poke(1, false);
            if (ClutterSystem.instance != null)
            {
                ClutterSystem.instance.ResetGrass(center, radius);
            }
        }

        // Takes back exactly what this cast added, so other digging in the same spot survives.
        private static bool Settle(Change change)
        {
            TerrainComp comp = TerrainComp.FindTerrainCompiler(change.At);
            Heightmap map = Heightmap.FindHeightmap(change.At);
            if (comp == null || map == null || !Open(comp))
            {
                return false;
            }

            bool[] modified = Traverse.Create(comp).Field("m_modifiedHeight").GetValue<bool[]>();
            float[] level = Traverse.Create(comp).Field("m_levelDelta").GetValue<float[]>();
            float[] smooth = Traverse.Create(comp).Field("m_smoothDelta").GetValue<float[]>();
            foreach (KeyValuePair<int, float> entry in change.Added)
            {
                level[entry.Key] -= entry.Value;
            }

            for (int i = 0; i < change.Fresh.Count; i++)
            {
                int index = change.Fresh[i];
                if (Mathf.Abs(level[index]) < 0.001f && smooth[index] == 0f)
                {
                    level[index] = 0f;
                    modified[index] = false;
                }
            }

            Publish(comp, map, change.Center, change.Radius);
            return true;
        }
    }

    /// <summary>
    /// Settles heaved ground before the world is saved and left.
    /// </summary>
    [HarmonyPatch(typeof(Game), "Shutdown")]
    public static class TerrainHeaveShutdownPatch
    {
        /// <summary>
        /// Puts the terrain back.
        /// </summary>
        [HarmonyPrefix]
        public static void Prefix()
        {
            TerrainHeave.SettleAll();
        }
    }
}
