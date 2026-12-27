using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The ground zones left by Difficult Terrain and Sheet of Ice. Every client keeps the same list, so whichever
    /// client owns a foe slows it or slides it.
    /// </summary>
    public static class FieldZones
    {
        /// <summary>
        /// How long Difficult Terrain and Sheet of Ice last when they are first learned.
        /// </summary>
        public const float Seconds = 15f;

        /// <summary>
        /// How long Difficult Terrain and Sheet of Ice last at level 80 with Elemental Magic 100.
        /// </summary>
        public const float EndSeconds = 30f;

        private const string Rpc = "VC_Field";
        private const float Above = 5f;
        private const float Below = 6f;
        private const float StartSlow = 0.25f;
        private const float EndSlow = 0.5f;

        private sealed class Zone
        {
            public bool Ice;
            public Vector3 Center;
            public float Radius;
            public float Slow;
            public float Ends;
            public long Caster;
            public float NextRedraw;
            public float NextScan;
            public float NextReport;
            public readonly HashSet<Character> Slowed = new HashSet<Character>();
            public int Redraws;
            public FieldVisual Visual;
            public int IceGround;
            public int IceCover;
            public readonly HashSet<Character> Caught = new HashSet<Character>();
        }

        private static readonly List<Zone> zones = new List<Zone>();

        private static ZRoutedRpc listening;

        /// <summary>
        /// Registers the message that shares a new zone with every client. Each world joined brings a new
        /// message router, so this registers once on each.
        /// </summary>
        public static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(Rpc, OnZone);
        }

        /// <summary>
        /// How far along the spell is: class level from 45 to 80, times Elemental Magic.
        /// </summary>
        /// <param name="player">The caster. Null is the starting spell.</param>
        /// <param name="skill">The zone spell.</param>
        /// <returns>0 for the starting size, 1 for level 80 with Elemental Magic 100.</returns>
        public static float Progress01(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return 0f;
            }

            float along = Mathf.Clamp01((Progress.GetLevel(player) - skill.Level) / (float)(80 - skill.Level));
            return along * ElementalSkill.Factor(player);
        }

        /// <summary>
        /// The zone radius in meters.
        /// </summary>
        /// <param name="player">The caster. Null is the starting spell.</param>
        /// <param name="skill">The zone spell. A is the starting radius and B is the largest.</param>
        /// <returns>The radius in meters.</returns>
        public static float Radius(Player player, SkillDef skill)
        {
            return Mathf.Lerp(skill.A, skill.B, Progress01(player, skill));
        }

        /// <summary>
        /// The share of movement speed Difficult Terrain takes from foes.
        /// </summary>
        /// <param name="player">The caster. Null is the starting spell.</param>
        /// <param name="skill">The zone spell.</param>
        /// <returns>A share from 0.25 to 0.5.</returns>
        public static float Slow(Player player, SkillDef skill)
        {
            return Mathf.Lerp(StartSlow, EndSlow, Progress01(player, skill));
        }

        /// <summary>
        /// How long a zone lasts. Difficult Terrain and Sheet of Ice grow from 15 to 30 seconds with class level
        /// and Elemental Magic.
        /// </summary>
        /// <param name="player">The caster. Null is the starting spell.</param>
        /// <param name="skill">The zone spell.</param>
        /// <returns>The duration in seconds.</returns>
        public static float Duration(Player player, SkillDef skill)
        {
            return Mathf.Lerp(Seconds, EndSeconds, Progress01(player, skill));
        }

        /// <summary>
        /// Lays a zone at a point. Outdoors, Difficult Terrain also heaves the ground until the zone ends, and Sheet of Ice
        /// levels the ground, clears grass, and hides rocks and plants until the zone ends.
        /// </summary>
        /// <param name="player">The local player who cast it.</param>
        /// <param name="skill">The zone spell.</param>
        /// <param name="center">The middle of the zone, on the ground.</param>
        public static void Cast(Player player, SkillDef skill, Vector3 center)
        {
            bool ice = skill.Arg != null && skill.Arg.IndexOf("ice") >= 0;
            float radius = Radius(player, skill);
            float slow = ice ? 0f : Slow(player, skill);
            float seconds = Duration(player, skill);
            if (!ice)
            {
                TerrainHeave.Raise(center, radius, seconds);
            }

            ZPackage package = new ZPackage();
            package.Write(ice);
            package.Write(center);
            package.Write(radius);
            package.Write(slow);
            package.Write(player.GetPlayerID());
            package.Write(seconds);
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, package);
            }

            player.RaiseSkill(Skills.SkillType.ElementalMagic, 1f);
            SkillAudit.Detail("radius " + radius.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
        }

        private static void OnZone(long sender, ZPackage package)
        {
            Zone zone = new Zone();
            zone.Ice = package.ReadBool();
            zone.Center = package.ReadVector3();
            zone.Radius = package.ReadSingle();
            zone.Slow = package.ReadSingle();
            zone.Caster = package.ReadLong();
            zone.Ends = Time.time + package.ReadSingle();
            if (zone.Ice)
            {
                // The caster levels the ground and clears the grass; every client hides rocks and plants.
                Player local = Player.m_localPlayer;
                if (local != null && local.GetPlayerID() == zone.Caster)
                {
                    zone.IceGround = IceSheet.Flatten(zone.Center, zone.Radius);
                }

                zone.IceCover = IceSheet.Cover(zone.Center, zone.Radius);
                zone.Visual = new FieldVisual(zone.Center, zone.Radius, true);
            }
            else
            {
                // The broken ground is the only lasting sign of Difficult Terrain.
                FieldVisual.DirtBurst(zone.Center, zone.Radius);
            }

            zones.Add(zone);
        }

        /// <summary>
        /// Ends old zones, redraws new ones over the changed ground, trains the caster for each foe caught,
        /// and settles heaved terrain. Call once a frame.
        /// </summary>
        public static void Tick()
        {
            TerrainHeave.Tick();
            IceSheet.Tick();
            if (zones.Count == 0)
            {
                return;
            }

            for (int i = zones.Count - 1; i >= 0; i--)
            {
                Zone zone = zones[i];
                if (ZNet.instance == null || Time.time >= zone.Ends)
                {
                    zone.Visual?.Destroy();
                    if (zone.Ice)
                    {
                        IceSheet.End(zone.IceGround);
                        IceSheet.End(zone.IceCover);
                    }

                    zones.RemoveAt(i);
                    continue;
                }

                if (zone.Visual != null && zone.Redraws < 4 && Time.time >= zone.NextRedraw)
                {
                    zone.Redraws++;
                    zone.NextRedraw = Time.time + 0.5f;
                    zone.Visual.Drape();
                }

                Train(zone);
                Report(zone);
            }
        }

        // Writes one log line, on the client that moves the foe, for each foe the zone is slowing.
        private static void Report(Zone zone)
        {
            if (zone.Ice || Time.time < zone.NextReport)
            {
                return;
            }

            zone.NextReport = Time.time + 0.5f;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (Foe(foe) && foe.IsOwner() && Inside(zone, foe) && zone.Slowed.Add(foe))
                {
                    float slow = SlowOn(foe);
                    ZLog.Log("Difficult Terrain slowing " + foe.m_name + " by " + Mathf.RoundToInt(slow * 100f) + "%");
                }
            }
        }

        private static void Train(Zone zone)
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.GetPlayerID() != zone.Caster || Time.time < zone.NextScan)
            {
                return;
            }

            zone.NextScan = Time.time + 0.5f;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (Foe(foe) && Inside(zone, foe) && zone.Caught.Add(foe))
                {
                    player.RaiseSkill(Skills.SkillType.ElementalMagic, 1f);
                }
            }
        }

        private static bool Foe(Character character)
        {
            return character != null && !character.IsDead() && !character.IsPlayer() && !character.IsTamed()
                && character.GetFaction() != Character.Faction.Players;
        }

        private static bool Inside(Zone zone, Character character)
        {
            Vector3 point = character.transform.position;
            float height = point.y - zone.Center.y;
            float x = point.x - zone.Center.x;
            float z = point.z - zone.Center.z;
            return height <= Above && height >= -Below && (x * x) + (z * z) <= zone.Radius * zone.Radius;
        }

        /// <summary>
        /// Whether a foe is standing where a Sheet of Ice lies.
        /// </summary>
        /// <param name="character">The creature that is walking.</param>
        /// <returns>True for a foe on the ice. Players and tamed creatures are never on it.</returns>
        public static bool OnIce(Character character)
        {
            if (zones.Count == 0 || !Foe(character))
            {
                return false;
            }

            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i].Ice && Inside(zones[i], character))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The share of speed Difficult Terrain takes from this creature. Overlapping zones do not stack, and bosses feel a little over half.
        /// </summary>
        /// <param name="character">The creature that is moving.</param>
        /// <returns>0 when it is not slowed.</returns>
        public static float SlowOn(Character character)
        {
            if (zones.Count == 0 || !Foe(character) || character.IsFlying())
            {
                return 0f;
            }

            float slow = 0f;
            for (int i = 0; i < zones.Count; i++)
            {
                if (!zones[i].Ice && Inside(zones[i], character))
                {
                    slow = Mathf.Max(slow, zones[i].Slow);
                }
            }

            return character.IsBoss() ? slow * 0.55f : slow;
        }
    }

    /// <summary>
    /// Difficult Terrain's slow, applied where the game applies its own speed effects.
    /// </summary>
    [HarmonyPatch(typeof(SEMan), "ApplyStatusEffectSpeedMods")]
    public static class FieldSlowPatch
    {
        /// <summary>
        /// Cuts the speed of a foe inside Difficult Terrain.
        /// </summary>
        /// <param name="___m_character">The creature the speed belongs to.</param>
        /// <param name="speed">The speed after status effects.</param>
        [HarmonyPostfix]
        public static void Postfix(Character ___m_character, ref float speed)
        {
            speed *= 1f - FieldZones.SlowOn(___m_character);
        }
    }

    /// <summary>
    /// Gives foes on a Sheet of Ice true low-traction sliding physics after Character.CustomFixedUpdate.
    /// Preserves horizontal momentum, makes turning and braking sluggish so foes skid and overshoot,
    /// and amplifies knockback carry across the ice without halting movement.
    /// </summary>
    [HarmonyPatch(typeof(Character), nameof(Character.CustomFixedUpdate))]
    public static class FieldIcePatch
    {
        private const float NormalTraction = 0.95f;
        private const float BrakeTraction = 0.45f;
        private const float BossTraction = 2.4f;
        private const float MinPushAccel = 2.8f;
        private const float IceDrag = 0.28f;
        private const float KnockbackBoost = 1.35f;
        private const float MaxSlideSpeed = 12f;

        private sealed class SlideState
        {
            public Vector3 Velocity;
            public float LastSeen;
        }

        private static readonly Dictionary<int, SlideState> slides = new Dictionary<int, SlideState>();
        private static float nextPrune;

        /// <summary>
        /// Applies low-traction ice momentum to foes standing on a Sheet of Ice on their owning client.
        /// </summary>
        /// <param name="__instance">The character updated this physics step.</param>
        /// <param name="dt">Physics step duration.</param>
        [HarmonyPostfix]
        public static void Postfix(Character __instance, float dt)
        {
            if (__instance == null || dt <= 0f || !__instance.IsOwner())
            {
                return;
            }

            int id = __instance.GetInstanceID();
            if (__instance.IsFlying() || !FieldZones.OnIce(__instance))
            {
                slides.Remove(id);
                Prune();
                return;
            }

            Rigidbody body = __instance.GetComponent<Rigidbody>();
            if (body == null)
            {
                return;
            }

            Vector3 vel = body.linearVelocity;
            if (float.IsNaN(vel.x) || float.IsNaN(vel.z) || float.IsInfinity(vel.x) || float.IsInfinity(vel.z))
            {
                return;
            }

            Vector3 aiVel = new Vector3(vel.x, 0f, vel.z);
            SlideState state;
            if (!slides.TryGetValue(id, out state))
            {
                state = new SlideState();
                // Carry entry momentum onto the ice so the foe immediately begins gliding.
                state.Velocity = aiVel;
                state.LastSeen = Time.time;
                slides[id] = state;
            }
            else
            {
                state.LastSeen = Time.time;
                Vector3 prev = state.Velocity;
                float prevMag = prev.magnitude;
                float aiMag = aiVel.magnitude;
                Vector3 delta = aiVel - prev;

                // Sudden large velocity jumps (knockback / stagger push) carry extra momentum across the ice.
                bool boss = __instance.IsBoss();
                if (!boss && delta.magnitude > 4.5f && aiMag > prevMag + 2f)
                {
                    state.Velocity = prev + (delta * KnockbackBoost);
                }
                else
                {
                    bool brakingOrTurning = prevMag > 0.8f && (aiMag < prevMag * 0.45f || Vector3.Dot(prev.normalized, aiMag > 0.1f ? aiVel / aiMag : Vector3.zero) < 0.3f);
                    float traction = boss ? BossTraction : (brakingOrTurning ? BrakeTraction : NormalTraction);
                    float blend = 1f - Mathf.Exp(-traction * dt);
                    Vector3 next = Vector3.Lerp(prev, aiVel, blend);

                    // Ensure a foe trying to start moving from near-rest always gets a small push so it never stalls.
                    if (aiMag > 0.25f && prevMag < 1.2f)
                    {
                        Vector3 pushed = Vector3.MoveTowards(prev, aiVel, MinPushAccel * dt);
                        if (pushed.sqrMagnitude > next.sqrMagnitude)
                        {
                            next = pushed;
                        }
                    }

                    // Gentle ice drag so an unpowered slide gradually settles instead of gliding forever.
                    next *= Mathf.Exp(-IceDrag * dt);
                    state.Velocity = next;
                }
            }

            float speed = state.Velocity.magnitude;
            if (speed > MaxSlideSpeed)
            {
                state.Velocity *= MaxSlideSpeed / speed;
            }

            if (!float.IsNaN(state.Velocity.x) && !float.IsNaN(state.Velocity.z))
            {
                vel.x = state.Velocity.x;
                vel.z = state.Velocity.z;
                body.linearVelocity = vel;
            }

            Prune();
        }

        private static void Prune()
        {
            if (slides.Count == 0 || Time.time < nextPrune)
            {
                return;
            }

            nextPrune = Time.time + 2f;
            List<int> stale = null;
            float cutoff = Time.time - 1.5f;
            foreach (KeyValuePair<int, SlideState> entry in slides)
            {
                if (entry.Value.LastSeen < cutoff)
                {
                    if (stale == null)
                    {
                        stale = new List<int>();
                    }

                    stale.Add(entry.Key);
                }
            }

            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                {
                    slides.Remove(stale[i]);
                }
            }
        }
    }
}
