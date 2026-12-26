using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Places three Wizard Spires in each biome once per world, and hands their positions to every client.
    /// The server alone places them. Clients only receive nearby objects, so the list travels by routed RPC.
    /// </summary>
    internal static class SpireWorld
    {
        /// <summary>One spire that was placed with the world.</summary>
        internal struct Entry
        {
            public Vector3 Position;
            public Heightmap.Biome Biome;
        }

        internal const string WorldKey = "vc_spire_world";
        internal const string BiomeKey = "vc_spire_biome";
        internal const string SnappedKey = "vc_spire_snapped";

        private const string SeededKey = "vc_wizard_spires_seeded";
        private const string DeepNorthKey = "vc_wizard_spires_deepnorth";
        private const string AskRpc = "VC_SpireAsk";
        private const string ListRpc = "VC_SpireList";
        private const int PerBiome = 3;
        private const float SettleSeconds = 10f;
        private const float AskSeconds = 5f;
        private const float ClearRadius = 9f;
        private const int WantedCandidates = 250;
        private const int MaxAttempts = 120000;

        // The rarest ground picks first, so the spacing rules do not crowd it out.
        private static readonly Heightmap.Biome[] Biomes =
        {
            Heightmap.Biome.AshLands, Heightmap.Biome.Mountain, Heightmap.Biome.Swamp, Heightmap.Biome.Mistlands,
            Heightmap.Biome.Plains, Heightmap.Biome.BlackForest, Heightmap.Biome.Meadows, Heightmap.Biome.DeepNorth
        };

        // Each pass relaxes: spacing within a biome, spacing to other biomes' spires, height above water, slope, and fresh ground.
        private static readonly float[][] Passes =
        {
            new float[] { 1500f, 900f, 1.5f, 2.5f, 1f },
            new float[] { 1000f, 600f, 1f, 3.5f, 1f },
            new float[] { 600f, 300f, 0.5f, 5f, 1f },
            new float[] { 250f, 100f, 0.2f, 7f, 0f },
            new float[] { 60f, 40f, -0.3f, 12f, 0f }
        };

        private struct Candidate
        {
            public Vector3 Position;
            public float AboveWater;
            public float Slope;
            public bool Fresh;
        }

        private static readonly List<Entry> spires = new List<Entry>();
        private static ZRoutedRpc registeredOn;
        private static bool known;
        private static float readyAt = -1f;
        private static float nextAsk;

        /// <summary>Bumps each time the spire list changes.</summary>
        internal static int Version { get; private set; }

        /// <summary>The world spires this client knows about.</summary>
        internal static IReadOnlyList<Entry> All
        {
            get { return spires; }
        }

        /// <summary>
        /// Registers the list RPCs for this session, places the spires on the server, and asks for the list on a client.
        /// Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            if (ZRoutedRpc.instance == null || ZNet.instance == null)
            {
                Reset();
                return;
            }

            if (registeredOn != ZRoutedRpc.instance)
            {
                Reset();
                registeredOn = ZRoutedRpc.instance;
                registeredOn.Register(AskRpc, OnAsk);
                registeredOn.Register<ZPackage>(ListRpc, OnList);
            }

            if (ZNet.instance.IsServer())
            {
                TickServer();
                return;
            }

            if (!known && Player.m_localPlayer != null && Time.time >= nextAsk)
            {
                nextAsk = Time.time + AskSeconds;
                ZRoutedRpc.instance.InvokeRoutedRPC(AskRpc);
            }
        }

        private static void Reset()
        {
            registeredOn = null;
            readyAt = -1f;
            nextAsk = 0f;
            known = false;
            if (spires.Count > 0)
            {
                spires.Clear();
                Version++;
            }
        }

        private static void TickServer()
        {
            if (known)
            {
                return;
            }

            if (WorldGenerator.instance == null || ZDOMan.instance == null || ZNetScene.instance == null
                || ZoneSystem.instance == null || !ZoneSystem.instance.LocationsGenerated)
            {
                readyAt = -1f;
                return;
            }

            // A short wait so the saved objects and global keys are in before the one-time check reads them.
            if (readyAt < 0f)
            {
                readyAt = Time.time + SettleSeconds;
            }

            if (Time.time < readyAt)
            {
                return;
            }

            known = true;
            try
            {
                Load();
                bool seeded = ZoneSystem.instance.GetGlobalKey(SeededKey);
                if (!seeded && spires.Count == 0)
                {
                    Seed();
                }

                if (!seeded)
                {
                    ZoneSystem.instance.SetGlobalKey(SeededKey);
                }

                BackfillDeepNorth();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not place the Wizard Spires: " + ex);
            }

            Version++;
            Send(ZRoutedRpc.Everybody);
        }

        // Only spires placed with the world count. Spires a player built with the hammer are left alone.
        private static void Load()
        {
            spires.Clear();
            List<ZDO> found = new List<ZDO>();
            for (int variation = 1; variation <= SpireGeometry.Variations; variation++)
            {
                int index = 0;
                while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(VariantName(variation), found, ref index))
                {
                }
            }

            for (int i = 0; i < found.Count; i++)
            {
                if (found[i].GetLong(WorldKey, 0L) != 0L)
                {
                    spires.Add(new Entry { Position = found[i].GetPosition(), Biome = (Heightmap.Biome)found[i].GetInt(BiomeKey, 0) });
                }
            }
        }

        private static string VariantName(int variation)
        {
            return variation == 1 ? WizardSpire.PrefabName : WizardSpire.PrefabName + "_" + variation;
        }

        // Worlds seeded before Deep North joined the list already carry the seeded key and their 21 spires.
        // They get the 3 Deep North spires once, and nothing in the other biomes is placed again.
        private static void BackfillDeepNorth()
        {
            if (ZoneSystem.instance.GetGlobalKey(DeepNorthKey))
            {
                return;
            }

            int have = 0;
            List<Vector3> taken = new List<Vector3>();
            for (int i = 0; i < spires.Count; i++)
            {
                taken.Add(spires[i].Position);
                if (spires[i].Biome == Heightmap.Biome.DeepNorth)
                {
                    have++;
                }
            }

            if (have == 0)
            {
                System.Random random = new System.Random();
                PlaceBiome(Heightmap.Biome.DeepNorth, random, WorldId(), taken);
            }

            ZoneSystem.instance.SetGlobalKey(DeepNorthKey);
        }

        private static long WorldId()
        {
            long world = ZNet.instance.GetWorldUID();
            return world == 0L ? 1L : world;
        }

        private static void Seed()
        {
            System.Random random = new System.Random();
            long world = WorldId();
            List<Vector3> taken = new List<Vector3>();
            for (int b = 0; b < Biomes.Length; b++)
            {
                PlaceBiome(Biomes[b], random, world, taken);
            }
        }

        // Places up to three spires in one biome, keeping clear of the spires already in taken, and adds the new ones to it.
        private static void PlaceBiome(Heightmap.Biome biome, System.Random random, long world, List<Vector3> taken)
        {
                List<Candidate> candidates = Candidates(biome, random);
                List<Vector3> mine = new List<Vector3>();
                for (int pass = 0; pass < Passes.Length && mine.Count < PerBiome; pass++)
                {
                    float[] rule = Passes[pass];
                    for (int i = 0; i < candidates.Count && mine.Count < PerBiome; i++)
                    {
                        Candidate c = candidates[i];
                        if (c.AboveWater < rule[2] || c.Slope > rule[3] || (rule[4] > 0f && !c.Fresh))
                        {
                            continue;
                        }

                        if (!Apart(c.Position, mine, rule[0]) || !Apart(c.Position, taken, rule[1]))
                        {
                            continue;
                        }

                        mine.Add(c.Position);
                    }
                }

                for (int i = 0; i < mine.Count; i++)
                {
                    Place(mine[i], biome, random, world);
                    taken.Add(mine[i]);
                }

                Debug.Log("Valheim Classes placed " + mine.Count + " Wizard Spires in " + biome + ".");
        }

        private static bool Apart(Vector3 point, List<Vector3> others, float distance)
        {
            for (int i = 0; i < others.Count; i++)
            {
                if (Utils.DistanceXZ(point, others[i]) < distance)
                {
                    return false;
                }
            }

            return true;
        }

        private static List<Candidate> Candidates(Heightmap.Biome biome, System.Random random)
        {
            List<Candidate> list = new List<Candidate>();
            float water = ZoneSystem.instance.m_waterLevel;
            // The Ashlands and the Deep North sit at the world's edges, so their search reaches a little farther out.
            float radius = biome == Heightmap.Biome.AshLands || biome == Heightmap.Biome.DeepNorth ? 10000f : 9500f;
            for (int attempt = 0; attempt < MaxAttempts && list.Count < WantedCandidates; attempt++)
            {
                float angle = (float)(random.NextDouble() * Math.PI * 2.0);
                float range = Mathf.Sqrt((float)random.NextDouble()) * radius;
                float x = Mathf.Cos(angle) * range;
                float z = Mathf.Sin(angle) * range;
                if (WorldGenerator.instance.GetBiome(x, z) != biome)
                {
                    continue;
                }

                Color mask;
                float height = WorldGenerator.instance.GetHeight(x, z, out mask);
                if (height - water < -0.3f || (biome == Heightmap.Biome.AshLands && mask.a > 0.3f))
                {
                    continue;
                }

                float slope = 0f;
                bool inside = true;
                for (int i = 0; i < 8 && inside; i++)
                {
                    float turn = i * Mathf.PI / 4f;
                    float px = x + (Mathf.Cos(turn) * 10f);
                    float pz = z + (Mathf.Sin(turn) * 10f);
                    inside = WorldGenerator.instance.GetBiome(px, pz) == biome;
                    Color side;
                    float other = WorldGenerator.instance.GetHeight(px, pz, out side);
                    slope = Mathf.Max(slope, Mathf.Abs(other - height));
                    inside = inside && !(biome == Heightmap.Biome.AshLands && side.a > 0.5f);
                }

                Vector3 point = new Vector3(x, height, z);
                if (!inside || OnLocation(point))
                {
                    continue;
                }

                // Ground nobody has visited holds no base, and its plants have not grown yet.
                bool fresh = !Generated(point);
                list.Add(new Candidate { Position = point, AboveWater = height - water, Slope = slope, Fresh = fresh });
            }

            return list;
        }

        // IsZoneGenerated is private, so it is called through reflection. When it is missing, every zone reads as fresh.
        private static bool Generated(Vector3 point)
        {
            MethodInfo method = AccessTools.Method(typeof(ZoneSystem), "IsZoneGenerated");
            return method != null && (bool)method.Invoke(ZoneSystem.instance, new object[] { ZoneSystem.GetZone(point) });
        }

        private static bool OnLocation(Vector3 point)
        {
            foreach (ZoneSystem.LocationInstance place in ZoneSystem.instance.GetLocationList())
            {
                float keep = (place.m_location != null ? place.m_location.m_exteriorRadius : 0f) + 15f;
                if (Utils.DistanceXZ(point, place.m_position) < keep)
                {
                    return true;
                }
            }

            return false;
        }

        private static void Place(Vector3 point, Heightmap.Biome biome, System.Random random, long world)
        {
            int hash = VariantName(1 + random.Next(SpireGeometry.Variations)).GetStableHashCode();
            ZDO zdo = ZDOMan.instance.CreateNewZDO(point, hash);
            // Persistent first, so every later write marks the save chunk as changed.
            zdo.Persistent = true;
            zdo.Type = ZDO.ObjectType.Default;
            zdo.SetPrefab(hash);
            zdo.SetRotation(Quaternion.Euler(0f, (float)(random.NextDouble() * 360.0), 0f));
            zdo.Set(BiomeKey, (int)biome);
            zdo.Set(WorldKey, world);
            spires.Add(new Entry { Position = point, Biome = biome });
        }

        private static void OnAsk(long sender)
        {
            if (ZNet.instance != null && ZNet.instance.IsServer() && known)
            {
                Send(sender);
            }
        }

        private static void Send(long target)
        {
            ZPackage package = new ZPackage();
            package.Write(spires.Count);
            for (int i = 0; i < spires.Count; i++)
            {
                package.Write((int)spires[i].Biome);
                package.Write(spires[i].Position);
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(target, ListRpc, package);
        }

        private static void OnList(long sender, ZPackage package)
        {
            // The host built the list and already holds it.
            if (ZNet.instance == null || ZNet.instance.IsServer())
            {
                return;
            }

            spires.Clear();
            int count = package.ReadInt();
            for (int i = 0; i < count; i++)
            {
                Heightmap.Biome biome = (Heightmap.Biome)package.ReadInt();
                spires.Add(new Entry { Biome = biome, Position = package.ReadVector3() });
            }

            known = true;
            Version++;
        }

        // Keeps trees and rocks from growing through a world spire when its zone is first built.
        [HarmonyPatch(typeof(ZoneSystem), "PlaceVegetation")]
        private static class KeepClear
        {
            private static void Prefix(object[] __args)
            {
                if (spires.Count == 0 || __args == null)
                {
                    return;
                }

                Vector3 center = Vector3.zero;
                IList areas = null;
                for (int i = 0; i < __args.Length; i++)
                {
                    if (__args[i] is Vector3 point)
                    {
                        center = point;
                    }
                    else if (__args[i] is IList list && areas == null)
                    {
                        areas = list;
                    }
                }

                Type area = AccessTools.Inner(typeof(ZoneSystem), "ClearArea");
                if (areas == null || area == null)
                {
                    return;
                }

                for (int i = 0; i < spires.Count; i++)
                {
                    Vector3 spire = spires[i].Position;
                    if (Mathf.Abs(spire.x - center.x) < 32f + ClearRadius && Mathf.Abs(spire.z - center.z) < 32f + ClearRadius)
                    {
                        areas.Add(Activator.CreateInstance(area, spire, ClearRadius));
                    }
                }
            }
        }

        // The hammer cannot take down a spire that came with the world.
        [HarmonyPatch(typeof(Piece), nameof(Piece.CanBeRemoved))]
        private static class NoRemoval
        {
            private static void Postfix(Piece __instance, ref bool __result)
            {
                SpireGround ground = __instance.GetComponent<SpireGround>();
                if (ground != null && ground.FromWorld)
                {
                    __result = false;
                }
            }
        }
    }

    // Settles a world spire onto the real terrain the first time it appears. Hammer-built spires are not moved.
    internal sealed class SpireGround : MonoBehaviour
    {
        internal bool FromWorld
        {
            get
            {
                ZNetView view = GetComponent<ZNetView>();
                return view != null && view.IsValid() && view.GetZDO().GetLong(SpireWorld.WorldKey, 0L) != 0L;
            }
        }

        private void OnDestroy()
        {
            ArcaneTravel.RemoveAnchor(this);
        }

        private void Start()
        {
            ZNetView live = GetComponent<ZNetView>();
            if (live != null && live.IsValid())
            {
                ArcaneTravel.AddAnchor(this);
            }

            InvokeRepeating(nameof(Settle), 0.1f, 1f);
        }

        private void Settle()
        {
            ZNetView view = GetComponent<ZNetView>();
            if (!FromWorld || view.GetZDO().GetBool(SpireWorld.SnappedKey, false))
            {
                CancelInvoke(nameof(Settle));
                return;
            }

            float height;
            Vector3 position = transform.position;
            if (!Heightmap.GetHeight(position, out height))
            {
                return;
            }

            position.y = height;
            transform.position = position;
            Physics.SyncTransforms();
            if (view.IsOwner())
            {
                view.GetZDO().SetPosition(position);
                view.GetZDO().Set(SpireWorld.SnappedKey, true);
            }

            CancelInvoke(nameof(Settle));
        }
    }
}
