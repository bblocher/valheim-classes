using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Procedural skinned 3D geometry for all eight Ancient Book of Knowledge pedestal volumes (I through VIII).
    /// Volumes progress from a humble, compact Meadows fieldstone stump (Volume I, ~1.05m) up to an intricate,
    /// multi-tiered Deep North glacier-stone &amp; Bloodgold monument with a hovering tome (Volume VIII, ~1.48m).
    /// Every volume pairs its own biome-matched stone base, wood tabletop, metal/stone trim, and glowing runes
    /// with a solid, watertight open worn brown leather tome with dirty-white parchment pages.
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
            internal readonly SpireGeometry.Solid Crystals = new SpireGeometry.Solid();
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
                case 2: return BuildVolumeIIBlackForest();
                case 3: return BuildVolumeIIISwamp();
                case 4: return BuildVolumeIVMountain();
                case 5: return BuildVolumeVPlains();
                case 6: return BuildVolumeVIMistlands();
                case 7: return BuildVolumeVIIAshlands();
                case 8: return BuildVolumeVIIIDeepNorth();
                default: return BuildVolumeIMeadows();
            }
        }

        // Volume I (Meadows, ~1.05m): Simplest & shortest — modest rustic fieldstone block, flat rough pine plank top, minimal flint corner pegs.
        private static Design BuildVolumeIMeadows()
        {
            Design d = new Design();
            AddBox(d.Body, new Vector3(0f, -0.06f, 0f), new Vector3(0.78f, 0.30f, 0.78f), 1.4f);
            AddFrustum(d.Body, 4, 0.09f, 0.98f, 0.37f, 0.33f, Mathf.PI * 0.25f, 1.3f);

            // Minimal chipped flint corner pegs under the rough tabletop
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    AddBox(d.Trim, new Vector3(sx * 0.25f, 0.95f, sz * 0.21f), new Vector3(0.07f, 0.08f, 0.07f), 2.2f);
                }
            }

            // Simple flat rough-hewn pine plank tabletop (~1.05m top)
            AddBox(d.WoodTop, new Vector3(0f, 1.02f, 0f), new Vector3(0.76f, 0.08f, 0.62f), 1.6f);

            AddCardinalRunePanels(d.Runes, 0.24f, 0.86f, 0.264f, 0.238f, 0.22f);
            d.RuneLightPos = new Vector3(0f, 0.56f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.08f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 14f, 0.96f);
            d.BookCenter = bookPos + new Vector3(0f, 0.17f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.10f, 0f), Size = new Vector3(0.78f, 0.22f, 0.78f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.56f, 0f), Size = new Vector3(0.52f, 0.84f, 0.52f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.10f, 0f), Size = new Vector3(0.76f, 0.30f, 0.62f) });
            return d;
        }

        // Volume II (Black Forest, ~1.12m): Stepped mossy forest-stone plinth, square pillar with burnished bronze collars, slanted Core Wood reading desk with simple wooden corbels.
        private static Design BuildVolumeIIBlackForest()
        {
            Design d = new Design();
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(0.84f, 0.28f, 0.84f), 1.4f);
            AddBox(d.Body, new Vector3(0f, 0.14f, 0f), new Vector3(0.68f, 0.16f, 0.68f), 1.4f);
            AddBox(d.Body, new Vector3(0f, 0.62f, 0f), new Vector3(0.44f, 0.80f, 0.44f), 1.4f);

            // Burnished bronze base and capital collar bands
            AddBox(d.Trim, new Vector3(0f, 0.25f, 0f), new Vector3(0.50f, 0.06f, 0.50f), 2.0f);
            AddBox(d.Trim, new Vector3(0f, 0.99f, 0f), new Vector3(0.52f, 0.07f, 0.52f), 2.0f);

            // Simple Core Wood corbels + slanted reading desk (~1.12m)
            Quaternion deskRot = Quaternion.Euler(22f, 0f, 0f);
            AddBox(d.WoodTop, new Vector3(-0.24f, 1.03f, 0f), new Vector3(0.08f, 0.12f, 0.38f), 1.6f);
            AddBox(d.WoodTop, new Vector3(0.24f, 1.03f, 0f), new Vector3(0.08f, 0.12f, 0.38f), 1.6f);
            AddBox(d.WoodTop, new Vector3(0f, 1.06f, 0f), new Vector3(0.58f, 0.06f, 0.44f), 1.5f);
            AddOrientedBox(d.WoodTop, new Vector3(0f, 1.13f, 0.02f), deskRot, new Vector3(0.82f, 0.08f, 0.60f), 1.5f);
            AddOrientedBox(d.WoodTop, new Vector3(0f, 1.07f, 0.29f), deskRot, new Vector3(0.82f, 0.05f, 0.05f), 1.8f);

            AddCardinalRunePanels(d.Runes, 0.33f, 0.92f, 0.224f, 0.224f, 0.24f);
            d.RuneLightPos = new Vector3(0f, 0.63f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.19f, 0.02f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 22f, 0.98f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0.02f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.12f, 0f), Size = new Vector3(0.84f, 0.26f, 0.84f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.63f, 0f), Size = new Vector3(0.50f, 0.84f, 0.50f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.19f, 0.02f), Size = new Vector3(0.82f, 0.34f, 0.64f) });
            return d;
        }

        // Volume III (Swamp, ~1.18m): Octagonal weathered crypt base, iron-strapped column with corner iron brackets & hanging studs, heavy knotted Ancient Bark desk.
        private static Design BuildVolumeIIISwamp()
        {
            Design d = new Design();
            AddFrustum(d.Body, 8, -0.18f, 0.14f, 0.54f, 0.50f, Mathf.PI / 8f, 1.3f);
            AddFrustum(d.Body, 8, 0.14f, 0.26f, 0.44f, 0.40f, Mathf.PI / 8f, 1.3f);
            AddFrustum(d.Body, 8, 0.26f, 1.08f, 0.34f, 0.31f, Mathf.PI / 8f, 1.2f);

            // Forged iron straps: lower, mid-shaft, and upper collars
            AddHollowRing(d.Trim, 8, 0.26f, 0.33f, 0.33f, 0.39f, Mathf.PI / 8f, 2.2f);
            AddHollowRing(d.Trim, 8, 0.62f, 0.68f, 0.31f, 0.37f, Mathf.PI / 8f, 2.2f);
            AddFrustum(d.Trim, 8, 1.00f, 1.10f, 0.33f, 0.44f, Mathf.PI / 8f, 2.0f);

            // 4 diagonal corner iron brackets + hanging iron ring/stud blocks
            for (int i = 0; i < 4; i++)
            {
                float a = (i * Mathf.PI * 0.5f) + (Mathf.PI * 0.25f);
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                AddOrientedBox(d.Trim, dir * 0.31f + new Vector3(0f, 0.66f, 0f), rot, new Vector3(0.06f, 0.72f, 0.08f), 2.2f);
                AddOrientedBox(d.Trim, dir * 0.37f + new Vector3(0f, 0.84f, 0f), rot, new Vector3(0.06f, 0.10f, 0.09f), 2.4f);
            }

            // Heavy knotted Ancient Bark desk (~1.18m)
            AddBox(d.WoodTop, new Vector3(0f, 1.15f, 0f), new Vector3(0.84f, 0.10f, 0.70f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.21f, 0f), new Vector3(0.64f, 0.04f, 0.50f), 1.6f);

            AddCardinalRunePanels(d.Runes, 0.36f, 0.96f, 0.318f, 0.292f, 0.22f);
            d.RuneLightPos = new Vector3(0f, 0.66f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.25f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 16f, 1.00f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.12f, 0f), Size = new Vector3(0.92f, 0.28f, 0.92f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.67f, 0f), Size = new Vector3(0.62f, 0.86f, 0.62f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.24f, 0f), Size = new Vector3(0.84f, 0.34f, 0.70f) });
            return d;
        }

        // Volume IV (Mountain, ~1.24m): Faceted obsidian pedestal with tapered geometric base, silver filigree collars, angled silver corner ribs, and pale crystal finials framing the frosted tabletop.
        private static Design BuildVolumeIVMountain()
        {
            Design d = new Design();
            AddFrustum(d.Body, 8, -0.18f, 0.16f, 0.58f, 0.50f, Mathf.PI / 8f, 1.3f);
            AddFrustum(d.Body, 8, 0.16f, 0.30f, 0.46f, 0.38f, Mathf.PI / 8f, 1.3f);
            AddFrustum(d.Body, 8, 0.30f, 1.14f, 0.36f, 0.29f, Mathf.PI / 8f, 1.1f);

            // Bright hammered silver filigree collars & flared geometric capital
            AddHollowRing(d.Trim, 8, 0.30f, 0.37f, 0.35f, 0.41f, Mathf.PI / 8f, 2.2f);
            AddHollowRing(d.Trim, 8, 0.72f, 0.78f, 0.31f, 0.37f, Mathf.PI / 8f, 2.2f);
            AddFrustum(d.Trim, 8, 1.04f, 1.16f, 0.31f, 0.46f, Mathf.PI / 8f, 2.0f);

            // 4 angled silver corner ribs climbing the diagonal faces
            for (int i = 0; i < 4; i++)
            {
                float a = (i * Mathf.PI * 0.5f) + (Mathf.PI * 0.25f);
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f) * Quaternion.Euler(0f, 0f, 5f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                AddOrientedBox(d.Trim, dir * 0.32f + new Vector3(0f, 0.72f, 0f), rot, new Vector3(0.055f, 0.80f, 0.07f), 2.2f);
            }

            // Frosted Ancient Bark tabletop (~1.24m)
            AddBox(d.WoodTop, new Vector3(0f, 1.21f, 0f), new Vector3(0.86f, 0.10f, 0.72f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.27f, 0f), new Vector3(0.66f, 0.04f, 0.52f), 1.6f);

            // 4 silver mounts + glowing pale crystal finials at the tabletop corners
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 corner = new Vector3(sx * 0.38f, 1.28f, sz * 0.31f);
                    AddBox(d.Trim, corner, new Vector3(0.08f, 0.05f, 0.08f), 2.4f);
                    AddDiamondCrystal(d.Crystals, corner + new Vector3(0f, 0.09f, 0f), 0.038f, 0.075f);
                }
            }

            AddCardinalRunePanels(d.Runes, 0.40f, 1.02f, 0.334f, 0.276f, 0.22f);
            d.RuneLightPos = new Vector3(0f, 0.71f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.31f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 16f, 1.02f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(0.96f, 0.30f, 0.96f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.72f, 0f), Size = new Vector3(0.64f, 0.90f, 0.64f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.30f, 0f), Size = new Vector3(0.88f, 0.36f, 0.74f) });
            return d;
        }

        // Volume V (Plains, ~1.30m): Tiered sandstone plains altar with broad stepped base, 4 stout corner stone pilasters, Black Metal corner braces & brackets, polished Fine Wood + tar lectern.
        private static Design BuildVolumeVPlains()
        {
            Design d = new Design();
            AddBox(d.Body, new Vector3(0f, -0.08f, 0f), new Vector3(1.00f, 0.28f, 1.00f), 1.3f);
            AddBox(d.Body, new Vector3(0f, 0.17f, 0f), new Vector3(0.82f, 0.22f, 0.82f), 1.3f);
            AddBox(d.Body, new Vector3(0f, 0.73f, 0f), new Vector3(0.46f, 0.90f, 0.46f), 1.3f);

            // 4 stout corner stone pilasters + Black Metal corner braces & decorative underside brackets
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    AddBox(d.Body, new Vector3(sx * 0.27f, 0.72f, sz * 0.27f), new Vector3(0.14f, 0.88f, 0.14f), 1.6f);
                    AddBox(d.Trim, new Vector3(sx * 0.27f, 0.33f, sz * 0.27f), new Vector3(0.18f, 0.08f, 0.18f), 2.2f);
                    AddBox(d.Trim, new Vector3(sx * 0.27f, 0.73f, sz * 0.27f), new Vector3(0.18f, 0.07f, 0.18f), 2.2f);
                    AddBox(d.Trim, new Vector3(sx * 0.27f, 1.13f, sz * 0.27f), new Vector3(0.19f, 0.09f, 0.19f), 2.2f);
                    // Decorative angled support bracket reaching toward lectern corners
                    Vector3 bPos = new Vector3(sx * 0.36f, 1.16f, sz * 0.30f);
                    Quaternion bRot = Quaternion.Euler(sz * -24f, 0f, sx * 24f);
                    AddOrientedBox(d.Trim, bPos, bRot, new Vector3(0.07f, 0.20f, 0.07f), 2.2f);
                }
            }

            // Black Metal plinth & capital frames
            AddBox(d.Trim, new Vector3(0f, 0.29f, 0f), new Vector3(0.74f, 0.06f, 0.74f), 2.0f);
            AddBox(d.Trim, new Vector3(0f, 1.19f, 0f), new Vector3(0.76f, 0.07f, 0.70f), 2.0f);

            // Polished Fine Wood + tarred-seam lectern (~1.30m)
            AddBox(d.WoodTop, new Vector3(0f, 1.27f, 0f), new Vector3(0.92f, 0.10f, 0.76f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.33f, 0f), new Vector3(0.70f, 0.05f, 0.54f), 1.6f);

            AddCardinalRunePanels(d.Runes, 0.38f, 1.06f, 0.236f, 0.236f, 0.24f);
            d.RuneLightPos = new Vector3(0f, 0.72f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.37f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 17f, 1.03f);
            d.BookCenter = bookPos + new Vector3(0f, 0.18f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.14f, 0f), Size = new Vector3(1.00f, 0.30f, 1.00f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.74f, 0f), Size = new Vector3(0.72f, 0.94f, 0.72f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.34f, 0f), Size = new Vector3(0.92f, 0.36f, 0.76f) });
            return d;
        }

        // Volume VI (Mistlands, ~1.36m): Hexagonal stepped Black Marble dais, fluted 8-sided column with Dvergr bronze capital & flying mini-buttresses, orbiting eitr-crystal accents around the Yggdrasil wood desk.
        private static Design BuildVolumeVIMistlands()
        {
            Design d = new Design();
            // Hexagonal stepped Black Marble dais
            AddFrustum(d.Body, 6, -0.18f, 0.16f, 0.64f, 0.60f, 0f, 1.3f);
            AddFrustum(d.Body, 6, 0.16f, 0.30f, 0.52f, 0.48f, 0f, 1.3f);
            // Fluted 8-sided Black Marble column
            AddFrustum(d.Body, 8, 0.30f, 1.22f, 0.36f, 0.33f, Mathf.PI / 8f, 1.1f);

            // Ornate Dvergr brass/bronze base collar, mid filigree ring, and capital
            AddHollowRing(d.Trim, 8, 0.30f, 0.38f, 0.35f, 0.43f, Mathf.PI / 8f, 2.0f);
            AddHollowRing(d.Trim, 8, 0.74f, 0.81f, 0.33f, 0.40f, Mathf.PI / 8f, 2.0f);
            AddFrustum(d.Trim, 8, 1.12f, 1.26f, 0.35f, 0.50f, Mathf.PI / 8f, 1.8f);

            // 4 flying mini-buttresses arching outward from mid-shaft up to the tabletop corners
            for (int i = 0; i < 4; i++)
            {
                float a = (i * Mathf.PI * 0.5f) + (Mathf.PI * 0.25f);
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                // Lower vertical pier on dais + arched flying strut to tabletop
                AddOrientedBox(d.Body, dir * 0.45f + new Vector3(0f, 0.54f, 0f), rot, new Vector3(0.09f, 0.48f, 0.09f), 1.6f);
                AddOrientedBox(d.Trim, dir * 0.45f + new Vector3(0f, 0.79f, 0f), rot, new Vector3(0.11f, 0.06f, 0.11f), 2.2f);
                Quaternion strutRot = rot * Quaternion.Euler(0f, 0f, -34f);
                AddOrientedBox(d.Trim, dir * 0.39f + new Vector3(0f, 1.00f, 0f), strutRot, new Vector3(0.07f, 0.46f, 0.07f), 2.2f);
            }

            // Golden-amber Yggdrasil wood desk (~1.36m)
            AddBox(d.WoodTop, new Vector3(0f, 1.33f, 0f), new Vector3(0.94f, 0.11f, 0.78f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.40f, 0f), new Vector3(0.72f, 0.05f, 0.56f), 1.6f);

            // 4 glowing violet eitr-crystal accents hovering above Dvergr corner sconces
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 sconce = new Vector3(sx * 0.45f, 1.36f, sz * 0.37f);
                    AddBox(d.Trim, sconce, new Vector3(0.09f, 0.07f, 0.09f), 2.2f);
                    AddDiamondCrystal(d.Crystals, sconce + new Vector3(0f, 0.13f, 0f), 0.046f, 0.090f);
                }
            }

            AddCardinalRunePanels(d.Runes, 0.42f, 1.10f, 0.338f, 0.312f, 0.24f);
            d.RuneLightPos = new Vector3(0f, 0.76f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.44f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 16f, 1.05f);
            d.BookCenter = bookPos + new Vector3(0f, 0.19f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.15f, 0f), Size = new Vector3(1.08f, 0.32f, 1.08f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.76f, 0f), Size = new Vector3(0.78f, 0.96f, 0.78f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.42f, 0f), Size = new Vector3(0.96f, 0.38f, 0.80f) });
            return d;
        }

        // Volume VII (Ashlands, ~1.42m): Fortress-like layered Grausten monolith with 4 flared buttress fins, double-tiered glowing Flametal armor collars, horned volcanic capital framing the charred Ashwood altar.
        private static Design BuildVolumeVIIAshlands()
        {
            Design d = new Design();
            // Heavy 2-tier volcanic Grausten foundation
            AddFrustum(d.Body, 8, -0.18f, 0.18f, 0.68f, 0.62f, Mathf.PI / 8f, 1.2f);
            AddFrustum(d.Body, 8, 0.18f, 0.34f, 0.56f, 0.50f, Mathf.PI / 8f, 1.2f);
            // Thick central Grausten monolith core
            AddFrustum(d.Body, 8, 0.34f, 1.28f, 0.38f, 0.34f, Mathf.PI / 8f, 1.1f);

            // 4 flared volcanic buttress fins sweeping from the foundation up to the capital
            for (int i = 0; i < 4; i++)
            {
                float a = (i * Mathf.PI * 0.5f) + (Mathf.PI * 0.25f);
                Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Quaternion finRot = rot * Quaternion.Euler(0f, 0f, 12f);
                AddOrientedBox(d.Body, dir * 0.42f + new Vector3(0f, 0.76f, 0f), finRot, new Vector3(0.16f, 0.92f, 0.11f), 1.4f);
                AddOrientedBox(d.Trim, dir * 0.47f + new Vector3(0f, 0.76f, 0f), finRot, new Vector3(0.05f, 0.88f, 0.13f), 2.0f);
            }

            // Double-tiered Flametal armor collars (lower, mid belt, twin upper crown rings)
            AddHollowRing(d.Trim, 8, 0.34f, 0.42f, 0.37f, 0.46f, Mathf.PI / 8f, 2.0f);
            AddHollowRing(d.Trim, 8, 0.76f, 0.84f, 0.35f, 0.44f, Mathf.PI / 8f, 2.0f);
            AddHollowRing(d.Trim, 8, 1.12f, 1.19f, 0.36f, 0.48f, Mathf.PI / 8f, 2.0f);
            AddFrustum(d.Trim, 8, 1.20f, 1.32f, 0.40f, 0.54f, Mathf.PI / 8f, 1.8f);

            // Charred Ashwood altar tabletop (~1.42m)
            AddBox(d.WoodTop, new Vector3(0f, 1.39f, 0f), new Vector3(0.96f, 0.11f, 0.80f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.46f, 0f), new Vector3(0.74f, 0.05f, 0.58f), 1.6f);

            // 4 horned/spiked volcanic Flametal prongs framing the altar + molten ember crystal tips
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 basePos = new Vector3(sx * 0.48f, 1.44f, sz * 0.40f);
                    Quaternion hornRot = Quaternion.Euler(sz * 22f, 0f, sx * -22f);
                    AddOrientedBox(d.Trim, basePos, hornRot, new Vector3(0.08f, 0.24f, 0.08f), 2.2f);
                    AddDiamondCrystal(d.Crystals, basePos + new Vector3(sx * 0.05f, 0.14f, sz * 0.04f), 0.036f, 0.072f);
                }
            }

            AddCardinalRunePanels(d.Runes, 0.44f, 1.16f, 0.354f, 0.324f, 0.24f);
            d.RuneLightPos = new Vector3(0f, 0.80f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.50f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 16f, 1.06f);
            d.BookCenter = bookPos + new Vector3(0f, 0.19f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.16f, 0f), Size = new Vector3(1.16f, 0.34f, 1.16f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.80f, 0f), Size = new Vector3(0.86f, 1.02f, 0.86f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.48f, 0f), Size = new Vector3(1.02f, 0.40f, 0.84f) });
            return d;
        }

        // Volume VIII (Deep North, ~1.48m): Tallest & most intricate — grand 3-tiered octagonal glacier-stone dais, carved Nordic column with 4 detached outer pillar ribs, ornate Bloodgold crown & filigree rings, floating Frostcore spires, and hovering tome.
        private static Design BuildVolumeVIIIDeepNorth()
        {
            Design d = new Design();
            d.HoverBook = true;

            // Grand 3-tiered octagonal glacier-frosted Grausten dais
            AddFrustum(d.Body, 8, -0.18f, 0.14f, 0.72f, 0.68f, Mathf.PI / 8f, 1.2f);
            AddFrustum(d.Body, 8, 0.14f, 0.28f, 0.60f, 0.56f, Mathf.PI / 8f, 1.2f);
            AddFrustum(d.Body, 8, 0.28f, 0.40f, 0.50f, 0.46f, Mathf.PI / 8f, 1.2f);

            // Tall carved Nordic 8-sided central column
            AddFrustum(d.Body, 8, 0.40f, 1.34f, 0.36f, 0.33f, Mathf.PI / 8f, 1.1f);

            // 4 detached outer slender pillar ribs standing on the middle dais tier with Bloodgold bases & capitals
            for (int i = 0; i < 4; i++)
            {
                float a = (i * Mathf.PI * 0.5f) + (Mathf.PI * 0.25f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 pBase = dir * 0.47f;
                AddBox(d.Trim, pBase + new Vector3(0f, 0.32f, 0f), new Vector3(0.13f, 0.08f, 0.13f), 2.2f);
                AddBox(d.Body, pBase + new Vector3(0f, 0.82f, 0f), new Vector3(0.09f, 0.92f, 0.09f), 1.6f);
                AddBox(d.Trim, pBase + new Vector3(0f, 0.82f, 0f), new Vector3(0.12f, 0.07f, 0.12f), 2.2f);
                AddBox(d.Trim, pBase + new Vector3(0f, 1.31f, 0f), new Vector3(0.14f, 0.09f, 0.14f), 2.2f);
            }

            // Ornate Bloodgold collar, twin waist filigree rings, and grand crown capital
            AddHollowRing(d.Trim, 8, 0.40f, 0.47f, 0.36f, 0.44f, Mathf.PI / 8f, 2.0f);
            AddHollowRing(d.Trim, 8, 0.78f, 0.83f, 0.34f, 0.41f, Mathf.PI / 8f, 2.0f);
            AddHollowRing(d.Trim, 8, 0.89f, 0.94f, 0.34f, 0.41f, Mathf.PI / 8f, 2.0f);
            AddFrustum(d.Trim, 8, 1.24f, 1.38f, 0.38f, 0.56f, Mathf.PI / 8f, 1.8f);

            // Carved pale silver-blue Timberwood grand lectern (~1.48m)
            AddBox(d.WoodTop, new Vector3(0f, 1.45f, 0f), new Vector3(1.00f, 0.11f, 0.84f), 1.5f);
            AddBox(d.WoodTop, new Vector3(0f, 1.52f, 0f), new Vector3(0.76f, 0.05f, 0.60f), 1.6f);

            // 4 Bloodgold corner pedestals + floating Frostcore / ice-crystal spires
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 mount = new Vector3(sx * 0.46f, 1.53f, sz * 0.38f);
                    AddBox(d.Trim, mount, new Vector3(0.10f, 0.07f, 0.10f), 2.2f);
                    AddDiamondCrystal(d.Crystals, mount + new Vector3(0f, 0.17f, 0f), 0.050f, 0.125f);
                }
            }

            // Floating Bloodgold arcane halo ring & hovering open tome
            AddHollowRing(d.FloatingTrim, 16, 1.59f, 1.63f, 0.32f, 0.38f, 0f, 2.4f);

            AddCardinalRunePanels(d.Runes, 0.50f, 1.22f, 0.336f, 0.312f, 0.25f);
            d.RuneLightPos = new Vector3(0f, 0.86f, 0f);

            Vector3 bookPos = new Vector3(0f, 1.65f, 0f);
            AddOpenBook(d.BookCover, d.BookPages, bookPos, 15f, 1.08f);
            d.BookCenter = bookPos + new Vector3(0f, 0.20f, 0f);

            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.18f, 0f), Size = new Vector3(1.24f, 0.38f, 1.24f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 0.86f, 0f), Size = new Vector3(0.92f, 1.08f, 0.92f) });
            d.Hits.Add(new HitBox { Center = new Vector3(0f, 1.62f, 0f), Size = new Vector3(1.04f, 0.48f, 0.86f) });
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

        private static void AddDiamondCrystal(SpireGeometry.Solid solid, Vector3 center, float radius, float halfHeight)
        {
            Vector3 top = center + new Vector3(0f, halfHeight, 0f);
            Vector3 bot = center - new Vector3(0f, halfHeight, 0f);
            Vector3[] mid = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float a = (i * Mathf.PI * 0.5f) + (Mathf.PI * 0.25f);
                mid[i] = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            }

            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) & 3;
                Vector3 outDir = ((mid[i] + mid[next]) * 0.5f) - center;
                AddTri(solid, top, mid[i], mid[next], new Vector2(0.5f, 1f), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), (outDir + Vector3.up * 0.5f).normalized);
                AddTri(solid, bot, mid[next], mid[i], new Vector2(0.5f, 0f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), (outDir - Vector3.up * 0.5f).normalized);
            }
        }
    }
}
