using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Paladin Divine Smite's overhead swing and the golden beam of light that crashes down on the target.
    /// The swing uses vanilla attack triggers: swing_longsword2 (the third sword, mace, and club combo hit, a downward strike)
    /// for one-handed weapons, torches, and knives, and swing_sledge (the sledge overhead slam) for two-handed weapons.
    /// A shield in the other hand does not change the swing. The swing plays slower than the vanilla clip,
    /// and damage lands only on enemies the weapon's path touches at the clip's own hit frame. The beam is sent to every client.
    /// </summary>
    internal static class DivineSmiteStrike
    {
        private const string Rpc = "VC_SmiteBeam";

        /// <summary>Seconds from the one-handed swing start to its hit at normal speed.</summary>
        public const float OneHandImpact = 0.35f;

        /// <summary>Seconds from the sledge slam start to its hit at normal speed.</summary>
        public const float TwoHandImpact = 1.16f;

        private const float AxeImpact = 0.6f;
        private const float OneHandSpeed = 0.7f;
        private const float TwoHandSpeed = 0.8f;

        private const float BeamHeight = 14f;
        private static ZRoutedRpc listening;

        /// <summary>
        /// Registers the beam message once the routed RPC system exists.
        /// </summary>
        public static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<Vector3>(Rpc, OnBeam);
        }

        /// <summary>
        /// True when the item is a melee weapon Divine Smite can swing: a one-handed or two-handed melee weapon, a torch, or a pickaxe.
        /// Bows, crossbows, magic staves, shields, and tools such as the hammer are not.
        /// </summary>
        /// <param name="item">The item in hand. Null is not a melee weapon.</param>
        /// <returns>True for a melee weapon.</returns>
        public static bool IsMeleeWeapon(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null)
            {
                return false;
            }

            ItemDrop.ItemData.SharedData shared = item.m_shared;
            if (shared.m_skillType == Skills.SkillType.Bows || shared.m_skillType == Skills.SkillType.Crossbows || shared.m_skillType == Skills.SkillType.ElementalMagic || shared.m_skillType == Skills.SkillType.BloodMagic)
            {
                return false;
            }

            ItemDrop.ItemData.ItemType type = shared.m_itemType;
            if (type == ItemDrop.ItemData.ItemType.Torch)
            {
                return true;
            }

            if (type == ItemDrop.ItemData.ItemType.OneHandedWeapon || type == ItemDrop.ItemData.ItemType.TwoHandedWeapon || type == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft)
            {
                return shared.m_attack != null && !string.IsNullOrEmpty(shared.m_attack.m_attackAnimation) && shared.m_attack.m_attackAnimation != "emote_drink";
            }

            return type == ItemDrop.ItemData.ItemType.Tool && shared.m_attack != null && shared.m_attack.m_attackAnimation == "swing_pickaxe";
        }

        /// <summary>
        /// True when the melee weapon is held in two hands.
        /// </summary>
        /// <param name="item">The equipped weapon.</param>
        /// <returns>True for a two-handed weapon or pickaxe.</returns>
        public static bool IsTwoHanded(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null)
            {
                return false;
            }

            ItemDrop.ItemData.ItemType type = item.m_shared.m_itemType;
            return type == ItemDrop.ItemData.ItemType.TwoHandedWeapon || type == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft || type == ItemDrop.ItemData.ItemType.Tool;
        }

        /// <summary>
        /// Plays the slowed overhead swing and, at the frame the weapon comes down, reports the enemies it touches.
        /// </summary>
        /// <param name="player">The paladin using Divine Smite.</param>
        /// <param name="weapon">The melee weapon in hand.</param>
        /// <param name="target">The enemy the swing is aimed at.</param>
        /// <param name="reach">The weapon's melee reach in meters.</param>
        /// <param name="canHit">True for a character the swing may damage.</param>
        /// <param name="onHit">Runs for each enemy the weapon touches.</param>
        internal static void PlaySwing(Player player, ItemDrop.ItemData weapon, Character target, float reach, Func<Character, bool> canHit, Action<Character> onHit)
        {
            if (player == null)
            {
                return;
            }

            bool two = IsTwoHanded(weapon);
            player.transform.rotation = player.GetLookYaw();
            if (target != null)
            {
                Vector3 to = target.transform.position - player.transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                {
                    player.transform.rotation = Quaternion.LookRotation(to);
                }
            }

            string trigger = "swing_longsword2";
            string state = "swing_sword 2";
            float seconds = OneHandImpact;
            float point = 0.334f;
            if (two)
            {
                trigger = "swing_sledge";
                state = "swing_sledge";
                seconds = TwoHandImpact;
                point = 0.778f;
            }
            else if (weapon != null && weapon.m_shared != null && weapon.m_shared.m_skillType == Skills.SkillType.Axes)
            {
                trigger = "swing_axe2";
                state = "swing_axe 2";
                seconds = AxeImpact;
                point = 0.823f;
            }

            PaladinSwing.Begin(player, trigger, state, two ? TwoHandSpeed : OneHandSpeed, seconds, point, delegate
            {
                if (player == null || player.IsDead() || player.GetCurrentWeapon() != weapon)
                {
                    return;
                }

                List<Character> hits = Touched(player, reach, two ? 0.8f : 0.55f, canHit);
                Vector3 shown = Vector3.zero;
                bool any = false;
                for (int i = 0; i < hits.Count; i++)
                {
                    if (!any || hits[i] == target)
                    {
                        shown = hits[i].transform.position;
                        any = true;
                    }

                    onHit(hits[i]);
                }

                if (any)
                {
                    ShowBeam(shown);
                }
            }, null);
        }

        // Sweeps the overhead blow's path down through the space in front of the paladin, the way vanilla vertical melee does.
        private static List<Character> Touched(Player player, float reach, float width, Func<Character, bool> canHit)
        {
            List<Character> found = new List<Character>();
            int mask = LayerMask.GetMask("character", "character_net", "character_ghost", "hitbox", "character_noenv");
            Vector3 forward = player.transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            Quaternion facing = Quaternion.LookRotation(forward);
            Vector3 origin = player.transform.position + Vector3.up;
            for (float pitch = -50f; pitch <= 50f; pitch += 10f)
            {
                Vector3 dir = facing * Quaternion.Euler(pitch, 0f, 0f) * Vector3.forward;
                RaycastHit[] hits = Physics.SphereCastAll(origin, width, dir, reach, mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider collider = hits[i].collider;
                    if (collider == null)
                    {
                        continue;
                    }

                    GameObject owner = Projectile.FindHitObject(collider);
                    Character foe = owner != null ? owner.GetComponent<Character>() : null;
                    if (foe == null)
                    {
                        foe = collider.GetComponentInParent<Character>();
                    }

                    if (foe == null || foe == player || foe.IsDead() || found.Contains(foe) || !canHit(foe))
                    {
                        continue;
                    }

                    if (Vector3.Dot(foe.transform.position - player.transform.position, forward) <= 0f)
                    {
                        continue;
                    }

                    found.Add(foe);
                }
            }

            return found;
        }

        /// <summary>
        /// Shows the golden beam crashing down onto a point on every client.
        /// </summary>
        /// <param name="at">The ground point under the target.</param>
        public static void ShowBeam(Vector3 at)
        {
            Register();
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, at);
                return;
            }

            DrawBeam(at, true);
        }

        private static void OnBeam(long sender, Vector3 at)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            DrawBeam(at, State.ClassAudio.IsLocalSender(sender));
        }

        private static void DrawBeam(Vector3 at, bool local)
        {
            GameObject root = new GameObject("vc-smite-beam");
            root.transform.position = at;
            SmiteBeam beam = root.AddComponent<SmiteBeam>();
            beam.Build();
            HolyBlast.Smite(at, local);
        }

        internal static Material GlowMaterial()
        {
            Shader shader = Shader.Find("Sprites/Default");
            return shader != null ? new Material(shader) : null;
        }

        internal static float Height
        {
            get { return BeamHeight; }
        }
    }

    /// <summary>
    /// A flowing golden column of light on the Divine Smite target, with soft edges, spiraling wisps, and drifting motes.
    /// </summary>
    internal sealed class SmiteBeam : MonoBehaviour
    {
        private const float Duration = 1.25f;
        private const int Rows = 32;
        private const int Columns = 9;
        private const int Ribbons = 6;
        private const int GroundSegments = 40;
        private const int GroundRings = 5;

        private Mesh mesh;
        private Material material;
        private Vector3[] vertices;
        private Color[] colors;
        private Light glowLight;
        private ParticleSystem motes;
        private float age;
        private float moteCarry;

        /// <summary>
        /// Builds the beam column and its particles at the strike point.
        /// </summary>
        internal void Build()
        {
            GameObject surface = new GameObject("vc-smite-flow");
            surface.transform.SetParent(transform, false);
            int ribbonVertices = Ribbons * Rows * Columns;
            int groundVertices = 1 + (GroundRings * GroundSegments);
            vertices = new Vector3[ribbonVertices + groundVertices];
            colors = new Color[vertices.Length];
            System.Collections.Generic.List<int> triangles = new System.Collections.Generic.List<int>();

            for (int r = 0; r < Ribbons; r++)
            {
                for (int y = 0; y < Rows - 1; y++)
                {
                    for (int x = 0; x < Columns - 1; x++)
                    {
                        int a = (r * Rows * Columns) + (y * Columns) + x;
                        int b = a + 1;
                        int c = a + Columns;
                        int d = c + 1;
                        triangles.Add(a); triangles.Add(c); triangles.Add(b);
                        triangles.Add(b); triangles.Add(c); triangles.Add(d);
                    }
                }
            }

            for (int s = 0; s < GroundSegments; s++)
            {
                int next = (s + 1) % GroundSegments;
                triangles.Add(ribbonVertices);
                triangles.Add(ribbonVertices + 1 + next);
                triangles.Add(ribbonVertices + 1 + s);
                for (int ring = 0; ring < GroundRings - 1; ring++)
                {
                    int a = ribbonVertices + 1 + (ring * GroundSegments) + s;
                    int b = ribbonVertices + 1 + (ring * GroundSegments) + next;
                    int c = a + GroundSegments;
                    int d = b + GroundSegments;
                    triangles.Add(a); triangles.Add(b); triangles.Add(c);
                    triangles.Add(b); triangles.Add(d); triangles.Add(c);
                }
            }

            mesh = new Mesh();
            mesh.name = "vc-smite-flow";
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.SetTriangles(triangles, 0);
            Vector2[] uv = new Vector2[vertices.Length];
            mesh.uv = uv;
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = surface.AddComponent<MeshRenderer>();
            material = DivineSmiteStrike.GlowMaterial();
            if (material != null)
            {
                renderer.sharedMaterial = material;
            }
            else
            {
                renderer.enabled = false;
            }

            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            GameObject lightObject = new GameObject("vc-smite-light");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = Vector3.up * 1.6f;
            glowLight = lightObject.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(1f, 0.82f, 0.43f);
            glowLight.range = 10f;
            glowLight.intensity = 6f;
            glowLight.shadows = LightShadows.None;

            motes = StormArt.Particles(transform, "vc-smite-motes", 220, 0f);
            Burst();
            Redraw();
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= Duration || mesh == null)
            {
                Destroy(gameObject);
                return;
            }

            Redraw();

            if (age < Duration - 0.3f)
            {
                moteCarry += Time.deltaTime * 110f;
                int count = Mathf.FloorToInt(moteCarry);
                moteCarry -= count;
                float lifeFade = Mathf.Clamp01((Duration - age) / 0.65f);
                for (int i = 0; i < count; i++)
                {
                    float angle = Random.Range(0f, Mathf.PI * 2f);
                    Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    Vector3 tangent = new Vector3(-radial.z, 0f, radial.x);
                    if (i % 3 == 0)
                    {
                        // Warm motes rise and curl away from the base.
                        Vector3 at = transform.position + (radial * Random.Range(0.25f, 1.1f)) + (Vector3.up * Random.Range(0.05f, 0.7f));
                        Vector3 velocity = (Vector3.up * Random.Range(0.8f, 2.1f)) + (tangent * Random.Range(0.3f, 0.8f)) + (radial * 0.2f);
                        StormArt.Emit(motes, at, velocity, Random.Range(0.06f, 0.15f), Random.Range(0.45f, 0.8f),
                            new Color(1f, Random.Range(0.72f, 0.9f), 0.32f, 0.95f * lifeFade));
                    }
                    else
                    {
                        // Smaller lights stream down through the beam.
                        float h = Random.Range(1f, 10f);
                        float radius = Random.Range(0.1f, 1.05f);
                        Vector3 at = transform.position + (radial * radius) + (Vector3.up * h);
                        Vector3 velocity = (-Vector3.up * Random.Range(3f, 6.5f)) + (tangent * 0.45f);
                        float life = Mathf.Min(Random.Range(0.35f, 0.75f), h / -velocity.y);
                        StormArt.Emit(motes, at, velocity, Random.Range(0.05f, 0.16f), Mathf.Max(0.1f, life),
                            new Color(1f, Random.Range(0.82f, 0.98f), Random.Range(0.4f, 0.72f), lifeFade));
                    }
                }
            }
        }

        private void Redraw()
        {
            float t = Mathf.Clamp01(age / Duration);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 1f, t));
            float impact = 1f - Mathf.Clamp01(age / 0.22f);
            impact *= impact;
            float pulse = 0.88f + (0.08f * Mathf.Sin(age * 15f)) + (0.04f * Mathf.Sin((age * 27f) + 1.3f));
            float strength = fade * pulse;

            Vector3 side = Vector3.right;
            Vector3 depth = Vector3.forward;
            Camera camera = Camera.main;
            if (camera != null)
            {
                Vector3 toward = camera.transform.position - transform.position;
                toward.y = 0f;
                if (toward.sqrMagnitude > 0.0001f)
                {
                    depth = toward.normalized;
                    side = Vector3.Cross(Vector3.up, depth).normalized;
                }
            }

            float height = DivineSmiteStrike.Height;
            for (int r = 0; r < Ribbons; r++)
            {
                for (int y = 0; y < Rows; y++)
                {
                    float v = y / (float)(Rows - 1);
                    float h = (v * height) + 0.02f;
                    float lower = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(h / 0.35f));
                    float upper = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.38f, 1f, v));
                    float flow = 0.5f + (0.5f * Mathf.Sin((h * 1.25f) + (age * 11f) + (r * 1.7f)));
                    float flow2 = 0.5f + (0.5f * Mathf.Sin((h * 2.3f) + (age * 7.3f) + 0.8f));

                    Vector3 center;
                    float width;
                    Color tint;
                    float alpha;
                    float sway = Mathf.Clamp01(h / 1.5f) *
                        ((0.10f * Mathf.Sin((h * 0.85f) + (age * 6f))) + (0.045f * Mathf.Sin((h * 1.9f) + (age * 9.5f))));

                    if (r < 3)
                    {
                        if (r == 0)
                        {
                            width = 1.65f;
                            tint = new Color(1f, 0.66f, 0.16f);
                            alpha = 0.32f;
                        }
                        else if (r == 1)
                        {
                            width = 0.88f;
                            tint = new Color(1f, 0.84f, 0.36f);
                            alpha = 0.62f;
                        }
                        else
                        {
                            width = 0.36f;
                            tint = new Color(1f, 0.98f, 0.86f);
                            alpha = 0.98f;
                        }

                        center = side * sway * (r == 0 ? 0.6f : 1f);
                        width *= (1.12f - (0.28f * v)) * (0.72f + (0.28f * fade));
                        width *= 1f + (0.45f * impact) + (0.07f * flow);
                        if (r == 2)
                        {
                            width *= 1f + (0.2f * (pulse - 0.88f) / 0.12f);
                        }
                    }
                    else
                    {
                        int wisp = r - 3;
                        float angle = (h * 0.95f) + (age * 5.5f) + (wisp * Mathf.PI * 2f / 3f);
                        float radius = (0.72f + (0.22f * Mathf.Sin((h * 0.7f) + age * 3f))) * (1f - (0.3f * v));
                        center = (side * ((Mathf.Cos(angle) * radius) + sway)) + (depth * (Mathf.Sin(angle) * radius));
                        width = 0.10f + (0.06f * flow);
                        tint = new Color(1f, 0.88f, 0.52f);
                        // Wisps passing behind the core are dimmer.
                        alpha = Mathf.Lerp(0.22f, 0.62f, 0.5f + (0.5f * Mathf.Sin(angle)));
                        alpha *= Mathf.Clamp01(h / 0.3f);
                    }

                    float vertical = lower * upper * strength * (r == 2 ? 0.9f + (0.1f * flow) : 0.76f + (0.16f * flow) + (0.08f * flow2));
                    for (int x = 0; x < Columns; x++)
                    {
                        float u = ((x / (float)(Columns - 1)) * 2f) - 1f;
                        float edge = Mathf.Clamp01(1f - (u * u));
                        edge = edge * edge;
                        int index = (r * Rows * Columns) + (y * Columns) + x;
                        vertices[index] = center + (Vector3.up * h) + (side * (u * width));
                        Color c = Color.Lerp(tint, new Color(1f, 1f, 0.9f), 0.18f * impact * edge);
                        c.a = Mathf.Clamp01(alpha * edge * vertical * (1f + (0.35f * impact)));
                        colors[index] = c;
                    }
                }
            }

            int start = Ribbons * Rows * Columns;
            float spread = (1.8f + (1.8f * (1f - ((1f - t) * (1f - t)))));
            vertices[start] = Vector3.up * 0.06f;
            colors[start] = new Color(1f, 0.96f, 0.72f, Mathf.Clamp01((0.65f + (0.3f * impact)) * strength));
            for (int ring = 0; ring < GroundRings; ring++)
            {
                float f = (ring + 1) / (float)GroundRings;
                float a;
                if (ring == 0) a = 0.48f;
                else if (ring == 1) a = 0.25f;
                else if (ring == 2) a = 0.30f;
                else if (ring == 3) a = 0.12f;
                else a = 0f;

                for (int s = 0; s < GroundSegments; s++)
                {
                    float angle = s * Mathf.PI * 2f / GroundSegments;
                    int index = start + 1 + (ring * GroundSegments) + s;
                    vertices[index] = new Vector3(Mathf.Cos(angle) * spread * f, 0.06f, Mathf.Sin(angle) * spread * f);
                    colors[index] = new Color(1f, Mathf.Lerp(0.92f, 0.68f, f), 0.35f, a * strength);
                }
            }

            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.RecalculateBounds();

            if (glowLight != null)
            {
                glowLight.intensity = ((3.8f * strength) + (4.5f * impact * fade));
            }
        }

        // Soft golden motes and brighter sparks spreading out where the light lands.
        private void Burst()
        {
            for (int i = 0; i < 48; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float speed = Random.Range(1.5f, 4.5f);
                Vector3 at = transform.position + (radial * Random.Range(0.1f, 0.45f)) + (Vector3.up * Random.Range(0.1f, 0.5f));
                Vector3 velocity = (radial * speed) + (Vector3.up * Random.Range(0.8f, 3.2f));
                Color color = Color.Lerp(new Color(1f, 0.72f, 0.22f, 1f), new Color(1f, 0.97f, 0.75f, 1f), Random.value);
                StormArt.Emit(motes, at, velocity, Random.Range(0.08f, 0.22f), Random.Range(0.35f, 0.8f), color);
            }

            StormArt.Emit(motes, transform.position + (Vector3.up * 1.1f), Vector3.zero, 3.2f, 0.32f, new Color(1f, 0.88f, 0.5f, 0.85f));
        }

        private void OnDestroy()
        {
            if (mesh != null)
            {
                Destroy(mesh);
            }

            if (material != null)
            {
                Destroy(material);
            }
        }
    }
}
