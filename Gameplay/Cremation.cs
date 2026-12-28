using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Necromancer Cremation: the tame under the crosshair erupts in flames and dies at once. The health it had
    /// left burns the enemies around it, and a pile of ash stays behind for half a minute.
    /// </summary>
    internal static class Cremation
    {
        /// <summary>How far the caster can look for a tame.</summary>
        internal const float LookRange = 25f;

        private const string VfxRpc = "vc_cremation";
        private const float FullRadius = 5f;
        private const float FullMark = 80f;
        private const float ConeDegrees = 6f;
        private const int NoProp = 0;
        private const int HelmetProp = 1;
        private const int CrownProp = 2;
        private static readonly int HitMark = "vc_cremation_hit".GetStableHashCode();

        private static ZRoutedRpc listening;

        internal static float Radius(Player player)
        {
            return player == null ? 0f : FullRadius * Progress.GetLevel(player) / FullMark;
        }

        // Fire damage per point of health the tame had left.
        internal static float Share(Player player)
        {
            if (player == null || player.GetSkills() == null)
            {
                return 0f;
            }

            float blood = Mathf.Clamp(player.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic), 0f, 100f);
            return (blood / 100f) * (Progress.GetLevel(player) / FullMark);
        }

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(VfxRpc, OnVfx);
        }

        // A tame or minion this caster may burn: never a player, a wild creature, or another player's summon.
        private static bool Eligible(Player player, Character c)
        {
            if (c == null || c is Player || c.IsDead() || c.IsBoss() || !c.IsTamed() || c.GetHealth() <= 0f
                || c.GetBaseAI() == null)
            {
                return false;
            }

            ZNetView view = GameRefs.View(c);
            if (view == null || !view.IsValid() || Vector3.Distance(player.transform.position, c.transform.position) > LookRange)
            {
                return false;
            }

            long me = player.GetPlayerID();
            long summoner = view.GetZDO().GetLong(PetService.OwnerKey, 0L);
            long raiser = Possession.RisenOwner(view.GetZDO());
            return (summoner == 0L || summoner == me) && (raiser == 0L || raiser == me);
        }

        /// <summary>The tame under the crosshair, or failing that the one nearest to it within a narrow cone.</summary>
        /// <param name="player">The necromancer.</param>
        /// <returns>The tame, or null when none is looked at.</returns>
        internal static Character Target(Player player)
        {
            if (player == null)
            {
                return null;
            }

            Vector3 eye = player.GetEyePoint();
            Vector3 look = player.GetLookDir();
            RaycastHit[] hits = Physics.SphereCastAll(eye, 0.35f, look, LookRange);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null || collider.isTrigger)
                {
                    continue;
                }

                Character c = collider.GetComponentInParent<Character>();
                if (c != null)
                {
                    if (c != player && Eligible(player, c))
                    {
                        return c;
                    }

                    continue;
                }

                if (Blocks(collider, player))
                {
                    break;
                }
            }

            Character best = null;
            float bestAngle = ConeDegrees;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (!Eligible(player, c))
                {
                    continue;
                }

                float angle = Vector3.Angle(look, c.GetCenterPoint() - eye);
                if (angle <= bestAngle && Sees(player, eye, c.GetCenterPoint()))
                {
                    best = c;
                    bestAngle = angle;
                }
            }

            return best;
        }

        // Walls and rocks block the look; bodies and the ground do not.
        private static bool Blocks(Collider collider, Player player)
        {
            return !collider.isTrigger && !(collider is TerrainCollider) && collider.GetComponent<Heightmap>() == null
                && collider.GetComponentInParent<Character>() == null && !collider.transform.IsChildOf(player.transform)
                && collider.GetComponentInParent<ItemDrop>() == null;
        }

        private static bool Sees(Player player, Vector3 eye, Vector3 point)
        {
            Vector3 way = point - eye;
            RaycastHit[] hits = Physics.RaycastAll(eye, way.normalized, way.magnitude);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider != null && Blocks(hits[i].collider, player))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Burns the tame: shows the eruption everywhere, scorches nearby enemies, and removes the tame.</summary>
        /// <param name="player">The local necromancer.</param>
        /// <param name="tame">The creature returned by <see cref="Target"/>.</param>
        /// <returns>True when the tame was cremated.</returns>
        internal static bool Cast(Player player, Character tame)
        {
            ZNetView view = tame != null ? GameRefs.View(tame) : null;
            if (player == null || view == null || !view.IsValid() || ZNetScene.instance == null)
            {
                return false;
            }

            Register();
            NecromancerSounds.Broadcast(NecromancerSounds.KindCremationCast, player.GetEyePoint(), 0.80f, 30f);
            float leftover = Mathf.Max(0f, tame.GetHealth());
            float damage = leftover * Share(player);
            float radius = Radius(player);
            Vector3 feet = tame.transform.position;
            Vector3 size = SizeOf(tame);

            int prop = NoProp;
            Quaternion worn = Quaternion.identity;
            float propScale = 1f;
            if (BigBones.Is(tame))
            {
                prop = CrownProp;
                propScale = Mathf.Abs(tame.transform.lossyScale.x);
            }
            else if (view.GetZDO().GetBool(PetService.BonesKey, false))
            {
                prop = HelmetProp;
                ReadHelmet(tame, out worn, out propScale);
            }

            if (ZRoutedRpc.instance != null)
            {
                ZPackage pkg = new ZPackage();
                pkg.Write(feet);
                pkg.Write(size);
                pkg.Write(tame.transform.eulerAngles.y);
                pkg.Write(prop);
                pkg.Write(worn);
                pkg.Write(propScale);
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, VfxRpc, pkg);
            }

            Burn(player, tame, feet, radius, damage);

            // Destroyed, not killed: no death runs, so nothing drops, rots on, or is raised again.
            view.ClaimOwnership();
            ZNetScene.instance.Destroy(tame.gameObject);
            SkillAudit.Detail("cremate " + tame.name + " health " + leftover.ToString("0") + " damage " + damage.ToString("0"));
            return true;
        }

        private static void Burn(Player player, Character tame, Vector3 center, float radius, float damage)
        {
            if (damage <= 0f)
            {
                return;
            }

            List<Character> all = new List<Character>(Character.GetAllCharacters());
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == tame || foe.IsDead() || SkillCast.FriendlyTo(player, foe)
                    || Vector3.Distance(center, foe.transform.position) > radius)
                {
                    continue;
                }

                HitData hit = new HitData();
                hit.m_damage.m_fire = damage;
                hit.m_point = foe.GetCenterPoint();
                hit.m_dir = (foe.transform.position - center).normalized;
                hit.m_hitType = HitData.HitType.PlayerHit;
                // The class spell mark keeps weapon bonuses off this hit, and has its fire land all at once.
                hit.m_statusEffectHash = HitMark;
                hit.m_toolTier = 99;
                hit.SetAttacker(player);
                foe.Damage(hit);
            }
        }

        internal static bool IsHit(int hash)
        {
            return hash == HitMark;
        }

        // The game turns fire damage into burning over several seconds. Runs on the creature's owner, just before
        // the hit is applied: the creature's own resistances are taken off here and what is left lands as one blow.
        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class Instant
        {
            private static void Prefix(Character __instance, HitData hit)
            {
                if (__instance == null || hit == null || hit.m_statusEffectHash != HitMark || hit.m_damage.m_fire <= 0f)
                {
                    return;
                }

                HitData fire = new HitData();
                fire.m_damage.m_fire = hit.m_damage.m_fire;
                fire.ApplyResistance(__instance.GetDamageModifiers(), out _);
                hit.m_damage.m_damage += fire.m_damage.m_fire;
                hit.m_damage.m_fire = 0f;
            }
        }

        // Width in x and z and height in y, from the body and its drawn meshes.
        private static Vector3 SizeOf(Character tame)
        {
            Collider body = tame.GetComponent<CapsuleCollider>();
            Bounds all = body != null ? body.bounds : new Bounds(tame.GetCenterPoint(), Vector3.one);
            foreach (Renderer r in tame.GetComponentsInChildren<Renderer>())
            {
                if ((r is SkinnedMeshRenderer || r is MeshRenderer) && r.enabled && !r.name.StartsWith("vc", System.StringComparison.Ordinal))
                {
                    all.Encapsulate(r.bounds);
                }
            }

            float height = Mathf.Max(all.max.y - tame.transform.position.y, all.size.y);
            float width = Mathf.Max(all.size.x, all.size.z);
            return new Vector3(Mathf.Clamp(width, 0.8f, 8f), Mathf.Clamp(height, 1f, 9f), Mathf.Clamp(width, 0.8f, 8f));
        }

        // How the iron helmet sits on Bones right now, so it lands on the ash the way he wore it.
        private static void ReadHelmet(Character bones, out Quaternion worn, out float scale)
        {
            worn = Quaternion.identity;
            scale = 1f;
            VisEquipment equipment = bones.GetComponent<VisEquipment>();
            if (equipment == null || equipment.m_helmet == null || equipment.m_helmet.childCount == 0)
            {
                return;
            }

            Transform helmet = equipment.m_helmet.GetChild(equipment.m_helmet.childCount - 1);
            worn = Quaternion.Inverse(Quaternion.Euler(0f, bones.transform.eulerAngles.y, 0f)) * helmet.rotation;
            Transform model = HelmetModel();
            if (model != null && Mathf.Abs(model.lossyScale.x) > 0.0001f)
            {
                scale = Mathf.Clamp(Mathf.Abs(helmet.lossyScale.x / model.lossyScale.x), 0.25f, 4f);
            }
        }

        private static Transform HelmetModel()
        {
            GameObject item = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab("HelmetIron") : null;
            if (item == null)
            {
                return null;
            }

            Transform model = item.transform.Find("attach");
            return model != null ? model : item.transform.Find("attach_skin");
        }

        private static void OnVfx(long sender, ZPackage pkg)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            Vector3 feet = pkg.ReadVector3();
            Vector3 size = pkg.ReadVector3();
            float yaw = pkg.ReadSingle();
            int prop = pkg.ReadInt();
            Quaternion worn = pkg.ReadQuaternion();
            float propScale = pkg.ReadSingle();

            CremationFire.Show(feet, size.x, size.y, State.ClassAudio.IsLocalSender(sender));
            CremationAsh ash = CremationAsh.Show(feet, size.x, size.y, yaw);
            if (prop == HelmetProp)
            {
                Transform model = HelmetModel();
                if (model != null)
                {
                    GameObject helmet = Object.Instantiate(model.gameObject);
                    helmet.transform.localScale = model.lossyScale * propScale;
                    helmet.SetActive(true);
                    foreach (Collider c in helmet.GetComponentsInChildren<Collider>(true))
                    {
                        Object.Destroy(c);
                    }

                    ash.Rest(helmet, Quaternion.Euler(0f, yaw, 0f) * worn);
                }
            }
            else if (prop == CrownProp)
            {
                GameObject crown = BigBonesDress.LooseCrown(propScale);
                ash.Rest(crown, Quaternion.Euler(0f, yaw, 0f));
            }
        }
    }

    // A violent burst of fire large enough to swallow the whole creature: fireballs, flame columns, embers,
    // smoke, a flash of orange light, and a boom. Every client runs its own copy.
    internal sealed class CremationFire : MonoBehaviour
    {
        private const float Life = 3.2f;
        private static AudioClip boom;

        private sealed class Bit
        {
            internal Transform Body;
            internal int Skin;
            internal Vector3 Speed;
            internal float Born;
            internal float Span;
            internal float Size;
            internal float Grow;
            internal float Fall;
        }

        private readonly List<Bit> bits = new List<Bit>();
        private readonly List<Material> skins = new List<Material>();
        private readonly List<Color> tints = new List<Color>();
        private Light glow;
        private float scale;
        private float age;

        internal static void Show(Vector3 feet, float width, float height, bool isLocalPlayer = true)
        {
            GameObject go = new GameObject("vc-cremation-fire");
            go.transform.position = feet;
            go.AddComponent<CremationFire>().Build(width, height);
            ArcaneSounds.Play(Boom(), feet + Vector3.up, 1f, isLocalPlayer);
        }

        private void Build(float width, float height)
        {
            float half = (width * 0.5f) + 0.35f;
            float tall = height * 1.15f;
            scale = Mathf.Max(width, height);
            // One puff is large against the body, so overlapping puffs leave no gap.
            float puff = Mathf.Max(half * 1.3f, tall * 0.5f);

            int smoke = Skin(new Color(0.08f, 0.06f, 0.05f, 0.75f), 3000);
            int red = Skin(new Color(0.85f, 0.16f, 0.02f, 0.97f), 3010);
            int orange = Skin(new Color(1f, 0.45f, 0.03f, 0.97f), 3020);
            int yellow = Skin(new Color(1f, 0.85f, 0.3f, 0.95f), 3030);

            // The first wall of fire stands at once, in layers from the ground to above the head.
            for (int i = 0; i < 70; i++)
            {
                float y = ((i % 7) + Random.value) / 7f * tall;
                Vector2 ring = Random.insideUnitCircle * half;
                Vector3 at = new Vector3(ring.x, y, ring.y);
                int skin = i % 3 == 0 ? yellow : (i % 3 == 1 ? orange : red);
                Vector3 speed = new Vector3(ring.x * 0.5f, Random.Range(0.3f, 1.4f), ring.y * 0.5f);
                Add(skin, at, speed, 0f, Random.Range(0.8f, 1.4f), puff * Random.Range(0.75f, 1.1f), 0.5f, 0f);
            }

            // Columns that keep roaring up for most of a second.
            for (int i = 0; i < 90; i++)
            {
                Vector2 ring = Random.insideUnitCircle * half;
                Add(i % 3 == 0 ? yellow : orange, new Vector3(ring.x, Random.value * tall * 0.3f, ring.y),
                    new Vector3(0f, tall * Random.Range(1f, 2f), 0f), Random.value * 0.9f, Random.Range(0.45f, 0.8f), puff * Random.Range(0.35f, 0.65f), -0.3f, 0f);
            }

            for (int i = 0; i < 80; i++)
            {
                Vector3 way = Random.onUnitSphere;
                way.y = Mathf.Abs(way.y) + 0.4f;
                Add(i % 2 == 0 ? yellow : orange, Vector3.up * (tall * 0.4f), way * Random.Range(2f, 4f + scale), Random.value * 0.3f,
                    Random.Range(0.8f, 1.8f), Random.Range(0.06f, 0.14f), -0.5f, 5f);
            }

            for (int i = 0; i < 30; i++)
            {
                Vector2 ring = Random.insideUnitCircle * half;
                Add(smoke, new Vector3(ring.x, tall * Random.Range(0.4f, 1f), ring.y), new Vector3(ring.x * 0.2f, Random.Range(0.8f, 2f), ring.y * 0.2f),
                    0.25f + (Random.value * 0.8f), Random.Range(1.2f, 1.9f), puff * Random.Range(0.6f, 0.9f), 0.9f, 0f);
            }

            glow = gameObject.AddComponent<Light>();
            glow.color = new Color(1f, 0.45f, 0.1f);
            glow.range = 7f + (scale * 2f);
            glow.intensity = 6f;
            Step(0f);
        }

        private int Skin(Color color, int queue)
        {
            skins.Add(NecroVfx.Dot(color, queue));
            tints.Add(color);
            return skins.Count - 1;
        }

        private void Add(int skin, Vector3 at, Vector3 speed, float born, float span, float size, float grow, float fall)
        {
            // Each bit owns a material copy so it can fade on its own.
            Material own = new Material(skins[skin]);
            Bit bit = new Bit { Skin = skin, Speed = speed, Born = born, Span = span, Size = size, Grow = grow, Fall = fall };
            bit.Body = SoftSprite.Shared(transform, own, size);
            bit.Body.localPosition = at;
            bit.Body.gameObject.SetActive(born <= 0f);
            bits.Add(bit);
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= Life)
            {
                Destroy(gameObject);
                return;
            }

            Step(Time.deltaTime);
        }

        private void Step(float dt)
        {
            for (int i = 0; i < bits.Count; i++)
            {
                Bit bit = bits[i];
                float t = (age - bit.Born) / bit.Span;
                bool on = t >= 0f && t < 1f;
                if (bit.Body.gameObject.activeSelf != on)
                {
                    bit.Body.gameObject.SetActive(on);
                }

                if (!on)
                {
                    continue;
                }

                bit.Speed += Vector3.down * (bit.Fall * dt);
                bit.Body.localPosition += bit.Speed * dt;
                bit.Body.localScale = Vector3.one * (bit.Size * Mathf.Max(0.1f, 1f + (bit.Grow * t)));
                Color color = tints[bit.Skin];
                color.a *= t < 0.5f ? 1f : (1f - t) * 2f;
                bit.Body.GetComponent<MeshRenderer>().sharedMaterial.color = color;
                SoftSprite.Face(bit.Body);
            }

            float fade = Mathf.Clamp01(1f - (age / 2f));
            glow.intensity = 6f * fade * (0.85f + (0.15f * Mathf.Sin(age * 37f)));
        }

        private void OnDestroy()
        {
            for (int i = 0; i < bits.Count; i++)
            {
                if (bits[i].Body != null)
                {
                    Destroy(bits[i].Body.GetComponent<MeshRenderer>().sharedMaterial);
                }
            }

            for (int i = 0; i < skins.Count; i++)
            {
                Destroy(skins[i]);
            }
        }

        // A deep thump followed by a crackling roar that dies away.
        private static AudioClip Boom()
        {
            if (boom == null)
            {
                System.Random random = new System.Random(63);
                float low = 0f;
                boom = ArcaneSounds.Make("vc_cremation_boom", 2.2f, t =>
                {
                    float noise = ((float)random.NextDouble() * 2f) - 1f;
                    low += (noise - low) * 0.08f;
                    float thump = Mathf.Sin(Mathf.PI * 2f * ((70f * t) - (12f * t * t))) * 0.7f * Mathf.Exp(-t * 4f);
                    float roar = low * 2.4f * Mathf.Exp(-t * 1.6f) * Mathf.Clamp01(t / 0.03f);
                    float crackle = random.NextDouble() < 0.004 ? noise * 0.8f * Mathf.Exp(-t * 1.2f) : 0f;
                    return (thump + roar + crackle) * Mathf.Clamp01((2.2f - t) / 0.3f);
                });
            }

            return boom;
        }
    }

    // The heap left behind: an uneven mound of ash with glowing embers and a thin wisp of smoke. Whatever the
    // creature wore rests on top. After 30 seconds it has sunk into the ground and is gone.
    internal sealed class CremationAsh : MonoBehaviour
    {
        private const float Life = 30f;
        private const float SinkAt = 25f;
        private const int Segments = 24;
        private const int Rings = 5;
        // The heap, its embers, and its smoke against the creature's size. Gear resting on it keeps its own size.
        private const float Shrink = 0.5f;

        private readonly List<Material> materials = new List<Material>();
        private readonly List<Transform> embers = new List<Transform>();
        private readonly List<Transform> wisp = new List<Transform>();
        private Material emberSkin;
        private Material smokeSkin;
        private Mesh mound;
        private Vector3 ground;
        private float radius;
        private float height;
        private float age;

        internal static CremationAsh Show(Vector3 feet, float width, float tall, float yaw)
        {
            GameObject go = new GameObject("vc-cremation-ash");
            CremationAsh ash = go.AddComponent<CremationAsh>();
            ash.radius = Shrink * Mathf.Clamp(Mathf.Max(width * 0.55f, tall * 0.3f), 0.3f, 3f);
            ash.height = ash.radius * 0.38f;
            ash.ground = Floor(feet);
            go.transform.position = ash.ground;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            ash.Build(new System.Random(Mathf.RoundToInt((feet.x * 31f) + (feet.z * 17f))));
            return ash;
        }

        private static Vector3 Floor(Vector3 feet)
        {
            RaycastHit[] hits = Physics.RaycastAll(feet + Vector3.up, Vector3.down, 30f);
            float best = float.MinValue;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c != null && !c.isTrigger && c.GetComponentInParent<Character>() == null && c.GetComponentInParent<ItemDrop>() == null
                    && c.attachedRigidbody == null && hits[i].point.y > best)
                {
                    best = hits[i].point.y;
                }
            }

            return best > float.MinValue ? new Vector3(feet.x, best, feet.z) : feet;
        }

        private void Build(System.Random random)
        {
            List<Vector3> points = new List<Vector3>();
            List<Color> colors = new List<Color>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();
            float[] lobes = new float[Segments];
            for (int s = 0; s < Segments; s++)
            {
                lobes[s] = 0.75f + ((float)random.NextDouble() * 0.45f);
            }

            points.Add(new Vector3(0f, height, 0f));
            colors.Add(new Color(0.24f, 0.22f, 0.21f, 1f));
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int r = 1; r <= Rings; r++)
            {
                float out01 = r / (float)Rings;
                for (int s = 0; s < Segments; s++)
                {
                    float angle = s * Mathf.PI * 2f / Segments;
                    float reach = radius * out01 * Mathf.Lerp(1f, lobes[s], out01);
                    float rough = r == Rings ? 0f : ((float)random.NextDouble() - 0.5f) * height * 0.3f;
                    float y = r == Rings ? 0.01f : (height * (1f - (out01 * out01))) + rough + 0.01f;
                    points.Add(new Vector3(Mathf.Cos(angle) * reach, y, Mathf.Sin(angle) * reach));
                    float shade = 0.07f + ((float)random.NextDouble() * 0.2f);
                    colors.Add(new Color(shade * 1.08f, shade, shade * 0.95f, 1f));
                    uvs.Add(new Vector2(0.5f, 0.5f));
                }
            }

            for (int s = 0; s < Segments; s++)
            {
                triangles.Add(0);
                triangles.Add(1 + ((s + 1) % Segments));
                triangles.Add(1 + s);
                for (int r = 0; r < Rings - 1; r++)
                {
                    int a = 1 + (r * Segments) + s;
                    int b = 1 + (r * Segments) + ((s + 1) % Segments);
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(a + Segments);
                    triangles.Add(b);
                    triangles.Add(b + Segments);
                    triangles.Add(a + Segments);
                }
            }

            mound = new Mesh();
            mound.SetVertices(points);
            mound.SetColors(colors);
            mound.SetUVs(0, uvs);
            mound.SetTriangles(triangles, 0);
            mound.RecalculateNormals();
            mound.RecalculateBounds();

            Shader shader = Shader.Find("Particles/Standard Unlit");
            Material skin = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
            skin.mainTexture = Texture2D.whiteTexture;
            materials.Add(skin);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mound;
            MeshRenderer renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = skin;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            emberSkin = NecroVfx.Dot(new Color(1f, 0.4f, 0.05f, 1f), 3010);
            smokeSkin = NecroVfx.Dot(new Color(0.25f, 0.23f, 0.22f, 0.3f), 3000);
            materials.Add(emberSkin);
            materials.Add(smokeSkin);
            int count = 14 + Mathf.RoundToInt(radius * 14f);
            for (int i = 0; i < count; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float out01 = (float)random.NextDouble() * 0.75f;
                Transform ember = SoftSprite.Shared(transform, emberSkin, 0.05f * Shrink);
                ember.localPosition = new Vector3(Mathf.Cos(angle) * radius * out01, (height * (1f - (out01 * out01))) + (0.04f * Shrink), Mathf.Sin(angle) * radius * out01);
                embers.Add(ember);
            }

            for (int i = 0; i < 8; i++)
            {
                wisp.Add(SoftSprite.Shared(transform, smokeSkin, 0.1f * Shrink));
            }
        }

        // Sets a piece of the creature's gear on top of the heap, tipped a little to one side.
        internal void Rest(GameObject prop, Quaternion upright)
        {
            if (prop == null)
            {
                return;
            }

            prop.transform.rotation = Quaternion.AngleAxis(17f, transform.forward) * Quaternion.AngleAxis(-9f, transform.right) * upright;
            prop.transform.position = ground;
            Renderer[] renderers = prop.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }

                Vector3 seat = ground + (Vector3.up * (height - (bounds.size.y * 0.12f)));
                prop.transform.position += seat - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            }

            prop.transform.SetParent(transform, true);
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= Life)
            {
                Destroy(gameObject);
                return;
            }

            // The whole heap, gear included, settles into the ground and narrows away at the end.
            float sink = Mathf.Clamp01((age - SinkAt) / (Life - SinkAt));
            transform.position = ground + (Vector3.down * (sink * (height + 0.6f)));
            transform.localScale = Vector3.one * (1f - (0.35f * sink));

            float heat = Mathf.Clamp01(1f - (age / SinkAt));
            emberSkin.color = new Color(1f, 0.25f + (0.3f * heat), 0.05f, (0.25f + (0.75f * heat)) * (1f - sink));
            for (int i = 0; i < embers.Count; i++)
            {
                embers[i].localScale = Vector3.one * (Shrink * (0.03f + (0.05f * Mathf.PerlinNoise(i * 3.7f, age * 2f))));
                SoftSprite.Face(embers[i]);
            }

            smokeSkin.color = new Color(0.25f, 0.23f, 0.22f, 0.3f * (1f - sink));
            for (int i = 0; i < wisp.Count; i++)
            {
                float t = Mathf.Repeat((age * 0.3f) + (i / (float)wisp.Count), 1f);
                wisp[i].localPosition = new Vector3(Mathf.Sin((age * 1.3f) + (t * 5f)) * 0.15f * Shrink * t, height + (t * (Shrink + radius)), 0f);
                wisp[i].localScale = Vector3.one * ((0.12f * Shrink) + (t * radius * 0.6f)) * Mathf.Sin(t * Mathf.PI);
                SoftSprite.Face(wisp[i]);
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < materials.Count; i++)
            {
                Destroy(materials[i]);
            }

            if (mound != null)
            {
                Destroy(mound);
            }
        }
    }
}
