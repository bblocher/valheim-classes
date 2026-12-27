using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Procedural skinned 3D geometry for all eight Ancient Book of Knowledge pedestal volumes (I through VIII).
    /// Every volume pairs a carved stone pedestal base carrying glowing runes with a distinct wood top table/lectern
    /// and a solid, watertight open worn brown leather tome with aged dirty-white parchment pages and layered deckle edges.
    /// </summary>
    internal static class KnowledgeBookGeometry
    {
        internal const int Variations = 8;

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
        /// Builds the geometry solids and collider bounds for one volume (1 through 8).
        /// </summary>
        /// <param name="variation">1-based volume index.</param>
        /// <returns>The assembled design.</returns>
        internal static Design Build(int variation)
        {
            switch (variation)
            {
                case 2: return BuildIronboundLectern();
                case 3: return BuildObsidianObelisk();
                case 4: return BuildMossyAltar();
                case 5: return BuildGildedTemple();
                case 6: return BuildMistlandsPedestal();
                case 7: return BuildAshlandsPedestal();
                case 8: return BuildDeepNorthPedestal();
                default: return BuildRunestonePillar();
            }
        }

        // Volume I (Meadows): Runestone Pillar — stepped Nordic stone base & shaft, glowing runes, oak wood table top, open tome.
        private static Design BuildRunestonePillar()
        {
            Design d = new Design();
            AddBox(d.Body, new Vector3(0f, -0.10f, 0f), new Vector3(0.92f, 0.36f, 0.92f), 1.4f);
            AddBox(d.Body, new Vector3(0f, 0.16f, 0f), new Vector3(0.76f, 0.18f, 0.76f), 1.4f);
            AddFrustum(d.Body, 4, 0.25f, 1.04f, 0.44f, 0.36f, Mathf.PI * 0.25f, 1.2f);
            AddFrustum(d.Trim, 4, 1.02f, 1.12f, 0.38f, 0.48f, Mathf.PI * 0.25f, 1.4f);

            AddBox(d.WoodTop, new Vector3(0f, 1.17f, 0f), new Vector3(0.84f, 0.10f, 0.72f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.23f, 0f), new Vector3(0.64f, 0.04f, 0.50f), 1.6f);

            AddCardinalRunePanels(d.Runes, 0.34f, 0.96f, 0.312f, 0.256f, 0.26f);
            d.RuneLightPos = new Vector3(0f, 0.66f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.27f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 16f, 1.0f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(0.90f, 0.28f, 0.90f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.70f, 0f), Size = new Vector3(0.62f, 0.94f, 0.62f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.28f, 0f), Size = new Vector3(0.84f, 0.34f, 0.72f) });
            return d;
        }

        // Volume II (Black Forest): Stone & Timber Lectern — carved stone base with forged bands, slanted wood reading desk, open tome.
        private static Design BuildIronboundLectern()
        {
            Design d = new Design();
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(0.94f, 0.30f, 0.94f), 1.4f);
            AddBox(d.Body, new Vector3(0f, 0.14f, 0f), new Vector3(0.70f, 0.16f, 0.70f), 1.4f);
            AddBox(d.Body, new Vector3(0f, 0.64f, 0f), new Vector3(0.46f, 0.88f, 0.46f), 1.4f);
            AddBox(d.Trim, new Vector3(0f, 0.25f, 0f), new Vector3(0.52f, 0.07f, 0.52f), 2.0f);
            AddBox(d.Trim, new Vector3(0f, 1.02f, 0f), new Vector3(0.52f, 0.07f, 0.52f), 2.0f);

            Quaternion deskRot = Quaternion.Euler(24f, 0f, 0f);
            AddBox(d.WoodTop, new Vector3(0f, 1.09f, 0f), new Vector3(0.62f, 0.07f, 0.48f), 1.5f);
            AddOrientedBox(d.WoodTop, new Vector3(0f, 1.17f, 0.02f), deskRot, new Vector3(0.84f, 0.08f, 0.60f), 1.5f);
            AddOrientedBox(d.WoodTop, new Vector3(0f, 1.11f, 0.29f), deskRot, new Vector3(0.84f, 0.06f, 0.06f), 1.8f);
            AddBox(d.Trim, new Vector3(-0.28f, 1.08f, 0f), new Vector3(0.06f, 0.14f, 0.36f), 2.0f);
            AddBox(d.Trim, new Vector3(0.28f, 1.08f, 0f), new Vector3(0.06f, 0.14f, 0.36f), 2.0f);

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

        // Volume III (Swamp): Basalt Obelisk Lectern — dark stone pillar, glowing runes, carved wood tabletop, hovering tome.
        private static Design BuildObsidianObelisk()
        {
            Design d = new Design();
            d.HoverBook = true;
            AddFrustum(d.Body, 8, -0.22f, 0.14f, 0.56f, 0.52f, Mathf.PI / 8f, 1.3f);
            AddFrustum(d.Body, 8, 0.14f, 0.26f, 0.46f, 0.40f, Mathf.PI / 8f, 1.3f);
            AddFrustum(d.Body, 4, 0.26f, 1.08f, 0.42f, 0.28f, Mathf.PI * 0.25f, 1.2f);

            AddFrustum(d.WoodTop, 8, 1.06f, 1.18f, 0.34f, 0.46f, Mathf.PI / 8f, 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.20f, 0f), new Vector3(0.76f, 0.07f, 0.64f), 1.5f);

            AddHollowRing(d.FloatingTrim, 8, 0.94f, 1.00f, 0.33f, 0.39f, Mathf.PI / 8f, 1.8f);

            AddCardinalRunePanels(d.Runes, 0.32f, 1.00f, 0.296f, 0.200f, 0.22f);
            d.RuneLightPos = new Vector3(0f, 0.66f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.34f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 18f, 1.02f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(0.96f, 0.28f, 0.96f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.70f, 0f), Size = new Vector3(0.56f, 0.94f, 0.56f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.32f, 0f), Size = new Vector3(0.78f, 0.36f, 0.66f) });
            return d;
        }

        // Volume IV (Mountain): Mossy Ruin Altar — mossy carved stone ruin column, glowing runes, heavy timber plank table top, open tome.
        private static Design BuildMossyAltar()
        {
            Design d = new Design();
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(1.02f, 0.32f, 1.02f), 1.2f);
            AddFrustum(d.Body, 8, 0.08f, 0.24f, 0.52f, 0.46f, Mathf.PI / 8f, 1.2f);
            AddFrustum(d.Body, 8, 0.24f, 1.02f, 0.38f, 0.36f, Mathf.PI / 8f, 1.1f);
            AddFrustum(d.Trim, 8, 1.00f, 1.10f, 0.38f, 0.46f, Mathf.PI / 8f, 1.3f);
            AddBox(d.Trim, new Vector3(-0.36f, 0.12f, 0.34f), new Vector3(0.22f, 0.14f, 0.22f), 1.4f);
            AddBox(d.Trim, new Vector3(0.38f, 0.10f, -0.34f), new Vector3(0.20f, 0.10f, 0.20f), 1.4f);

            AddBox(d.WoodTop, new Vector3(0f, 1.16f, 0f), new Vector3(0.92f, 0.12f, 0.78f), 1.4f);
            AddBox(d.WoodTop, new Vector3(0f, 1.23f, 0f), new Vector3(0.68f, 0.04f, 0.52f), 1.6f);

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

        // Volume V (Plains): Temple Pedestal — fluted pale stone column with gold rings, glowing runes, polished wood table top, open tome.
        private static Design BuildGildedTemple()
        {
            Design d = new Design();
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(0.96f, 0.30f, 0.96f), 1.3f);
            AddBox(d.Trim, new Vector3(0f, 0.10f, 0f), new Vector3(0.86f, 0.06f, 0.86f), 2.0f);
            AddBox(d.Body, new Vector3(0f, 0.18f, 0f), new Vector3(0.76f, 0.12f, 0.76f), 1.3f);
            AddFrustum(d.Body, 12, 0.24f, 1.04f, 0.35f, 0.33f, Mathf.PI / 12f, 1.2f);
            AddFrustum(d.Trim, 12, 0.24f, 0.32f, 0.40f, 0.38f, Mathf.PI / 12f, 2.0f);
            AddFrustum(d.Trim, 12, 0.96f, 1.04f, 0.38f, 0.42f, Mathf.PI / 12f, 2.0f);

            AddBox(d.WoodTop, new Vector3(0f, 1.12f, 0f), new Vector3(0.86f, 0.12f, 0.74f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.20f, 0f), new Vector3(0.68f, 0.05f, 0.54f), 1.6f);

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

        // Volume VI (Mistlands): Black Marble Spire Pedestal — hexagonal black marble plinth & chamfered column with dvergr bronze trim,
        // eitr-glowing runes, warm Yggdrasil wood tabletop, and open worn leather tome.
        private static Design BuildMistlandsPedestal()
        {
            Design d = new Design();
            // Stepped hexagonal black marble plinth
            AddFrustum(d.Body, 6, -0.18f, 0.14f, 0.60f, 0.54f, Mathf.PI / 6f, 1.3f);
            AddFrustum(d.Trim, 6, 0.14f, 0.22f, 0.50f, 0.46f, Mathf.PI / 6f, 2.0f);
            // Tapered 8-sided black marble shaft so cardinal faces sit cleanly behind rune panels
            AddFrustum(d.Body, 8, 0.22f, 1.02f, 0.38f, 0.32f, Mathf.PI / 8f, 1.2f);
            // Flared gothic marble & dvergr trim capital
            AddFrustum(d.Trim, 8, 0.96f, 1.08f, 0.35f, 0.46f, Mathf.PI / 8f, 1.8f);
            AddHollowRing(d.Trim, 6, 0.54f, 0.60f, 0.37f, 0.43f, Mathf.PI / 6f, 2.0f);

            // Warm Yggdrasil wood lectern tabletop & angled cradle
            AddBox(d.WoodTop, new Vector3(0f, 1.14f, 0f), new Vector3(0.88f, 0.11f, 0.74f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.21f, 0f), new Vector3(0.68f, 0.05f, 0.52f), 1.6f);

            // 4 proud glowing eitr-violet rune panels on cardinal stone faces
            AddCardinalRunePanels(d.Runes, 0.28f, 0.94f, 0.352f, 0.302f, 0.23f);
            d.RuneLightPos = new Vector3(0f, 0.62f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.26f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 17f, 1.04f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(1.00f, 0.30f, 1.00f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.66f, 0f), Size = new Vector3(0.66f, 0.88f, 0.66f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.26f, 0f), Size = new Vector3(0.88f, 0.36f, 0.74f) });
            return d;
        }

        // Volume VII (Ashlands): Grausten Fortress Pedestal — battered volcanic grausten plinth with corner buttresses,
        // forged flametal collars, ember-glowing runes, charred Ashwood lectern desk, and open worn leather tome.
        private static Design BuildAshlandsPedestal()
        {
            Design d = new Design();
            // Heavy fortress grausten base + 4 corner buttress piers
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(1.02f, 0.32f, 1.02f), 1.3f);
            AddBox(d.Body, new Vector3(0f, 0.16f, 0f), new Vector3(0.82f, 0.18f, 0.82f), 1.3f);
            AddBox(d.Trim, new Vector3(-0.34f, 0.36f, -0.34f), new Vector3(0.16f, 0.36f, 0.16f), 1.8f);
            AddBox(d.Trim, new Vector3( 0.34f, 0.36f, -0.34f), new Vector3(0.16f, 0.36f, 0.16f), 1.8f);
            AddBox(d.Trim, new Vector3(-0.34f, 0.36f,  0.34f), new Vector3(0.16f, 0.36f, 0.16f), 1.8f);
            AddBox(d.Trim, new Vector3( 0.34f, 0.36f,  0.34f), new Vector3(0.16f, 0.36f, 0.16f), 1.8f);
            // Tapered 4-sided volcanic grausten pillar
            AddFrustum(d.Body, 4, 0.25f, 1.06f, 0.46f, 0.38f, Mathf.PI * 0.25f, 1.2f);
            // Forged flametal trim bands at lower and upper neck
            AddBox(d.Trim, new Vector3(0f, 0.28f, 0f), new Vector3(0.68f, 0.07f, 0.68f), 2.0f);
            AddBox(d.Trim, new Vector3(0f, 1.03f, 0f), new Vector3(0.62f, 0.08f, 0.62f), 2.0f);

            // Charred Ashwood tabletop + angled reading cradle
            AddBox(d.WoodTop, new Vector3(0f, 1.13f, 0f), new Vector3(0.88f, 0.12f, 0.76f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.21f, 0f), new Vector3(0.68f, 0.05f, 0.54f), 1.6f);

            // 4 proud glowing molten-ember rune panels on the 4 flat grausten faces
            AddCardinalRunePanels(d.Runes, 0.35f, 0.96f, 0.320f, 0.270f, 0.26f);
            d.RuneLightPos = new Vector3(0f, 0.66f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.26f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 18f, 1.04f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(1.00f, 0.30f, 1.00f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.68f, 0f), Size = new Vector3(0.66f, 0.90f, 0.66f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.26f, 0f), Size = new Vector3(0.88f, 0.36f, 0.76f) });
            return d;
        }

        // Volume VIII (Deep North): Glacier Spire Pedestal — wide octagonal frost-grausten plinth, faceted glacial column
        // with bloodgold trim bands, ice-glowing runes, pale frosted Timberwood tabletop, and open worn leather tome.
        private static Design BuildDeepNorthPedestal()
        {
            Design d = new Design();
            // Stepped octagonal glacier stone plinth
            AddFrustum(d.Body, 8, -0.18f, 0.12f, 0.60f, 0.56f, Mathf.PI / 8f, 1.2f);
            AddFrustum(d.Trim, 8, 0.12f, 0.19f, 0.52f, 0.48f, Mathf.PI / 8f, 2.0f);
            AddFrustum(d.Body, 8, 0.19f, 0.30f, 0.46f, 0.40f, Mathf.PI / 8f, 1.2f);
            // Tall faceted 8-sided frost-grausten column
            AddFrustum(d.Body, 8, 0.30f, 1.06f, 0.36f, 0.34f, Mathf.PI / 8f, 1.1f);
            // Bloodgold upper capital crown & collar ring
            AddFrustum(d.Trim, 8, 0.98f, 1.10f, 0.36f, 0.48f, Mathf.PI / 8f, 2.0f);
            AddHollowRing(d.Trim, 8, 0.30f, 0.36f, 0.37f, 0.42f, Mathf.PI / 8f, 2.0f);

            // Pale frosted Timberwood tabletop + carved book cradle
            AddBox(d.WoodTop, new Vector3(0f, 1.16f, 0f), new Vector3(0.90f, 0.11f, 0.76f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.23f, 0f), new Vector3(0.68f, 0.05f, 0.54f), 1.6f);

            // 4 proud glowing frost-cyan rune panels on cardinal facets
            AddCardinalRunePanels(d.Runes, 0.38f, 0.96f, 0.336f, 0.318f, 0.24f);
            d.RuneLightPos = new Vector3(0f, 0.67f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.28f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 16f, 1.05f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(1.00f, 0.30f, 1.00f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.68f, 0f), Size = new Vector3(0.68f, 0.92f, 0.68f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.28f, 0f), Size = new Vector3(0.90f, 0.36f, 0.76f) });
            return d;
        }

        // Builds a solid, watertight open worn leather tome:
        // - Worn brown leather spine and angled cover boards framing the pages cleanly from every angle.
        // - Single closed, watertight 3D arched page stack seated directly into the leather cover boards with
        //   stitched multi-layer perimeter walls (front, back, left fore-edge, right fore-edge) and subtle organic
        //   deckle-edge page layering so top, front, back, and side views are all crisp with zero gaps or z-fighting.
        private static void AddOpenBook(SpireGeometry.Solid cover, SpireGeometry.Solid pages, Vector3 origin, float tiltDeg, float scale)
        {
            Quaternion tilt = Quaternion.Euler(tiltDeg, 0f, 0f);
            float halfW = 0.28f * scale;
            float depth = 0.38f * scale;
            float coverThick = 0.022f * scale;
            float pageThick = 0.044f * scale;
            float openAngle = 16f;

            // Center worn brown leather spine bridge
            AddOrientedBox(cover, origin + (tilt * new Vector3(0f, 0.008f * scale, 0f)), tilt, new Vector3(0.068f * scale, coverThick * 1.15f, depth * 1.05f), 1.6f);

            // Left & right angled worn brown leather cover boards
            Quaternion leftRot = tilt * Quaternion.Euler(0f, 0f, -openAngle);
            Quaternion rightRot = tilt * Quaternion.Euler(0f, 0f, openAngle);
            Vector3 leftCoverOffset = leftRot * new Vector3(-halfW * 0.52f, 0.01f * scale, 0f);
            Vector3 rightCoverOffset = rightRot * new Vector3(halfW * 0.52f, 0.01f * scale, 0f);
            AddOrientedBox(cover, origin + leftCoverOffset, leftRot, new Vector3(halfW * 1.06f, coverThick, depth * 1.05f), 1.4f);
            AddOrientedBox(cover, origin + rightCoverOffset, rightRot, new Vector3(halfW * 1.06f, coverThick, depth * 1.05f), 1.4f);

            // Watertight closed 3D arched page stack with 3 layered vertical strips on all 4 perimeter walls
            const int uSteps = 12;
            const int vSteps = 8;
            const int layerSteps = 3;
            float zHalf = depth * 0.465f;
            float pageHalfW = halfW * 0.93f;
            float coverTopY = (0.01f * scale) + (coverThick * 0.5f) - (0.004f * scale);

            Vector3 up = tilt * Vector3.up;
            Vector3 down = -up;
            Vector3 right = tilt * Vector3.right;
            Vector3 left = -right;
            Vector3 front = tilt * Vector3.forward;
            Vector3 back = -front;

            Vector3[,,] grid = new Vector3[uSteps + 1, vSteps + 1, layerSteps + 1];
            for (int iu = 0; iu <= uSteps; iu++)
            {
                float u = iu / (float)uSteps;
                for (int iv = 0; iv <= vSteps; iv++)
                {
                    float v = iv / (float)vSteps;
                    for (int il = 0; il <= layerSteps; il++)
                    {
                        float layerT = il / (float)layerSteps;
                        Vector3 local = PageStackPoint(u, v, layerT, pageHalfW, zHalf, openAngle, coverTopY, pageThick, scale);
                        grid[iu, iv, il] = origin + (tilt * local);
                    }
                }
            }

            // 1. Top readable parchment spread (il == layerSteps), mapped directly to knowledge_book_pages.png
            for (int iu = 0; iu < uSteps; iu++)
            {
                float u0 = iu / (float)uSteps;
                float u1 = (iu + 1) / (float)uSteps;
                for (int iv = 0; iv < vSteps; iv++)
                {
                    float v0 = iv / (float)vSteps;
                    float v1 = (iv + 1) / (float)vSteps;
                    AddQuad(
                        pages,
                        grid[iu, iv, layerSteps],
                        grid[iu + 1, iv, layerSteps],
                        grid[iu + 1, iv + 1, layerSteps],
                        grid[iu, iv + 1, layerSteps],
                        new Vector2(u0, v0),
                        new Vector2(u1, v0),
                        new Vector2(u1, v1),
                        new Vector2(u0, v1),
                        up);
                }
            }

            // 2. Closed underside of page stack (il == 0) so hovering Volume III is solid from beneath too
            for (int iu = 0; iu < uSteps; iu++)
            {
                for (int iv = 0; iv < vSteps; iv++)
                {
                    AddQuad(
                        pages,
                        grid[iu, iv, 0],
                        grid[iu, iv + 1, 0],
                        grid[iu + 1, iv + 1, 0],
                        grid[iu + 1, iv, 0],
                        new Vector2(0.03f, 0.12f),
                        new Vector2(0.03f, 0.22f),
                        new Vector2(0.07f, 0.22f),
                        new Vector2(0.07f, 0.12f),
                        down);
                }
            }

            // 3. Stitched layered perimeter walls using aged parchment margin UVs (clean stacked paper edges, no stretched ink)
            // Left fore-edge wall (iu == 0, facing -X)
            for (int iv = 0; iv < vSteps; iv++)
            {
                float v0 = Mathf.Lerp(0.08f, 0.92f, iv / (float)vSteps);
                float v1 = Mathf.Lerp(0.08f, 0.92f, (iv + 1) / (float)vSteps);
                for (int il = 0; il < layerSteps; il++)
                {
                    float e0 = Mathf.Lerp(0.014f, 0.052f, il / (float)layerSteps);
                    float e1 = Mathf.Lerp(0.014f, 0.052f, (il + 1) / (float)layerSteps);
                    AddQuad(
                        pages,
                        grid[0, iv, il],
                        grid[0, iv + 1, il],
                        grid[0, iv + 1, il + 1],
                        grid[0, iv, il + 1],
                        new Vector2(e0, v0),
                        new Vector2(e0, v1),
                        new Vector2(e1, v1),
                        new Vector2(e1, v0),
                        left);
                }
            }

            // Right fore-edge wall (iu == uSteps, facing +X)
            for (int iv = 0; iv < vSteps; iv++)
            {
                float v0 = Mathf.Lerp(0.08f, 0.92f, iv / (float)vSteps);
                float v1 = Mathf.Lerp(0.08f, 0.92f, (iv + 1) / (float)vSteps);
                for (int il = 0; il < layerSteps; il++)
                {
                    float e0 = Mathf.Lerp(0.948f, 0.986f, il / (float)layerSteps);
                    float e1 = Mathf.Lerp(0.948f, 0.986f, (il + 1) / (float)layerSteps);
                    AddQuad(
                        pages,
                        grid[uSteps, iv, il],
                        grid[uSteps, iv, il + 1],
                        grid[uSteps, iv + 1, il + 1],
                        grid[uSteps, iv + 1, il],
                        new Vector2(e0, v0),
                        new Vector2(e1, v0),
                        new Vector2(e1, v1),
                        new Vector2(e0, v1),
                        right);
                }
            }

            // Front tail-edge wall (iv == 0, facing +Z)
            for (int iu = 0; iu < uSteps; iu++)
            {
                float u0 = Mathf.Lerp(0.08f, 0.92f, iu / (float)uSteps);
                float u1 = Mathf.Lerp(0.08f, 0.92f, (iu + 1) / (float)uSteps);
                for (int il = 0; il < layerSteps; il++)
                {
                    float e0 = Mathf.Lerp(0.014f, 0.052f, il / (float)layerSteps);
                    float e1 = Mathf.Lerp(0.014f, 0.052f, (il + 1) / (float)layerSteps);
                    AddQuad(
                        pages,
                        grid[iu, 0, il],
                        grid[iu + 1, 0, il],
                        grid[iu + 1, 0, il + 1],
                        grid[iu, 0, il + 1],
                        new Vector2(u0, e0),
                        new Vector2(u1, e0),
                        new Vector2(u1, e1),
                        new Vector2(u0, e1),
                        front);
                }
            }

            // Back head-edge wall (iv == vSteps, facing -Z)
            for (int iu = 0; iu < uSteps; iu++)
            {
                float u0 = Mathf.Lerp(0.08f, 0.92f, iu / (float)uSteps);
                float u1 = Mathf.Lerp(0.08f, 0.92f, (iu + 1) / (float)uSteps);
                for (int il = 0; il < layerSteps; il++)
                {
                    float e0 = Mathf.Lerp(0.948f, 0.986f, il / (float)layerSteps);
                    float e1 = Mathf.Lerp(0.948f, 0.986f, (il + 1) / (float)layerSteps);
                    AddQuad(
                        pages,
                        grid[iu, vSteps, il],
                        grid[iu, vSteps, il + 1],
                        grid[iu + 1, vSteps, il + 1],
                        grid[iu + 1, vSteps, il],
                        new Vector2(u0, e0),
                        new Vector2(u0, e1),
                        new Vector2(u1, e1),
                        new Vector2(u1, e0),
                        back);
                }
            }
        }

        private static Vector3 PageStackPoint(
            float u,
            float v,
            float layerT,
            float pageHalfW,
            float zHalf,
            float openAngleDeg,
            float coverTopY,
            float pageThick,
            float scale)
        {
            float s = (u - 0.5f) * 2f; // -1..+1
            float absS = Mathf.Abs(s);
            float rad = openAngleDeg * Mathf.Deg2Rad;

            float x = s * pageHalfW * Mathf.Cos(rad);
            float z = Mathf.Lerp(zHalf, -zHalf, v);

            // Subtle, organic deckle-edge wear on the outer perimeter with cohesive page-layer stepping (never self-intersecting)
            float layerStep = Mathf.Sin((layerT * 6.28318f) + (v * 9.5f)) * 0.0022f * scale;
            if (u <= 0.001f)
            {
                float deckle = ((Mathf.Sin(v * 15.7f) * 0.5f) + 0.5f) * 0.0075f * scale;
                x += deckle + (layerStep * (0.4f + (0.6f * layerT)));
            }
            else if (u >= 0.999f)
            {
                float deckle = ((Mathf.Sin((v * 17.3f) + 1.1f) * 0.5f) + 0.5f) * 0.0075f * scale;
                x -= deckle + (layerStep * (0.4f + (0.6f * layerT)));
            }

            if (v <= 0.001f && absS > 0.12f)
            {
                float zDeckle = ((Mathf.Sin(u * 19.1f) * 0.5f) + 0.5f) * 0.0055f * scale;
                z -= zDeckle + (layerStep * 0.5f);
            }
            else if (v >= 0.999f && absS > 0.12f)
            {
                float zDeckle = ((Mathf.Cos(u * 16.9f) * 0.5f) + 0.5f) * 0.0055f * scale;
                z += zDeckle + (layerStep * 0.5f);
            }

            // Bottom rests directly on the angled leather boards; top rises into a clean arched parchment spread
            float yBottom = coverTopY + (absS * pageHalfW * Mathf.Sin(rad));
            float arch = Mathf.Sin(absS * Mathf.PI) * 0.019f * scale;
            float gutterDip = (1f - Mathf.SmoothStep(0f, 0.14f, absS)) * 0.015f * scale;
            float stackHeight = pageThick + arch - gutterDip;
            float y = yBottom + (stackHeight * layerT);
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
                center + (rot * new Vector3(-h.x,  h.y,  h.z))
            };

            float ux = size.x * uvScale;
            float uy = size.y * uvScale;
            float uz = size.z * uvScale;

            AddQuad(solid, c[0], c[3], c[2], c[1], Vector2.zero, new Vector2(0f, uy), new Vector2(ux, uy), new Vector2(ux, 0f), rot * Vector3.back);
            AddQuad(solid, c[4], c[5], c[6], c[7], Vector2.zero, new Vector2(ux, 0f), new Vector2(ux, uy), new Vector2(0f, uy), rot * Vector3.forward);
            AddQuad(solid, c[0], c[4], c[7], c[3], Vector2.zero, new Vector2(uz, 0f), new Vector2(uz, uy), new Vector2(0f, uy), rot * Vector3.left);
            AddQuad(solid, c[1], c[2], c[6], c[5], Vector2.zero, new Vector2(0f, uy), new Vector2(uz, uy), new Vector2(uz, 0f), rot * Vector3.right);
            AddQuad(solid, c[3], c[7], c[6], c[2], Vector2.zero, new Vector2(0f, uz), new Vector2(ux, uz), new Vector2(ux, 0f), rot * Vector3.up);
            AddQuad(solid, c[0], c[1], c[5], c[4], Vector2.zero, new Vector2(ux, 0f), new Vector2(ux, uz), new Vector2(0f, uz), rot * Vector3.down);
        }

        private static void AddFrustum(SpireGeometry.Solid solid, int sides, float y0, float y1, float r0, float r1, float angleOffset, float uvScale)
        {
            Vector3[] bot = new Vector3[sides];
            Vector3[] top = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = angleOffset + ((i * Mathf.PI * 2f) / sides);
                float cs = Mathf.Cos(a);
                float sn = Mathf.Sin(a);
                bot[i] = new Vector3(cs * r0, y0, sn * r0);
                top[i] = new Vector3(cs * r1, y1, sn * r1);
            }

            float vSpan = Mathf.Abs(y1 - y0) * uvScale;
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                float u0 = (i / (float)sides) * (Mathf.PI * 2f * ((r0 + r1) * 0.5f)) * uvScale * 0.5f;
                float u1 = ((i + 1) / (float)sides) * (Mathf.PI * 2f * ((r0 + r1) * 0.5f)) * uvScale * 0.5f;
                Vector3 mid = (bot[i] + bot[next] + top[i] + top[next]) * 0.25f;
                Vector3 outDir = new Vector3(mid.x, 0f, mid.z).normalized;
                AddQuad(solid, bot[i], bot[next], top[next], top[i], new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, vSpan), new Vector2(u0, vSpan), outDir);
            }

            Vector3 topCenter = new Vector3(0f, y1, 0f);
            Vector3 botCenter = new Vector3(0f, y0, 0f);
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                AddTri(
                    solid,
                    topCenter,
                    top[i],
                    top[next],
                    new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f + (top[i].x * uvScale * 0.5f), 0.5f + (top[i].z * uvScale * 0.5f)),
                    new Vector2(0.5f + (top[next].x * uvScale * 0.5f), 0.5f + (top[next].z * uvScale * 0.5f)),
                    Vector3.up);
                AddTri(
                    solid,
                    botCenter,
                    bot[next],
                    bot[i],
                    new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f + (bot[next].x * uvScale * 0.5f), 0.5f + (bot[next].z * uvScale * 0.5f)),
                    new Vector2(0.5f + (bot[i].x * uvScale * 0.5f), 0.5f + (bot[i].z * uvScale * 0.5f)),
                    Vector3.down);
            }
        }

        private static void AddHollowRing(SpireGeometry.Solid solid, int sides, float y0, float y1, float rInner, float rOuter, float angleOffset, float uvScale)
        {
            float vScale = Mathf.Abs(y1 - y0) * uvScale;
            for (int i = 0; i < sides; i++)
            {
                float a0 = angleOffset + ((i * Mathf.PI * 2f) / sides);
                float a1 = angleOffset + (((i + 1) * Mathf.PI * 2f) / sides);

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
