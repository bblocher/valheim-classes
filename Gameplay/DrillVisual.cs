using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // Draining Essence: a core of flowing green liquid running from the foe into the caster, wrapped in a
    // three-flute drill bit with droplets winding around it. Everything is alpha-blended Sprites/Default.
    internal sealed class DrillVisual : MonoBehaviour
    {
        private const int Sides = 10;
        private const int Flutes = 3;
        private const int Motes = 42;
        private const float TurnsPerMeter = 1.5f;
        private const float LiquidRadius = 0.082f;
        private const float SpinSpeed = 1.6f;

        private readonly LineRenderer[] edges = new LineRenderer[Flutes];
        private readonly List<Transform> motes = new List<Transform>();
        private readonly List<Material> materials = new List<Material>();
        private NecroRibbonMesh liquid;
        private NecroRibbonMesh core;
        private NecroRibbonMesh drill;
        private Texture2D flow;
        private Light glow;
        private Character from;
        private Player to;

        internal static GameObject Create()
        {
            GameObject go = new GameObject("vc-draining-essence");
            go.AddComponent<DrillVisual>();
            return go;
        }

        internal void Bind(Character source, Player caster)
        {
            from = source;
            to = caster;
        }

        private void Awake()
        {
            flow = NecroVfx.FlowTexture();
            Material core0 = Keep(NecroVfx.Skin(flow, 3000));
            Material liquid0 = Keep(NecroVfx.Skin(flow, 3001));
            Material solid = Keep(NecroVfx.Skin(null, 3002));
            core = new NecroRibbonMesh(transform, "vc-drain-core", core0);
            liquid = new NecroRibbonMesh(transform, "vc-drain-liquid", liquid0);
            drill = new NecroRibbonMesh(transform, "vc-drain-drill", solid);
            for (int s = 0; s < Flutes; s++)
            {
                LineRenderer edge = NecroVfx.Line(transform, solid);
                edge.widthMultiplier = 0.016f;
                edge.startColor = new Color(0.45f, 0.95f, 0.3f, 0.9f);
                edge.endColor = new Color(0.62f, 1f, 0.4f, 0.9f);
                edges[s] = edge;
            }

            Material dark = Keep(NecroVfx.Dot(new Color(0.08f, 0.5f, 0.1f, 0.9f), 3003));
            Material bright = Keep(NecroVfx.Dot(new Color(0.55f, 1f, 0.25f, 0.95f), 3004));
            for (int i = 0; i < Motes; i++)
            {
                motes.Add(SoftSprite.Shared(transform, i % 3 == 0 ? bright : dark, 0.05f));
            }

            GameObject light = new GameObject("vc-drain-light");
            light.transform.SetParent(transform, false);
            glow = light.AddComponent<Light>();
            glow.color = new Color(0.3f, 1f, 0.25f);
            glow.range = 4f;
            glow.intensity = 1.2f;
        }

        private Material Keep(Material material)
        {
            materials.Add(material);
            return material;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < materials.Count; i++)
            {
                Destroy(materials[i]);
            }

            if (flow != null)
            {
                Destroy(flow);
            }

            core.Release();
            liquid.Release();
            drill.Release();
        }

        private void LateUpdate()
        {
            if (from == null || to == null)
            {
                return;
            }

            Vector3 start = from.GetCenterPoint();
            Vector3 end = to.transform.position + (Vector3.up * 1.2f) + (to.transform.forward * 0.22f);
            Vector3 axis = end - start;
            float length = axis.magnitude;
            if (length < 0.05f)
            {
                return;
            }

            axis /= length;
            Vector3 side = Vector3.Cross(axis, Vector3.up);
            if (side.sqrMagnitude < 0.001f)
            {
                side = Vector3.Cross(axis, Vector3.right);
            }

            side.Normalize();
            Vector3 up = Vector3.Cross(side, axis).normalized;
            float time = Time.time;
            int rings = Mathf.Clamp(Mathf.CeilToInt(length * 12f), 48, 240);
            Liquid(core, start, end, side, up, length, rings, time, 0.028f, new Color(0.72f, 1f, 0.36f, 0.95f), 1.7f);
            Liquid(liquid, start, end, side, up, length, rings, time, LiquidRadius, new Color(0.1f, 0.72f, 0.14f, 0.62f), 1f);
            Drill(start, end, side, up, length, time);
            Droplets(start, end, side, up, length, time);
            glow.transform.position = Vector3.Lerp(start, end, Mathf.Repeat(time * 2.5f / length, 1f));
        }

        // The liquid's own centerline: it snakes a little, and the bends travel into the caster.
        private static Vector3 Center(Vector3 start, Vector3 end, Vector3 side, Vector3 up, float length, float t, float time)
        {
            float along = t * length;
            float wide = Mathf.Sin(Mathf.PI * t) * 0.035f;
            return Vector3.Lerp(start, end, t)
                + (side * (Mathf.Sin((along * 2.1f) - (time * 6f)) * wide))
                + (up * (Mathf.Cos((along * 1.7f) - (time * 5f)) * wide));
        }

        private static float Taper(float t, float length)
        {
            return Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(Mathf.Min(t * length / 0.5f, (1f - t) * length / 0.35f)));
        }

        private void Liquid(NecroRibbonMesh mesh, Vector3 start, Vector3 end, Vector3 side, Vector3 up, float length, int rings, float time, float radius, Color color, float speed)
        {
            mesh.Begin(start);
            for (int i = 0; i <= rings; i++)
            {
                float t = i / (float)rings;
                float along = t * length;
                Vector3 center = Center(start, end, side, up, length, t, time);
                float swell = Mathf.Sin((along * 8f) - (time * 12f * speed));
                float pulse = 1f + (0.25f * swell) + (0.12f * Mathf.Sin((along * 21f) - (time * 19f)));
                float wide = radius * pulse * Taper(t, length);
                Color shade = Color.Lerp(color, new Color(0.65f, 1f, 0.3f, color.a), Mathf.Pow(Mathf.Clamp01(swell), 3f) * 0.65f);
                float u = (along * 0.8f) - (time * 2.6f * speed);
                for (int j = 0; j <= Sides; j++)
                {
                    float a = j / (float)Sides * Mathf.PI * 2f;
                    mesh.Add(center + (((side * Mathf.Cos(a)) + (up * Mathf.Sin(a))) * wide), shade, new Vector2(u, j / (float)Sides));
                }

                if (i > 0)
                {
                    mesh.Join(Sides + 1);
                }
            }

            mesh.End();
        }

        // Three twisted cutting flutes, narrow at the foe and widening toward the caster.
        private void Drill(Vector3 start, Vector3 end, Vector3 side, Vector3 up, float length, float time)
        {
            float turns = Mathf.Clamp(length * TurnsPerMeter, 4f, 24f);
            int samples = Mathf.Clamp(Mathf.CeilToInt(turns * 22f), 96, 480);
            Vector3 axis = (end - start) / length;
            drill.Begin(start);
            for (int s = 0; s < Flutes; s++)
            {
                LineRenderer edge = edges[s];
                edge.positionCount = samples + 1;
                for (int p = 0; p <= samples; p++)
                {
                    float t = p / (float)samples;
                    float envelope = Mathf.Clamp01(Mathf.Min(t * length / 0.7f, (1f - t) * length / 0.45f));
                    // The inner edge stays just inside the liquid's thinnest ripple, so the blade never leaves it.
                    float inner = LiquidRadius * 0.6f * Taper(t, length);
                    float outer = inner + ((Mathf.Lerp(0.13f, 0.19f, t) - inner) * Mathf.Lerp(0.25f, 1f, envelope));
                    float angle = (t * turns * Mathf.PI * 2f) - (time * SpinSpeed) + (s * Mathf.PI * 2f / Flutes);
                    Vector3 center = Center(start, end, side, up, length, t, time);
                    Vector3 rim = center + (((side * Mathf.Cos(angle)) + (up * Mathf.Sin(angle))) * outer);
                    float back = Mathf.Max(0f, t - (0.07f / length));
                    Vector3 rootAt = Center(start, end, side, up, length, back, time) + (((side * Mathf.Cos(angle - 0.75f)) + (up * Mathf.Sin(angle - 0.75f))) * inner);
                    float shine = 0.5f + (0.5f * Mathf.Sin(angle * 2f));
                    Vector3 ridge = Vector3.Lerp(rootAt, rim, 0.55f) + (axis * 0.015f);
                    drill.Add(rootAt, new Color(0.03f, 0.26f, 0.07f, 0.85f), Vector2.zero);
                    drill.Add(ridge, Color.Lerp(new Color(0.02f, 0.22f, 0.06f, 0.7f), new Color(0.1f, 0.5f, 0.14f, 0.8f), shine), Vector2.zero);
                    drill.Add(rim, Color.Lerp(new Color(0.08f, 0.42f, 0.1f, 0.85f), new Color(0.3f, 0.85f, 0.24f, 0.95f), shine), Vector2.zero);
                    edge.SetPosition(p, rim);
                    if (p > 0)
                    {
                        drill.Join(3);
                    }
                }
            }

            drill.End();
        }

        private void Droplets(Vector3 start, Vector3 end, Vector3 side, Vector3 up, float length, float time)
        {
            for (int i = 0; i < motes.Count; i++)
            {
                float t = Mathf.Repeat((time * (2.8f / Mathf.Max(2f, length))) + (i / (float)motes.Count) + (0.013f * (i % 5)), 1f);
                float angle = (t * length * 7f) - (time * SpinSpeed) + (i * 2.4f);
                float orbit = Mathf.Lerp(0.14f, 0.26f, Mathf.Repeat(i * 0.37f, 1f)) * Mathf.Clamp01((1f - t) * 4f);
                Transform mote = motes[i];
                mote.position = Center(start, end, side, up, length, t, time) + (((side * Mathf.Cos(angle)) + (up * Mathf.Sin(angle))) * orbit);
                mote.localScale = Vector3.one * ((0.035f + (0.045f * Mathf.Repeat(i * 0.61f, 1f))) * Mathf.Clamp01((Mathf.Min(t, 1f - t) * 10f) + 0.2f));
                SoftSprite.Face(mote);
            }
        }
    }
}
