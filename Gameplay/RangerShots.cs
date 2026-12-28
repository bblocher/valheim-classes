using System.Collections.Generic;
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
        private static ZRoutedRpc listening;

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

        /// <summary>
        /// Starts the level 72 Volley at the ground point under the crosshair, up to 40 m away.
        /// </summary>
        /// <param name="player">The ranger casting Volley.</param>
        /// <param name="skill">The Volley skill row.</param>
        /// <returns>True when the Volley started.</returns>
        public static bool StartVolley(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return false;
            }

            Vector3 point;
            if (!GroundPoint(player, out point))
            {
                EffectVisuals.Say(player, "Aim at the ground within 40 m.");
                return false;
            }

            float duration = VolleyDuration(player);
            float damage = skill.A * SkillMath.Power(player) * SkillMath.Growth(player);
            ArrowRain rain = new GameObject("vc-arrow-rain").AddComponent<ArrowRain>();
            rain.Owner = player;
            rain.Center = point;
            rain.Damage = damage;
            rain.Duration = duration;

            Register();
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, VolleyRpc, point, duration);
            }
            else
            {
                ArrowRainVisual.Spawn(point, duration);
            }

            EffectVisuals.Say(player, "Volley!");
            return true;
        }

        private static bool GroundPoint(Player player, out Vector3 point)
        {
            point = Vector3.zero;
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
            return true;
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
            private float age;
            private float next;

            private void Update()
            {
                if (Owner == null || Owner.IsDead())
                {
                    Destroy(gameObject);
                    return;
                }

                age += Time.deltaTime;
                if (Time.time >= next)
                {
                    next = Time.time + VolleyInterval;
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
                }

                if (age >= Duration)
                {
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

        /// <summary>
        /// Starts the falling arrows over a point.
        /// </summary>
        /// <param name="point">The ground point at the center of the Volley.</param>
        /// <param name="duration">Seconds the arrows keep falling.</param>
        internal static void Spawn(Vector3 point, float duration)
        {
            GameObject go = new GameObject("vc-arrow-rain-visual");
            go.transform.position = point;
            ArrowRainVisual visual = go.AddComponent<ArrowRainVisual>();
            visual.duration = duration;
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age <= duration && Time.time >= next)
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
}
