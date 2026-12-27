using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Procedural skinned 3D geometry for the five Ancient Book of Knowledge pedestal variations.
    /// Every variation pairs a carved stone pedestal base carrying glowing runes with a distinct wood top table/lectern
    /// and an open worn brown leather tome with dirty white pages and ragged torn page edges.
    /// </summary>
    internal static class KnowledgeBookGeometry
    {
        internal const int Variations = 5;

        internal struct HitBox
        {
            internal Vector3 Center;
            internal Vector3 Size;
        }

        internal sealed class Design
        {
            internal readonly SpireGeometry.Solid Body = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid Trim = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid WoodTop = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid Runes = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid BookCover = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid BookPages = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid FloatingTrim = new SpireGeometry.Solid();
            internal readonly List<HitBox> Hits = new List<HitBox>();
            internal Vector3 BookCenter;
            internal Vector3 RuneLightPos;
            internal bool HoverBook;
        }

        /// <summary>
        /// Builds the geometry solids and collider bounds for one variation (1 through 5).
        /// </summary>
        /// <param name="variation">1-based variation index.</param>
        /// <returns>The assembled design.</returns>
        internal static Design Build(int variation)
        {
            switch (variation)
            {
                case 2: return BuildIronboundLectern();
                case 3: return BuildObsidianObelisk();
                case 4: return BuildMossyAltar();
                case 5: return BuildGildedTemple();
                default: return BuildRunestonePillar();
            }
        }

        // Variation I: Runestone Pillar — stepped Nordic stone base & shaft, glowing runes, oak wood table top, open tome.
        private static Design BuildRunestonePillar()
        {
            Design d = new Design();
            // Stone base plinth + tapered 4-sided runestone shaft
            AddBox(d.Body, new Vector3(0f, -0.10f, 0f), new Vector3(0.92f, 0.36f, 0.92f), 1.4f);
            AddBox(d.Body, new Vector3(0f, 0.16f, 0f), new Vector3(0.76f, 0.18f, 0.76f), 1.4f);
            AddFrustum(d.Body, 4, 0.25f, 1.04f, 0.44f, 0.36f, Mathf.PI * 0.25f, 1.2f);
            // Stone capital collar
            AddFrustum(d.Trim, 4, 1.02f, 1.12f, 0.38f, 0.48f, Mathf.PI * 0.25f, 1.4f);

            // Distinct wood top table slab + wooden book cradle
            AddBox(d.WoodTop, new Vector3(0f, 1.17f, 0f), new Vector3(0.84f, 0.10f, 0.72f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.23f, 0f), new Vector3(0.64f, 0.04f, 0.50f), 1.6f);

            // 4 proud glowing rune panels on the 4 cardinal stone faces
            AddCardinalRunePanels(d.Runes, 0.34f, 0.96f, 0.312f, 0.256f, 0.26f);
            d.RuneLightPos = new Vector3(0f, 0.66f, 0f);

            // Open worn leather book with dirty white torn pages
            Vector3 bookPos = new Vector3(0f, 1.27f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 16f, 1.0f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(0.90f, 0.28f, 0.90f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.70f, 0f), Size = new Vector3(0.62f, 0.94f, 0.62f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.28f, 0f), Size = new Vector3(0.84f, 0.34f, 0.72f) });
            return d;
        }

        // Variation II: Stone & Timber Lectern — dark carved stone base with iron bands, slanted oak reading desk, open tome.
        private static Design BuildIronboundLectern()
        {
            Design d = new Design();
            // Stepped stone pedestal base & stout stone column
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(0.94f, 0.30f, 0.94f), 1.4f);
            AddBox(d.Body, new Vector3(0f, 0.14f, 0f), new Vector3(0.70f, 0.16f, 0.70f), 1.4f);
            AddBox(d.Body, new Vector3(0f, 0.64f, 0f), new Vector3(0.46f, 0.88f, 0.46f), 1.4f);
            // Forged iron collar bands on the stone shaft
            AddBox(d.Trim, new Vector3(0f, 0.25f, 0f), new Vector3(0.52f, 0.07f, 0.52f), 2.0f);
            AddBox(d.Trim, new Vector3(0f, 1.02f, 0f), new Vector3(0.52f, 0.07f, 0.52f), 2.0f);

            // Slanted wooden reading desk + wooden support corbels + bottom book lip
            Quaternion deskRot = Quaternion.Euler(24f, 0f, 0f);
            AddBox(d.WoodTop, new Vector3(0f, 1.09f, 0f), new Vector3(0.62f, 0.07f, 0.48f), 1.5f);
            AddOrientedBox(d.WoodTop, new Vector3(0f, 1.17f, 0.02f), deskRot, new Vector3(0.84f, 0.08f, 0.60f), 1.5f);
            AddOrientedBox(d.WoodTop, new Vector3(0f, 1.11f, 0.29f), deskRot, new Vector3(0.84f, 0.06f, 0.06f), 1.8f);
            AddBox(d.Trim, new Vector3(-0.28f, 1.08f, 0f), new Vector3(0.06f, 0.14f, 0.36f), 2.0f);
            AddBox(d.Trim, new Vector3(0.28f, 1.08f, 0f), new Vector3(0.06f, 0.14f, 0.36f), 2.0f);

            // 4 glowing rune panels on the 4 flat stone shaft sides between iron bands
            AddCardinalRunePanels(d.Runes, 0.32f, 0.95f, 0.232f, 0.232f, 0.26f);
            d.RuneLightPos = new Vector3(0f, 0.64f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.24f, 0.02f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 24f, 0.98f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0.02f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.12f, 0f), Size = new Vector3(0.92f, 0.26f, 0.92f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.66f, 0f), Size = new Vector3(0.52f, 0.92f, 0.52f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.24f, 0.02f), Size = new Vector3(0.84f, 0.36f, 0.64f) });
            return d;
        }

        // Variation III: Basalt Obelisk Lectern — dark volcanic stone pillar, glowing runes, carved wood tabletop, hovering tome.
        private static Design BuildObsidianObelisk()
        {
            Design d = new Design();
            d.HoverBook = true;
            // Octagonal dark basalt stone base + tapered 4-sided stone obelisk shaft
            AddFrustum(d.Body, 8, -0.22f, 0.14f, 0.56f, 0.52f, Mathf.PI / 8f, 1.3f);
            AddFrustum(d.Body, 8, 0.14f, 0.26f, 0.46f, 0.40f, Mathf.PI / 8f, 1.3f);
            AddFrustum(d.Body, 4, 0.26f, 1.08f, 0.42f, 0.28f, Mathf.PI * 0.25f, 1.2f);

            // Carved octagonal wood table crown atop the stone obelisk
            AddFrustum(d.WoodTop, 8, 1.06f, 1.18f, 0.34f, 0.46f, Mathf.PI / 8f, 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.20f, 0f), new Vector3(0.76f, 0.07f, 0.64f), 1.5f);

            // Floating dark stone collar around upper neck (bobs gently with hovering book)
            AddHollowRing(d.FloatingTrim, 8, 0.94f, 1.00f, 0.33f, 0.39f, Mathf.PI / 8f, 1.8f);

            // 4 tall glowing rune panels along the tapered stone cardinal faces
            AddCardinalRunePanels(d.Runes, 0.32f, 1.00f, 0.296f, 0.200f, 0.22f);
            d.RuneLightPos = new Vector3(0f, 0.66f, 0f);

            // Hovering open worn leather tome slightly above the wood tabletop
            Vector3 bookPos = new Vector3(0f, 1.34f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 18f, 1.02f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(0.96f, 0.28f, 0.96f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.70f, 0f), Size = new Vector3(0.56f, 0.94f, 0.56f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.32f, 0f), Size = new Vector3(0.78f, 0.36f, 0.66f) });
            return d;
        }

        // Variation IV: Mossy Ruin Altar — mossy carved stone ruin column, glowing runes, heavy timber plank table top, open tome.
        private static Design BuildMossyAltar()
        {
            Design d = new Design();
            // Wide weathered stone ruin base + 8-sided ancient mossy stone column
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(1.02f, 0.32f, 1.02f), 1.2f);
            AddFrustum(d.Body, 8, 0.08f, 0.24f, 0.52f, 0.46f, Mathf.PI / 8f, 1.2f);
            AddFrustum(d.Body, 8, 0.24f, 1.02f, 0.38f, 0.36f, Mathf.PI / 8f, 1.1f);
            AddFrustum(d.Trim, 8, 1.00f, 1.10f, 0.38f, 0.46f, Mathf.PI / 8f, 1.3f);
            // Worn corner stone blocks on base
            AddBox(d.Trim, new Vector3(-0.36f, 0.12f, 0.34f), new Vector3(0.22f, 0.14f, 0.22f), 1.4f);
            AddBox(d.Trim, new Vector3(0.38f, 0.10f, -0.34f), new Vector3(0.20f, 0.10f, 0.20f), 1.4f);

            // Heavy timber plank top table resting on the mossy stone capital
            AddBox(d.WoodTop, new Vector3(0f, 1.16f, 0f), new Vector3(0.92f, 0.12f, 0.78f), 1.4f);
            AddBox(d.WoodTop, new Vector3(0f, 1.23f, 0f), new Vector3(0.68f, 0.04f, 0.52f), 1.6f);

            // 4 glowing rune panels on the cardinal flat faces of the 8-sided stone column
            AddCardinalRunePanels(d.Runes, 0.30f, 0.94f, 0.354f, 0.336f, 0.24f);
            d.RuneLightPos = new Vector3(0f, 0.62f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.27f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 14f, 1.04f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(1.00f, 0.28f, 1.00f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.66f, 0f), Size = new Vector3(0.72f, 0.88f, 0.72f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.26f, 0f), Size = new Vector3(0.92f, 0.34f, 0.78f) });
            return d;
        }

        // Variation V: Temple Pedestal — fluted pale stone column with gold rings, glowing runes, polished wood table top, open tome.
        private static Design BuildGildedTemple()
        {
            Design d = new Design();
            // Tiered stone temple plinth + 12-sided fluted stone column
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(0.96f, 0.30f, 0.96f), 1.3f);
            AddBox(d.Trim, new Vector3(0f, 0.10f, 0f), new Vector3(0.86f, 0.06f, 0.86f), 2.0f);
            AddBox(d.Body, new Vector3(0f, 0.18f, 0f), new Vector3(0.76f, 0.12f, 0.76f), 1.3f);
            AddFrustum(d.Body, 12, 0.24f, 1.04f, 0.35f, 0.33f, Mathf.PI / 12f, 1.2f);
            // Upper & lower gilded trim rings on the stone column
            AddFrustum(d.Trim, 12, 0.24f, 0.32f, 0.40f, 0.38f, Mathf.PI / 12f, 2.0f);
            AddFrustum(d.Trim, 12, 0.96f, 1.04f, 0.38f, 0.42f, Mathf.PI / 12f, 2.0f);

            // Carved wood temple lectern table atop the stone column
            AddBox(d.WoodTop, new Vector3(0f, 1.12f, 0f), new Vector3(0.86f, 0.12f, 0.74f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.20f, 0f), new Vector3(0.68f, 0.05f, 0.54f), 1.6f);

            // 4 glowing rune panels around the stone column
            AddCardinalRunePanels(d.Runes, 0.34f, 0.94f, 0.348f, 0.330f, 0.24f);
            d.RuneLightPos = new Vector3(0f, 0.64f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.25f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 18f, 1.04f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(0.94f, 0.28f, 0.94f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.68f, 0f), Size = new Vector3(0.68f, 0.90f, 0.68f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.26f, 0f), Size = new Vector3(0.86f, 0.36f, 0.74f) });
            return d;
        }

        // Builds a detailed open worn tome: single-color worn brown leather cover + thick dirty-white page blocks
        // + arched open parchment spread with jagged torn outer page edges and slightly lifted torn corner flaps.
        private static void AddOpenBook(SpireGeometry.Solid cover, SpireGeometry.Solid pages, Vector3 origin, float tiltDeg, float scale)
        {
            Quaternion tilt = Quaternion.Euler(tiltDeg, 0f, 0f);
            float halfW = 0.28f * scale;
            float depth = 0.38f * scale;
            float coverThick = 0.022f * scale;
            float pageThick = 0.044f * scale;
            float openAngle = 18f;

            // Center worn brown leather spine bridge
            AddOrientedBox(cover, origin + (tilt * new Vector3(0f, 0.008f * scale, 0f)), tilt, new Vector3(0.065f * scale, coverThick * 1.15f, depth * 1.05f), 1.6f);

            // Left & right angled worn brown leather cover boards
            Quaternion leftRot = tilt * Quaternion.Euler(0f, 0f, -openAngle);
            Quaternion rightRot = tilt * Quaternion.Euler(0f, 0f, openAngle);
            Vector3 leftCoverOffset = leftRot * new Vector3(-halfW * 0.52f, 0.01f * scale, 0f);
            Vector3 rightCoverOffset = rightRot * new Vector3(halfW * 0.52f, 0.01f * scale, 0f);
            AddOrientedBox(cover, origin + leftCoverOffset, leftRot, new Vector3(halfW * 1.06f, coverThick, depth * 1.05f), 1.4f);
            AddOrientedBox(cover, origin + rightCoverOffset, rightRot, new Vector3(halfW * 1.06f, coverThick, depth * 1.05f), 1.4f);

            // Left & right thick dirty-white page blocks (slightly inset inside the leather boards)
            Vector3 leftPageOffset = leftRot * new Vector3(-halfW * 0.48f, (coverThick * 0.5f) + (pageThick * 0.5f), 0f);
            Vector3 rightPageOffset = rightRot * new Vector3(halfW * 0.48f, (coverThick * 0.5f) + (pageThick * 0.5f), 0f);
            AddOrientedBox(pages, origin + leftPageOffset, leftRot, new Vector3(halfW * 0.92f, pageThick, depth * 0.93f), 0.35f);
            AddOrientedBox(pages, origin + rightPageOffset, rightRot, new Vector3(halfW * 0.92f, pageThick, depth * 0.93f), 0.35f);

            // Arched top open parchment spread subdivided into a 10x6 grid so outer margins can be visibly torn/notched in 3D
            const int uSteps = 10;
            const int vSteps = 6;
            float zHalf = depth * 0.465f;
            float topYBase = coverThick + pageThick + (0.005f * scale);
            Vector3 up = tilt * Vector3.up;

            for (int iu = 0; iu < uSteps; iu++)
            {
                float u0 = iu / (float)uSteps;
                float u1 = (iu + 1) / (float)uSteps;
                for (int iv = 0; iv < vSteps; iv++)
                {
                    float v0 = iv / (float)vSteps;
                    float v1 = (iv + 1) / (float)vSteps;

                    Vector3 p00 = origin + (tilt * TornPagePoint(u0, v0, zHalf, halfW, openAngle, topYBase, scale));
                    Vector3 p10 = origin + (tilt * TornPagePoint(u1, v0, zHalf, halfW, openAngle, topYBase, scale));
                    Vector3 p11 = origin + (tilt * TornPagePoint(u1, v1, zHalf, halfW, openAngle, topYBase, scale));
                    Vector3 p01 = origin + (tilt * TornPagePoint(u0, v1, zHalf, halfW, openAngle, topYBase, scale));

                    // v=0 at front (+zHalf), v=1 at back (-zHalf) so text reads right-side up when facing the book
                    AddQuad(pages, p00, p10, p11, p01, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1), up);
                }
            }

            // Slightly curled / dog-eared torn loose page flaps near the outer corners for unmistakable 3D raggedness
            AddTornFlap(pages, origin, tilt, halfW, zHalf, openAngle, topYBase, scale, 0.04f, 0.14f, 0.10f, 0.024f, up);
            AddTornFlap(pages, origin, tilt, halfW, zHalf, openAngle, topYBase, scale, 0.96f, 0.84f, 0.10f, 0.026f, up);
            AddTornFlap(pages, origin, tilt, halfW, zHalf, openAngle, topYBase, scale, 0.95f, 0.18f, 0.09f, 0.018f, up);
        }

        private static Vector3 TornPagePoint(float u, float v, float zHalf, float halfW, float openAngleDeg, float baseY, float scale)
        {
            // v=0 is front (+zHalf), v=1 is top/back (-zHalf)
            float z = Mathf.Lerp(zHalf, -zHalf, v);
            float uAdj = u;
            float zAdj = z;

            // Deterministic jagged tear notches along the outer left (u==0), right (u==1), front (v==0), and top (v==1) edges
            if (u <= 0.001f)
            {
                float notch = (Mathf.Sin(v * 17.3f) * 0.5f + 0.5f) * 0.045f + (Mathf.Cos(v * 29.1f) > 0.35f ? 0.032f : 0f);
                uAdj += notch;
            }
            else if (u >= 0.999f)
            {
                float notch = (Mathf.Sin(v * 19.7f + 1.2f) * 0.5f + 0.5f) * 0.045f + (Mathf.Cos(v * 23.4f) > 0.35f ? 0.032f : 0f);
                uAdj -= notch;
            }

            if (v <= 0.001f && Mathf.Abs(u - 0.5f) > 0.08f)
            {
                float zNotch = (Mathf.Sin(u * 21.1f) * 0.5f + 0.5f) * 0.018f * scale;
                zAdj -= zNotch;
            }
            else if (v >= 0.999f && Mathf.Abs(u - 0.5f) > 0.08f)
            {
                float zNotch = (Mathf.Cos(u * 18.7f) * 0.5f + 0.5f) * 0.018f * scale;
                zAdj += zNotch;
            }

            return PageSurface(uAdj, zAdj, halfW, openAngleDeg, baseY, scale);
        }

        private static void AddTornFlap(SpireGeometry.Solid pages, Vector3 origin, Quaternion tilt, float halfW, float zHalf, float openAngleDeg, float baseY, float scale, float uCorner, float vCorner, float size, float lift, Vector3 up)
        {
            float du = uCorner < 0.5f ? size : -size;
            float dv = vCorner < 0.5f ? size : -size;
            float z0 = Mathf.Lerp(zHalf, -zHalf, vCorner);
            float z1 = Mathf.Lerp(zHalf, -zHalf, Mathf.Clamp01(vCorner + dv));
            Vector3 baseA = PageSurface(Mathf.Clamp01(uCorner + du), z0, halfW, openAngleDeg, baseY + (0.003f * scale), scale);
            Vector3 baseB = PageSurface(uCorner, z1, halfW, openAngleDeg, baseY + (0.003f * scale), scale);
            Vector3 tip = PageSurface(uCorner, z0, halfW, openAngleDeg, baseY + (lift * scale), scale);

            Vector3 pA = origin + (tilt * baseA);
            Vector3 pB = origin + (tilt * baseB);
            Vector3 pTip = origin + (tilt * tip);

            Vector2 uvA = new Vector2(Mathf.Clamp01(uCorner + du), vCorner);
            Vector2 uvB = new Vector2(uCorner, Mathf.Clamp01(vCorner + dv));
            Vector2 uvTip = new Vector2(uCorner, vCorner);

            // Double-sided torn flap so it reads cleanly from above and from the side
            AddTri(pages, pA, pB, pTip, uvA, uvB, uvTip, up);
            AddTri(pages, pA, pTip, pB, uvA, uvTip, uvB, -up);
        }

        private static Vector3 PageSurface(float u, float z, float halfW, float openAngleDeg, float baseY, float scale)
        {
            float s = (u - 0.5f) * 2f; // -1..+1
            float absS = Mathf.Abs(s);
            float rad = openAngleDeg * Mathf.Deg2Rad;
            float x = s * halfW * 0.94f * Mathf.Cos(rad);
            float arch = Mathf.Sin(absS * Mathf.PI) * 0.022f * scale;
            float y = baseY + (absS * halfW * 0.94f * Mathf.Sin(rad)) + arch;
            return new Vector3(x, y, z);
        }

        // Places 4 proud glowing rune panels on the +Z, -Z, +X, -X sides of a vertical or tapered stone shaft.
        private static void AddCardinalRunePanels(SpireGeometry.Solid runes, float y0, float y1, float rBottom, float rTop, float width)
        {
            float hw = width * 0.5f;
            float proud = 0.016f;
            float rb = rBottom + proud;
            float rt = rTop + proud;
            for (int side = 0; side < 4; side++)
            {
                float yaw = side * 90f;
                Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
                Vector3 bl = rot * new Vector3(-hw, y0, rb);
                Vector3 br = rot * new Vector3(hw, y0, rb);
                Vector3 tr = rot * new Vector3(hw, y1, rt);
                Vector3 tl = rot * new Vector3(-hw, y1, rt);
                Vector3 outward = rot * Vector3.forward;
                AddQuad(runes, bl, br, tr, tl, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f), outward);
            }
        }

        private static void AddBox(SpireGeometry.Solid solid, Vector3 center, Vector3 size, float uvScale)
        {
            AddOrientedBox(solid, center, Quaternion.identity, size, uvScale);
        }

        private static void AddOrientedBox(SpireGeometry.Solid solid, Vector3 center, Quaternion rot, Vector3 size, float uvScale)
        {
            Vector3 h = size * 0.5f;
            Vector3[] c =
            {
                center + (rot * new Vector3(-h.x, -h.y, -h.z)),
                center + (rot * new Vector3( h.x, -h.y, -h.z)),
                center + (rot * new Vector3( h.x,  h.y, -h.z)),
                center + (rot * new Vector3(-h.x,  h.y, -h.z)),
                center + (rot * new Vector3(-h.x, -h.y,  h.z)),
                center + (rot * new Vector3( h.x, -h.y,  h.z)),
                center + (rot * new Vector3( h.x,  h.y,  h.z)),
                center + (rot * new Vector3(-h.x,  h.y,  h.z)),
            };

            float ux = size.x * uvScale;
            float uy = size.y * uvScale;
            float uz = size.z * uvScale;

            AddQuad(solid, c[4], c[5], c[6], c[7], Vector2.zero, new Vector2(ux, 0f), new Vector2(ux, uy), new Vector2(0f, uy), rot * Vector3.forward);
            AddQuad(solid, c[1], c[0], c[3], c[2], Vector2.zero, new Vector2(ux, 0f), new Vector2(ux, uy), new Vector2(0f, uy), rot * Vector3.back);
            AddQuad(solid, c[5], c[1], c[2], c[6], Vector2.zero, new Vector2(uz, 0f), new Vector2(uz, uy), new Vector2(0f, uy), rot * Vector3.right);
            AddQuad(solid, c[0], c[4], c[7], c[3], Vector2.zero, new Vector2(uz, 0f), new Vector2(uz, uy), new Vector2(0f, uy), rot * Vector3.left);
            AddQuad(solid, c[7], c[6], c[2], c[3], Vector2.zero, new Vector2(ux, 0f), new Vector2(ux, uz), new Vector2(0f, uz), rot * Vector3.up);
            AddQuad(solid, c[0], c[1], c[5], c[4], Vector2.zero, new Vector2(ux, 0f), new Vector2(ux, uz), new Vector2(0f, uz), rot * Vector3.down);
        }

        private static void AddFrustum(SpireGeometry.Solid solid, int sides, float y0, float y1, float r0, float r1, float angleOffset, float uvScale)
        {
            float height = Mathf.Abs(y1 - y0);
            float vScale = height * uvScale;
            Vector3 bottomCenter = new Vector3(0f, y0, 0f);
            Vector3 topCenter = new Vector3(0f, y1, 0f);

            for (int i = 0; i < sides; i++)
            {
                float a0 = angleOffset + (i * Mathf.PI * 2f / sides);
                float a1 = angleOffset + ((i + 1) * Mathf.PI * 2f / sides);
                Vector3 b0 = new Vector3(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0);
                Vector3 b1 = new Vector3(Mathf.Cos(a1) * r0, y0, Mathf.Sin(a1) * r0);
                Vector3 t0 = new Vector3(Mathf.Cos(a0) * r1, y1, Mathf.Sin(a0) * r1);
                Vector3 t1 = new Vector3(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1);

                float midA = (a0 + a1) * 0.5f;
                Vector3 sideOut = new Vector3(Mathf.Cos(midA), 0f, Mathf.Sin(midA));
                float u0 = (i / (float)sides) * (Mathf.PI * 2f * ((r0 + r1) * 0.5f)) * uvScale;
                float u1 = ((i + 1) / (float)sides) * (Mathf.PI * 2f * ((r0 + r1) * 0.5f)) * uvScale;
                AddQuad(solid, b0, b1, t1, t0, new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, vScale), new Vector2(u0, vScale), sideOut);

                AddTri(solid, topCenter, t0, t1, new Vector2(0.5f, 0.5f), new Vector2(0.5f + Mathf.Cos(a0) * 0.5f, 0.5f + Mathf.Sin(a0) * 0.5f), new Vector2(0.5f + Mathf.Cos(a1) * 0.5f, 0.5f + Mathf.Sin(a1) * 0.5f), Vector3.up);
                AddTri(solid, bottomCenter, b1, b0, new Vector2(0.5f, 0.5f), new Vector2(0.5f + Mathf.Cos(a1) * 0.5f, 0.5f + Mathf.Sin(a1) * 0.5f), new Vector2(0.5f + Mathf.Cos(a0) * 0.5f, 0.5f + Mathf.Sin(a0) * 0.5f), Vector3.down);
            }
        }

        private static void AddHollowRing(SpireGeometry.Solid solid, int sides, float y0, float y1, float rInner, float rOuter, float angleOffset, float uvScale)
        {
            float vScale = Mathf.Abs(y1 - y0) * uvScale;
            for (int i = 0; i < sides; i++)
            {
                float a0 = angleOffset + (i * Mathf.PI * 2f / sides);
                float a1 = angleOffset + ((i + 1) * Mathf.PI * 2f / sides);
                Vector3 ob0 = new Vector3(Mathf.Cos(a0) * rOuter, y0, Mathf.Sin(a0) * rOuter);
                Vector3 ob1 = new Vector3(Mathf.Cos(a1) * rOuter, y0, Mathf.Sin(a1) * rOuter);
                Vector3 ot0 = new Vector3(Mathf.Cos(a0) * rOuter, y1, Mathf.Sin(a0) * rOuter);
                Vector3 ot1 = new Vector3(Mathf.Cos(a1) * rOuter, y1, Mathf.Sin(a1) * rOuter);
                Vector3 ib0 = new Vector3(Mathf.Cos(a0) * rInner, y0, Mathf.Sin(a0) * rInner);
                Vector3 ib1 = new Vector3(Mathf.Cos(a1) * rInner, y0, Mathf.Sin(a1) * rInner);
                Vector3 it0 = new Vector3(Mathf.Cos(a0) * rInner, y1, Mathf.Sin(a0) * rInner);
                Vector3 it1 = new Vector3(Mathf.Cos(a1) * rInner, y1, Mathf.Sin(a1) * rInner);

                float midA = (a0 + a1) * 0.5f;
                Vector3 outDir = new Vector3(Mathf.Cos(midA), 0f, Mathf.Sin(midA));
                AddQuad(solid, ob0, ob1, ot1, ot0, Vector2.zero, new Vector2(0.5f, 0f), new Vector2(0.5f, vScale), new Vector2(0f, vScale), outDir);
                AddQuad(solid, ib1, ib0, it0, it1, Vector2.zero, new Vector2(0.5f, 0f), new Vector2(0.5f, vScale), new Vector2(0f, vScale), -outDir);
                AddQuad(solid, it0, it1, ot1, ot0, Vector2.zero, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.25f), new Vector2(0f, 0.25f), Vector3.up);
                AddQuad(solid, ob0, ob1, ib1, ib0, Vector2.zero, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.25f), new Vector2(0f, 0.25f), Vector3.down);
            }
        }

        private static void AddQuad(SpireGeometry.Solid solid, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3, Vector3 expectedOutward)
        {
            AddTri(solid, p0, p1, p2, uv0, uv1, uv2, expectedOutward);
            AddTri(solid, p0, p2, p3, uv0, uv2, uv3, expectedOutward);
        }

        private static void AddTri(SpireGeometry.Solid solid, Vector3 a, Vector3 b, Vector3 c, Vector2 uva, Vector2 uvb, Vector2 uvc, Vector3 expectedOutward)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, expectedOutward) < 0f)
            {
                Vector3 tmp = b;
                b = c;
                c = tmp;
                Vector2 tmpUv = uvb;
                uvb = uvc;
                uvc = tmpUv;
            }

            int ia = solid.Point(a, uva.x, uva.y);
            int ib = solid.Point(b, uvb.x, uvb.y);
            int ic = solid.Point(c, uvc.x, uvc.y);
            solid.Tri(ia, ib, ic);
        }
    }
}
