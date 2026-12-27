using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Deforms real Valheim terrain during Druid's Earthquake through the game's terrain compilers.
    /// Only the caster's client edits terrain, and Valheim syncs the updated ZDO to every player.
    /// </summary>
    public static class QuakeTerrain
    {
        private const float PieceGap = 1.5f;
        private const float Limit = 4f;
        private const float MinRadius = 2.0f;
        private const float MaxRadius = 3.0f;
        private const float MinDelta = 0.4f;
        private const float MaxDelta = 0.65f;
        private const float PaintThreshold = 0.35f;

        private static readonly Color Dirt = new Color(1f, 0f, 0f, 1f);

        /// <summary>
        /// Applies one balanced heave-and-dip deformation pulse inside an Earthquake circle,
        /// churning the affected ground into bare dirt while leaving wards, no-build locations,
        /// player buildings, and dungeon interiors untouched.
        /// </summary>
        /// <param name="center">The center of the Earthquake.</param>
        /// <param name="radius">The radius of the Earthquake in meters.</param>
        public static void Pulse(Vector3 center, float radius)
        {
            if (center.y > 3000f || radius <= 0.5f)
            {
                return;
            }

            List<Heightmap> maps = new List<Heightmap>();
            Heightmap.FindHeightmap(center, radius, maps);
            if (maps.Count == 0)
            {
                return;
            }

            List<Piece> pieces = new List<Piece>();
            Piece.GetAllPiecesInRadius(center, radius + 40f, pieces);
            pieces.RemoveAll(delegate (Piece piece) { return piece == null || !piece.IsPlacedByPlayer(); });

            float spread = Mathf.Max(0.5f, radius * 0.72f);
            Vector2 offRaise = Random.insideUnitCircle * spread;
            Vector2 offLower = Random.insideUnitCircle * spread;
            Vector3 raiseAt = new Vector3(center.x + offRaise.x, center.y, center.z + offRaise.y);
            Vector3 lowerAt = new Vector3(center.x + offLower.x, center.y, center.z + offLower.y);
            float raiseRadius = Random.Range(MinRadius, MaxRadius);
            float lowerRadius = Random.Range(MinRadius, MaxRadius);
            float raiseDelta = Random.Range(MinDelta, MaxDelta);
            float lowerDelta = -Random.Range(MinDelta, MaxDelta);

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

                if (Apply(comp, map, center, radius, pieces, raiseAt, raiseRadius, raiseDelta, lowerAt, lowerRadius, lowerDelta))
                {
                    Publish(comp, map, center, radius);
                }
            }
        }

        private static bool Apply(
            TerrainComp comp,
            Heightmap map,
            Vector3 center,
            float radius,
            List<Piece> pieces,
            Vector3 raiseAt,
            float raiseRadius,
            float raiseDelta,
            Vector3 lowerAt,
            float lowerRadius,
            float lowerDelta)
        {
            Traverse data = Traverse.Create(comp);
            bool[] modifiedHeight = data.Field("m_modifiedHeight").GetValue<bool[]>();
            float[] level = data.Field("m_levelDelta").GetValue<float[]>();
            bool[] modifiedPaint = data.Field("m_modifiedPaint").GetValue<bool[]>();
            Color[] paint = data.Field("m_paintMask").GetValue<Color[]>();
            if (modifiedHeight == null || level == null)
            {
                return false;
            }

            int width = map.m_width;
            int pitch = width + 1;
            Vector3 origin = map.transform.position;
            bool changed = false;

            for (int z = 0; z < pitch; z++)
            {
                for (int x = 0; x < pitch; x++)
                {
                    Vector3 point = new Vector3(
                        origin.x + ((x - (width / 2)) * map.m_scale),
                        center.y,
                        origin.z + ((z - (width / 2)) * map.m_scale));

                    if (Utils.DistanceXZ(point, center) > radius)
                    {
                        continue;
                    }

                    float distRaise = Utils.DistanceXZ(point, raiseAt);
                    float distLower = Utils.DistanceXZ(point, lowerAt);
                    if (distRaise >= raiseRadius && distLower >= lowerRadius)
                    {
                        continue;
                    }

                    if (Protected(point, pieces))
                    {
                        continue;
                    }

                    float fallRaise = distRaise < raiseRadius ? Mathf.Cos((distRaise / raiseRadius) * (Mathf.PI * 0.5f)) : 0f;
                    float fallLower = distLower < lowerRadius ? Mathf.Cos((distLower / lowerRadius) * (Mathf.PI * 0.5f)) : 0f;
                    float delta = (raiseDelta * fallRaise * fallRaise) + (lowerDelta * fallLower * fallLower);

                    int index = (z * pitch) + x;
                    float next = Mathf.Clamp(level[index] + delta, -Limit, Limit);
                    if (Mathf.Abs(next - level[index]) >= 0.01f)
                    {
                        level[index] = next;
                        modifiedHeight[index] = true;
                        changed = true;
                    }

                    if (modifiedPaint != null && paint != null && index < paint.Length && Mathf.Max(fallRaise, fallLower) > PaintThreshold)
                    {
                        Color dirt = Dirt;
                        dirt.a = paint[index].a;
                        if (paint[index] != dirt || !modifiedPaint[index])
                        {
                            paint[index] = dirt;
                            modifiedPaint[index] = true;
                            changed = true;
                        }
                    }
                }
            }

            return changed;
        }

        private static bool Protected(Vector3 point, List<Piece> pieces)
        {
            if (!PrivateArea.CheckAccess(point, 0f, false, true))
            {
                return true;
            }

            if (Location.IsInsideNoBuildLocation(point))
            {
                return true;
            }

            for (int i = 0; i < pieces.Count; i++)
            {
                if (Utils.DistanceXZ(pieces[i].transform.position, point) < PieceGap)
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
    }
}
