using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Druid's level 66 to 76 spells: Solar Flare, Cyclone, Tranquility, Earthquake, and Wild Stampede.
    /// Every client keeps the same effect. The caster's client deals the damage, the client that moves a foe
    /// pulls, throws, and slows it, and each client heals the friends it owns.
    /// </summary>
    internal static class WildSpells
    {
        internal const string Solar = "solar";
        internal const string Cyclone = "cyclone";
        internal const string Tranquility = "tranquility";
        internal const string Quake = "quake";
        internal const string Stampede = "stampede";

        internal const float SolarStrike = 0.55f;
        internal const float LaneHalfWidth = 2.8f;
        internal const float HerdSpeed = 14f;
        internal const float HerdBack = 4f;
        internal const float HerdDelay = 0.2f;

        private const string Rpc = "VC_Wild";
        private const float Above = 6f;
        private const float Below = 6f;
        private const float NightBonus = 1.5f;

        private sealed class Cast_
        {
            public string Op;
            public SkillDef Skill;
            public long Caster;
            public Vector3 Center;
            public Vector3 Forward;
            public float Radius;
            public float Seconds;
            public float Amount;
            public float Stamina;
            public float Control;
            public float Born;
            public int Pulses;
            public bool Tossed;
            public readonly HashSet<Character> Hit = new HashSet<Character>();
            public readonly HashSet<Character> Moved = new HashSet<Character>();
        }

        private static readonly List<Cast_> live = new List<Cast_>();
        private static ZRoutedRpc listening;

        /// <summary>
        /// Whether this row is one of the five high level Druid spells.
        /// </summary>
        /// <param name="skill">The catalog row.</param>
        /// <returns>True for Solar Flare, Cyclone, Tranquility, Earthquake, and Wild Stampede.</returns>
        internal static bool Is(SkillDef skill)
        {
            if (skill == null || skill.ClassId != "druid")
            {
                return false;
            }

            string op = skill.Op;
            return op == Solar || op == Cyclone || op == Tranquility || op == Quake || op == Stampede;
        }

        /// <summary>
        /// How long the effect acts and shows.
        /// </summary>
        /// <param name="op">The spell.</param>
        /// <param name="radius">The radius, or the lane length of Wild Stampede.</param>
        /// <returns>The duration in seconds.</returns>
        internal static float Seconds(string op, float radius)
        {
            switch (op)
            {
                case Solar:
                    return 3f;
                case Tranquility:
                    return 10f;
                case Stampede:
                    return ((radius + HerdBack) / HerdSpeed) + 1.2f;
                default:
                    return 5f;
            }
        }

        /// <summary>
        /// Registers the message that shares a cast with every client, once for each world joined.
        /// </summary>
        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            live.Clear();
            listening.Register<ZPackage>(Rpc, OnCast);
        }

        /// <summary>
        /// Sends a cast to every client.
        /// </summary>
        /// <param name="player">The local Druid who cast it.</param>
        /// <param name="skill">The spell.</param>
        /// <param name="center">The aimed ground point, or where the herd starts.</param>
        /// <param name="forward">The flat direction the caster faces.</param>
        /// <param name="radius">The radius, or the lane length of Wild Stampede.</param>
        /// <param name="amount">Damage or healing for each hit or pulse.</param>
        /// <param name="stamina">Stamina restored each pulse.</param>
        /// <param name="control">The Nature multiplier on how long staggers and slows last.</param>
        internal static void Send(Player player, SkillDef skill, Vector3 center, Vector3 forward, float radius, float amount, float stamina, float control)
        {
            ZPackage package = new ZPackage();
            package.Write(skill.Id);
            package.Write(player.GetPlayerID());
            package.Write(center);
            package.Write(forward);
            package.Write(radius);
            package.Write(amount);
            package.Write(stamina);
            package.Write(control);
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, package);
            }
        }

        private static void OnCast(long sender, ZPackage package)
        {
            SkillDef skill = SkillCatalog.Find(package.ReadString());
            Cast_ cast = new Cast_();
            cast.Caster = package.ReadLong();
            cast.Center = package.ReadVector3();
            cast.Forward = package.ReadVector3();
            cast.Radius = package.ReadSingle();
            cast.Amount = package.ReadSingle();
            cast.Stamina = package.ReadSingle();
            cast.Control = package.ReadSingle();
            if (skill == null)
            {
                return;
            }

            cast.Skill = skill;
            cast.Op = skill.Op;
            cast.Seconds = Seconds(cast.Op, cast.Radius);
            cast.Born = Time.time;
            live.Add(cast);
            if (!Application.isBatchMode)
            {
                WildVisual.Spawn(cast.Op, cast.Center, cast.Forward, cast.Radius, cast.Seconds);
            }
        }

        /// <summary>
        /// Runs every live cast on this client.
        /// </summary>
        internal static void Tick()
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                Cast_ cast = live[i];
                float age = Time.time - cast.Born;
                if (age > cast.Seconds)
                {
                    live.RemoveAt(i);
                    continue;
                }

                switch (cast.Op)
                {
                    case Solar:
                        SolarTick(cast, age);
                        break;
                    case Cyclone:
                        CycloneTick(cast, age);
                        break;
                    case Tranquility:
                        TranquilityTick(cast, age);
                        break;
                    case Quake:
                        QuakeTick(cast, age);
                        break;
                    case Stampede:
                        StampedeTick(cast, age);
                        break;
                }
            }
        }

        // True once for each second of the effect, five times for the damaging areas and ten for Tranquility.
        private static bool Pulse(Cast_ cast, float age, int most)
        {
            if (cast.Pulses >= most || age < 0.25f + cast.Pulses)
            {
                return false;
            }

            cast.Pulses++;
            return true;
        }

        private static void SolarTick(Cast_ cast, float age)
        {
            if (cast.Pulses > 0 || age < SolarStrike)
            {
                return;
            }

            cast.Pulses = 1;
            Player caster = LocalCaster(cast);
            if (caster == null)
            {
                return;
            }

            foreach (Character foe in Foes(cast.Center, cast.Radius))
            {
                float scale = NightCreature(foe) ? NightBonus : 1f;
                HitData hit = NewHit(caster, foe, foe.transform.position - cast.Center);
                HitData.DamageTypes types = hit.m_damage;
                // Fire and spirit land at once, the same way the other caster strikes do.
                types.m_damage += cast.Amount * scale * ((0.55f * EffectVisuals.ElementFactor(foe, "fire")) + (0.45f * EffectVisuals.ElementFactor(foe, "spirit")));
                hit.m_damage = types;
                foe.Damage(hit);
            }
        }

        private static void CycloneTick(Cast_ cast, float age)
        {
            bool toss = !cast.Tossed && age >= 4.5f;
            foreach (Character foe in Foes(cast.Center, cast.Radius))
            {
                if (!foe.IsOwner() || SkillCast.Boss(foe))
                {
                    continue;
                }

                Vector3 inward = cast.Center - foe.transform.position;
                inward.y = 0f;
                float far = inward.magnitude;
                if (toss)
                {
                    Vector3 away = far > 0.3f ? -inward / far : foe.transform.forward;
                    foe.ForceJump((away * 7f) + (Vector3.up * 6f), false);
                }
                else if (age < 4.5f && far > 1f)
                {
                    // A push toward the eye, turned a little so the foe circles on the way in.
                    Vector3 way = inward / far;
                    Vector3 pull = way + (Vector3.Cross(Vector3.up, way) * 0.7f);
                    Rigidbody body = foe.GetComponent<Rigidbody>();
                    foe.ApplyPushback(pull, 4f * (body != null ? body.mass : 10f));
                }
            }

            if (toss)
            {
                cast.Tossed = true;
            }

            if (!Pulse(cast, age, 5))
            {
                return;
            }

            Player caster = LocalCaster(cast);
            if (caster == null)
            {
                return;
            }

            foreach (Character foe in Foes(cast.Center, cast.Radius))
            {
                HitData hit = NewHit(caster, foe, foe.transform.position - cast.Center);
                EffectVisuals.ApplyElement(hit, "blunt", cast.Amount);
                foe.Damage(hit);
                // The first and third gusts stagger, which breaks an attack already under way.
                if ((cast.Pulses == 1 || cast.Pulses == 3) && !SkillCast.Boss(foe))
                {
                    foe.Stagger(cast.Center - foe.transform.position);
                }
            }
        }

        private static void TranquilityTick(Cast_ cast, float age)
        {
            if (!Pulse(cast, age, 10))
            {
                return;
            }

            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character friend = all[i];
                if (friend == null || friend.IsDead() || !(friend.IsPlayer() || friend.IsTamed()) || !friend.IsOwner()
                    || !Inside(cast.Center, cast.Radius, friend))
                {
                    continue;
                }

                friend.Heal(cast.Amount, friend.GetHealth() < friend.GetMaxHealth());
                Player player = friend as Player;
                if (player != null)
                {
                    player.AddStamina(cast.Stamina);
                }
            }
        }

        private static void QuakeTick(Cast_ cast, float age)
        {
            if (!Pulse(cast, age, 5))
            {
                return;
            }

            Player caster = LocalCaster(cast);
            bool stagger = cast.Pulses % 2 == 1;
            foreach (Character foe in Foes(cast.Center, cast.Radius))
            {
                if (foe.IsOwner())
                {
                    SkillCast.ApplySlow(foe, 0.5f, 1.5f * cast.Control, 0f, cast.Skill);
                }

                if (caster == null)
                {
                    continue;
                }

                HitData hit = NewHit(caster, foe, foe.transform.position - cast.Center);
                EffectVisuals.ApplyElement(hit, "blunt", cast.Amount);
                foe.Damage(hit);
                if (stagger && !SkillCast.Boss(foe))
                {
                    foe.Stagger(cast.Center - foe.transform.position);
                }
            }
        }

        private static void StampedeTick(Cast_ cast, float age)
        {
            float front = ((age - HerdDelay) * HerdSpeed) - HerdBack;
            if (front < 0f)
            {
                return;
            }

            front = Mathf.Min(front, cast.Radius);
            Player caster = LocalCaster(cast);
            Vector3 right = Vector3.Cross(Vector3.up, cast.Forward);
            List<Character> all = Character.GetAllCharacters();
            List<Character> trampled = new List<Character>();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (!Foe(foe) || cast.Hit.Contains(foe))
                {
                    continue;
                }

                Vector3 to = foe.transform.position - cast.Center;
                float along = Vector3.Dot(to, cast.Forward);
                float reach = foe.GetRadius();
                float ground = cast.Center.y + (cast.Forward.y * along);
                float height = foe.transform.position.y - ground;
                if (along < -1f || along > front + reach || Mathf.Abs(Vector3.Dot(to, right)) > LaneHalfWidth + reach
                    || height > Above || height < -Below - Mathf.Max(0f, along * 0.3f))
                {
                    continue;
                }

                trampled.Add(foe);
            }

            for (int i = 0; i < trampled.Count; i++)
            {
                Character foe = trampled[i];
                cast.Hit.Add(foe);
                bool boss = SkillCast.Boss(foe);
                if (foe.IsOwner() && !boss)
                {
                    foe.ForceJump((cast.Forward * 8f * cast.Control) + (Vector3.up * 4f), false);
                    SkillCast.ApplySlow(foe, 0.6f, 2.5f * cast.Control, 0f, cast.Skill);
                }

                if (caster == null)
                {
                    continue;
                }

                HitData hit = NewHit(caster, foe, cast.Forward);
                EffectVisuals.ApplyElement(hit, "blunt", cast.Amount);
                hit.m_pushForce = 120f * cast.Control;
                foe.Damage(hit);
                if (!boss)
                {
                    foe.Stagger(cast.Forward);
                }
            }
        }

        private static HitData NewHit(Player caster, Character foe, Vector3 away)
        {
            HitData hit = new HitData();
            hit.m_point = foe.GetCenterPoint();
            away.y = 0f;
            hit.m_dir = away.sqrMagnitude < 0.01f ? Vector3.forward : away.normalized;
            hit.m_toolTier = 99;
            hit.m_statusEffectHash = 4242;
            hit.SetAttacker(caster);
            return hit;
        }

        private static Player LocalCaster(Cast_ cast)
        {
            Player local = Player.m_localPlayer;
            return local != null && !local.IsDead() && local.GetPlayerID() == cast.Caster ? local : null;
        }

        private static List<Character> Foes(Vector3 center, float radius)
        {
            List<Character> found = new List<Character>();
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                if (Foe(all[i]) && Inside(center, radius, all[i]))
                {
                    found.Add(all[i]);
                }
            }

            return found;
        }

        private static bool Foe(Character character)
        {
            return character != null && !character.IsDead() && !character.IsPlayer() && !character.IsTamed()
                && character.GetFaction() != Character.Faction.Players && !CrowSwarm.IsCrow(character);
        }

        private static bool Inside(Vector3 center, float radius, Character character)
        {
            Vector3 point = character.transform.position;
            float height = point.y - center.y;
            float x = point.x - center.x;
            float z = point.z - center.z;
            float reach = radius + character.GetRadius();
            return height <= Above && height >= -Below && (x * x) + (z * z) <= reach * reach;
        }

        // Undead, plus the creatures that come out after dark.
        private static bool NightCreature(Character foe)
        {
            if (SkillCast.IsUndead(foe))
            {
                return true;
            }

            string name = foe.gameObject.name.ToLowerInvariant();
            return name.StartsWith("fenring") || name.StartsWith("ulv") || name.StartsWith("bat") || name.StartsWith("charred") || name.StartsWith("skeleton");
        }
    }
}
