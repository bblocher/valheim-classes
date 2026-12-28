using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The ground Creeping Vines and Entangle grow over. Every client keeps the same patch, shows it, and
    /// afflicts the foes it owns that stand inside.
    /// </summary>
    internal static class GroveZones
    {
        private const string Rpc = "VC_Grove";
        private const float StartRadius = 3.5f;
        private const float EndRadius = 8.5f;
        private const float Above = 5f;
        private const float Below = 6f;

        private sealed class Zone
        {
            public bool Roots;
            public Vector3 Center;
            public float Radius;
            public float Ends;
            public long Caster;
            public string SkillId;
            public float Dot;
            public float NextScan;
            public GroveVisual Visual;
            public readonly HashSet<Character> Held = new HashSet<Character>();
            public readonly HashSet<Character> Wrapped = new HashSet<Character>();
        }

        private const string GripRpc = "VC_GroveGrip";

        private static readonly List<Zone> zones = new List<Zone>();
        private static ZRoutedRpc listening;

        /// <summary>
        /// Whether this row grows over an area.
        /// </summary>
        /// <param name="skill">The catalog row.</param>
        /// <returns>True for Creeping Vines and Entangle.</returns>
        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.Arg != null && skill.Arg.IndexOf("grove") >= 0;
        }

        /// <summary>
        /// Whether this row puts vines or roots on one foe instead of growing over an area.
        /// </summary>
        /// <param name="skill">The catalog row.</param>
        /// <returns>True for Snare and Root.</returns>
        internal static bool IsSingle(SkillDef skill)
        {
            return skill != null && skill.Arg != null && skill.Arg.IndexOf("vinegrip") >= 0;
        }

        /// <summary>
        /// Whether this row is one of the growing spells, over an area or on one foe.
        /// </summary>
        /// <param name="skill">The catalog row.</param>
        /// <returns>True for Creeping Vines, Entangle, Snare, and Root.</returns>
        internal static bool Grows(SkillDef skill)
        {
            return Is(skill) || IsSingle(skill);
        }

        /// <summary>
        /// Registers the message that shares a new patch with every client, once for each world joined.
        /// </summary>
        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(Rpc, OnZone);
            listening.Register<ZPackage>(GripRpc, OnGrip);
        }

        /// <summary>
        /// How long the patch and its hold last. The catalog length when the spell is learned, three times that at level 80,
        /// and up to four times that at level 80 with Nature 100.
        /// </summary>
        /// <param name="player">The caster. Null is the starting spell.</param>
        /// <param name="skill">The spell.</param>
        /// <returns>The duration in seconds.</returns>
        internal static float Seconds(Player player, SkillDef skill)
        {
            if (skill == null)
            {
                return 0f;
            }

            float start = skill.Op == "root" ? skill.B + 2f : skill.B;
            if (player == null)
            {
                return start;
            }

            return start * Mathf.Lerp(1f, 3f, Along(player, skill)) * NatureSkill.DurationFactor(player);
        }

        private static float Along(Player player, SkillDef skill)
        {
            return Mathf.Clamp01((Progress.GetLevel(player) - skill.Level) / (float)Mathf.Max(1, 80 - skill.Level));
        }

        /// <summary>
        /// The radius in meters: 3.5 when the spell is learned, growing with class level to 8.5 at level 80, and further with Nature.
        /// </summary>
        /// <param name="player">The caster. Null is the starting spell.</param>
        /// <param name="skill">The spell.</param>
        /// <returns>The radius.</returns>
        internal static float Radius(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return StartRadius;
            }

            return Mathf.Lerp(StartRadius, EndRadius, Along(player, skill)) * NatureSkill.Factor(player);
        }

        /// <summary>
        /// Grows a patch at a point for every client.
        /// </summary>
        /// <param name="player">The local Druid who cast it.</param>
        /// <param name="skill">The spell.</param>
        /// <param name="center">The middle of the patch, on the ground.</param>
        /// <param name="dot">Poison dealt each tick by vines. Roots deal none.</param>
        /// <param name="seconds">How long the patch lasts.</param>
        internal static void Cast(Player player, SkillDef skill, Vector3 center, float dot, float seconds)
        {
            float radius = Radius(player, skill);
            ZPackage package = new ZPackage();
            package.Write(skill.Op == "root");
            package.Write(center);
            package.Write(radius);
            package.Write(seconds);
            package.Write(player.GetPlayerID());
            package.Write(skill.Id);
            package.Write(dot);
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, package);
            }

            SkillAudit.Detail("radius " + radius.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Winds vines or roots around one foe for every client. The client that moves the foe applies the hold.
        /// </summary>
        /// <param name="player">The local Druid who cast it.</param>
        /// <param name="skill">The spell.</param>
        /// <param name="foe">The targeted foe.</param>
        /// <param name="dot">Poison dealt each tick by vines. Roots deal none.</param>
        /// <param name="seconds">How long the hold lasts.</param>
        internal static void Grip(Player player, SkillDef skill, Character foe, float dot, float seconds)
        {
            ZPackage package = new ZPackage();
            package.Write(foe.GetZDOID());
            package.Write(seconds);
            package.Write(player.GetPlayerID());
            package.Write(skill.Id);
            package.Write(dot);
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, GripRpc, package);
            }
        }

        private static void OnGrip(long sender, ZPackage package)
        {
            ZDOID id = package.ReadZDOID();
            float seconds = package.ReadSingle();
            long caster = package.ReadLong();
            SkillDef skill = SkillCatalog.Find(package.ReadString());
            float dot = package.ReadSingle();
            GameObject body = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(id) : null;
            Character foe = body != null ? body.GetComponent<Character>() : null;
            if (skill == null || foe == null || foe.IsDead())
            {
                return;
            }

            if (!Application.isBatchMode)
            {
                GroveVisual.Grip(foe, skill.Op == "root", seconds);
            }

            if (foe.IsOwner())
            {
                SkillCast.GroveAfflict(foe, skill, caster, dot, seconds);
            }
        }

        private static void OnZone(long sender, ZPackage package)
        {
            Zone zone = new Zone();
            zone.Roots = package.ReadBool();
            zone.Center = package.ReadVector3();
            zone.Radius = package.ReadSingle();
            float seconds = package.ReadSingle();
            zone.Ends = Time.time + seconds;
            zone.Caster = package.ReadLong();
            zone.SkillId = package.ReadString();
            zone.Dot = package.ReadSingle();
            if (Application.isBatchMode)
            {
                zone.Visual = null;
            }
            else
            {
                zone.Visual = GroveVisual.Patch(zone.Center, zone.Radius, zone.Roots, seconds, State.ClassAudio.IsLocalPlayerId(zone.Caster));
            }

            zones.Add(zone);
        }

        /// <summary>
        /// Catches foes standing in a patch and drops finished patches. Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            for (int i = zones.Count - 1; i >= 0; i--)
            {
                Zone zone = zones[i];
                float left = zone.Ends - Time.time;
                if (ZNet.instance == null || left <= 0f)
                {
                    zones.RemoveAt(i);
                    continue;
                }

                if (Time.time < zone.NextScan || left < 0.5f)
                {
                    continue;
                }

                zone.NextScan = Time.time + 0.25f;
                Scan(zone, left);
            }
        }

        private static void Scan(Zone zone, float left)
        {
            SkillDef skill = SkillCatalog.Find(zone.SkillId);
            if (skill == null)
            {
                return;
            }

            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (!Foe(foe) || !Inside(zone, foe))
                {
                    continue;
                }

                if (zone.Visual != null && zone.Wrapped.Add(foe))
                {
                    zone.Visual.Wrap(foe);
                }

                // The status lives on the client that moves the foe, so the slow really holds it.
                if (foe.IsOwner() && zone.Held.Add(foe))
                {
                    SkillCast.GroveAfflict(foe, skill, zone.Caster, zone.Dot, left);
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
            float reach = zone.Radius + character.GetRadius();
            return height <= Above && height >= -Below && (x * x) + (z * z) <= reach * reach;
        }
    }
}
