using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Draws one wizard concentration chain. Earth is a heavy rock chain, frost a crystal helix,
    /// lightning a jittering arc, and fire flickering flame with rising embers.
    /// </summary>
    public sealed class BeamVisual
    {
        private const int Points = 18;

        private static Material material;

        private readonly string element;
        private readonly GameObject root;
        private readonly Light glow;
        private readonly List<LineRenderer> strands = new List<LineRenderer>();
        private readonly List<LineRenderer> pieces = new List<LineRenderer>();
        private readonly Vector3[] jag = new Vector3[Points];
        private float nextJag;

        /// <summary>
        /// Builds the lines for one element.
        /// </summary>
        /// <param name="element">blunt for earth, or frost, lightning, or fire.</param>
        public BeamVisual(string element)
        {
            this.element = element;
            root = new GameObject("vc-beam-" + element);
            GameObject lamp = new GameObject("vc-beam-glow");
            lamp.transform.SetParent(root.transform, false);
            glow = lamp.AddComponent<Light>();
            glow.range = 4f;
            glow.intensity = 1.6f;

            if (element == "frost")
            {
                glow.color = new Color(0.55f, 0.85f, 1f);
                Strand(0.07f, new Color(0.9f, 0.98f, 1f, 0.9f), new Color(0.6f, 0.9f, 1f, 0.9f));
                Strand(0.028f, new Color(0.45f, 0.85f, 1f, 0.8f), new Color(0.8f, 0.95f, 1f, 0.8f));
                Strand(0.028f, new Color(0.45f, 0.85f, 1f, 0.8f), new Color(0.8f, 0.95f, 1f, 0.8f));
                for (int i = 0; i < 7; i++)
                {
                    Piece(4, 0.1f, 0.022f, new Color(0.85f, 0.97f, 1f, 0.95f), 0f);
                }
            }
            else if (element == "lightning")
            {
                glow.color = new Color(0.6f, 0.5f, 1f);
                Strand(0.15f, new Color(0.5f, 0.3f, 1f, 0.45f), new Color(0.6f, 0.5f, 1f, 0.45f));
                Strand(0.045f, new Color(0.85f, 0.95f, 1f, 1f), new Color(0.75f, 0.85f, 1f, 1f));
                Strand(0.025f, new Color(0.7f, 0.65f, 1f, 0.9f), new Color(0.9f, 0.95f, 1f, 0.3f));
                Strand(0.025f, new Color(0.7f, 0.65f, 1f, 0.9f), new Color(0.9f, 0.95f, 1f, 0.3f));
            }
            else if (element == "fire")
            {
                glow.color = new Color(1f, 0.5f, 0.1f);
                Strand(0.17f, new Color(1f, 0.5f, 0.05f, 0.75f), new Color(0.9f, 0.15f, 0.02f, 0.55f));
                Strand(0.09f, new Color(1f, 0.9f, 0.25f, 0.9f), new Color(1f, 0.45f, 0.05f, 0.8f));
                Strand(0.06f, new Color(0.95f, 0.2f, 0.02f, 0.8f), new Color(1f, 0.65f, 0.1f, 0.6f));
                for (int i = 0; i < 12; i++)
                {
                    Piece(4, 0.035f, 0.03f, new Color(1f, i % 2 == 0 ? 0.75f : 0.4f, 0.1f, 0.95f), 0f);
                }
            }
            else
            {
                glow.color = new Color(0.85f, 0.6f, 0.25f);
                glow.intensity = 0.8f;
                Strand(0.13f, new Color(0.42f, 0.28f, 0.13f, 0.95f), new Color(0.72f, 0.5f, 0.18f, 0.95f));
                for (int i = 0; i < 10; i++)
                {
                    Color stone = i % 2 == 0 ? new Color(0.5f, 0.43f, 0.33f, 1f) : new Color(0.66f, 0.45f, 0.17f, 1f);
                    Piece(6, 0.14f, 0.07f, stone, 0.45f);
                }
            }
        }

        /// <summary>
        /// Stretches the chain between two points and animates it for this frame.
        /// </summary>
        /// <param name="from">The caster's end.</param>
        /// <param name="to">The foe's end.</param>
        public void Draw(Vector3 from, Vector3 to)
        {
            if (root == null)
            {
                return;
            }

            Vector3 delta = to - from;
            Vector3 dir = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(side, dir).normalized;
            float time = Time.time;

            glow.transform.position = to;
            if (time >= nextJag)
            {
                nextJag = time + (element == "lightning" ? 0.05f : 0.22f);
                for (int i = 0; i < Points; i++)
                {
                    jag[i] = (side * Random.Range(-1f, 1f)) + (up * Random.Range(-1f, 1f));
                }

                if (element == "lightning")
                {
                    glow.intensity = Random.Range(1f, 3f);
                }
            }

            if (element == "frost")
            {
                DrawFrost(from, to, side, up, time);
            }
            else if (element == "lightning")
            {
                DrawLightning(from, to, side, up);
            }
            else if (element == "fire")
            {
                DrawFire(from, to, side, up, time);
            }
            else
            {
                DrawEarth(from, to, side, up, time);
            }
        }

        /// <summary>
        /// Removes the chain from the world.
        /// </summary>
        public void Destroy()
        {
            if (root != null)
            {
                Object.Destroy(root);
            }
        }

        private void DrawFrost(Vector3 from, Vector3 to, Vector3 side, Vector3 up, float time)
        {
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                Vector3 at = Vector3.Lerp(from, to, t);
                float turn = (t * 14f) - (time * 2.5f);
                Vector3 coil = ((side * Mathf.Cos(turn)) + (up * Mathf.Sin(turn))) * 0.14f * Mathf.Sin(t * Mathf.PI);
                strands[0].SetPosition(i, at);
                strands[1].SetPosition(i, at + coil);
                strands[2].SetPosition(i, at - coil);
            }

            strands[0].widthMultiplier = 0.055f + (0.025f * Mathf.Sin(time * 5f));
            Scatter(from, to, side, up, time * 0.12f, 0f, 45f);
        }

        private void DrawLightning(Vector3 from, Vector3 to, Vector3 side, Vector3 up)
        {
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                Vector3 at = Vector3.Lerp(from, to, t) + (jag[i] * 0.3f * Mathf.Sin(t * Mathf.PI));
                strands[0].SetPosition(i, at);
                strands[1].SetPosition(i, at);
            }

            // Two short forks split off the arc.
            for (int fork = 0; fork < 2; fork++)
            {
                int start = 4 + (fork * 7);
                Vector3 at = strands[1].GetPosition(start);
                Vector3 end = at + (jag[start + 2] * 0.6f) + ((to - from).normalized * 0.5f);
                LineRenderer line = strands[2 + fork];
                for (int i = 0; i < Points; i++)
                {
                    float t = i / (Points - 1f);
                    line.SetPosition(i, Vector3.Lerp(at, end, t) + (jag[(i + start) % Points] * 0.09f));
                }
            }
        }

        private void DrawFire(Vector3 from, Vector3 to, Vector3 side, Vector3 up, float time)
        {
            for (int s = 0; s < strands.Count; s++)
            {
                for (int i = 0; i < Points; i++)
                {
                    float t = i / (Points - 1f);
                    float sway = (Mathf.PerlinNoise((t * 5f) - (time * 3f), s * 3.1f) - 0.5f) * 0.55f;
                    float lick = Mathf.PerlinNoise((t * 7f) - (time * 4f), 10f + s) * 0.28f;
                    float ends = Mathf.Sin(t * Mathf.PI);
                    strands[s].SetPosition(i, Vector3.Lerp(from, to, t) + (((side * sway) + (Vector3.up * lick)) * ends));
                }

                strands[s].widthMultiplier = (s == 0 ? 0.17f : s == 1 ? 0.09f : 0.06f) * (0.7f + (0.6f * Mathf.PerlinNoise(time * 9f, s)));
            }

            glow.intensity = 1.4f + (1.4f * Mathf.PerlinNoise(time * 8f, 0.5f));
            Scatter(from, to, side, up, time * 0.6f, 0.5f, 200f);
        }

        private void DrawEarth(Vector3 from, Vector3 to, Vector3 side, Vector3 up, float time)
        {
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                strands[0].SetPosition(i, Vector3.Lerp(from, to, t) + (jag[i] * 0.11f * Mathf.Sin(t * Mathf.PI)));
            }

            strands[0].widthMultiplier = 0.12f + (0.03f * Mathf.Sin(time * 3f));
            Scatter(from, to, side, up, time * 0.08f, 0f, 30f);
        }

        // Moves the links, crystals, rocks, or embers along the chain toward the foe.
        private void Scatter(Vector3 from, Vector3 to, Vector3 side, Vector3 up, float travel, float rise, float spin)
        {
            Vector3 delta = to - from;
            Quaternion face = delta.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(delta.normalized, up) : Quaternion.identity;
            for (int i = 0; i < pieces.Count; i++)
            {
                float t = Mathf.Repeat((i / (float)pieces.Count) + travel, 1f);
                Vector3 at = Vector3.Lerp(from, to, t);
                if (rise > 0f)
                {
                    float life = Mathf.Repeat((Time.time * 1.7f) + (i * 0.37f), 1f);
                    at += (Vector3.up * life * rise) + (side * Mathf.Sin((i * 2.3f) + (Time.time * 3f)) * 0.18f);
                }

                Transform piece = pieces[i].transform;
                piece.position = at;
                Quaternion turn = face * Quaternion.Euler(0f, (i & 1) == 0 ? 90f : 0f, (Time.time * spin) + (i * 37f));
                piece.rotation = turn;
            }
        }

        private LineRenderer Line(string name, float width, Color start, Color end)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            if (material == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    material = new Material(shader);
                }
            }

            if (material != null)
            {
                line.sharedMaterial = material;
            }

            line.widthMultiplier = width;
            line.startColor = start;
            line.endColor = end;
            return line;
        }

        private void Strand(float width, Color start, Color end)
        {
            LineRenderer line = Line("vc-beam-strand", width, start, end);
            line.useWorldSpace = true;
            line.positionCount = Points;
            strands.Add(line);
        }

        private void Piece(int corners, float radius, float width, Color color, float ragged)
        {
            LineRenderer line = Line("vc-beam-piece", width, color, color);
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = corners;
            for (int i = 0; i < corners; i++)
            {
                float angle = i * (360f / corners) * Mathf.Deg2Rad;
                float reach = radius * (1f + Random.Range(-ragged, ragged));
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * reach, Mathf.Sin(angle) * reach, 0f));
            }

            pieces.Add(line);
        }
    }
}
