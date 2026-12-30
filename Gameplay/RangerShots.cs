using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Ranger Ricochet (level 60) and the ground-targeted Volley (level 72, button id arrowrain).
    /// Ricochet: an arrow that hits a foe bounces to the nearest other foe within 8 m for 60% of that arrow's damage,
    /// and on to a third foe for 60% of the second hit when bow skill is at least 50 and Ranger level is at least 70.
    /// Volley: arrows rain down on the aimed ground point within 6 m, striking every 0.5 s.
    /// The rain uses alternating 2 and 1 arrows of the fired type per strike, 3 arrows per second, and stops early when that type runs out.
    /// Duration is 3 s + 2.5 x (level - 72) / 8 + 2.5 x bow skill / 100, from 3 s at level 72 and bow 0 to 8 s at level 80 and bow 100.
    /// </summary>
    internal static class RangerShots
    {
        /// <summary>Distance in meters a Ricochet bounce can reach.</summary>
        public const float RicochetRange = 8f;

        /// <summary>Share of the previous hit each Ricochet bounce deals.</summary>
        public const float RicochetShare = 0.6f;

        /// <summary>Bow skill needed, with Ranger level 70, for a third Ricochet target.</summary>
        public const float ThirdTargetBow = 50f;

        /// <summary>Ranger level needed, with bow skill 50, for a third Ricochet target.</summary>
        public const int ThirdTargetLevel = 70;

        private const float VolleyRadius = 6f;
        private const float VolleyReach = 40f;
        private const float VolleyInterval = 0.5f;
        private const string VolleyRpc = "VC_ArrowRain";
        private const string VolleyTrackedRpc = "VC_ArrowRainTracked";
        private const string VolleyStopRpc = "VC_ArrowRainStop";
        private static ZRoutedRpc listening;
        internal static readonly Dictionary<string, ArrowRainVisual> VolleyVisuals = new Dictionary<string, ArrowRainVisual>();
        private static Player firingPlayer;
        private static ItemDrop.ItemData firingWeapon;
        private static ItemDrop.ItemData firingAmmo;

        /// <summary>
        /// Registers the Volley visual message once the routed RPC system exists.
        /// </summary>
        public static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<Vector3, float>(VolleyRpc, OnVolleyVisual);
            listening.Register<string, Vector3, float>(VolleyTrackedRpc, OnTrackedVolleyVisual);
            listening.Register<string>(VolleyStopRpc, OnVolleyStop);
        }

        internal static void CaptureFiringAmmo(Player player, ItemDrop.ItemData weapon, ItemDrop.ItemData ammo)
        {
            firingPlayer = player;
            firingWeapon = weapon;
            firingAmmo = ammo;
        }

        internal static void ClearFiringAmmo()
        {
            firingPlayer = null;
            firingWeapon = null;
            firingAmmo = null;
        }

        /// <summary>
        /// Bounces a Ricochet arrow from the foe it hit to nearby foes.
        /// </summary>
        /// <param name="projectile">The arrow that hit.</param>
        /// <param name="player">The ranger who fired.</param>
        /// <param name="target">The foe the arrow hit.</param>
        public static void Ricochet(Projectile projectile, Player player, Character target)
        {
            if (projectile == null || player == null || target == null)
            {
                return;
            }

            float damage = projectile.m_damage.m_pierce + projectile.m_damage.m_blunt + projectile.m_damage.m_damage;
            if (damage <= 0f)
            {
                return;
            }

            bool blunt = projectile.m_damage.m_blunt > projectile.m_damage.m_pierce;
            int bounces = BowLevel(player) >= ThirdTargetBow && Progress.GetLevel(player) >= ThirdTargetLevel ? 2 : 1;
            HashSet<Character> hit = new HashSet<Character>();
            hit.Add(target);
            Character from = target;
            for (int i = 0; i < bounces; i++)
            {
                Character next = NearestFoe(from.GetCenterPoint(), player, hit);
                if (next == null)
                {
                    return;
                }

                damage *= RicochetShare;
                hit.Add(next);
                HitData hitData = new HitData();
                HitData.DamageTypes types = hitData.m_damage;
                if (blunt)
                {
                    types.m_blunt = damage;
                }
                else
                {
                    types.m_pierce = damage;
                }

                hitData.m_damage = types;
                hitData.m_point = next.GetCenterPoint();
                hitData.m_dir = (next.GetCenterPoint() - from.GetCenterPoint()).normalized;
                hitData.m_skill = Skills.SkillType.Bows;
                hitData.SetAttacker(player);
                next.Damage(hitData);
                EffectVisuals.ShowShot(from.GetCenterPoint(), next.GetCenterPoint(), "pierce", false);
                EffectVisuals.Flash(next.GetCenterPoint(), "pierce", 3f);
                from = next;
            }
        }

        private static Character NearestFoe(Vector3 at, Player player, HashSet<Character> exclude)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            foreach (Character c in Character.GetAllCharacters())
            {
                if (c == null || exclude.Contains(c) || !RangerKit.IsFoe(c))
                {
                    continue;
                }

                float d = Vector3.Distance(at, c.GetCenterPoint());
                if (d <= RicochetRange && d < bestDistance)
                {
                    bestDistance = d;
                    best = c;
                }
            }

            return best;
        }

        /// <summary>
        /// The player's bow skill level.
        /// </summary>
        /// <param name="player">The player whose bow skill is read. Null reads as 0.</param>
        /// <returns>The bow skill, from 0 to 100.</returns>
        public static float BowLevel(Player player)
        {
            if (player == null || player.GetSkills() == null)
            {
                return 0f;
            }

            return Mathf.Clamp(player.GetSkills().GetSkillLevel(Skills.SkillType.Bows), 0f, 100f);
        }

        /// <summary>
        /// How long the level 72 Volley rains arrows: 3 s plus up to 2.5 s from Ranger level 72 to 80, plus up to 2.5 s from bow skill.
        /// </summary>
        /// <param name="player">The ranger casting Volley.</param>
        /// <returns>The duration in seconds, from 3 to 8.</returns>
        public static float VolleyDuration(Player player)
        {
            float level = player != null ? Mathf.Clamp(Progress.GetLevel(player), 0, 80) : 0;
            float levelShare = Mathf.Clamp01((level - 72f) / 8f);
            float bowShare = BowLevel(player) / 100f;
            return 3f + (2.5f * levelShare) + (2.5f * bowShare);
        }

        private static Player volleyOwner;
        private static SkillDef volleySkill;
        private static bool markerValid;
        private static Vector3 markerPoint;
        private static GameObject marker;

        /// <summary>
        /// Primes the level 72 Volley instead of raining arrows right away. A target ring appears on the ground
        /// under the crosshair for the local player, and the rain starts where the ring is when the next bow shot is loosed.
        /// </summary>
        /// <param name="player">The ranger casting Volley.</param>
        /// <param name="skill">The Volley skill row.</param>
        /// <returns>True when Volley was primed.</returns>
        public static bool PrimeVolley(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return false;
            }

            volleyOwner = player;
            volleySkill = skill;
            SkillCast.ArmVolley(player, skill);
            TickVolleyMarker();
            return true;
        }

        /// <summary>
        /// Moves the local Volley target ring to the ground under the crosshair every frame, and hides it when
        /// Volley is no longer primed, its 180 s primed window ends, the bow is put away, or the aim is not on ground within 40 m.
        /// </summary>
        public static void TickVolleyMarker()
        {
            Player player = Player.m_localPlayer;
            if (player == null || volleyOwner != player || volleySkill == null || !SkillCast.NockHas(player, "arrowrain") || !Statuses.Has(player, "vc_nock"))
            {
                ClearVolley();
                return;
            }

            if (!HoldingBowNow(player) || player.IsDead())
            {
                HideMarker();
                return;
            }

            Vector3 point;
            Vector3 normal;
            if (!GroundPoint(player, out point, out normal))
            {
                HideMarker();
                return;
            }

            markerValid = true;
            markerPoint = point;
            ShowMarker(point, normal);
        }

        /// <summary>
        /// Starts the primed Volley rain at the target ring's position when the primed bow shot is loosed.
        /// </summary>
        /// <param name="player">The player who loosed the shot.</param>
        /// <param name="weapon">The weapon that fired. Only a bow releases Volley.</param>
        /// <param name="primed">True when Volley was stacked on the shot before it was consumed.</param>
        public static void ReleaseVolley(Player player, ItemDrop.ItemData weapon, bool primed)
        {
            if (!primed || player == null || weapon == null || weapon.m_shared == null)
            {
                return;
            }

            if (weapon.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Bow && weapon.m_shared.m_skillType != Skills.SkillType.Bows && weapon.m_shared.m_skillType != Skills.SkillType.Crossbows)
            {
                return;
            }

            SkillDef skill = volleySkill;
            bool havePoint = markerValid && volleyOwner == player;
            Vector3 point = markerPoint;
            if (volleyOwner == player)
            {
                ClearVolley();
            }

            if (skill == null)
            {
                return;
            }

            if (!havePoint)
            {
                Vector3 normal;
                if (!GroundPoint(player, out point, out normal))
                {
                    // Looking at the sky or beyond range sends the volley to the farthest point ahead.
                    Vector3 forward = player.GetLookDir();
                    forward.y = 0f;
                    if (forward.sqrMagnitude < 0.001f)
                    {
                        forward = player.transform.forward;
                        forward.y = 0f;
                    }

                    forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
                    point = player.transform.position + (forward * (VolleyReach - 1f));
                    int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece", "Default_small", "vehicle");
                    RaycastHit ground;
                    if (Physics.Raycast(point + (Vector3.up * 30f), Vector3.down, out ground, 100f, mask, QueryTriggerInteraction.Ignore))
                    {
                        point.y = ground.point.y;
                    }
                    else
                    {
                        float terrain;
                        if (ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(point, out terrain))
                        {
                            point.y = terrain;
                        }
                    }
                }
            }

            StartVolley(player, skill, point);
        }

        private static bool HoldingBowNow(Player player)
        {
            ItemDrop.ItemData weapon = player.GetCurrentWeapon();
            if (weapon == null || weapon.m_shared == null)
            {
                return false;
            }

            return weapon.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Bow || weapon.m_shared.m_skillType == Skills.SkillType.Bows || weapon.m_shared.m_skillType == Skills.SkillType.Crossbows;
        }

        private static void ClearVolley()
        {
            volleyOwner = null;
            volleySkill = null;
            markerValid = false;
            HideMarker();
        }

        private static void HideMarker()
        {
            if (marker != null)
            {
                marker.SetActive(false);
            }
        }

        private static void ShowMarker(Vector3 point, Vector3 normal)
        {
            if (marker == null)
            {
                marker = VolleyMarker.Create();
            }

            if (marker == null)
            {
                return;
            }

            marker.SetActive(true);
            if (normal.sqrMagnitude < 0.01f)
            {
                normal = Vector3.up;
            }

            marker.transform.position = point + (normal.normalized * 0.06f);
            marker.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal.normalized);
        }

        /// <summary>
        /// Starts the level 72 Volley rain at a ground point. The rain is shown on every client.
        /// </summary>
        /// <param name="player">The ranger whose Volley rains down.</param>
        /// <param name="skill">The Volley skill row.</param>
        /// <param name="point">The ground point at the center of the rain.</param>
        public static void StartVolley(Player player, SkillDef skill, Vector3 point)
        {
            if (player == null || skill == null)
            {
                return;
            }

            bool captured = firingPlayer != null && firingPlayer == player;
            ItemDrop.ItemData weapon = captured ? firingWeapon : player.GetCurrentWeapon();
            ItemDrop.ItemData ammo = captured ? firingAmmo : player.GetAmmoItem();
            float duration = VolleyDuration(player);
            float damage = skill.A * SkillMath.Power(player) * SkillMath.Growth(player);
            ArrowRain rain = new GameObject("vc-arrow-rain").AddComponent<ArrowRain>();
            rain.Owner = player;
            rain.Center = point;
            rain.Damage = damage;
            rain.Duration = duration;
            rain.Ammo = ammo;
            rain.Weapon = weapon;
            rain.Id = System.Guid.NewGuid().ToString("N");

            Register();
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, VolleyTrackedRpc, rain.Id, point, duration);
            }
            else
            {
                ArrowRainVisual.Spawn(point, duration, rain.Id, 0L);
            }

            EffectVisuals.Say(player, "Volley!");
        }

        private static bool GroundPoint(Player player, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.up;
            Camera cam = Camera.main;
            Ray ray = cam != null ? cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)) : new Ray(player.GetEyePoint(), player.GetLookDir());
            int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece", "Default_small", "vehicle");
            RaycastHit seen;
            if (!Physics.Raycast(ray, out seen, VolleyReach + 10f, mask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            if (Vector3.Distance(player.transform.position, seen.point) > VolleyReach)
            {
                return false;
            }

            point = seen.point;
            normal = seen.normal;
            return true;
        }

        private static void OnTrackedVolleyVisual(long sender, string id, Vector3 point, float duration)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            ArrowRainVisual.Spawn(point, duration, id, sender);
        }

        private static void OnVolleyStop(long sender, string id)
        {
            ArrowRainVisual visual;
            if (id != null && VolleyVisuals.TryGetValue(id, out visual) && visual != null && visual.Sender == sender)
            {
                visual.StopRain();
            }
        }

        private static void OnVolleyVisual(long sender, Vector3 point, float duration)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            ArrowRainVisual.Spawn(point, duration);
        }

        /// <summary>
        /// Deals the Volley's pierce damage on the caster's client while the rain lasts.
        /// </summary>
        internal sealed class ArrowRain : MonoBehaviour
        {
            public Player Owner;
            public Vector3 Center;
            public float Damage;
            public float Duration;
            public ItemDrop.ItemData Ammo;
            public ItemDrop.ItemData Weapon;
            public string Id;
            private float age;
            private float next;
            private int strikes;
            private int paid;
            private bool stopped;

            private void StopEarly()
            {
                stopped = true;
                if (ZRoutedRpc.instance != null && Id != null)
                {
                    ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, VolleyStopRpc, Id);
                }
                else
                {
                    ArrowRainVisual visual;
                    if (Id != null && VolleyVisuals.TryGetValue(Id, out visual) && visual != null)
                    {
                        visual.StopRain();
                    }
                }

                Destroy(gameObject);
            }

            private void Update()
            {
                if (stopped)
                {
                    return;
                }

                if (Owner == null || Owner.IsDead())
                {
                    Destroy(gameObject);
                    return;
                }

                age += Time.deltaTime;
                if (Time.time >= next)
                {
                    next = Time.time + VolleyInterval;
                    float covered = Mathf.Min(Duration, (strikes + 1) * VolleyInterval);
                    strikes++;
                    // 1.5 arrows per half-second strike: take 2, then 1, so every full second takes 3.
                    int due = Mathf.FloorToInt((covered * 3f) + 0.5f + 0.0001f);
                    int need = Mathf.Max(0, due - paid);
                    int taken = 0;
                    for (int i = 0; i < need; i++)
                    {
                        if (!ArrowRecovery.TakeAmmo(Owner, Weapon, Ammo))
                        {
                            break;
                        }

                        taken++;
                    }

                    paid += taken;
                    if ((need > 0 && taken == 0) || (need == 0 && !ArrowRecovery.HasAmmo(Owner, Ammo)))
                    {
                        StopEarly();
                        return;
                    }

                    bool exhausted = taken < need;
                    foreach (Character c in Character.GetAllCharacters())
                    {
                        if (c == null || !RangerKit.IsFoe(c))
                        {
                            continue;
                        }

                        Vector3 d = c.transform.position - Center;
                        float flat = new Vector2(d.x, d.z).magnitude;
                        if (flat > VolleyRadius || Mathf.Abs(d.y) > 6f)
                        {
                            continue;
                        }

                        HitData hit = new HitData();
                        HitData.DamageTypes types = hit.m_damage;
                        types.m_pierce = Damage;
                        hit.m_damage = types;
                        hit.m_point = c.GetCenterPoint();
                        hit.m_dir = Vector3.down;
                        hit.m_skill = Skills.SkillType.Bows;
                        hit.SetAttacker(Owner);
                        c.Damage(hit);
                    }

                    int total = Mathf.FloorToInt((Duration * 3f) + 0.5f + 0.0001f);
                    if (exhausted || (paid < total && age < Duration && !ArrowRecovery.HasAmmo(Owner, Ammo)))
                    {
                        StopEarly();
                        return;
                    }
                }

                if (age >= Duration)
                {
                    // Account for a final fractional part of the rain when frame timing skipped its strike.
                    int expected = Mathf.FloorToInt((Duration * 3f) + 0.5f + 0.0001f);
                    while (paid < expected && ArrowRecovery.TakeAmmo(Owner, Weapon, Ammo))
                    {
                        paid++;
                    }

                    Destroy(gameObject);
                }
            }
        }
    }

    /// <summary>
    /// Falling arrow streaks over a Volley area, shown on every client.
    /// </summary>
    internal sealed class ArrowRainVisual : MonoBehaviour
    {
        private float duration;
        private float age;
        private float next;
        private string id;
        private bool stopped;

        /// <summary>The network peer that started this Volley.</summary>
        internal long Sender;

        /// <summary>
        /// Starts the falling arrows over a point.
        /// </summary>
        /// <param name="point">The ground point at the center of the Volley.</param>
        /// <param name="duration">Seconds the arrows keep falling.</param>
        internal static void Spawn(Vector3 point, float duration)
        {
            Spawn(point, duration, null, 0L);
        }

        /// <summary>
        /// Starts the falling arrows over a point and tracks them so the rain can stop early.
        /// </summary>
        /// <param name="point">The ground point at the center of the Volley.</param>
        /// <param name="duration">Seconds the arrows keep falling.</param>
        /// <param name="id">The identifier shared by the Volley and its visual.</param>
        /// <param name="sender">The network peer that started the Volley.</param>
        internal static void Spawn(Vector3 point, float duration, string id, long sender)
        {
            GameObject go = new GameObject("vc-arrow-rain-visual");
            go.transform.position = point;
            ArrowRainVisual visual = go.AddComponent<ArrowRainVisual>();
            visual.duration = duration;
            visual.id = id;
            visual.Sender = sender;
            if (id != null)
            {
                RangerShots.VolleyVisuals[id] = visual;
            }
        }

        /// <summary>
        /// Stops new falling arrows when the Volley runs out of ammo. Arrows already falling still land.
        /// </summary>
        internal void StopRain()
        {
            stopped = true;
            duration = Mathf.Min(duration, age);
        }

        private void OnDestroy()
        {
            ArrowRainVisual visual;
            if (id != null && RangerShots.VolleyVisuals.TryGetValue(id, out visual) && ReferenceEquals(visual, this))
            {
                RangerShots.VolleyVisuals.Remove(id);
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (!stopped && age <= duration && Time.time >= next)
            {
                next = Time.time + 0.06f;
                Vector2 circle = Random.insideUnitCircle * 6f;
                Vector3 top = transform.position + new Vector3(circle.x, 16f, circle.y);
                GameObject streak = GameObject.CreatePrimitive(PrimitiveType.Cube);
                streak.name = "vc-rain-arrow";
                Collider col = streak.GetComponent<Collider>();
                if (col != null)
                {
                    Destroy(col);
                }

                streak.transform.position = top;
                streak.transform.localScale = new Vector3(0.04f, 0.9f, 0.04f);
                streak.transform.rotation = Quaternion.Euler(Random.Range(-6f, 6f), 0f, Random.Range(-6f, 6f));
                Renderer renderer = streak.GetComponent<Renderer>();
                Material material = DivineSmiteStrike.GlowMaterial();
                if (renderer != null && material != null)
                {
                    renderer.sharedMaterial = material;
                    renderer.sharedMaterial.color = new Color(0.95f, 0.9f, 0.7f, 1f);
                }

                FallingArrow fall = streak.AddComponent<FallingArrow>();
                fall.Ground = transform.position.y;
            }

            if (age > duration + 2f)
            {
                Destroy(gameObject);
            }
        }
    }

    /// <summary>
    /// One falling Volley arrow streak.
    /// </summary>
    internal sealed class FallingArrow : MonoBehaviour
    {
        /// <summary>Height of the ground the arrow falls toward.</summary>
        public float Ground;

        private void Update()
        {
            transform.position += Vector3.down * 32f * Time.deltaTime;
            if (transform.position.y <= Ground + 0.3f)
            {
                Destroy(gameObject);
            }
        }
    }

    /// <summary>
    /// Releases a primed level 72 Volley when the bow shot it is stacked on is loosed.
    /// </summary>
    [HarmonyPatch(typeof(SkillCast), nameof(SkillCast.BakeArrow))]
    public static class VolleyReleasePatch
    {
        /// <summary>
        /// Notes whether Volley is stacked on this shot before the primed shots are consumed.
        /// </summary>
        /// <param name="player">The player firing. Null primes nothing.</param>
        /// <param name="__state">True when Volley was stacked on the shot.</param>
        public static void Prefix(Player player, out bool __state)
        {
            __state = player != null && SkillCast.NockHas(player, "arrowrain") && Statuses.Has(player, "vc_nock");
        }

        /// <summary>
        /// Starts the Volley rain at the target ring after the shot is baked.
        /// </summary>
        /// <param name="player">The player who fired.</param>
        /// <param name="weapon">The weapon that fired. Only a bow releases Volley.</param>
        /// <param name="__state">True when the prefix saw Volley stacked on the shot.</param>
        public static void Postfix(Player player, ItemDrop.ItemData weapon, bool __state)
        {
            RangerShots.ReleaseVolley(player, weapon, __state);
        }
    }

    /// <summary>
    /// Local target ring on the ground for a primed level 72 Volley. Only the aiming player sees it.
    /// </summary>
    internal static class VolleyMarker
    {
        private const int Points = 48;

        /// <summary>
        /// Builds the bullseye: an outer ring at the 6 m Volley radius, an inner ring, and a center dot.
        /// </summary>
        /// <returns>The marker object, inactive until placed.</returns>
        internal static GameObject Create()
        {
            Material material = DivineSmiteStrike.GlowMaterial();
            if (material == null)
            {
                return null;
            }

            material.color = new Color(1f, 0.82f, 0.3f, 0.9f);
            GameObject root = new GameObject("vc-volley-marker");
            Ring(root, material, 6f, 0.16f);
            Ring(root, material, 3f, 0.1f);
            Ring(root, material, 0.45f, 0.3f);
            root.SetActive(false);
            return root;
        }

        private static void Ring(GameObject root, Material material, float radius, float width)
        {
            GameObject go = new GameObject("ring");
            go.transform.SetParent(root.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.sharedMaterial = material;
            line.positionCount = Points;
            line.widthMultiplier = width;
            line.startColor = material.color;
            line.endColor = material.color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            for (int i = 0; i < Points; i++)
            {
                float a = (i / (float)Points) * Mathf.PI * 2f;
                line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
        }
    }
}
