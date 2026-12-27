using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Procedural skinned 3D geometry for the five Ancient Book of Knowledge pedestal variations.
    /// Every face is automatically wound outward using its expected normal so lighting and culling stay clean.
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
            internal readonly SpireGeometry.Solid Runes = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid BookCover = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid BookPages = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid FloatingTrim = new SpireGeometry.Solid();
            internal readonly List<HitBox> Hits = new List<HitBox>();
            internal Vector3 BookCenter;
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
                case 2: return BuildTimberLectern();
                case 3: return BuildObsidianObelisk();
                case 4: return BuildMossyAltar();
                case 5: return BuildGildedTemple();
                default: return BuildRunestonePillar();
            }
        }

        // Variation I: Runestone Pillar — weathered stepped Nordic stone pedestal, recessed rune panels, open tome.
        private static Design BuildRunestonePillar()
        {
            Design d = new Design();
            // Underground skirt + 2-tier stepped square stone plinth
            AddBox(d.Body, new Vector3(0f, -0.10f, 0f), new Vector3(0.92f, 0.36f, 0.92f), 1.4f);
            AddBox(d.Body, new Vector3(0f, 0.16f, 0f), new Vector3(0.76f, 0.18f, 0.76f), 1.4f);
            // Tapered 4-sided runestone shaft
            AddFrustum(d.Body, 4, 0.25f, 1.06f, 0.44f, 0.36f, Mathf.PI * 0.25f, 1.2f);
            // Beveled stone capital + top slab
            AddFrustum(d.Trim, 4, 1.04f, 1.14f, 0.38f, 0.50f, Mathf.PI * 0.25f, 1.4f);
            AddBox(d.Body, new Vector3(0f, 1.18f, 0f), new Vector3(0.76f, 0.09f, 0.76f), 1.4f);
            // Subtle angled stone book cradle
            AddBox(d.Trim, new Vector3(0f, 1.24f, 0f), new Vector3(0.56f, 0.04f, 0.44f), 1.5f);

            // 4 proud glowing rune panels on the 4 cardinal tapered faces
            AddCardinalRunePanels(d.Runes, 0.34f, 0.98f, 0.312f, 0.256f, 0.24f);

            // Open worn book resting at a gentle reading tilt (16 deg toward +Z)
            Vector3 bookPos = new Vector3(0f, 1.28f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 16f, 1.0f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(0.90f, 0.28f, 0.90f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.72f, 0f), Size = new Vector3(0.62f, 0.96f, 0.62f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.28f, 0f), Size = new Vector3(0.76f, 0.32f, 0.76f) });
            return d;
        }

        // Variation II: Timber & Iron Lectern — dark carved oak lectern, iron collar bands, angled desk, open grimoire.
        private static Design BuildTimberLectern()
        {
            Design d = new Design();
            // Crossed timber feet + oak base plinth
            AddBox(d.Body, new Vector3(0f, -0.06f, 0f), new Vector3(0.96f, 0.22f, 0.34f), 1.5f);
            AddBox(d.Body, new Vector3(0f, -0.06f, 0f), new Vector3(0.34f, 0.22f, 0.96f), 1.5f);
            AddBox(d.Body, new Vector3(0f, 0.12f, 0f), new Vector3(0.68f, 0.16f, 0.68f), 1.5f);
            // Stout oak lectern shaft
            AddBox(d.Body, new Vector3(0f, 0.64f, 0f), new Vector3(0.42f, 0.92f, 0.42f), 1.4f);
            // Hammered iron collar bands & corner straps
            AddBox(d.Trim, new Vector3(0f, 0.24f, 0f), new Vector3(0.48f, 0.08f, 0.48f), 2.0f);
            AddBox(d.Trim, new Vector3(0f, 1.02f, 0f), new Vector3(0.48f, 0.08f, 0.48f), 2.0f);
            AddBox(d.Trim, new Vector3(0f, 0.12f, 0f), new Vector3(0.72f, 0.05f, 0.72f), 2.0f);

            // Slanted wooden reading desk + bottom book lip
            Quaternion deskRot = Quaternion.Euler(24f, 0f, 0f);
            AddOrientedBox(d.Body, new Vector3(0f, 1.16f, 0.02f), deskRot, new Vector3(0.78f, 0.07f, 0.56f), 1.5f);
            AddOrientedBox(d.Trim, new Vector3(0f, 1.10f, 0.27f), deskRot, new Vector3(0.78f, 0.06f, 0.05f), 2.0f);
            // Iron side brackets under desk
            AddBox(d.Trim, new Vector3(-0.26f, 1.08f, 0f), new Vector3(0.06f, 0.14f, 0.36f), 2.0f);
            AddBox(d.Trim, new Vector3(0.26f, 1.08f, 0f), new Vector3(0.06f, 0.14f, 0.36f), 2.0f);

            // 4 inlaid glowing rune plaques on oak shaft between iron bands
            AddCardinalRunePanels(d.Runes, 0.31f, 0.95f, 0.214f, 0.214f, 0.24f);

            // Open book resting on the slanted desk
            Vector3 bookPos = new Vector3(0f, 1.22f, 0.02f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 24f, 0.98f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0.02f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.12f, 0f), Size = new Vector3(0.92f, 0.24f, 0.92f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.66f, 0f), Size = new Vector3(0.50f, 0.94f, 0.50f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.24f, 0.02f), Size = new Vector3(0.80f, 0.34f, 0.62f) });
            return d;
        }

        // Variation III: Obsidian Obelisk — tapered dark obsidian pillar, floating collar, hovering open relic tome.
        private static Design BuildObsidianObelisk()
        {
            Design d = new Design();
            d.HoverBook = true;
            // Octagonal stepped obsidian base
            AddFrustum(d.Body, 8, -0.22f, 0.14f, 0.56f, 0.52f, Mathf.PI / 8f, 1.3f);
            AddFrustum(d.Body, 8, 0.14f, 0.26f, 0.46f, 0.40f, Mathf.PI / 8f, 1.3f);
            // Sleek tapered 4-sided obsidian obelisk shaft
            AddFrustum(d.Body, 4, 0.26f, 1.12f, 0.42f, 0.26f, Mathf.PI * 0.25f, 1.2f);
            // Flat dark arcane crown
            AddFrustum(d.Trim, 8, 1.10f, 1.18f, 0.28f, 0.34f, Mathf.PI / 8f, 1.6f);

            // Floating detached obsidian collar hovering around the upper neck (bobs with book)
            AddHollowRing(d.FloatingTrim, 8, 0.96f, 1.03f, 0.33f, 0.40f, Mathf.PI / 8f, 1.8f);

            // 4 tall narrow glowing glyph plates along the tapered cardinal faces
            AddCardinalRunePanels(d.Runes, 0.32f, 1.04f, 0.296f, 0.186f, 0.20f);

            // Open relic tome hovering ~12 cm above the crown
            Vector3 bookPos = new Vector3(0f, 1.32f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 18f, 1.02f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(0.96f, 0.28f, 0.96f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.72f, 0f), Size = new Vector3(0.56f, 0.96f, 0.56f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.34f, 0f), Size = new Vector3(0.70f, 0.36f, 0.64f) });
            return d;
        }

        // Variation IV: Mossy Ruin Altar — cracked moss-streaked ancient column with heavy ruin altar slab.
        private static Design BuildMossyAltar()
        {
            Design d = new Design();
            // Wide weathered ruin slab base
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(1.02f, 0.32f, 1.02f), 1.2f);
            AddFrustum(d.Body, 8, 0.08f, 0.24f, 0.52f, 0.46f, Mathf.PI / 8f, 1.2f);
            // Stout 8-sided ancient ruin column
            AddFrustum(d.Body, 8, 0.24f, 1.02f, 0.38f, 0.36f, Mathf.PI / 8f, 1.1f);
            // Heavy stepped altar capital & thick weathered stone tabletop
            AddFrustum(d.Trim, 8, 1.00f, 1.10f, 0.38f, 0.48f, Mathf.PI / 8f, 1.3f);
            AddBox(d.Body, new Vector3(0f, 1.16f, 0f), new Vector3(0.88f, 0.12f, 0.78f), 1.2f);
            // Subtle worn corner stone blocks on base for ruin silhouette
            AddBox(d.Trim, new Vector3(-0.36f, 0.12f, 0.34f), new Vector3(0.22f, 0.14f, 0.22f), 1.4f);
            AddBox(d.Trim, new Vector3(0.38f, 0.10f, -0.34f), new Vector3(0.20f, 0.10f, 0.20f), 1.4f);

            // 4 glowing rune reliefs set on the cardinal flat faces of the 8-sided column
            // For 8-sided prism rotated by pi/8, apothem = r * cos(pi/8) ~ r * 0.9239
            AddCardinalRunePanels(d.Runes, 0.30f, 0.94f, 0.354f, 0.336f, 0.22f);

            // Battered open tome resting on the moss-streaked altar top
            Vector3 bookPos = new Vector3(0f, 1.24f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 14f, 1.04f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(1.00f, 0.28f, 1.00f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.66f, 0f), Size = new Vector3(0.72f, 0.88f, 0.72f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.24f, 0f), Size = new Vector3(0.88f, 0.34f, 0.78f) });
            return d;
        }

        // Variation V: Gilded Temple Pedestal — fluted temple marble pedestal with burnished gold trim rings & ornate tome.
        private static Design BuildGildedTemple()
        {
            Design d = new Design();
            // Tiered temple marble plinth with gilded trim molding
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(0.96f, 0.30f, 0.96f), 1.3f);
            AddBox(d.Trim, new Vector3(0f, 0.10f, 0f), new Vector3(0.86f, 0.06f, 0.86f), 2.0f);
            AddBox(d.Body, new Vector3(0f, 0.18f, 0f), new Vector3(0.76f, 0.12f, 0.76f), 1.3f);
            // 12-sided fluted temple column
            AddFrustum(d.Body, 12, 0.24f, 1.06f, 0.35f, 0.33f, Mathf.PI / 12f, 1.2f);
            // Upper & lower gilded bronze/gold trim rings
            AddFrustum(d.Trim, 12, 0.24f, 0.32f, 0.40f, 0.38f, Mathf.PI / 12f, 2.0f);
            AddFrustum(d.Trim, 12, 0.98f, 1.06f, 0.38f, 0.42f, Mathf.PI / 12f, 2.0f);
            // Ornate flared temple capital + gilded bookrest
            AddBox(d.Body, new Vector3(0f, 1.13f, 0f), new Vector3(0.82f, 0.12f, 0.82f), 1.3f);
            AddBox(d.Trim, new Vector3(0f, 1.21f, 0f), new Vector3(0.68f, 0.05f, 0.54f), 2.0f);

            // 4 glowing rune medallions framed on the 4 cardinal sides of the fluted column
            AddCardinalRunePanels(d.Runes, 0.36f, 0.94f, 0.344f, 0.326f, 0.22f);

            // Ornate open worn tome on the gilded bookrest
            Vector3 bookPos = new Vector3(0f, 1.26f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 18f, 1.04f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(0.94f, 0.28f, 0.94f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.68f, 0f), Size = new Vector3(0.68f, 0.90f, 0.68f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.26f, 0f), Size = new Vector3(0.82f, 0.34f, 0.82f) });
            return d;
        }

        // Builds a detailed open worn tome with angled leather cover boards, spine bridge, thick page blocks,
        // arched inner parchment pages, and clean [0,1]x[0,1] top page spread UVs.
        private static void AddOpenBook(SpireGeometry.Solid cover, SpireGeometry.Solid pages, Vector3 origin, float tiltDeg, float scale)
        {
            Quaternion tilt = Quaternion.Euler(tiltDeg, 0f, 0f);
            float halfW = 0.28f * scale;
            float depth = 0.38f * scale;
            float coverThick = 0.022f * scale;
            float pageThick = 0.044f * scale;
            float openAngle = 18f; // V-opening angle for left & right halves

            // Center leather spine bridge
            AddOrientedBox(cover, origin + (tilt * new Vector3(0f, 0.008f * scale, 0f)), tilt, new Vector3(0.06f * scale, coverThick * 1.15f, depth * 1.04f), 1.6f);

            // Left & right angled leather cover boards
            Quaternion leftRot = tilt * Quaternion.Euler(0f, 0f, -openAngle);
            Quaternion rightRot = tilt * Quaternion.Euler(0f, 0f, openAngle);
            Vector3 leftCoverOffset = leftRot * new Vector3(-halfW * 0.52f, 0.01f * scale, 0f);
            Vector3 rightCoverOffset = rightRot * new Vector3(halfW * 0.52f, 0.01f * scale, 0f);
            AddOrientedBox(cover, origin + leftCoverOffset, leftRot, new Vector3(halfW * 1.04f, coverThick, depth * 1.04f), 1.4f);
            AddOrientedBox(cover, origin + rightCoverOffset, rightRot, new Vector3(halfW * 1.04f, coverThick, depth * 1.04f), 1.4f);

            // Left & right thick parchment page blocks (sides/edges)
            Vector3 leftPageOffset = leftRot * new Vector3(-halfW * 0.48f, (coverThick * 0.5f) + (pageThick * 0.5f), 0f);
            Vector3 rightPageOffset = rightRot * new Vector3(halfW * 0.48f, (coverThick * 0.5f) + (pageThick * 0.5f), 0f);
            AddOrientedBox(pages, origin + leftPageOffset, leftRot, new Vector3(halfW * 0.94f, pageThick, depth * 0.94f), 0.35f);
            AddOrientedBox(pages, origin + rightPageOffset, rightRot, new Vector3(halfW * 0.94f, pageThick, depth * 0.94f), 0.35f);

            // Arched top open parchment spread (6 strips across X, mapping u=0..1 left-to-right, v=0..1 front-to-back)
            const int strips = 8;
            float zHalf = depth * 0.47f;
            float topYBase = coverThick + pageThick + (0.004f * scale);
            for (int i = 0; i < strips; i++)
            {
                float u0 = i / (float)strips;
                float u1 = (i + 1) / (float)strips;
                Vector3 p00 = origin + (tilt * PageSurface(u0, -zHalf, halfW, openAngle, topYBase, scale));
                Vector3 p10 = origin + (tilt * PageSurface(u1, -zHalf, halfW, openAngle, topYBase, scale));
                Vector3 p11 = origin + (tilt * PageSurface(u1, zHalf, halfW, openAngle, topYBase, scale));
                Vector3 p01 = origin + (tilt * PageSurface(u0, zHalf, halfW, openAngle, topYBase, scale));
                Vector3 up = tilt * Vector3.up;
                // v=0 at front (+zHalf), v=1 at top (-zHalf) so drop-cap "A" reads right-side up when facing the book
                AddQuad(pages, p01, p11, p10, p00, new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f), up);
            }
        }

        private static Vector3 PageSurface(float u, float z, float halfW, float openAngleDeg, float baseY, float scale)
        {
            float s = (u - 0.5f) * 2f; // -1..+1
            float absS = Mathf.Abs(s);
            float rad = openAngleDeg * Mathf.Deg2Rad;
            float x = s * halfW * 0.94f * Mathf.Cos(rad);
            // Gentle open V-slope plus subtle page arch peaking in the middle of each page
            float arch = Mathf.Sin(absS * Mathf.PI) * 0.022f * scale;
            float y = baseY + (absS * halfW * 0.94f * Mathf.Sin(rad)) + arch;
            return new Vector3(x, y, z);
        }

        // Places 4 proud glowing rune panels on the +Z, -Z, +X, -X sides of a vertical or tapered shaft.
        private static void AddCardinalRunePanels(SpireGeometry.Solid runes, float y0, float y1, float rBottom, float rTop, float width)
        {
            float hw = width * 0.5f;
            float proud = 0.010f;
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

            // Front (+Z), Back (-Z), Right (+X), Left (-X), Top (+Y), Bottom (-Y)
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

                // Top cap triangle
                AddTri(solid, topCenter, t0, t1, new Vector2(0.5f, 0.5f), new Vector2(0.5f + Mathf.Cos(a0) * 0.5f, 0.5f + Mathf.Sin(a0) * 0.5f), new Vector2(0.5f + Mathf.Cos(a1) * 0.5f, 0.5f + Mathf.Sin(a1) * 0.5f), Vector3.up);
                // Bottom cap triangle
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
