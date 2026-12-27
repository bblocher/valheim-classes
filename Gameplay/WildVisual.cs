using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The pictures of the high level Druid spells. Each client draws its own copy.
    /// </summary>
    internal sealed class WildVisual : MonoBehaviour
    {
        private sealed class Ring
        {
            public LineRenderer Line;
            public float Radius;
            public float Spin;
            public float Jag;
            public Color Color;
            public float Width;
            public float Born;
            public float Life;
            public float Grow;
        }

        private sealed class Flake
        {
            public Transform Body;
            public Mesh Mesh;
            public float Angle;
            public float Radius;
            public float Height;
            public float Speed;
            public Vector3 Velocity;
            public float Born;
        }

        private sealed class Beast
        {
            public Transform Body;
            public Material Skin;
            public float Lane;
            public float Delay;
            public float DustCarry;
            public Animator[] Animators;
            public int Wave;
        }

        private sealed class Slab
        {
            public Transform Body;
            public Vector3 Home;
            public Quaternion Rest;
            public float Phase;
            public float Speed;
            public float Lift;
            public float Tilt;
        }

        private static Material flakeMaterial;

        private string op;
        private Vector3 center;
        private Vector3 forward;
        private float radius;
        private float seconds;
        private float age;
        private float carry;
        private float trailCarry;
        private int beat;
        private bool struck;
        private ParticleSystem motes;
        private ParticleSystem dust;
        private Light glow;
        private AudioSource voice;
        private readonly List<Ring> rings = new List<Ring>();
        private readonly List<Flake> flakes = new List<Flake>();
        private readonly List<LineRenderer> strands = new List<LineRenderer>();
        private readonly List<Beast> herd = new List<Beast>();
        private readonly List<Flake> rocks = new List<Flake>();
        private readonly List<Slab> slabs = new List<Slab>();
        private int waves = 1;
        private int wavesHeard = 1;
        private float nextPound;
        private float nextCrack;

        /// <summary>
        /// Draws and voices one cast.
        /// </summary>
        /// <param name="op">The spell.</param>
        /// <param name="center">The aimed ground point, or where the herd starts.</param>
        /// <param name="forward">The flat direction the caster faces.</param>
        /// <param name="radius">The radius, or the lane length of Wild Stampede.</param>
        /// <param name="seconds">How long it lasts.</param>
        /// <param name="waves">How many waves Wild Stampede sends. Other spells ignore it.</param>
        /// <returns>The picture, so a held spell can remove it when concentration ends.</returns>
        internal static WildVisual Spawn(string op, Vector3 center, Vector3 forward, float radius, float seconds, int waves = 1)
        {
            GameObject go = new GameObject("vc-wild-" + op);
            go.transform.position = center;
            WildVisual visual = go.AddComponent<WildVisual>();
            visual.op = op;
            visual.center = center;
            visual.forward = forward;
            visual.radius = radius;
            visual.seconds = seconds;
            visual.waves = Mathf.Clamp(waves, 1, 3);
            visual.Build();
            return visual;
        }

        /// <summary>
        /// Moves this picture, and the sound on it, to a new center. A held Cyclone uses this as it follows the crosshair.
        /// </summary>
        /// <param name="point">The new ground center.</param>
        internal void MoveTo(Vector3 point)
        {
            center = point;
            transform.position = point;
        }

        private void Build()
        {
            motes = StormArt.Particles(transform, "motes", 900, -0.02f);
            dust = StormArt.Particles(transform, "dust", 600, 0.02f);
            GameObject lamp = new GameObject("glow");
            lamp.transform.SetParent(transform, false);
            lamp.transform.position = center + (Vector3.up * 2.5f);
            glow = lamp.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.shadows = LightShadows.None;
            glow.intensity = 0f;

            switch (op)
            {
                case WildSpells.Solar:
                    BuildSolar();
                    break;
                case WildSpells.Cyclone:
                    BuildCyclone();
                    break;
                case WildSpells.Tranquility:
                    BuildTranquility();
                    break;
                case WildSpells.Quake:
                    BuildQuake();
                    break;
                case WildSpells.Stampede:
                    BuildStampede();
                    break;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age > seconds + 2f)
            {
                Destroy(gameObject);
                return;
            }

            float fade = Mathf.Clamp01(age / 0.3f) * Mathf.Clamp01((seconds - age) / 0.8f);
            switch (op)
            {
                case WildSpells.Solar:
                    Solar(dt);
                    break;
                case WildSpells.Cyclone:
                    Cyclone(dt, fade);
                    break;
                case WildSpells.Tranquility:
                    Tranquility(dt, fade);
                    break;
                case WildSpells.Quake:
                    Quake(dt, fade);
                    break;
                case WildSpells.Stampede:
                    Stampede(dt);
                    break;
            }

            UpdateRings(fade);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < flakes.Count; i++)
            {
                Destroy(flakes[i].Mesh);
            }

            for (int i = 0; i < herd.Count; i++)
            {
                Destroy(herd[i].Skin);
            }

            for (int i = 0; i < slabs.Count; i++)
            {
                if (slabs[i].Body != null)
                {
                    Destroy(slabs[i].Body.gameObject);
                }
            }
        }

        // ---- Solar Flare: motes gather, a pillar of sun slams down, and a corona with rings bursts out.
        private void BuildSolar()
        {
            glow.color = new Color(1f, 0.85f, 0.4f);
            glow.range = radius * 5f;
            AddRing(radius * 1.8f, new Color(1f, 0.82f, 0.3f, 0.9f), 0.12f, 0f, 0f, WildSpells.SolarStrike, -radius * 2.6f);
            // Outer halo, golden body, and white-hot core.
            Strand(new Color(1f, 0.6f, 0.1f, 0.25f), 3.6f);
            Strand(new Color(1f, 0.85f, 0.3f, 0.65f), 1.7f);
            Strand(new Color(1f, 1f, 0.9f, 0.95f), 0.6f);
            for (int i = 0; i < 16; i++)
            {
                Strand(new Color(1f, 0.9f, 0.45f, 0.9f), 0.25f);
            }

            WildSounds.Play(gameObject, WildSounds.SolarFlare(), 0.9f, false);
        }

        private void Solar(float dt)
        {
            float strike = WildSpells.SolarStrike;
            Vector3 heart = center + (Vector3.up * 1.2f);
            if (age < strike)
            {
                carry += dt * 160f;
                while (carry >= 1f)
                {
                    carry -= 1f;
                    Vector3 from = heart + (Random.onUnitSphere * radius) + (Vector3.up * Random.Range(1f, 7f));
                    float life = Mathf.Max(0.08f, strike - age);
                    StormArt.Emit(motes, from, (heart - from) / life, Random.Range(0.08f, 0.2f), life, new Color(1f, 0.85f, 0.35f, 0.9f));
                }

                for (int i = 0; i < strands.Count; i++)
                {
                    strands[i].enabled = false;
                }

                glow.intensity = (age / strike) * 1.5f;
                return;
            }

            float after = age - strike;
            if (!struck)
            {
                struck = true;
                AddRing(0.5f, new Color(1f, 0.98f, 0.8f, 0.95f), 0.35f, 0f, 0f, 0.6f, radius * 2.4f);
                AddRing(0.3f, new Color(1f, 0.8f, 0.25f, 0.9f), 0.2f, 0f, 0f, 0.9f, radius * 1.6f);
                AddRing(0.2f, new Color(1f, 0.5f, 0.1f, 0.8f), 0.5f, 0f, 0f, 1.3f, radius * 0.9f);
                for (int i = 0; i < 160; i++)
                {
                    Vector3 way = Random.onUnitSphere;
                    way.y = Mathf.Abs(way.y) * 0.6f;
                    StormArt.Emit(motes, heart, way * Random.Range(3f, 11f), Random.Range(0.15f, 0.45f), Random.Range(0.3f, 0.8f), Color.Lerp(new Color(1f, 0.55f, 0.1f, 0.9f), new Color(1f, 1f, 0.75f, 0.95f), Random.value));
                }

                WildSounds.Game(center, 0.75f, 0.9f, "sfx_staff_lightning_fire");
            }

            float beam = Mathf.Clamp01(1f - ((after - 0.35f) / 0.9f));
            float[] widths = { 3.6f, 1.7f, 0.6f };
            for (int i = 0; i < 3; i++)
            {
                LineRenderer line = strands[i];
                line.enabled = beam > 0f;
                float flicker = 1f + (0.12f * Mathf.Sin((age * 41f) + i));
                line.widthMultiplier = widths[i] * beam * flicker * Mathf.Clamp01(radius / 4f);
                line.SetPosition(0, center + (Vector3.up * 32f));
                line.SetPosition(1, center);
            }

            // Corona: rays turning around the point of impact.
            float flare = Mathf.Clamp01(1f - (after / 1.1f));
            for (int i = 3; i < strands.Count; i++)
            {
                LineRenderer ray = strands[i];
                ray.enabled = flare > 0f;
                float angle = ((i - 3) * Mathf.PI * 2f / 16f) + (after * 0.9f);
                Vector3 way = new Vector3(Mathf.Cos(angle), ((i % 2) * 0.35f) + 0.05f, Mathf.Sin(angle));
                float reach = radius * (((i % 2) == 0 ? 1.3f : 0.8f)) * Mathf.Clamp01(after / 0.12f);
                ray.widthMultiplier = 0.4f * flare;
                ray.endWidth = 0f;
                ray.SetPosition(0, heart);
                ray.SetPosition(1, heart + (way * reach));
            }

            glow.intensity = 7f * flare;
            carry += dt * 90f * Mathf.Clamp01((2.2f - after) / 1f);
            while (carry >= 1f)
            {
                carry -= 1f;
                Vector2 spot = Random.insideUnitCircle * radius;
                Vector3 at = center + new Vector3(spot.x, Random.Range(0.05f, 0.6f), spot.y);
                StormArt.Emit(motes, at, Vector3.up * Random.Range(0.4f, 1.6f), Random.Range(0.06f, 0.16f), Random.Range(0.6f, 1.4f), Color.Lerp(new Color(1f, 0.45f, 0.05f, 0.95f), new Color(1f, 0.9f, 0.4f, 0.95f), Random.value));
            }
        }

        // ---- Cyclone: spiralling air ribbons in a widening funnel, leaves and dust caught in it, and a ground swirl.
        private void BuildCyclone()
        {
            glow.color = new Color(0.65f, 0.95f, 0.85f);
            glow.range = radius * 2f;
            for (int i = 0; i < 16; i++)
            {
                Strand(new Color(0.75f, 0.92f, 0.9f, i % 3 == 0 ? 0.6f : 0.3f), i % 3 == 0 ? 0.22f : 0.6f, 36);
            }

            for (int i = 0; i < 4; i++)
            {
                Strand(new Color(0.8f, 0.85f, 0.75f, 0.55f), 0.3f, 24);
            }

            AddRing(radius, new Color(0.7f, 0.9f, 0.82f, 0.55f), 0.18f, 1.6f, 0.06f, seconds, 0f);
            for (int i = 0; i < 70; i++)
            {
                Color leaf = i % 3 == 0 ? new Color(0.45f, 0.3f, 0.12f, 1f) : Color.Lerp(new Color(0.2f, 0.55f, 0.12f, 1f), new Color(0.6f, 0.75f, 0.2f, 1f), Random.value);
                Flake flake = Leaf(leaf, Random.Range(0.14f, 0.3f));
                flake.Angle = Random.value * 6.28f;
                flake.Height = Random.value;
                flake.Radius = Random.Range(0.75f, 1.25f);
                flake.Speed = Random.Range(4f, 7f);
            }

            WildSounds.Play(gameObject, WildSounds.Wind(), 0f, true);
            voice = GetComponent<AudioSource>();
            WildSounds.Game(center, 0.6f, 0.8f, "sfx_spear_throw", "sfx_club_swing");
        }

        private static float Funnel(float height)
        {
            return 0.5f + (2.8f * height * height) + (0.5f * height);
        }

        private void Cyclone(float dt, float fade)
        {
            const float tall = 8f;
            for (int i = 0; i < 16; i++)
            {
                LineRenderer line = strands[i];
                float start = i / 16f;
                float low = Mathf.Repeat((age * 0.22f) + (i * 0.137f), 0.55f);
                for (int p = 0; p < 36; p++)
                {
                    float height = low + ((p / 35f) * 0.45f);
                    float angle = (start * 6.283f) + (age * 7.5f) + (height * 9f) + (p * 0.05f);
                    float wide = Funnel(height) * (0.85f + (0.15f * ((i % 4) / 3f)));
                    float sway = Mathf.Sin((age * 2.2f) + (height * 4f)) * height * 0.7f;
                    line.SetPosition(p, center + new Vector3((Mathf.Cos(angle) * wide) + sway, height * tall, Mathf.Sin(angle) * wide));
                }

                Tint(line, fade);
            }

            // Four spiral arms sweeping the ground.
            for (int i = 0; i < 4; i++)
            {
                LineRenderer arm = strands[16 + i];
                for (int p = 0; p < 24; p++)
                {
                    float out_ = p / 23f;
                    float angle = (i * 1.571f) + (age * 4f) - (out_ * 3f);
                    float wide = 0.4f + (out_ * (radius - 0.4f));
                    arm.SetPosition(p, center + new Vector3(Mathf.Cos(angle) * wide, 0.15f, Mathf.Sin(angle) * wide));
                }

                Tint(arm, fade);
            }

            for (int i = 0; i < flakes.Count; i++)
            {
                Flake flake = flakes[i];
                float height = Mathf.Repeat(flake.Height + (age * 0.3f), 1f);
                float angle = flake.Angle + (age * flake.Speed);
                float wide = Funnel(height) * flake.Radius;
                flake.Body.position = center + new Vector3(Mathf.Cos(angle) * wide, 0.2f + (height * tall), Mathf.Sin(angle) * wide);
                flake.Body.rotation = Quaternion.Euler(age * 320f, angle * 57f, i * 37f);
                flake.Body.gameObject.SetActive(fade > 0.15f);
            }

            carry += dt * 110f * fade;
            while (carry >= 1f)
            {
                carry -= 1f;
                float angle = Random.value * 6.283f;
                float wide = Random.Range(0.6f, radius);
                Vector3 way = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 velocity = (Vector3.Cross(way, Vector3.up) * -5f) - (way * 1.5f) + (Vector3.up * Random.Range(0.5f, 3f));
                StormArt.Emit(dust, center + (way * wide) + (Vector3.up * 0.2f), velocity, Random.Range(0.2f, 0.7f), Random.Range(0.4f, 0.9f), new Color(0.6f, 0.55f, 0.42f, 0.45f));
            }

            glow.intensity = 1.1f * fade;
            if (voice != null)
            {
                voice.volume = 0.95f * fade;
                voice.pitch = 1f + (0.08f * Mathf.Sin(age * 3f));
            }
        }

        // ---- Tranquility: an emerald and gold circle, rising motes, falling petals, soft shafts of light.
        private void BuildTranquility()
        {
            glow.color = new Color(0.55f, 1f, 0.55f);
            glow.range = radius * 2f;
            AddRing(radius, new Color(0.2f, 0.95f, 0.45f, 0.85f), 0.22f, 0f, 0f, seconds, 0f);
            AddRing(radius * 0.92f, new Color(1f, 0.85f, 0.35f, 0.8f), 0.08f, 0f, 0f, seconds, 0f);
            AddRing(radius * 0.55f, new Color(0.4f, 1f, 0.6f, 0.55f), 0.1f, 0f, 0f, seconds, 0f);
            AddRing(radius * 0.2f, new Color(1f, 0.9f, 0.45f, 0.75f), 0.08f, 0f, 0f, seconds, 0f);
            // Eight leaf shaped petals drawn between the two inner circles.
            for (int i = 0; i < 16; i++)
            {
                Strand(new Color(0.85f, 0.95f, 0.45f, 0.6f), 0.07f, 16);
            }

            for (int i = 0; i < 7; i++)
            {
                Strand(i % 2 == 0 ? new Color(1f, 0.9f, 0.5f, 0.22f) : new Color(0.45f, 1f, 0.6f, 0.22f), i == 0 ? 1.8f : 0.8f);
            }

            Color[] colors = { new Color(1f, 0.72f, 0.82f, 1f), new Color(1f, 0.93f, 0.7f, 1f), new Color(0.45f, 0.85f, 0.35f, 1f) };
            for (int i = 0; i < 60; i++)
            {
                Flake petal = Leaf(colors[i % 3], Random.Range(0.1f, 0.18f));
                petal.Angle = Random.value * 6.283f;
                petal.Radius = Mathf.Sqrt(Random.value) * radius;
                petal.Height = Random.value;
                petal.Speed = Random.Range(0.12f, 0.22f);
            }

            WildSounds.Game(center, 1f, 0.7f, "sfx_Potion_health_Start");
        }

        private void Tranquility(float dt, float fade)
        {
            float turn = age * 0.25f;
            for (int i = 0; i < 16; i++)
            {
                LineRenderer line = strands[i];
                float axis = ((i / 2) * Mathf.PI / 4f) + turn;
                float side = (i % 2) == 0 ? 1f : -1f;
                for (int p = 0; p < 16; p++)
                {
                    float along = p / 15f;
                    float out_ = Mathf.Lerp(radius * 0.2f, radius * 0.9f, along);
                    float angle = axis + (side * 0.3f * Mathf.Sin(along * Mathf.PI));
                    line.SetPosition(p, OnGround(Mathf.Cos(angle) * out_, Mathf.Sin(angle) * out_, 0.12f));
                }

                Tint(line, fade);
            }

            for (int i = 0; i < 7; i++)
            {
                LineRenderer shaft = strands[16 + i];
                float angle = (i * 1.047f) - (turn * 1.5f);
                float out_ = i == 0 ? 0f : radius * 0.68f;
                Vector3 foot = OnGround(Mathf.Cos(angle) * out_, Mathf.Sin(angle) * out_, 0.05f);
                shaft.SetPosition(0, foot);
                shaft.SetPosition(1, foot + (Vector3.up * (i == 0 ? 9f : 5f)));
                shaft.endWidth = 0f;
                Tint(shaft, fade * (0.55f + (0.45f * Mathf.Sin((age * 2f) + (i * 1.7f)))));
            }

            for (int i = 0; i < flakes.Count; i++)
            {
                Flake petal = flakes[i];
                float fall = 1f - Mathf.Repeat(petal.Height + (age * petal.Speed), 1f);
                float angle = petal.Angle + (age * 0.35f) + (Mathf.Sin((age * 2f) + i) * 0.15f);
                petal.Body.position = center + new Vector3(Mathf.Cos(angle) * petal.Radius, 0.1f + (fall * 4f), Mathf.Sin(angle) * petal.Radius);
                petal.Body.rotation = Quaternion.Euler(Mathf.Sin((age * 3f) + i) * 60f, (age * 90f) + (i * 50f), Mathf.Cos((age * 2f) + i) * 40f);
                petal.Body.gameObject.SetActive(fade > 0.1f);
            }

            carry += dt * 55f * fade;
            while (carry >= 1f)
            {
                carry -= 1f;
                Vector2 spot = Random.insideUnitCircle * radius;
                Color color = Random.value < 0.4f ? new Color(1f, 0.87f, 0.4f, 0.9f) : new Color(0.35f, 1f, 0.55f, 0.85f);
                StormArt.Emit(motes, OnGround(spot.x, spot.y, 0.1f), Vector3.up * Random.Range(0.35f, 0.9f), Random.Range(0.05f, 0.14f), Random.Range(1.4f, 2.6f), color);
            }

            // A chime and a widening ripple with each pulse of healing.
            if (age >= 0.25f + beat)
            {
                beat++;
                AddRing(0.4f, new Color(0.65f, 1f, 0.6f, 0.6f), 0.12f, 0f, 0f, 1f, radius);
                if (voice == null)
                {
                    voice = WildSounds.Play(gameObject, WildSounds.Chime(), 0.6f, false);
                }
                else
                {
                    voice.volume = beat % 3 == 1 ? 0.6f : 0.35f;
                    voice.pitch = beat % 3 == 0 ? 1.122f : 1f;
                    voice.Play();
                }
            }

            glow.intensity = fade * (1f + (0.35f * Mathf.Sin(age * 6.283f)));
        }

        // ---- Earthquake: a cracked ring, rock thrown up, dust, and a shaking camera on each pulse.
        private void BuildQuake()
        {
            glow.color = new Color(1f, 0.55f, 0.2f);
            glow.range = radius * 1.6f;
            AddRing(radius, new Color(0.14f, 0.09f, 0.05f, 0.95f), 0.4f, 0f, 0.07f, seconds, 0f);
            AddRing(radius * 0.97f, new Color(1f, 0.55f, 0.12f, 0.8f), 0.09f, 0f, 0.07f, seconds, 0f);
            // Cracks run out from the middle, a dark split with a glowing seam inside.
            for (int i = 0; i < 11; i++)
            {
                LineRenderer dark = Strand(new Color(0.1f, 0.06f, 0.03f, 0.95f), 0.42f, 9);
                LineRenderer seam = Strand(new Color(1f, 0.6f, 0.15f, 0.9f), 0.1f, 9);
                float angle = (i * 6.283f / 11f) + Random.Range(-0.2f, 0.2f);
                for (int p = 0; p < 9; p++)
                {
                    float out_ = radius * (p / 8f);
                    float bend = angle + (p == 0 ? 0f : Random.Range(-0.22f, 0.22f));
                    Vector3 at = OnGround(Mathf.Cos(bend) * out_, Mathf.Sin(bend) * out_, 0.1f);
                    dark.SetPosition(p, at);
                    seam.SetPosition(p, at + (Vector3.up * 0.03f));
                }

                dark.endWidth = 0.08f;
                seam.endWidth = 0.02f;
            }

            BuildSlabs();
            nextPound = 0.25f;
            nextCrack = 0.6f;
        }

        // Flat plates of ground that heave up, tilt, and settle again. They are only pictures, so the terrain itself never changes.
        private void BuildSlabs()
        {
            Material look = StormArt.Plain();
            int count = Mathf.Clamp(Mathf.RoundToInt(radius * 2.2f), 10, 26);
            for (int i = 0; i < count; i++)
            {
                Vector2 spot = Random.insideUnitCircle * radius * 0.85f;
                GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plate.name = "vc-quake-slab";
                foreach (Collider solid in plate.GetComponentsInChildren<Collider>())
                {
                    Destroy(solid);
                }

                plate.transform.SetParent(transform, false);
                float wide = Random.Range(1.1f, 2.4f);
                plate.transform.localScale = new Vector3(wide, Random.Range(0.18f, 0.32f), wide * Random.Range(0.7f, 1.2f));
                Vector3 home = OnGround(spot.x, spot.y, -0.08f);
                plate.transform.position = home;
                Quaternion rest = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                plate.transform.rotation = rest;
                MeshRenderer renderer = plate.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = look;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                Color earth = new Color(Random.Range(0.2f, 0.3f), Random.Range(0.15f, 0.22f), Random.Range(0.1f, 0.15f), 1f);
                renderer.material.color = earth;
                slabs.Add(new Slab { Body = plate.transform, Home = home, Rest = rest, Phase = Random.Range(0f, 6.283f), Speed = Random.Range(2.2f, 3.6f), Lift = Random.Range(0.35f, 0.9f), Tilt = Random.Range(6f, 16f) });
            }
        }

        private void Heave(float fade)
        {
            for (int i = 0; i < slabs.Count; i++)
            {
                Slab slab = slabs[i];
                if (slab.Body == null)
                {
                    continue;
                }

                float wave = Mathf.Sin((age * slab.Speed) + slab.Phase);
                float rise = Mathf.Max(0f, wave) * slab.Lift * fade;
                float shudder = Mathf.Sin(age * 37f + slab.Phase) * 0.03f * fade;
                slab.Body.position = slab.Home + (Vector3.up * (rise + shudder));
                float tilt = wave * slab.Tilt * fade;
                slab.Body.rotation = slab.Rest * Quaternion.Euler(tilt, 0f, tilt * 0.6f);
            }
        }

        // A fresh split opens across the ground now and then, dark with a glowing seam, and closes again.
        private void Crack()
        {
            float angle = Random.Range(0f, 6.283f);
            float start = Random.Range(0f, radius * 0.5f);
            Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 side = new Vector2(-dir.y, dir.x);
            Vector2 from = Random.insideUnitCircle * radius * 0.4f;
            LineRenderer dark = Strand(new Color(0.08f, 0.05f, 0.03f, 0.95f), 0.5f, 7);
            LineRenderer seam = Strand(new Color(1f, 0.55f, 0.12f, 0.95f), 0.12f, 7);
            float length = Random.Range(radius * 0.35f, radius * 0.8f);
            for (int p = 0; p < 7; p++)
            {
                Vector2 at = from + (dir * (start + (length * p / 6f))) + (side * Random.Range(-0.5f, 0.5f));
                Vector3 point = OnGround(at.x, at.y, 0.12f);
                dark.SetPosition(p, point);
                seam.SetPosition(p, point + (Vector3.up * 0.03f));
            }

            dark.endWidth = 0.1f;
            seam.endWidth = 0.03f;
            cracks.Add(new Ring { Line = dark, Born = age, Life = 2.4f, Color = new Color(0.08f, 0.05f, 0.03f, 0.95f) });
            cracks.Add(new Ring { Line = seam, Born = age, Life = 2.4f, Color = new Color(1f, 0.55f, 0.12f, 0.95f) });
        }

        private readonly List<Ring> cracks = new List<Ring>();

        private void FadeCracks(float fade)
        {
            for (int i = cracks.Count - 1; i >= 0; i--)
            {
                Ring crack = cracks[i];
                float old = age - crack.Born;
                if (old > crack.Life || crack.Line == null)
                {
                    if (crack.Line != null)
                    {
                        strands.Remove(crack.Line);
                        Destroy(crack.Line.gameObject);
                    }

                    cracks.RemoveAt(i);
                    continue;
                }

                Color color = crack.Color;
                color.a *= fade * Mathf.Clamp01(old / 0.15f) * Mathf.Clamp01((crack.Life - old) / 0.8f);
                crack.Line.startColor = color;
                crack.Line.endColor = color;
            }
        }

        private void Quake(float dt, float fade)
        {
            float since = age - 0.25f - (beat - 1);
            float throb = beat == 0 ? 0f : Mathf.Clamp01(1f - (since / 0.5f));
            for (int i = 0; i < strands.Count; i++)
            {
                Tint(strands[i], i % 2 == 0 ? fade : fade * (0.35f + (0.65f * throb)));
            }

            glow.intensity = fade * (0.4f + (2.2f * throb));
            Heave(fade);
            FadeCracks(fade);
            // Pounds, debris, dust, rumble, and camera shake keep going for the whole quake.
            if (age < seconds && age >= nextPound)
            {
                nextPound += 1f;
                beat++;
                Pound();
            }

            if (age < seconds - 0.5f && age >= nextCrack)
            {
                nextCrack += Random.Range(0.7f, 1.1f);
                Crack();
            }

            for (int i = rocks.Count - 1; i >= 0; i--)
            {
                Flake rock = rocks[i];
                if (age - rock.Born > 0.95f || rock.Body == null)
                {
                    if (rock.Body != null)
                    {
                        Destroy(rock.Body.gameObject);
                    }

                    rocks.RemoveAt(i);
                    continue;
                }

                rock.Velocity += Vector3.down * 16f * dt;
                rock.Body.position += rock.Velocity * dt;
                rock.Body.Rotate(rock.Velocity.z * 90f * dt, 180f * dt, rock.Velocity.x * 90f * dt);
            }
        }

        private void Pound()
        {
            AddRing(0.6f, new Color(0.62f, 0.5f, 0.34f, 0.85f), 0.45f, 0f, 0.08f, 0.55f, radius * 1.8f);
            for (int i = 0; i < 16; i++)
            {
                Vector2 spot = Random.insideUnitCircle * radius * 0.9f;
                GameObject stone = StormArt.Rock(Random.Range(0.22f, 0.65f));
                stone.transform.SetParent(transform, false);
                stone.transform.position = OnGround(spot.x, spot.y, -0.1f);
                stone.transform.rotation = Random.rotation;
                foreach (Collider solid in stone.GetComponentsInChildren<Collider>())
                {
                    Destroy(solid);
                }

                rocks.Add(new Flake { Body = stone.transform, Born = age, Velocity = new Vector3(spot.x * 0.15f, Random.Range(4f, 8f), spot.y * 0.15f) });
            }

            for (int i = 0; i < 70; i++)
            {
                Vector2 spot = Random.insideUnitCircle * radius;
                Vector3 velocity = new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(0.8f, 3.2f), Random.Range(-0.6f, 0.6f));
                StormArt.Emit(dust, OnGround(spot.x, spot.y, 0.2f), velocity, Random.Range(0.5f, 1.6f), Random.Range(0.7f, 1.5f), new Color(0.5f, 0.41f, 0.3f, 0.55f));
            }

            WildSounds.Play(gameObject, WildSounds.Quake(), beat == 1 ? 1f : 0.75f, false).pitch = Random.Range(0.88f, 1.08f);
            WildSounds.Game(center, Random.Range(0.7f, 0.85f), 0.8f, "sfx_rock_destroyed", "sfx_troll_rock_destroyed", "sfx_rock_wall_crumble");
            WildSounds.Game(center, Random.Range(0.6f, 0.75f), 0.5f, "sfx_stonegolem_attack_hit", "sfx_troll_attack_hit", "sfx_rock_hit");
            if (GameCamera.instance != null)
            {
                GameCamera.instance.AddShake(center, radius * 2.5f, 1.6f, false);
            }
        }

        // ---- Wild Stampede: ghostly emerald beasts running a lane, with hoof dust and spirit trails.
        private void BuildStampede()
        {
            glow.color = new Color(0.3f, 1f, 0.55f);
            glow.range = 11f;
            string[] kinds = { "Lox", "Deer", "Wolf", "Boar", "Deer", "Wolf", "Boar" };
            float[] sizes = { 0.75f, 1f, 1.15f, 1.3f, 0.95f, 1.1f, 1.2f };
            float[] lanes = { 0f, -1.9f, 1.8f, -0.9f, 1.1f, -2.3f, 2.3f };
            float[] delays = { 0.12f, 0f, 0.05f, 0.22f, 0.3f, 0.4f, 0.48f };
            for (int wave = 0; wave < waves; wave++)
            {
                for (int i = 0; i < kinds.Length; i++)
                {
                    Beast beast = Spirit(kinds[i], sizes[i]);
                    beast.Lane = lanes[i];
                    beast.Delay = WildSpells.HerdDelay + delays[i] + (wave * WildSpells.WaveGap);
                    beast.Wave = wave;
                    herd.Add(beast);
                }
            }

            WildSounds.Play(gameObject, WildSounds.Hooves(), 1f, false);
            WildSounds.Game(center, 0.7f, 1f, "sfx_fenring_howl", "sfx_wolf_haul");
            voice = WildSounds.Play(gameObject, WildSounds.Bellow(), 0.9f, false);
        }

        private Beast Spirit(string kind, float size)
        {
            Beast beast = new Beast();
            beast.Skin = new Material(Shader.Find("Sprites/Default"));
            beast.Skin.color = new Color(0.2f, 1f, 0.55f, 0f);
            GameObject body = new GameObject("vc-spirit-" + kind);
            body.transform.SetParent(transform, false);
            beast.Body = body.transform;
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(kind) : null;
            Transform visual = prefab != null ? prefab.transform.Find("Visual") : null;
            if (visual == null && prefab != null)
            {
                Animator found = prefab.GetComponentInChildren<Animator>(true);
                visual = found != null ? found.transform : null;
            }

            if (visual == null)
            {
                return beast;
            }

            // Only the creature's look is copied, so the spirit has no body to collide, think, or save.
            GameObject hold = new GameObject("vc-spirit-hold");
            hold.SetActive(false);
            GameObject copy = Instantiate(visual.gameObject, hold.transform);
            ShapeBody.Strip(copy);
            copy.transform.SetParent(body.transform, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            body.transform.localScale = Vector3.one * size;
            DestroyImmediate(hold);
            foreach (LODGroup lod in copy.GetComponentsInChildren<LODGroup>(true))
            {
                lod.ForceLOD(0);
            }

            foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>(true))
            {
                Material[] looks = new Material[renderer.sharedMaterials.Length];
                for (int i = 0; i < looks.Length; i++)
                {
                    looks[i] = beast.Skin;
                }

                renderer.sharedMaterials = looks;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
                if (skinned != null)
                {
                    skinned.updateWhenOffscreen = true;
                }
            }

            beast.Animators = copy.GetComponentsInChildren<Animator>(true);
            return beast;
        }

        private void Stampede(float dt)
        {
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            // Each later wave announces itself with the same hoofbeats and bellow as the first.
            while (wavesHeard < waves && age >= WildSpells.HerdDelay + (wavesHeard * WildSpells.WaveGap))
            {
                wavesHeard++;
                WildSounds.Play(gameObject, WildSounds.Hooves(), 1f, false);
                WildSounds.Play(gameObject, WildSounds.Bellow(), 0.9f, false);
            }

            float leader = 0f;
            trailCarry += dt * 45f;
            int trails = (int)trailCarry;
            trailCarry -= trails;
            for (int i = 0; i < herd.Count; i++)
            {
                Beast beast = herd[i];
                float along = ((age - beast.Delay) * WildSpells.HerdSpeed) - WildSpells.HerdBack;
                bool running = age >= beast.Delay && along < radius + 2f;
                beast.Body.gameObject.SetActive(running);
                if (!running)
                {
                    continue;
                }

                leader = Mathf.Max(leader, along);
                Run(beast);
                Vector3 line = center + (forward * along) + (right * beast.Lane);
                float ground;
                if (ZoneSystem.instance != null && ZoneSystem.instance.GetSolidHeight(line + (Vector3.up * 3f), out ground) && Mathf.Abs(ground - line.y) < 12f)
                {
                    line.y = ground;
                }

                float bound = Mathf.Abs(Mathf.Sin((age * 11f) + (i * 1.7f))) * 0.25f;
                beast.Body.position = line + (Vector3.up * bound);
                beast.Body.rotation = Quaternion.LookRotation(forward) * Quaternion.Euler(Mathf.Sin((age * 11f) + (i * 1.7f)) * 6f, 0f, 0f);
                float shown = Mathf.Clamp01((along + WildSpells.HerdBack) / 3f) * Mathf.Clamp01((radius + 2f - along) / 4f);
                beast.Skin.color = new Color(0.2f, 1f, 0.55f, 0.5f * shown);

                beast.DustCarry += dt * 24f;
                while (beast.DustCarry >= 1f)
                {
                    beast.DustCarry -= 1f;
                    Vector3 kick = (-forward * Random.Range(0.5f, 2.5f)) + (Vector3.up * Random.Range(0.3f, 1.6f)) + (Random.insideUnitSphere * 0.6f);
                    StormArt.Emit(dust, line + (right * Random.Range(-0.4f, 0.4f)) + (Vector3.up * 0.15f), kick, Random.Range(0.25f, 0.8f), Random.Range(0.4f, 0.9f), new Color(0.45f, 0.9f, 0.45f, 0.5f * shown));
                    StormArt.Emit(motes, line + (Vector3.up * 0.1f), kick * 1.6f, Random.Range(0.06f, 0.14f), 0.35f, new Color(0.85f, 1f, 0.55f, shown));
                }

                for (int n = 0; n < trails; n++)
                {
                    Vector3 at = line + (Vector3.up * Random.Range(0.3f, 1.3f)) + (Random.insideUnitSphere * 0.3f) - (forward * 0.6f);
                    StormArt.Emit(motes, at, -forward * 0.6f, Random.Range(0.15f, 0.4f), Random.Range(0.35f, 0.7f), new Color(0.15f, 0.95f, 0.55f, 0.55f * shown));
                }
            }

            Vector3 head = center + (forward * Mathf.Min(leader, radius)) + (Vector3.up * 1.5f);
            glow.transform.position = head;
            glow.intensity = 2f * Mathf.Clamp01((seconds - age) / 0.8f);
        }

        // The run clip is driven each frame, since a hidden animator forgets what it was told.
        private static void Run(Beast beast)
        {
            for (int i = 0; beast.Animators != null && i < beast.Animators.Length; i++)
            {
                Animator animator = beast.Animators[i];
                if (animator == null || animator.runtimeAnimatorController == null)
                {
                    continue;
                }

                animator.fireEvents = false;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.SetFloat("forward_speed", 9f);
                animator.SetBool("onGround", true);
            }
        }

        // ---- Shared pieces.
        private LineRenderer Strand(Color color, float width, int points = 2)
        {
            GameObject go = new GameObject("strand");
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = StormArt.Plain();
            line.positionCount = points;
            line.widthMultiplier = width;
            line.startColor = color;
            line.endColor = color;
            line.numCapVertices = 3;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            for (int i = 0; i < points; i++)
            {
                line.SetPosition(i, center);
            }

            strands.Add(line);
            tints[line] = color;
            return line;
        }

        private readonly Dictionary<LineRenderer, Color> tints = new Dictionary<LineRenderer, Color>();

        private void Tint(LineRenderer line, float fade)
        {
            Color color = tints[line];
            color.a *= Mathf.Clamp01(fade);
            line.startColor = color;
            line.endColor = color;
        }

        private void AddRing(float size, Color color, float width, float spin, float jag, float life, float grow)
        {
            GameObject go = new GameObject("ring");
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = true;
            line.sharedMaterial = StormArt.Plain();
            line.positionCount = 56;
            line.widthMultiplier = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            rings.Add(new Ring { Line = line, Radius = size, Color = color, Width = width, Spin = spin, Jag = jag, Born = age, Life = life, Grow = grow });
        }

        private void UpdateRings(float fade)
        {
            for (int i = rings.Count - 1; i >= 0; i--)
            {
                Ring ring = rings[i];
                float old = age - ring.Born;
                if (old > ring.Life)
                {
                    Destroy(ring.Line.gameObject);
                    rings.RemoveAt(i);
                    continue;
                }

                float size = Mathf.Max(0.1f, ring.Radius + (ring.Grow * old));
                Color color = ring.Color;
                // Short rings fade over their own life, standing circles fade with the spell.
                color.a *= ring.Life < seconds ? 1f - Mathf.Clamp01((old / ring.Life) - 0.3f) / 0.7f : fade;
                ring.Line.startColor = color;
                ring.Line.endColor = color;
                for (int p = 0; p < 56; p++)
                {
                    float angle = (p * Mathf.PI * 2f / 56f) + (ring.Spin * old);
                    float rough = 1f + (ring.Jag * Mathf.Sin(p * 12.9898f) * ((p % 2) == 0 ? 1f : -1f));
                    ring.Line.SetPosition(p, OnGround(Mathf.Cos(angle) * size * rough, Mathf.Sin(angle) * size * rough, 0.14f));
                }
            }
        }

        private Vector3 OnGround(float x, float z, float lift)
        {
            Vector3 at = new Vector3(center.x + x, center.y, center.z + z);
            float height;
            if (ZoneSystem.instance != null && ZoneSystem.instance.GetSolidHeight(at + (Vector3.up * 3f), out height) && Mathf.Abs(height - center.y) < 6f)
            {
                at.y = height;
            }

            at.y += lift;
            return at;
        }

        // A small pointed leaf, used for leaves and petals.
        private Flake Leaf(Color color, float size)
        {
            if (flakeMaterial == null)
            {
                flakeMaterial = new Material(Shader.Find("Sprites/Default"));
            }

            GameObject go = new GameObject("leaf");
            go.transform.SetParent(transform, false);
            go.transform.position = center;
            Mesh mesh = new Mesh();
            mesh.vertices = new[] { new Vector3(0f, 0f, size), new Vector3(size * 0.45f, 0f, 0f), new Vector3(0f, 0f, -size * 0.7f), new Vector3(-size * 0.45f, 0f, 0f) };
            mesh.colors = new[] { color, color * 0.8f, color, color * 0.8f };
            mesh.uv = new[] { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = flakeMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Flake flake = new Flake { Body = go.transform, Mesh = mesh };
            flakes.Add(flake);
            return flake;
        }
    }
}
