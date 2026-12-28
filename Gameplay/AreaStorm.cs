using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The wizard's area concentration storms: Avalanche, Blizzard, Lightning Storm, and Meteor Storm.
    /// Each stays on the ground picked at the cast. Objects fall on random points inside it, slowly at first.
    /// The fall rate and the concentration it holds rise together, from 1x and 50 up to 2x and 100, where it breaks.
    /// Every client builds the same strikes from a shared seed, and only the caster's client deals damage.
    /// </summary>
    public static class AreaStorm
    {
        /// <summary>Concentration a storm holds when it starts.</summary>
        public const float StartCost = 50f;

        private const float RampSeconds = 45f;
        private const string Rpc = "VC_Storm";
        private const string ArcRpc = "VC_StormArc";

        /// <summary>Movement speed a foe keeps while it stands in a Blizzard. Bosses lose half as much.</summary>
        public const float BlizzardSpeed = 0.6f;

        // A Blizzard flake splashes this far, so foes just past the edge that a flake hits are slowed too.
        private const float BlizzardEdge = 2.5f;

        private sealed class Held
        {
            public int Id;
            public long CasterId;
            public Player Caster;
            public SkillDef Skill;
            public float Started;
            public System.Action End;
        }

        private sealed class Strike
        {
            public Vector3 Point;
            public float LandsAt;
            public StormFall Fall;
        }

        private sealed class Storm
        {
            public long CasterId;
            public int Id;
            public string Kind;
            public string SkillId;
            public Vector3 Center;
            public float Radius;
            public System.Random Random;
            public float Started;
            public float NextAt;
            public float NextAmbient;
            public StormScene Scene;
            public readonly List<Strike> Strikes = new List<Strike>();
        }

        private static readonly List<Held> held = new List<Held>();
        private static readonly List<Storm> storms = new List<Storm>();
        private static ZRoutedRpc listening;
        private static int nextId;

        /// <summary>
        /// Listens for storms on the current world's network. Safe to call every frame.
        /// </summary>
        public static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            // A new world connection starts with no storms from the last one.
            Clear();
            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(Rpc, OnStorm);
            listening.Register<ZPackage>(ArcRpc, OnArcs);
        }

        /// <summary>
        /// Starts a storm on a patch of ground. Casting a storm that is already held moves it here.
        /// </summary>
        /// <param name="player">The casting wizard.</param>
        /// <param name="skill">The storm's catalog row.</param>
        /// <param name="center">Ground point picked at the cast.</param>
        public static void Cast(Player player, SkillDef skill, Vector3 center)
        {
            if (player == null || skill == null || ZRoutedRpc.instance == null || FeignBody.Lying(player))
            {
                return;
            }

            Register();
            long casterId = player.GetPlayerID();
            for (int i = held.Count - 1; i >= 0; i--)
            {
                if (i < held.Count && held[i].CasterId == casterId && held[i].Skill.Button == skill.Button)
                {
                    Drop(held[i], player);
                }
            }

            Held mine = new Held();
            mine.Id = ++nextId;
            mine.CasterId = casterId;
            mine.Caster = player;
            mine.Skill = skill;
            mine.Started = Time.time;
            mine.End = delegate
            {
                held.Remove(mine);
                SendStop(mine.CasterId, mine.Id);
            };
            held.Add(mine);

            ZPackage package = new ZPackage();
            package.Write(true);
            package.Write(casterId);
            package.Write(mine.Id);
            package.Write(skill.Button);
            package.Write(skill.Id);
            package.Write(center);
            package.Write(skill.B);
            package.Write(UnityEngine.Random.Range(1, int.MaxValue));
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, package);

            string status = "vc_" + skill.Button;
            Statuses.FromSkill(player, status, ElementFor(skill.Button), 99999f, 1f, skill, false);
            EffectVisuals.Say(player, skill.Name + ".");
            if (!OnlyTrainingDummies(player, center, skill.B))
            {
                player.RaiseSkill(Skills.SkillType.ElementalMagic, 1f);
            }

            Concentration.Remember(player, status, mine.End, StartCost, true);
        }

        private static bool OnlyTrainingDummies(Player caster, Vector3 center, float radius)
        {
            bool sawDummy = false;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe.IsDead() || foe == caster || SkillCast.FriendlyTo(caster, foe))
                {
                    continue;
                }

                if (Vector3.Distance(center, foe.transform.position) > radius + 2f)
                {
                    continue;
                }

                if (GameRefs.IsTrainingDummy(foe))
                {
                    sawDummy = true;
                }
                else
                {
                    return false;
                }
            }

            return sawDummy;
        }

        /// <summary>
        /// Raises the cost of held storms, ends ones that can no longer be held, and runs every storm's falls.
        /// </summary>
        public static void Tick()
        {
            Held[] mine = held.ToArray();
            for (int i = 0; i < mine.Length; i++)
            {
                Held entry = mine[i];
                if (!held.Contains(entry))
                {
                    continue;
                }

                Player caster = entry.Caster;
                if (caster == null || caster.IsDead() || ClassSave.GetClassId(caster) != entry.Skill.ClassId || FeignBody.Lying(caster))
                {
                    Player holder = caster != null ? caster : Player.m_localPlayer;
                    if (holder != null && holder.GetPlayerID() == entry.CasterId)
                    {
                        Drop(entry, holder);
                    }
                    else
                    {
                        entry.End();
                    }

                    continue;
                }

                Concentration.SetMeter(caster, entry.End, StartCost * Rate(Time.time - entry.Started));
            }

            for (int i = storms.Count - 1; i >= 0; i--)
            {
                if (i < storms.Count)
                {
                    Run(storms[i]);
                }
            }

            StormWeather.Tick(Focus());
        }

        /// <summary>
        /// Ends every storm here and puts the weather back, for leaving a world.
        /// </summary>
        public static void Clear()
        {
            for (int i = 0; i < storms.Count; i++)
            {
                Dispose(storms[i]);
            }

            storms.Clear();
            held.Clear();
            StormWeather.Restore();
        }

        private static void Drop(Held entry, Player holder)
        {
            if (!Concentration.Release(holder, entry.End))
            {
                entry.End();
            }
        }

        private static void SendStop(long casterId, int id)
        {
            if (ZRoutedRpc.instance == null)
            {
                return;
            }

            ZPackage package = new ZPackage();
            package.Write(false);
            package.Write(casterId);
            package.Write(id);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, package);
        }

        private static void OnStorm(long sender, ZPackage package)
        {
            bool start = package.ReadBool();
            long casterId = package.ReadLong();
            int id = package.ReadInt();
            for (int i = storms.Count - 1; i >= 0; i--)
            {
                if (storms[i].CasterId == casterId && storms[i].Id == id)
                {
                    Dispose(storms[i]);
                    storms.RemoveAt(i);
                }
            }

            if (!start)
            {
                return;
            }

            Storm storm = new Storm();
            storm.CasterId = casterId;
            storm.Id = id;
            storm.Kind = package.ReadString();
            storm.SkillId = package.ReadString();
            storm.Center = package.ReadVector3();
            storm.Radius = package.ReadSingle();
            storm.Random = new System.Random(package.ReadInt());
            storm.Started = Time.time;
            storm.NextAt = 0.6f;
            storm.Scene = new StormScene(storm.Kind, storm.Center, storm.Radius, State.ClassAudio.IsLocalPlayerId(storm.CasterId));
            storms.Add(storm);
        }

        // 1x at the start, 2x after the ramp. The held concentration uses the same number.
        private static float Rate(float elapsed)
        {
            return 1f + Mathf.Clamp01(elapsed / RampSeconds);
        }

        private static void Run(Storm storm)
        {
            float elapsed = Time.time - storm.Started;
            if (elapsed > RampSeconds + 5f)
            {
                // A caster who dropped out of the world never sends the stop.
                Dispose(storm);
                storms.Remove(storm);
                return;
            }

            while (storm.NextAt <= elapsed)
            {
                float angle = (float)storm.Random.NextDouble() * Mathf.PI * 2f;
                float reach = Mathf.Sqrt((float)storm.Random.NextDouble()) * storm.Radius;
                Vector3 point = storm.Center + new Vector3(Mathf.Cos(angle) * reach, 0f, Mathf.Sin(angle) * reach);
                point.y = GroundAt(point, storm.Center.y);
                float fall = FallSeconds(storm.Kind);
                Strike strike = new Strike();
                strike.Point = point;
                strike.LandsAt = storm.Started + storm.NextAt + fall;
                if (fall > 0f)
                {
                    strike.Fall = StormFall.Create(storm.Kind, point, fall);
                }

                storm.Strikes.Add(strike);
                storm.NextAt += 1f / (PerSecond(storm.Kind) * Rate(storm.NextAt));
            }

            float rate = Rate(elapsed);
            for (int i = storm.Strikes.Count - 1; i >= 0; i--)
            {
                Strike strike = storm.Strikes[i];
                if (Time.time < strike.LandsAt)
                {
                    if (strike.Fall != null)
                    {
                        strike.Fall.Move(storm.Scene);
                    }

                    continue;
                }

                storm.Strikes.RemoveAt(i);
                if (strike.Fall != null)
                {
                    strike.Fall.Destroy();
                }

                Land(storm, strike.Point, rate);
                // A hit can fill the caster's meter and end this storm while it is still landing.
                if (!storms.Contains(storm))
                {
                    return;
                }
            }

            if (storm.Kind == "lightningstorm" && elapsed >= storm.NextAmbient)
            {
                storm.NextAmbient = elapsed + (UnityEngine.Random.Range(0.35f, 0.9f) / rate);
                if (Seen(storm))
                {
                    storm.Scene.AmbientBolt();
                }
            }

            if (Seen(storm))
            {
                storm.Scene.Tick(rate, elapsed);
            }
        }

        private static void Land(Storm storm, Vector3 point, float rate)
        {
            string element = ElementFor(storm.Kind);
            Player local = Player.m_localPlayer;
            if (Seen(storm))
            {
                storm.Scene.Impact(point, rate);
                if (storm.Kind == "avalanche")
                {
                    StormSound.RockSmash(point, State.ClassAudio.IsLocalPlayerId(storm.CasterId));
                }
            }

            if (local == null || local.GetPlayerID() != storm.CasterId)
            {
                return;
            }

            for (int i = 0; i < held.Count; i++)
            {
                if (held[i].Id == storm.Id && held[i].CasterId == storm.CasterId)
                {
                    SkillCast.StormHit(local, SkillCatalog.Find(storm.SkillId), point, Splash(storm.Kind), element);
                    return;
                }
            }
        }

        // Far-off storms still deal the caster's damage but are not drawn.
        private static bool Seen(Storm storm)
        {
            Player local = Player.m_localPlayer;
            return local != null && (storm.Center - local.transform.position).sqrMagnitude < 150f * 150f;
        }

        /// <summary>
        /// Shows lightning arcs between chained creatures on every client, sent by the caster who worked out the chain.
        /// </summary>
        /// <param name="arcs">Pairs of arc ends, laid out as start, end, start, end.</param>
        public static void ShowArcs(List<Vector3> arcs)
        {
            if (arcs == null || arcs.Count < 2)
            {
                return;
            }

            if (ZRoutedRpc.instance == null)
            {
                DrawArcs(arcs);
                return;
            }

            ZPackage package = new ZPackage();
            package.Write(arcs.Count);
            for (int i = 0; i < arcs.Count; i++)
            {
                package.Write(arcs[i]);
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ArcRpc, package);
        }

        private static void OnArcs(long sender, ZPackage package)
        {
            int count = package.ReadInt();
            if (count < 2 || count > 64)
            {
                return;
            }

            List<Vector3> arcs = new List<Vector3>();
            for (int i = 0; i < count; i++)
            {
                arcs.Add(package.ReadVector3());
            }

            DrawArcs(arcs);
        }

        private static void DrawArcs(List<Vector3> arcs)
        {
            for (int i = 0; i + 1 < arcs.Count; i += 2)
            {
                Vector3 from = arcs[i];
                Vector3 to = arcs[i + 1];
                Storm storm = NearestLightning(from);
                if (storm != null && Seen(storm))
                {
                    storm.Scene.Arc(from, to);
                }
            }
        }

        private static Storm NearestLightning(Vector3 point)
        {
            Storm best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < storms.Count; i++)
            {
                if (storms[i].Kind != "lightningstorm")
                {
                    continue;
                }

                float d = Vector3.Distance(storms[i].Center, point);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = storms[i];
                }
            }

            return best;
        }

        /// <summary>
        /// Movement speed kept by a creature standing inside a Blizzard, or 1 when it is not in one.
        /// A Blizzard slows foes by 40 percent, and bosses by 20 percent.
        /// </summary>
        /// <param name="character">The creature whose speed is being worked out.</param>
        /// <returns>The speed multiplier, 1 when no Blizzard covers the creature.</returns>
        public static float BlizzardSpeedOn(Character character)
        {
            if (character == null || character is Player || character.IsTamed() || character.GetFaction() == Character.Faction.Players || storms.Count == 0)
            {
                return 1f;
            }

            Vector3 at = character.transform.position;
            for (int i = 0; i < storms.Count; i++)
            {
                Storm storm = storms[i];
                if (storm.Kind != "blizzard")
                {
                    continue;
                }

                Vector3 away = at - storm.Center;
                if (Mathf.Abs(away.y) > 12f)
                {
                    continue;
                }

                away.y = 0f;
                if (away.magnitude <= storm.Radius + BlizzardEdge)
                {
                    float slow = 1f - BlizzardSpeed;
                    if (character.IsBoss())
                    {
                        slow *= 0.5f;
                    }

                    return 1f - slow;
                }
            }

            return 1f;
        }

        private static void Dispose(Storm storm)
        {
            for (int i = 0; i < storm.Strikes.Count; i++)
            {
                if (storm.Strikes[i].Fall != null)
                {
                    storm.Strikes[i].Fall.Destroy();
                }
            }

            storm.Strikes.Clear();
            storm.Scene.Destroy();
        }

        // The nearest storm close enough to change the sky for the local player.
        private static string Focus()
        {
            Player local = Player.m_localPlayer;
            if (local == null)
            {
                return null;
            }

            string kind = null;
            float best = float.MaxValue;
            for (int i = 0; i < storms.Count; i++)
            {
                Vector3 away = storms[i].Center - local.transform.position;
                float high = Mathf.Abs(away.y);
                away.y = 0f;
                float distance = away.magnitude;
                if (distance < storms[i].Radius + 80f && high < 200f && distance < best)
                {
                    best = distance;
                    kind = storms[i].Kind;
                }
            }

            return kind;
        }

        private static float GroundAt(Vector3 point, float fallback)
        {
            RaycastHit hit;
            int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
            Vector3 from = new Vector3(point.x, fallback + 30f, point.z);
            return Physics.Raycast(from, Vector3.down, out hit, 60f, mask, QueryTriggerInteraction.Ignore) ? hit.point.y : fallback;
        }

        private static string ElementFor(string kind)
        {
            switch (kind)
            {
                case "avalanche":
                    return "blunt";
                case "blizzard":
                    return "frost";
                case "lightningstorm":
                    return "lightning";
                default:
                    return "fire";
            }
        }

        private static float PerSecond(string kind)
        {
            return kind == "lightningstorm" ? 1.2f : kind == "meteor" ? 1.5f : kind == "blizzard" ? 3f : 2f;
        }

        private static float FallSeconds(string kind)
        {
            return kind == "lightningstorm" ? 0f : kind == "meteor" ? 1.6f : kind == "blizzard" ? 1.1f : 1.4f;
        }

        private static float Splash(string kind)
        {
            return kind == "meteor" ? 3.5f : kind == "avalanche" ? 3f : 2.5f;
        }
    }

    /// <summary>
    /// Ends storms and restores the weather before the world is left.
    /// </summary>
    [HarmonyPatch(typeof(Game), "Shutdown")]
    public static class AreaStormShutdownPatch
    {
        /// <summary>
        /// Releases the local player's concentration and clears every storm.
        /// </summary>
        [HarmonyPrefix]
        public static void Prefix()
        {
            Concentration.EndAll(Player.m_localPlayer);
            AreaStorm.Clear();
        }
    }

    /// <summary>
    /// Blizzard's movement slow, applied where the game applies its own speed effects, on the client that moves the creature.
    /// </summary>
    [HarmonyPatch(typeof(SEMan), "ApplyStatusEffectSpeedMods")]
    public static class BlizzardSlowPatch
    {
        /// <summary>
        /// Slows a foe standing inside a Blizzard.
        /// </summary>
        /// <param name="___m_character">The creature the speed belongs to.</param>
        /// <param name="speed">The speed after status effects.</param>
        [HarmonyPostfix]
        public static void Postfix(Character ___m_character, ref float speed)
        {
            speed *= AreaStorm.BlizzardSpeedOn(___m_character);
        }
    }
}
