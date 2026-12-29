using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Druid's level 66 to 76 spells: Solar Flare, Cyclone, Tranquility, Earthquake, and Wild Stampede.
    /// Every client keeps the same effect. The caster's client deals the damage, the client that moves a foe
    /// pulls, throws, and slows it, and each client heals the friends it owns.
    /// Cyclone and Tranquility are concentration spells: they stay up until the Druid's concentration ends them
    /// or the Druid casts them again.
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

        /// <summary>Seconds between the starts of two Wild Stampede waves.</summary>
        internal const float WaveGap = 0.75f;

        // Earthquake lasts ten times as long as its old 5 seconds, and each of its hits deals a quarter of what it did.
        private const float QuakeSeconds = 50f;
        internal const float QuakeDamageShare = 0.25f;
        private const float QuakeStaggerEvery = 1.5f;
        private const float QuakeDeformEvery = 1.25f;

        /// <summary>Concentration that Cyclone and Tranquility each hold while they are up, before Nature lowers it.</summary>
        internal const float HoldCost = 50f;

        /// <summary>How much Nature lowers the concentration Cyclone and Tranquility hold, for each level of Nature.</summary>
        internal const float HoldNatureCut = 0.1f;

        /// <summary>
        /// The concentration Cyclone or Tranquility holds for this Druid: 50, lowered by 0.1 for each level of Nature, and never below 0.
        /// </summary>
        /// <param name="player">The Druid. Null reads as Nature 0, which is the full 50.</param>
        /// <returns>The concentration points the spell adds to the meter.</returns>
        internal static float HoldFor(Player player)
        {
            return Mathf.Max(0f, HoldCost - HoldNatureCut * NatureSkill.Level(player));
        }

        // Stands for "no end" in the effect and picture timers of a held spell.
        private const float HeldSeconds = 1000000000f;

        // The caster repeats a held cast this often. A copy that stops hearing it, because the caster left, ends.
        private const float BeatEvery = 2f;
        private const float BeatLost = 7f;

        // A held Cyclone traps, swirls, staggers, and loft-tosses non-boss foes inside the funnel.
        private const float CyclonePullMin = 8f;
        private const float CyclonePullMax = 24f;
        private const float CycloneSwirlSpeed = 5f;
        private const int CycloneStaggerEvery = 10;
        private const float CycloneTossEvery = 20f;
        private const float CycloneTossUp = 7.5f;
        private const float CycloneTossSwirl = 2.5f;

        private const string StopRpc = "VC_WildStop";
        private const string MoveRpc = "VC_WildMove";

        // A held Cyclone follows the caster's top-down ground cursor (or crosshair fallback).
        // 0.3.209: slowed 10x from 6 so the funnel gravitates toward the cursor instead of snapping to it.
        private const float FollowRate = 0.6f;
        // The caster shares the moving center this often, and again once it settles.
        private const float MoveEvery = 0.15f;
        private const float MoveEpsilon = 0.03f;
        // Other clients glide to each shared center over about this long.
        private const float GlideRate = 12f;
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
            public int Tosses;
            public int Id;
            public float Seen;
            public WildVisual Visual;
            public Vector3 Goal;
            public Vector3 Velocity;
            public readonly HashSet<Character> Hit = new HashSet<Character>();
            public readonly HashSet<Character> Moved = new HashSet<Character>();
            public readonly HashSet<Character> Trapped = new HashSet<Character>();
            public int Waves = 1;
            public readonly List<HashSet<Character>> WaveHit = new List<HashSet<Character>>();
            public int Staggers;
            public int Deforms;
        }

        private sealed class Held
        {
            public Player Caster;
            public long CasterId;
            public SkillDef Skill;
            public System.Func<float, ZPackage> Pack;
            public float Started;
            public float NextBeat;
            public System.Action End;
            public Vector3 Center;
            public Vector3 Sent;
            public float NextMove;
            public int Id;
        }

        private static readonly List<Cast_> live = new List<Cast_>();
        private static readonly List<Held> held = new List<Held>();
        private static ZRoutedRpc listening;
        private static int nextId;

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
        /// <param name="waves">How many waves Wild Stampede sends. Later waves start WaveGap seconds apart.</param>
        /// <returns>The duration in seconds. Cyclone and Tranquility have no fixed end, so theirs is very large.</returns>
        internal static float Seconds(string op, float radius, int waves = 1)
        {
            switch (op)
            {
                case Solar:
                    return 3f;
                case Cyclone:
                case Tranquility:
                    return HeldSeconds;
                case Stampede:
                    return ((radius + HerdBack) / HerdSpeed) + 1.2f + ((Mathf.Max(1, waves) - 1) * WaveGap);
                case Quake:
                    return QuakeSeconds;
                default:
                    return 5f;
            }
        }

        /// <summary>
        /// How many waves a Wild Stampede sends for a Nature skill level: 1 below 50, 2 from 50, and 3 from 90.
        /// </summary>
        /// <param name="nature">The caster's Nature skill level, from 0 to 100.</param>
        /// <returns>The number of waves, 1 to 3.</returns>
        internal static int StampedeWaves(float nature)
        {
            return nature >= 90f ? 3 : nature >= 50f ? 2 : 1;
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
            // A new world connection starts with nothing from the last one.
            for (int i = 0; i < live.Count; i++)
            {
                Dispose(live[i]);
            }

            live.Clear();
            held.Clear();
            listening.Register<ZPackage>(Rpc, OnCast);
            listening.Register<ZPackage>(StopRpc, OnStop);
            listening.Register<ZPackage>(MoveRpc, OnMove);
        }

        /// <summary>
        /// Sends a cast to every client. Cyclone and Tranquility are also recorded as concentration spells.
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
            if (player == null || skill == null || ZRoutedRpc.instance == null)
            {
                return;
            }

            Register();
            bool sustained = Sustained(skill.Op);
            if (sustained)
            {
                Cancel(player, skill);
            }

            int id = ++nextId;
            long casterId = player.GetPlayerID();
            Held mine = sustained ? new Held() : null;
            System.Func<float, ZPackage> pack = delegate (float elapsed)
            {
                ZPackage package = new ZPackage();
                package.Write(skill.Id);
                package.Write(casterId);
                package.Write(mine != null ? mine.Center : center);
                package.Write(forward);
                package.Write(radius);
                package.Write(amount);
                package.Write(stamina);
                package.Write(control);
                package.Write(id);
                package.Write(elapsed);
                package.Write(skill.Op == Stampede ? StampedeWaves(NatureSkill.Level(player)) : 1);
                return package;
            };
            if (!sustained)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, pack(0f));
                return;
            }

            mine.Center = center;
            mine.Sent = center;
            mine.Id = id;
            mine.Caster = player;
            mine.CasterId = casterId;
            mine.Skill = skill;
            mine.Pack = pack;
            mine.Started = Time.time;
            mine.NextBeat = Time.time + BeatEvery;
            mine.End = delegate
            {
                held.Remove(mine);
                SendStop(mine.CasterId, id);
                if (skill.Op == Cyclone)
                {
                    CycloneCamera.OnCycloneEnded();
                }
            };
            held.Add(mine);
            SendBeat(mine);

            string status = "vc_" + skill.Op;
            Statuses.FromSkill(player, status, skill.Op == Cyclone ? "blunt" : "heal", 99999f, 1f, skill, false);
            // A meter that cannot fit the spell ends it here, after every client has been told to start it.
            Concentration.Remember(player, status, mine.End, HoldFor(player), skill.Op == Cyclone);
        }

        /// <summary>
        /// Whether this spell stays up on concentration.
        /// </summary>
        /// <param name="op">The spell.</param>
        /// <returns>True for Cyclone and Tranquility.</returns>
        internal static bool Sustained(string op)
        {
            return op == Cyclone || op == Tranquility;
        }

        /// <summary>
        /// Ends this player's held copy of a Cyclone or Tranquility and frees its concentration.
        /// </summary>
        /// <param name="player">The local Druid.</param>
        /// <param name="skill">The spell being cast again.</param>
        /// <returns>True when a held copy was ended.</returns>
        internal static bool Cancel(Player player, SkillDef skill)
        {
            if (player == null || !Is(skill) || !Sustained(skill.Op))
            {
                return false;
            }

            long casterId = player.GetPlayerID();
            bool ended = false;
            Held[] all = held.ToArray();
            for (int i = 0; i < all.Length; i++)
            {
                if (held.Contains(all[i]) && all[i].CasterId == casterId && all[i].Skill.Op == skill.Op)
                {
                    Drop(all[i], player);
                    ended = true;
                }
            }

            return ended;
        }

        /// <summary>
        /// Whether the given local player currently holds an active Cyclone.
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <returns>True when this player has a held Cyclone.</returns>
        internal static bool HasLocalCyclone(Player player)
        {
            if (player == null)
            {
                return false;
            }

            long casterId = player.GetPlayerID();
            for (int i = 0; i < held.Count; i++)
            {
                if (held[i].CasterId == casterId && held[i].Skill != null && held[i].Skill.Op == Cyclone)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Cancels the local player's held Cyclone, if one is active.
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <returns>True when a held Cyclone was ended.</returns>
        internal static bool CancelLocalCyclone(Player player)
        {
            if (player == null)
            {
                return false;
            }

            long casterId = player.GetPlayerID();
            bool ended = false;
            Held[] all = held.ToArray();
            for (int i = 0; i < all.Length; i++)
            {
                if (held.Contains(all[i]) && all[i].CasterId == casterId && all[i].Skill != null && all[i].Skill.Op == Cyclone)
                {
                    Drop(all[i], player);
                    ended = true;
                }
            }

            return ended;
        }

        private static void Drop(Held entry, Player holder)
        {
            if (holder == null || !Concentration.Release(holder, entry.End))
            {
                entry.End();
            }
        }

        // The same message starts the effect and keeps it alive. It ends with how long the spell has been up.
        private static void SendBeat(Held entry)
        {
            if (ZRoutedRpc.instance == null)
            {
                return;
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, entry.Pack(Time.time - entry.Started));
        }

        private static void SendStop(long casterId, int id)
        {
            if (ZRoutedRpc.instance == null)
            {
                return;
            }

            ZPackage package = new ZPackage();
            package.Write(casterId);
            package.Write(id);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, StopRpc, package);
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
            cast.Id = package.ReadInt();
            float elapsed = package.ReadSingle();
            int waves = package.ReadInt();
            if (skill == null)
            {
                return;
            }

            cast.Skill = skill;
            cast.Op = skill.Op;
            cast.Waves = Mathf.Clamp(waves, 1, 3);
            cast.Seconds = Seconds(cast.Op, cast.Radius, cast.Waves);
            cast.Born = Time.time - elapsed;
            cast.Seen = Time.time;
            cast.Goal = cast.Center;
            if (Sustained(cast.Op))
            {
                for (int i = 0; i < live.Count; i++)
                {
                    if (live[i].Caster == cast.Caster && live[i].Id == cast.Id && live[i].Op == cast.Op)
                    {
                        live[i].Seen = Time.time;
                        // The heartbeat carries the current center, so a copy that missed a move catches up.
                        Player mine = Player.m_localPlayer;
                        if (live[i].Op == Cyclone && (mine == null || mine.GetPlayerID() != cast.Caster))
                        {
                            live[i].Goal = cast.Center;
                        }

                        return;
                    }
                }

                // A client that arrives late joins the spell where it is, without replaying what it missed.
                if (elapsed > 0.5f)
                {
                    cast.Pulses = Mathf.FloorToInt(elapsed);
                    cast.Tosses = Mathf.FloorToInt(elapsed / CycloneTossEvery);
                }
            }

            live.Add(cast);
            if (!Application.isBatchMode)
            {
                cast.Visual = WildVisual.Spawn(cast.Op, cast.Center, cast.Forward, cast.Radius, cast.Seconds, cast.Waves, State.ClassAudio.IsLocalPlayerId(cast.Caster));
            }
        }

        private static void OnMove(long sender, ZPackage package)
        {
            long casterId = package.ReadLong();
            int id = package.ReadInt();
            Vector3 center = package.ReadVector3();
            Player local = Player.m_localPlayer;
            if (local != null && local.GetPlayerID() == casterId)
            {
                return;
            }

            for (int i = 0; i < live.Count; i++)
            {
                if (live[i].Caster == casterId && live[i].Id == id && live[i].Op == Cyclone)
                {
                    live[i].Goal = center;
                }
            }
        }

        // Moves a held Cyclone after the caster's top-down cursor (or crosshair), and glides other clients' copies toward the shared center.
        private static void Follow(Cast_ cast)
        {
            Vector3 prev = cast.Center;
            Player caster = LocalCaster(cast);
            if (caster != null)
            {
                Vector3 want;
                if (!CycloneCamera.TryGetAimPoint(out want))
                {
                    want = SkillCast.LookGround(caster);
                }

                float step = 1f - Mathf.Exp(-FollowRate * Time.deltaTime);
                Vector3 next = Vector3.Lerp(cast.Center, want, step);
                next.y = Mathf.Max(cast.Center.y, want.y);
                cast.Center = Grounded(next);
                cast.Goal = cast.Center;
                ShareCenter(cast);
            }
            else
            {
                float step = 1f - Mathf.Exp(-GlideRate * Time.deltaTime);
                Vector3 next = Vector3.Lerp(cast.Center, cast.Goal, step);
                next.y = Mathf.Max(cast.Center.y, cast.Goal.y);
                cast.Center = Grounded(next);
            }

            Vector3 delta = cast.Center - prev;
            delta.y = 0f;
            cast.Velocity = Time.deltaTime > 0.0001f ? delta / Time.deltaTime : Vector3.zero;

            if (cast.Visual != null)
            {
                cast.Visual.MoveTo(cast.Center);
            }
        }

        // Keeps a moving center on the ground under it, the way the first aim is snapped down.
        private static Vector3 Grounded(Vector3 point)
        {
            int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
            RaycastHit floor;
            if (Physics.Raycast(point + (Vector3.up * 2f), Vector3.down, out floor, 30f, mask, QueryTriggerInteraction.Ignore))
            {
                point.y = floor.point.y;
            }

            return point;
        }

        private static void ShareCenter(Cast_ cast)
        {
            if (ZRoutedRpc.instance == null)
            {
                return;
            }

            for (int i = 0; i < held.Count; i++)
            {
                Held entry = held[i];
                if (entry.CasterId != cast.Caster || entry.Id != cast.Id || entry.Skill.Op != Cyclone)
                {
                    continue;
                }

                entry.Center = cast.Center;
                if (Time.time < entry.NextMove || (entry.Center - entry.Sent).sqrMagnitude < MoveEpsilon * MoveEpsilon)
                {
                    return;
                }

                entry.NextMove = Time.time + MoveEvery;
                entry.Sent = entry.Center;
                ZPackage package = new ZPackage();
                package.Write(entry.CasterId);
                package.Write(entry.Id);
                package.Write(entry.Center);
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, MoveRpc, package);
                return;
            }
        }

        private static void OnStop(long sender, ZPackage package)
        {
            long casterId = package.ReadLong();
            int id = package.ReadInt();
            for (int i = live.Count - 1; i >= 0; i--)
            {
                if (live[i].Caster == casterId && live[i].Id == id && Sustained(live[i].Op))
                {
                    Dispose(live[i]);
                    live.RemoveAt(i);
                }
            }
        }

        // Takes a held spell's picture and sound away at once.
        private static void Dispose(Cast_ cast)
        {
            if (cast.Visual != null && Sustained(cast.Op))
            {
                UnityEngine.Object.Destroy(cast.Visual.gameObject);
            }
        }

        // Ends held spells whose caster can no longer hold them, and repeats the rest.
        private static void TickHeld()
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
                    Drop(entry, holder != null && holder.GetPlayerID() == entry.CasterId ? holder : null);
                    continue;
                }

                if (Time.time >= entry.NextBeat)
                {
                    entry.NextBeat = Time.time + BeatEvery;
                    SendBeat(entry);
                }
            }
        }

        /// <summary>
        /// Runs every live cast on this client.
        /// </summary>
        internal static void Tick()
        {
            TickHeld();
            for (int i = live.Count - 1; i >= 0; i--)
            {
                // A hit can fill the caster's meter and end held spells while this list is being run.
                if (i >= live.Count)
                {
                    continue;
                }

                Cast_ cast = live[i];
                float age = Time.time - cast.Born;
                if (age > cast.Seconds || (Sustained(cast.Op) && Time.time - cast.Seen > BeatLost))
                {
                    Dispose(cast);
                    live.RemoveAt(i);
                    continue;
                }

                switch (cast.Op)
                {
                    case Solar:
                        SolarTick(cast, age);
                        break;
                    case Cyclone:
                        Follow(cast);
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

        // True once for each second of the effect, up to the most pulses that spell has.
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

        /// <summary>
        /// Keeps non-boss foes trapped, swirling, and carried along inside any active Cyclone on their owning client.
        /// Runs after Character.CustomFixedUpdate so enemy AI walking cannot pull them out of the vortex.
        /// </summary>
        /// <param name="foe">The character updated this physics step.</param>
        /// <param name="dt">Physics step duration.</param>
        internal static void HoldCycloneFoe(Character foe, float dt)
        {
            if (live.Count == 0 || foe == null || !Foe(foe) || !foe.IsOwner() || SkillCast.Boss(foe))
            {
                return;
            }

            for (int i = 0; i < live.Count; i++)
            {
                Cast_ cast = live[i];
                if (cast.Op != Cyclone)
                {
                    continue;
                }

                bool trapped = cast.Trapped.Contains(foe);
                if (!trapped)
                {
                    if (!Inside(cast.Center, cast.Radius, foe))
                    {
                        continue;
                    }

                    cast.Trapped.Add(foe);
                }

                Vector3 pos = foe.transform.position;
                Vector3 toCenter = cast.Center - pos;
                toCenter.y = 0f;
                float dist = toCenter.magnitude;
                float dropDist = (cast.Radius * 3f) + 15f;
                if (dist > dropDist)
                {
                    cast.Trapped.Remove(foe);
                    continue;
                }

                Vector3 dir = dist > 0.05f ? toCenter / dist : foe.transform.forward;
                Vector3 tangent = Vector3.Cross(Vector3.up, dir);
                float orbitRadius = Mathf.Clamp(cast.Radius * 0.32f, 1.1f, 2.2f);
                float maxRadius = Mathf.Max(1.6f, cast.Radius * 0.82f);

                float radialSpeed;
                if (dist > orbitRadius)
                {
                    float t = Mathf.Clamp01((dist - orbitRadius) / Mathf.Max(1f, cast.Radius));
                    radialSpeed = Mathf.Lerp(CyclonePullMin, CyclonePullMax, t);
                }
                else
                {
                    radialSpeed = -(orbitRadius - dist) * 2f;
                }

                Vector3 desiredXZ = (dir * radialSpeed) + (tangent * CycloneSwirlSpeed) + cast.Velocity;
                Rigidbody body = foe.GetComponent<Rigidbody>();
                if (body != null)
                {
                    Vector3 vel = body.linearVelocity;
                    vel.x = desiredXZ.x;
                    vel.z = desiredXZ.z;
                    if (foe.IsFlying())
                    {
                        float targetY = cast.Center.y + 2.2f;
                        vel.y = Mathf.Clamp((targetY - pos.y) * 4f, -6f, 6f);
                    }

                    body.linearVelocity = vel;
                }

                if (dist > maxRadius)
                {
                    Vector3 clamped = cast.Center - (dir * maxRadius);
                    Vector3 ground = Grounded(clamped);
                    clamped.y = Mathf.Max(pos.y, ground.y + 0.05f);
                    foe.transform.position = clamped;
                }

                break;
            }
        }

        private static void CycloneTick(Cast_ cast, float age)
        {
            // Capture any non-boss foes entering the funnel and prune invalid/dead entries.
            List<Character> inRange = Foes(cast.Center, cast.Radius);
            for (int i = 0; i < inRange.Count; i++)
            {
                Character foe = inRange[i];
                if (!SkillCast.Boss(foe))
                {
                    cast.Trapped.Add(foe);
                }
            }

            if (cast.Trapped.Count > 0)
            {
                List<Character> drop = null;
                foreach (Character foe in cast.Trapped)
                {
                    if (!Foe(foe) || SkillCast.Boss(foe))
                    {
                        if (drop == null)
                        {
                            drop = new List<Character>();
                        }

                        drop.Add(foe);
                    }
                }

                if (drop != null)
                {
                    for (int i = 0; i < drop.Count; i++)
                    {
                        cast.Trapped.Remove(drop[i]);
                    }
                }
            }

            // Every twenty seconds, loft trapped non-boss foes upward inside the funnel so they tumble back into the vortex.
            int due = Mathf.FloorToInt(age / CycloneTossEvery);
            bool toss = due > cast.Tosses;
            if (toss)
            {
                foreach (Character foe in cast.Trapped)
                {
                    if (!foe.IsOwner())
                    {
                        continue;
                    }

                    Vector3 inward = cast.Center - foe.transform.position;
                    inward.y = 0f;
                    float far = inward.magnitude;
                    Vector3 dir = far > 0.2f ? inward / far : foe.transform.forward;
                    Vector3 tangent = Vector3.Cross(Vector3.up, dir);
                    foe.ForceJump((dir * 2f) + (tangent * CycloneTossSwirl) + (Vector3.up * CycloneTossUp), false);
                }

                cast.Tosses = due;
            }

            if (!Pulse(cast, age, int.MaxValue))
            {
                return;
            }

            Player caster = LocalCaster(cast);
            if (caster == null)
            {
                return;
            }

            HashSet<Character> damaged = new HashSet<Character>();
            for (int i = 0; i < inRange.Count; i++)
            {
                damaged.Add(inRange[i]);
            }

            foreach (Character foe in cast.Trapped)
            {
                damaged.Add(foe);
            }

            foreach (Character foe in damaged)
            {
                if (!Foe(foe))
                {
                    continue;
                }

                HitData hit = NewHit(caster, foe, foe.transform.position - cast.Center);
                hit.m_statusEffectHash = EffectVisuals.ConcentrationHitHash;
                EffectVisuals.ApplyElement(hit, "blunt", cast.Amount);
                foe.Damage(hit);
                // The first gust and every tenth after it stagger, which breaks an attack already under way.
                if (cast.Pulses % CycloneStaggerEvery == 1 && !SkillCast.Boss(foe))
                {
                    foe.Stagger(cast.Center - foe.transform.position);
                }
            }
        }

        /// <summary>
        /// Finds a live Tranquility grove, cast by anyone, that this player stands inside.
        /// </summary>
        /// <param name="player">The player to test.</param>
        /// <returns>A handle for <see cref="TranquilityUp"/>, or null when the player is in no grove.</returns>
        internal static object TranquilityAt(Player player)
        {
            if (player == null)
            {
                return null;
            }

            for (int i = 0; i < live.Count; i++)
            {
                if (live[i].Op == Tranquility && Inside(live[i].Center, live[i].Radius, player))
                {
                    return live[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Whether a grove found by <see cref="TranquilityAt"/> is still up.
        /// </summary>
        /// <param name="grove">The handle returned when the grove was found.</param>
        /// <returns>True while that same grove lasts.</returns>
        internal static bool TranquilityUp(object grove)
        {
            Cast_ cast = grove as Cast_;
            return cast != null && live.Contains(cast);
        }

        private static void TranquilityTick(Cast_ cast, float age)
        {
            if (!Pulse(cast, age, int.MaxValue))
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
                    // Tranquility also restores a flat 1 eitr each tick, on top of health and stamina.
                    player.AddEitr(TranquilEitr);
                }
            }
        }

        /// <summary>Eitr that Tranquility restores to each player inside it on every tick.</summary>
        internal const float TranquilEitr = 1f;

        private static void QuakeTick(Cast_ cast, float age)
        {
            Player caster = LocalCaster(cast);
            if (caster != null)
            {
                int deformDue = age >= 0.25f ? 1 + Mathf.FloorToInt((age - 0.25f) / QuakeDeformEvery) : 0;
                if (deformDue > cast.Deforms)
                {
                    cast.Deforms = deformDue;
                    QuakeTerrain.Pulse(cast.Center, cast.Radius);
                }
            }

            // Non-boss foes are staggered every 1.5 seconds for the whole quake, apart from the damage pulses.
            int due = age >= 0.25f ? 1 + Mathf.FloorToInt((age - 0.25f) / QuakeStaggerEvery) : 0;
            if (due > cast.Staggers)
            {
                cast.Staggers = due;
                foreach (Character foe in Foes(cast.Center, cast.Radius))
                {
                    if (foe.IsOwner() && !SkillCast.Boss(foe))
                    {
                        foe.Stagger(cast.Center - foe.transform.position);
                    }
                }
            }

            if (!Pulse(cast, age, int.MaxValue))
            {
                return;
            }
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
                EffectVisuals.ApplyElement(hit, "blunt", cast.Amount * QuakeDamageShare);
                foe.Damage(hit);
            }
        }

        private static void StampedeTick(Cast_ cast, float age)
        {
            for (int wave = 0; wave < cast.Waves; wave++)
            {
                while (cast.WaveHit.Count <= wave)
                {
                    cast.WaveHit.Add(new HashSet<Character>());
                }

                StampedeWave(cast, age - (wave * WaveGap), cast.WaveHit[wave]);
            }
        }

        // One wave of the herd runs the lane, and each foe in it is hit once by this wave.
        private static void StampedeWave(Cast_ cast, float age, HashSet<Character> hitAlready)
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
                if (!Foe(foe) || hitAlready.Contains(foe))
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
                hitAlready.Add(foe);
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
