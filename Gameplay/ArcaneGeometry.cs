using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // Pure geometry for the Grounding Stone and Spire Astrolabe prototypes. Like SpireGeometry it only uses managed
    // vector math, so the designs can be exported and drawn outside the game. Every face is wound to point outward.
    internal static class ArcaneGeometry
    {
        internal const int Variations = 4;

        internal struct Hit
        {
            public Vector3 Center;
            public Vector3 Size;
        }

        internal sealed class Design
        {
            internal readonly SpireGeometry.Solid Stone = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid Copper = new SpireGeometry.Solid();
            // Small points of blue light set into the piece.
            internal readonly List<Vector3> Glints = new List<Vector3>();
            internal readonly List<Hit> Hits = new List<Hit>();
            internal Vector3 Orb;
            internal float OrbRadius;
        }

        internal static Design Grounding(int variation)
        {
            switch (variation)
            {
                case 2: return Drum();
                case 3: return Shards();
                case 4: return Tablet();
                default: return Menhir();
            }
        }

        internal static Design Astrolabe(int variation)
        {
            switch (variation)
            {
                case 2: return Conflux();
                case 3: return Gate();
                case 4: return Font();
                default: return Armillary();
            }
        }

        // ---- Grounding Stones ----

        // I: a six-sided standing stone bound by three copper bands, runes between them, and a copper point.
        private static Design Menhir()
        {
            Design d = new Design();
            Prism(d.Stone, 8, 22.5f, 0.6f, -0.4f, 0.6f, 0.06f, 0.52f, 0.13f);
            Band(d.Copper, 8, 22.5f, 0.45f, 0.5f, 0.128f, 0.155f);
            float[] rings = { 0.35f, 0.12f, 0.31f, 0.5f, 0.24f, 0.93f, 0.15f, 1.06f };
            Prism(d.Stone, 6, 0f, rings);
            float[] bands = { 0.21f, 0.55f, 0.88f };
            for (int b = 0; b < bands.Length; b++)
            {
                float y = bands[b];
                float r = RadiusAt(rings, y);
                Band(d.Copper, 6, 0f, r - 0.03f, r + 0.028f, y - 0.035f, y + 0.035f);
                for (int i = 0; i < 6; i++)
                {
                    float a = (i * 60f) + 30f;
                    Gem(d.Copper, Ring(a, (r + 0.028f) * 0.87f, y), 0.027f);
                }
            }

            Prism(d.Copper, 6, 0f, 0.17f, 1.05f, 0.16f, 1.09f, 0.012f, 1.27f);
            for (int i = 0; i < 6; i++)
            {
                float a = (i * 60f) + 30f;
                Rune(d.Copper, a, RadiusAt(rings, 0.27f) * 0.866f, 0.29f, RadiusAt(rings, 0.49f) * 0.866f, 0.48f, i);
                Rune(d.Copper, a, RadiusAt(rings, 0.62f) * 0.866f, 0.63f, RadiusAt(rings, 0.8f) * 0.866f, 0.8f, i + 3);
            }

            d.Glints.Add(new Vector3(0f, 1.3f, 0f));
            Block(d, 0f, 0.0f, 0f, 1.1f, 0.26f, 1.1f);
            Block(d, 0f, 0.7f, 0f, 0.56f, 1.15f, 0.56f);
            return d;
        }

        // II: a squat eight-sided binding drum strapped with copper, a copper circle inlaid in its capstone.
        private static Design Drum()
        {
            Design d = new Design();
            Prism(d.Stone, 8, 22.5f, 0.66f, -0.4f, 0.66f, 0.08f, 0.58f, 0.16f);
            Prism(d.Stone, 8, 22.5f, 0.44f, 0.16f, 0.4f, 0.7f);
            Prism(d.Stone, 8, 22.5f, 0.44f, 0.7f, 0.55f, 0.76f, 0.55f, 0.9f, 0.5f, 0.96f);
            Band(d.Copper, 8, 22.5f, 0.41f, 0.47f, 0.17f, 0.25f);
            Band(d.Copper, 8, 22.5f, 0.52f, 0.568f, 0.79f, 0.86f);
            Band(d.Copper, 16, 0f, 0.27f, 0.33f, 0.955f, 0.975f);
            Band(d.Copper, 16, 0f, 0.11f, 0.15f, 0.955f, 0.975f);
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f) + 45f;
                Strut(d.Copper, Ring(a, 0.47f, 0.17f), Ring(a, 0.42f, 0.71f), 0.05f, 0.028f, Ring(a, 1f, 0f));
                Strut(d.Copper, Ring(a, 0.57f, 0.76f), Ring(a, 0.57f, 0.9f), 0.05f, 0.022f, Ring(a, 1f, 0f));
                Strut(d.Copper, Ring(a, 0.55f, 0.945f), Ring(a, 0.13f, 0.97f), 0.035f, 0.016f, Vector3.up);
                Gem(d.Copper, Ring(a, 0.585f, 0.83f), 0.04f);
            }

            for (int i = 0; i < 4; i++)
            {
                Rune(d.Copper, i * 90f, 0.401f, 0.32f, 0.381f, 0.62f, i + 1);
            }

            Prism(d.Copper, 4, 45f, 0.1f, 0.955f, 0.012f, 1.07f);
            d.Glints.Add(new Vector3(0f, 1.11f, 0f));
            Block(d, 0f, 0.0f, 0f, 1.18f, 0.32f, 1.18f);
            Block(d, 0f, 0.56f, 0f, 0.9f, 0.82f, 0.9f);
            return d;
        }

        // III: three leaning shards of stone lashed together by a copper hoop around a copper spike.
        private static Design Shards()
        {
            Design d = new Design();
            Prism(d.Stone, 12, 15f, 0.62f, -0.4f, 0.62f, 0.05f, 0.54f, 0.13f);
            Band(d.Copper, 12, 15f, 0.43f, 0.49f, 0.128f, 0.155f);
            for (int i = 0; i < 3; i++)
            {
                float a = (i * 120f) + 90f;
                Vector3 foot = Ring(a, 0.36f, 0.08f);
                Vector3 tip = Ring(a, 0.085f, 1.12f);
                Shaft(d.Stone, foot, tip, 5, 0.18f, 0.075f);
                Vector3 along = (tip - foot).normalized;
                Shaft(d.Copper, tip - (along * 0.03f), tip + (along * 0.17f), 5, 0.092f, 0.006f);
                Vector3 mid = Vector3.Lerp(foot, tip, 0.2f);
                Shaft(d.Copper, mid, mid + (along * 0.07f), 5, 0.172f, 0.165f);
                Vector3 outward = Ring(a, 1f, 0f);
                Strut(d.Copper, Vector3.Lerp(foot, tip, 0.27f) + (outward * 0.14f), Vector3.Lerp(foot, tip, 0.84f) + (outward * 0.085f), 0.018f, 0.012f, outward);
                Block(d, mid.x * 0.7f, 0.6f, mid.z * 0.7f, 0.3f, 1.0f, 0.3f);
            }

            d.Copper.Add(SpireGeometry.Torus(new Vector3(0f, 0.6f, 0f), 0.345f, 0.04f, 36, 8));
            Prism(d.Copper, 4, 45f, 0.11f, 0.12f, 0.05f, 0.5f, 0.012f, 0.82f);
            d.Glints.Add(new Vector3(0f, 0.93f, 0f));
            Block(d, 0f, 0.0f, 0f, 1.1f, 0.26f, 1.1f);
            return d;
        }

        // IV: a round-headed waystone edged in copper, carrying the grounding mark on both faces.
        private static Design Tablet()
        {
            Design d = new Design();
            Prism(d.Stone, 4, 45f, 0.78f, -0.4f, 0.78f, 0.08f, 0.72f, 0.12f);
            Prism(d.Stone, 4, 45f, 0.62f, 0.12f, 0.56f, 0.21f);
            List<Vector2> outline = new List<Vector2> { new Vector2(-0.4f, 0.2f), new Vector2(0.4f, 0.2f) };
            const float spring = 0.82f;
            for (int i = 0; i <= 16; i++)
            {
                double a = i * Math.PI / 16.0;
                outline.Add(new Vector2((float)Math.Cos(a) * 0.37f, spring + ((float)Math.Sin(a) * 0.37f)));
            }

            Extrude(d.Stone, outline, -0.13f, 0.13f);
            for (int face = -1; face <= 1; face += 2)
            {
                Vector3 front = new Vector3(0f, 0f, face);
                for (int i = 1; i < outline.Count; i++)
                {
                    Vector2 p = outline[i];
                    Vector2 q = outline[(i + 1) % outline.Count];
                    Strut(d.Copper, new Vector3(p.x, p.y, face * 0.13f), new Vector3(q.x, q.y, face * 0.13f), 0.032f, 0.024f, front);
                }

                float z = face * 0.14f;
                Vector3 hub = new Vector3(0f, 0.93f, z);
                for (int i = 0; i < 16; i++)
                {
                    double a = i * Math.PI / 8.0;
                    double b = (i + 1) * Math.PI / 8.0;
                    Strut(d.Copper, hub + new Vector3((float)Math.Cos(a) * 0.14f, (float)Math.Sin(a) * 0.14f, 0f), hub + new Vector3((float)Math.Cos(b) * 0.14f, (float)Math.Sin(b) * 0.14f, 0f), 0.022f, 0.018f, front);
                }

                Strut(d.Copper, new Vector3(0f, 0.8f, z), new Vector3(0f, 0.52f, z), 0.026f, 0.018f, front);
                float[] widths = { 0.23f, 0.15f, 0.07f };
                for (int i = 0; i < widths.Length; i++)
                {
                    float y = 0.52f - (i * 0.085f);
                    Strut(d.Copper, new Vector3(-widths[i], y, z), new Vector3(widths[i], y, z), 0.025f, 0.018f, front);
                }

                Gem(d.Copper, new Vector3(-0.28f, 0.31f, z), 0.04f);
                Gem(d.Copper, new Vector3(0.28f, 0.31f, z), 0.04f);
            }

            d.Glints.Add(new Vector3(0f, 0.93f, 0.15f));
            d.Glints.Add(new Vector3(0f, 0.93f, -0.15f));
            Block(d, 0f, -0.05f, 0f, 1.05f, 0.34f, 1.05f);
            Block(d, 0f, 0.68f, 0f, 0.84f, 1.02f, 0.3f);
            return d;
        }

        // ---- Spire Astrolabes ----

        // I: a stone column bearing the sphere inside three nested copper rings.
        private static Design Armillary()
        {
            Design d = new Design();
            Prism(d.Stone, 8, 22.5f, 1.0f, -0.5f, 1.0f, 0.12f, 0.94f, 0.18f);
            Prism(d.Stone, 8, 22.5f, 0.72f, 0.18f, 0.66f, 0.36f);
            Prism(d.Stone, 8, 22.5f, 0.4f, 0.36f, 0.26f, 0.95f, 0.27f, 1.1f, 0.42f, 1.34f);
            Band(d.Copper, 8, 22.5f, 0.38f, 0.45f, 0.37f, 0.47f);
            Band(d.Copper, 8, 22.5f, 0.24f, 0.31f, 0.98f, 1.07f);
            Band(d.Copper, 8, 22.5f, 0.28f, 0.46f, 1.33f, 1.4f);
            Band(d.Copper, 8, 22.5f, 0.78f, 0.86f, 0.178f, 0.2f);
            d.Orb = new Vector3(0f, 2.0f, 0f);
            d.OrbRadius = 0.34f;
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f) + 45f;
                Strut(d.Copper, Ring(a, 0.44f, 0.42f), Ring(a, 0.3f, 1.0f), 0.04f, 0.03f, Ring(a, 1f, 0f));
                Strut(d.Copper, Ring(a, 0.3f, 1.38f), Ring(a, 0.45f, 1.62f), 0.04f, 0.04f, Ring(a, 1f, 0f));
                Strut(d.Copper, Ring(a, 0.45f, 1.62f), Ring(a, 0.3f, 1.82f), 0.03f, 0.03f, Ring(a, 1f, 0f));
                Rune(d.Copper, i * 90f, 0.34f, 0.55f, 0.263f, 0.9f, i + 2);
            }

            Loop(d.Copper, d.Orb, 0.66f, 0.038f, 0f, 0f);
            Loop(d.Copper, d.Orb, 0.59f, 0.033f, 68f, 25f);
            Loop(d.Copper, d.Orb, 0.52f, 0.03f, -62f, -35f);
            Strut(d.Copper, new Vector3(0f, 1.4f, 0f), new Vector3(0f, 1.56f, 0f), 0.07f, 0.07f, Vector3.forward);
            Prism(d.Copper, 6, 0f, 0.07f, 2.6f, 0.008f, 2.78f);
            Strut(d.Copper, new Vector3(0f, 2.5f, 0f), new Vector3(0f, 2.66f, 0f), 0.02f, 0.02f, Vector3.forward);
            Block(d, 0f, -0.04f, 0f, 1.8f, 0.44f, 1.8f);
            Block(d, 0f, 0.8f, 0f, 0.72f, 1.3f, 0.72f);
            return d;
        }

        // II: four curved stone claws, capped and banded with copper, closing around the sphere.
        private static Design Conflux()
        {
            Design d = new Design();
            Prism(d.Stone, 16, 11.25f, 1.08f, -0.5f, 1.08f, 0.1f, 1.0f, 0.18f);
            Prism(d.Stone, 8, 22.5f, 0.45f, 0.18f, 0.24f, 0.55f, 0.3f, 0.82f);
            Band(d.Copper, 8, 22.5f, 0.26f, 0.35f, 0.79f, 0.86f);
            Band(d.Copper, 32, 0f, 0.62f, 0.7f, 0.178f, 0.2f);
            d.Orb = new Vector3(0f, 1.55f, 0f);
            d.OrbRadius = 0.42f;
            for (int i = 0; i < 4; i++)
            {
                float yaw = (i * 90f) + 45f;
                SpireGeometry.Rib rib = new SpireGeometry.Rib { Yaw = yaw, P0 = new Vector3(0.82f, 0.1f, 0f), P1 = new Vector3(1.22f, 0.95f, 0f), P2 = new Vector3(0.98f, 2.35f, 0f), P3 = new Vector3(0.36f, 2.34f, 0f), Thick0 = 0.19f, Thick1 = 0.07f, Wide0 = 0.19f, Wide1 = 0.075f, Runes = false };
                d.Stone.Add(SpireGeometry.Sweep(rib, 28));
                Vector3 end = rib.Turn(rib.Center(1f));
                Shaft(d.Copper, end + Ring(yaw, 0.05f, 0f), end + Ring(yaw, -0.19f, -0.1f), 6, 0.092f, 0.006f);
                float[] at = { 0.2f, 0.52f, 0.82f };
                for (int k = 0; k < at.Length; k++)
                {
                    Vector3 p = rib.Turn(rib.Center(at[k] - 0.025f));
                    Vector3 q = rib.Turn(rib.Center(at[k] + 0.025f));
                    Shaft(d.Copper, p, q, 8, rib.Thick(at[k]) * 1.28f, rib.Thick(at[k]) * 1.26f);
                }

                Vector3 along = Vector3.zero;
                for (int k = 2; k < 18; k++)
                {
                    float t = k / 20f;
                    Vector3 tangent = rib.Tangent(t);
                    along = Vector3.Cross(tangent, Vector3.forward).normalized;
                    Vector3 p = rib.Center(t) - (along * rib.Thick(t));
                    float u = (k + 1) / 20f;
                    Vector3 next = rib.Center(u) - (Vector3.Cross(rib.Tangent(u), Vector3.forward).normalized * rib.Thick(u));
                    if (p.x < rib.Center(t).x)
                    {
                        p = rib.Center(t) + (along * rib.Thick(t));
                        next = rib.Center(u) + (Vector3.Cross(rib.Tangent(u), Vector3.forward).normalized * rib.Thick(u));
                    }

                    Strut(d.Copper, rib.Turn(p), rib.Turn(next), 0.028f, 0.018f, rib.Turn(p - rib.Center(t)));
                }

                Vector3 mid = rib.Turn(rib.Center(0.3f));
                Block(d, mid.x, 0.8f, mid.z, 0.34f, 1.4f, 0.34f);
                Gem(d.Copper, Ring(i * 90f, 0.84f, 0.21f), 0.07f);
            }

            d.Glints.Add(new Vector3(0f, 0.93f, 0f));
            Block(d, 0f, -0.05f, 0f, 1.9f, 0.46f, 1.9f);
            return d;
        }

        // III: two copper-bound stone pillars under a copper arch, the sphere hung in a ring between them.
        private static Design Gate()
        {
            Design d = new Design();
            Box(d.Stone, new Vector3(0f, -0.2f, 0f), new Vector3(2.35f, 0.6f, 1.15f));
            Box(d.Stone, new Vector3(0f, 0.16f, 0f), new Vector3(2.05f, 0.14f, 0.9f));
            d.Orb = new Vector3(0f, 1.42f, 0f);
            d.OrbRadius = 0.38f;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 0.82f;
                Vector3 at = new Vector3(x, 0f, 0f);
                Prism(d.Stone, at, 4, 45f, 0.34f, 0.22f, 0.3f, 0.45f, 0.22f, 1.95f);
                Prism(d.Stone, at, 4, 45f, 0.29f, 1.95f, 0.3f, 2.06f);
                Band(d.Copper, at, 4, 45f, 0.27f, 0.36f, 0.45f, 0.55f);
                Band(d.Copper, at, 4, 45f, 0.21f, 0.29f, 1.38f, 1.46f);
                Band(d.Copper, at, 4, 45f, 0.22f, 0.33f, 1.9f, 1.98f);
                Prism(d.Copper, at, 4, 45f, 0.23f, 2.06f, 0.012f, 2.36f);
                for (int face = -1; face <= 1; face += 2)
                {
                    Strut(d.Copper, new Vector3(x, 0.62f, face * 0.2f), new Vector3(x, 1.32f, face * 0.172f), 0.03f, 0.016f, new Vector3(0f, 0f, face));
                    Gem(d.Copper, new Vector3(x, 1.68f, face * 0.17f), 0.06f);
                }

                Strut(d.Copper, new Vector3(side * 0.66f, 1.42f, 0f), new Vector3(side * 0.55f, 1.42f, 0f), 0.045f, 0.045f, Vector3.up);
                Block(d, x, 1.1f, 0f, 0.44f, 2.1f, 0.44f);
                Vector3 from = new Vector3(x, 2.02f, 0f);
                for (int i = 1; i <= 10; i++)
                {
                    float t = i / 10f;
                    float u = 1f - t;
                    Vector3 to = (u * u * new Vector3(x, 2.02f, 0f)) + (2f * u * t * new Vector3(side * 0.64f, 2.6f, 0f)) + (t * t * new Vector3(0f, 2.66f, 0f));
                    Strut(d.Copper, from, to, 0.05f, 0.05f, Vector3.forward);
                    from = to;
                }
            }

            Prism(d.Copper, 6, 0f, 0.012f, 2.52f, 0.1f, 2.65f, 0.012f, 2.78f);
            Loop(d.Copper, d.Orb, 0.55f, 0.042f, 90f, 0f);
            Strut(d.Copper, new Vector3(0f, 0.23f, 0f), new Vector3(0f, 0.87f, 0f), 0.035f, 0.035f, Vector3.forward);
            d.Glints.Add(new Vector3(0f, 2.02f, 0f));
            Block(d, 0f, -0.04f, 0f, 2.1f, 0.54f, 1.0f);
            return d;
        }

        // IV: a wide stone font ribbed with copper, the sphere floating above it inside a tilted halo.
        private static Design Font()
        {
            Design d = new Design();
            Prism(d.Stone, 10, 0f, 0.92f, -0.5f, 0.92f, 0.1f, 0.84f, 0.17f);
            float[] rings = { 0.58f, 0.17f, 0.34f, 0.5f, 0.31f, 0.86f, 0.74f, 1.3f, 0.82f, 1.48f };
            Prism(d.Stone, 10, 0f, rings);
            Band(d.Stone, 10, 0f, 0.62f, 0.84f, 1.48f, 1.6f);
            Band(d.Copper, 10, 0f, 0.81f, 0.89f, 1.45f, 1.55f);
            Band(d.Copper, 10, 0f, 0.6f, 0.66f, 1.59f, 1.63f);
            Band(d.Copper, 10, 0f, 0.3f, 0.4f, 0.64f, 0.73f);
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72f;
                for (int k = 0; k + 3 < rings.Length; k += 2)
                {
                    Strut(d.Copper, Ring(a, rings[k] + 0.012f, rings[k + 1]), Ring(a, rings[k + 2] + 0.012f, rings[k + 3]), 0.045f, 0.025f, Ring(a, 1f, 0f));
                }

                Strut(d.Copper, Ring(a, 0.86f, 1.52f), Ring(a, 0.98f, 1.9f), 0.04f, 0.04f, Ring(a, 1f, 0f));
                Shaft(d.Copper, Ring(a, 0.98f, 1.9f), Ring(a, 0.82f, 2.14f), 4, 0.055f, 0.006f);
            }

            d.Orb = new Vector3(0f, 2.08f, 0f);
            d.OrbRadius = 0.4f;
            Loop(d.Copper, d.Orb, 0.63f, 0.035f, 18f, 0f);
            Loop(d.Copper, d.Orb, 0.55f, 0.022f, -40f, 60f);
            d.Glints.Add(new Vector3(0f, 1.6f, 0f));
            Block(d, 0f, -0.05f, 0f, 1.65f, 0.44f, 1.65f);
            Block(d, 0f, 0.6f, 0f, 0.66f, 0.9f, 0.66f);
            Block(d, 0f, 1.35f, 0f, 1.45f, 0.55f, 1.45f);
            return d;
        }

        // ---- Shapes ----

        private static Vector3 Ring(float degrees, float radius, float y)
        {
            double a = degrees * Math.PI / 180.0;
            return new Vector3((float)Math.Cos(a) * radius, y, (float)Math.Sin(a) * radius);
        }

        private static float RadiusAt(float[] rings, float y)
        {
            for (int k = 0; k + 3 < rings.Length; k += 2)
            {
                if (y <= rings[k + 3])
                {
                    return Mathf.Lerp(rings[k], rings[k + 2], (y - rings[k + 1]) / (rings[k + 3] - rings[k + 1]));
                }
            }

            return rings[rings.Length - 2];
        }

        private static void Block(Design d, float x, float y, float z, float sx, float sy, float sz)
        {
            d.Hits.Add(new Hit { Center = new Vector3(x, y, z), Size = new Vector3(sx, sy, sz) });
        }

        // One flat face, turned so that it points the same way as outward.
        private static void Face(SpireGeometry.Solid s, Vector3 outward, params Vector3[] points)
        {
            Vector3 normal = Vector3.zero;
            for (int i = 1; i + 1 < points.Length; i++)
            {
                normal += Vector3.Cross(points[i] - points[0], points[i + 1] - points[0]);
            }

            if (normal.sqrMagnitude < 1e-12f)
            {
                return;
            }

            bool flip = Vector3.Dot(normal, outward) < 0f;
            float ax = Mathf.Abs(normal.x);
            float ay = Mathf.Abs(normal.y);
            float az = Mathf.Abs(normal.z);
            int[] ids = new int[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 p = points[i];
                float u = ax >= ay && ax >= az ? p.z : p.x;
                float v = ay > ax && ay >= az ? p.z : p.y;
                ids[i] = s.Point(p, u / SpireGeometry.StoneTile, v / SpireGeometry.StoneTile);
            }

            for (int i = 1; i + 1 < ids.Length; i++)
            {
                if (flip)
                {
                    s.Tri(ids[0], ids[i + 1], ids[i]);
                }
                else
                {
                    s.Tri(ids[0], ids[i], ids[i + 1]);
                }
            }
        }

        // A faceted solid of revolution about a vertical axis: rings are (radius, height) pairs from the bottom up.
        private static void Prism(SpireGeometry.Solid s, int sides, float phase, params float[] rings)
        {
            Prism(s, Vector3.zero, sides, phase, rings);
        }

        private static void Prism(SpireGeometry.Solid s, Vector3 at, int sides, float phase, params float[] rings)
        {
            float step = 360f / sides;
            for (int i = 0; i < sides; i++)
            {
                float a = phase + (i * step);
                float b = a + step;
                for (int k = 0; k + 3 < rings.Length; k += 2)
                {
                    Vector3 outward = Ring(a + (step * 0.5f), 1f, 0f);
                    float slope = (rings[k] - rings[k + 2]) / Mathf.Max(0.001f, rings[k + 3] - rings[k + 1]);
                    outward.y = slope;
                    Face(s, outward, at + Ring(a, rings[k], rings[k + 1]), at + Ring(b, rings[k], rings[k + 1]), at + Ring(b, rings[k + 2], rings[k + 3]), at + Ring(a, rings[k + 2], rings[k + 3]));
                }

                int top = rings.Length - 2;
                Face(s, Vector3.down, at + new Vector3(0f, rings[1], 0f), at + Ring(a, rings[0], rings[1]), at + Ring(b, rings[0], rings[1]));
                Face(s, Vector3.up, at + new Vector3(0f, rings[top + 1], 0f), at + Ring(a, rings[top], rings[top + 1]), at + Ring(b, rings[top], rings[top + 1]));
            }
        }

        // A flat-sided hoop around a vertical axis.
        private static void Band(SpireGeometry.Solid s, int sides, float phase, float inner, float outer, float y0, float y1)
        {
            Band(s, Vector3.zero, sides, phase, inner, outer, y0, y1);
        }

        private static void Band(SpireGeometry.Solid s, Vector3 at, int sides, float phase, float inner, float outer, float y0, float y1)
        {
            float step = 360f / sides;
            for (int i = 0; i < sides; i++)
            {
                float a = phase + (i * step);
                float b = a + step;
                Vector3 outward = Ring(a + (step * 0.5f), 1f, 0f);
                Face(s, outward, at + Ring(a, outer, y0), at + Ring(b, outer, y0), at + Ring(b, outer, y1), at + Ring(a, outer, y1));
                Face(s, -outward, at + Ring(a, inner, y0), at + Ring(b, inner, y0), at + Ring(b, inner, y1), at + Ring(a, inner, y1));
                Face(s, Vector3.up, at + Ring(a, inner, y1), at + Ring(b, inner, y1), at + Ring(b, outer, y1), at + Ring(a, outer, y1));
                Face(s, Vector3.down, at + Ring(a, inner, y0), at + Ring(b, inner, y0), at + Ring(b, outer, y0), at + Ring(a, outer, y0));
            }
        }

        // A tapered bar with any number of sides from one point to another.
        private static void Shaft(SpireGeometry.Solid s, Vector3 from, Vector3 to, int sides, float r0, float r1)
        {
            Vector3 along = (to - from).normalized;
            Vector3 right = Vector3.Cross(along, Mathf.Abs(along.y) > 0.99f ? Vector3.forward : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(right, along).normalized;
            Vector3[] low = new Vector3[sides];
            Vector3[] high = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                double a = (i + 0.5) * Math.PI * 2.0 / sides;
                Vector3 out_ = (right * (float)Math.Cos(a)) + (up * (float)Math.Sin(a));
                low[i] = from + (out_ * r0);
                high[i] = to + (out_ * r1);
            }

            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                Face(s, ((low[i] + low[j]) * 0.5f) - from, low[i], low[j], high[j], high[i]);
            }

            Face(s, -along, low);
            Face(s, along, high);
        }

        // A rectangular bar. Its depth faces the way face points.
        private static void Strut(SpireGeometry.Solid s, Vector3 from, Vector3 to, float halfWide, float halfDeep, Vector3 face)
        {
            Vector3 along = (to - from).normalized;
            Vector3 right = Vector3.Cross(along, face).normalized;
            Vector3 deep = Vector3.Cross(right, along).normalized;
            Vector3 a = from - (along * halfDeep);
            Vector3 b = to + (along * halfDeep);
            Vector3[] low = { a + (right * halfWide) + (deep * halfDeep), a - (right * halfWide) + (deep * halfDeep), a - (right * halfWide) - (deep * halfDeep), a + (right * halfWide) - (deep * halfDeep) };
            Vector3[] high = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                high[i] = low[i] + (b - a);
            }

            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Face(s, ((low[i] + low[j]) * 0.5f) - a, low[i], low[j], high[j], high[i]);
            }

            Face(s, -along, low);
            Face(s, along, high);
        }

        private static void Box(SpireGeometry.Solid s, Vector3 center, Vector3 size)
        {
            Strut(s, center - new Vector3((size.x * 0.5f) - (size.y * 0.5f), 0f, 0f), center + new Vector3((size.x * 0.5f) - (size.y * 0.5f), 0f, 0f), size.z * 0.5f, size.y * 0.5f, Vector3.up);
        }

        // A small eight-faced rivet or jewel.
        private static void Gem(SpireGeometry.Solid s, Vector3 center, float r)
        {
            for (int x = -1; x <= 1; x += 2)
            {
                for (int y = -1; y <= 1; y += 2)
                {
                    for (int z = -1; z <= 1; z += 2)
                    {
                        Face(s, new Vector3(x, y, z), center + new Vector3(x * r, 0f, 0f), center + new Vector3(0f, y * r, 0f), center + new Vector3(0f, 0f, z * r));
                    }
                }
            }
        }

        // A convex outline in x and y, given counter clockwise, pushed from z0 to z1.
        private static void Extrude(SpireGeometry.Solid s, List<Vector2> outline, float z0, float z1)
        {
            Vector3[] front = new Vector3[outline.Count];
            Vector3[] back = new Vector3[outline.Count];
            Vector2 middle = Vector2.zero;
            for (int i = 0; i < outline.Count; i++)
            {
                front[i] = new Vector3(outline[i].x, outline[i].y, z1);
                back[i] = new Vector3(outline[i].x, outline[i].y, z0);
                middle += outline[i] / outline.Count;
            }

            Face(s, Vector3.forward, front);
            Face(s, Vector3.back, back);
            for (int i = 0; i < outline.Count; i++)
            {
                int j = (i + 1) % outline.Count;
                Vector2 edge = ((outline[i] + outline[j]) * 0.5f) - middle;
                Face(s, new Vector3(edge.x, edge.y, 0f), back[i], back[j], front[j], front[i]);
            }
        }

        // A copper rune on an upright face, leaning with the face from (r0, y0) to (r1, y1).
        private static void Rune(SpireGeometry.Solid s, float degrees, float r0, float y0, float r1, float y1, int kind)
        {
            Vector3 outward = Ring(degrees, 1f, 0f);
            Vector3 right = Ring(degrees + 90f, 1f, 0f);
            Vector3 low = Ring(degrees, r0 + 0.006f, y0);
            Vector3 high = Ring(degrees, r1 + 0.006f, y1);
            Vector3 mid = (low + high) * 0.5f;
            const float w = 0.055f;
            Strut(s, low, high, 0.012f, 0.01f, outward);
            switch (kind % 4)
            {
                case 0:
                    Strut(s, mid, high + (right * w), 0.01f, 0.01f, outward);
                    Strut(s, mid, high - (right * w), 0.01f, 0.01f, outward);
                    break;
                case 1:
                    Strut(s, high, mid + (right * w), 0.01f, 0.01f, outward);
                    Strut(s, mid + (right * w), mid, 0.01f, 0.01f, outward);
                    break;
                case 2:
                    Strut(s, mid - (right * w), mid + (right * w), 0.01f, 0.01f, outward);
                    Strut(s, mid + (right * w), low, 0.01f, 0.01f, outward);
                    break;
                default:
                    Strut(s, high, mid - (right * w), 0.01f, 0.01f, outward);
                    Strut(s, mid - (right * w), low, 0.01f, 0.01f, outward);
                    break;
            }
        }

        // A round copper ring about a point, tipped about x and then turned about the vertical.
        private static void Loop(SpireGeometry.Solid s, Vector3 center, float radius, float tube, float tip, float turn)
        {
            SpireGeometry.Solid ring = SpireGeometry.Torus(Vector3.zero, radius, tube, 56, 8);
            double a = tip * Math.PI / 180.0;
            float c = (float)Math.Cos(a);
            float n = (float)Math.Sin(a);
            for (int i = 0; i < ring.Verts.Count; i++)
            {
                Vector3 p = ring.Verts[i];
                p = new Vector3(p.x, (p.y * c) - (p.z * n), (p.y * n) + (p.z * c));
                ring.Verts[i] = SpireGeometry.Spin(p, turn) + center;
            }

            s.Add(ring);
        }
    }
}
