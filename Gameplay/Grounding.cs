using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The wizard's tether to one Grounding Stone in each world. It is not a spawn point.
    /// Each stone carries a lasting id on its ZDO. When a stone's ZDO is destroyed, wherever that happens, the id is
    /// written to a world global key, which the server saves and syncs to every client, so a bound wizard learns of it
    /// even when the stone's zone is not loaded on their machine.
    /// </summary>
    internal static class Grounding
    {
        private const string IdField = "vc_ground_id";
        private const string GonePrefix = "vc_ground_gone_";
        private const string LostPrefix = "vc_ground_lost_";
        private const float NearStone = 4f;

        private static string Key()
        {
            return ZNet.instance != null ? "vc_ground_" + ZNet.instance.GetWorldUID().ToString(CultureInfo.InvariantCulture) : null;
        }

        /// <summary>
        /// Ties the wizard to a stone, remembering the spot beside it where the wizard will arrive and the stone's id.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <param name="stone">Where the stone stands.</param>
        /// <param name="view">The stone's network view, which holds its id.</param>
        internal static void Bind(Player player, Vector3 stone, ZNetView view)
        {
            string key = Key();
            if (player == null || key == null)
            {
                return;
            }

            Vector3 out_ = player.transform.position - stone;
            out_.y = 0f;
            out_ = out_.sqrMagnitude > 0.01f ? out_.normalized : Vector3.forward;
            Vector3 stand = stone + (out_ * 1.35f);
            stand.y = Mathf.Max(stone.y, player.transform.position.y) + 0.2f;
            string id = EnsureId(view);
            string value = string.Format(CultureInfo.InvariantCulture, "{0};{1};{2}", stand.x, stand.y, stand.z);
            SaveSync.Write(player, key, id.Length > 0 ? value + ";" + id : value);
        }

        /// <summary>
        /// The arrival spot beside the stone this wizard is grounded to in this world, if that stone still stands.
        /// A bind whose stone was destroyed is cleared.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <param name="spot">The arrival spot.</param>
        /// <returns>False when the wizard is not grounded here or the bound stone was destroyed.</returns>
        internal static bool TryGet(Player player, out Vector3 spot)
        {
            bool destroyed;
            return TryGet(player, out spot, out destroyed);
        }

        /// <summary>
        /// The arrival spot beside the stone this wizard is grounded to in this world, if that stone still stands.
        /// A bind whose stone was destroyed is cleared.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <param name="spot">The arrival spot.</param>
        /// <param name="destroyed">True when the wizard was grounded but the bound stone has been destroyed.</param>
        /// <returns>False when the wizard is not grounded here or the bound stone was destroyed.</returns>
        internal static bool TryGet(Player player, out Vector3 spot, out bool destroyed)
        {
            destroyed = false;
            spot = Vector3.zero;
            string key = Key();
            string value = key != null ? SaveSync.Read(player, key) : null;
            string[] parts = string.IsNullOrEmpty(value) ? null : value.Split(';');
            float x;
            float y;
            float z;
            if (parts == null || (parts.Length != 3 && parts.Length != 4)
                || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
            {
                return false;
            }

            spot = new Vector3(x, y, z);
            string id = parts.Length == 4 ? parts[3] : string.Empty;
            if (id.Length > 0)
            {
                if (ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(GonePrefix + id))
                {
                    destroyed = true;
                }
                else
                {
                    ZDO near = LoadedStoneNear(spot);
                    string nearId = near != null ? near.GetString(IdField) : string.Empty;
                    if (near != null && (nearId == id || nearId.Length == 0))
                    {
                        return true;
                    }

                    // Another stone stands here, or none. If the surroundings are fully loaded, the bound stone is gone.
                    destroyed = near != null ? ZoneSystem.instance != null && ZoneSystem.instance.IsZoneLoaded(spot) : AreaReady(spot);
                }
            }
            else
            {
                // Bound before stones had ids: learn the id from the stone when it is loaded, otherwise look for it.
                ZDO near = LoadedStoneNear(spot);
                if (near != null)
                {
                    string found = near.GetString(IdField);
                    if (found.Length > 0)
                    {
                        SaveSync.Write(player, key, string.Join(";", parts) + ";" + found);
                    }

                    return true;
                }

                if (LostNear(spot) || AreaReady(spot) || (ZNet.instance != null && ZNet.instance.IsServer() && !AnyStoneNear(spot)))
                {
                    destroyed = true;
                }
            }

            if (destroyed)
            {
                SaveSync.Write(player, key, string.Empty);
                spot = Vector3.zero;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Gives a loaded Grounding Stone its lasting id when this machine owns it and it has none yet.
        /// </summary>
        /// <param name="view">The stone's network view.</param>
        /// <returns>The stone's id, or an empty string when it has none yet.</returns>
        internal static string EnsureId(ZNetView view)
        {
            if (view == null || !view.IsValid())
            {
                return string.Empty;
            }

            ZDO zdo = view.GetZDO();
            string id = zdo.GetString(IdField);
            if (id.Length == 0 && zdo.IsOwner())
            {
                id = System.Guid.NewGuid().ToString("N");
                zdo.Set(IdField, id);
            }

            return id;
        }

        private static string LostKey(Vector3 stone)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}_{2}_{3}", LostPrefix, Mathf.RoundToInt(stone.x * 10f), Mathf.RoundToInt(stone.y * 10f), Mathf.RoundToInt(stone.z * 10f));
        }

        // True when a Grounding Stone destroyed before it had an id stood within reach of this arrival spot.
        private static bool LostNear(Vector3 spot)
        {
            if (ZoneSystem.instance == null)
            {
                return false;
            }

            foreach (string line in ZoneSystem.instance.GetGlobalKeys())
            {
                if (line == null || !line.StartsWith(LostPrefix, System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string[] parts = line.Substring(LostPrefix.Length).Split('_');
                int x;
                int y;
                int z;
                if (parts.Length == 3
                    && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x)
                    && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out y)
                    && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out z)
                    && Utils.DistanceXZ(new Vector3(x / 10f, y / 10f, z / 10f), spot) < NearStone)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsStone(int prefab)
        {
            for (int v = 1; v <= ArcaneGeometry.Variations; v++)
            {
                if (prefab == (ArcaneDevices.StonePrefab + v).GetStableHashCode())
                {
                    return true;
                }
            }

            return false;
        }

        private static bool AreaReady(Vector3 spot)
        {
            return ZNetScene.instance != null && ZoneSystem.instance != null && ZNetScene.instance.IsAreaReady(spot);
        }

        // The closest Grounding Stone ZDO within a few meters of the arrival spot, when its zone is loaded here.
        private static ZDO LoadedStoneNear(Vector3 spot)
        {
            if (ZDOMan.instance == null || ZoneSystem.instance == null || !ZoneSystem.instance.IsZoneLoaded(spot))
            {
                return null;
            }

            List<ZDO> zdos = new List<ZDO>();
            ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(spot), new SimulationDistance(1, 0), zdos);
            return Closest(zdos, spot);
        }

        // Server only: the server holds every ZDO, so it can look for a stone in an unloaded zone.
        private static bool AnyStoneNear(Vector3 spot)
        {
            if (ZDOMan.instance == null)
            {
                return true;
            }

            for (int v = 1; v <= ArcaneGeometry.Variations; v++)
            {
                List<ZDO> zdos = new List<ZDO>();
                int index = 0;
                while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(ArcaneDevices.StonePrefab + v, zdos, ref index))
                {
                }

                if (Closest(zdos, spot) != null)
                {
                    return true;
                }
            }

            return false;
        }

        private static ZDO Closest(List<ZDO> zdos, Vector3 spot)
        {
            ZDO best = null;
            float bestDistance = NearStone;
            for (int i = 0; i < zdos.Count; i++)
            {
                ZDO zdo = zdos[i];
                if (zdo == null || !IsStone(zdo.GetPrefab()))
                {
                    continue;
                }

                float distance = Utils.DistanceXZ(zdo.GetPosition(), spot);
                if (distance < bestDistance)
                {
                    best = zdo;
                    bestDistance = distance;
                }
            }

            return best;
        }

        // Runs on every machine that holds the ZDO when it is destroyed, the server always among them.
        // Unloading a zone only removes the GameObject, never the ZDO, so this is not called for unloaded stones.
        [HarmonyPatch(typeof(ZDOMan), "HandleDestroyedZDO")]
        private static class ZdoDestroyed
        {
            private static void Prefix(ZDOID uid)
            {
                try
                {
                    ZDO zdo = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(uid) : null;
                    if (zdo == null || ZoneSystem.instance == null || !IsStone(zdo.GetPrefab()))
                    {
                        return;
                    }

                    string id = zdo.GetString(IdField);
                    if (id.Length > 0)
                    {
                        if (!ZoneSystem.instance.GetGlobalKey(GonePrefix + id))
                        {
                            ZoneSystem.instance.SetGlobalKey(GonePrefix + id);
                        }
                    }
                    else
                    {
                        // A stone from before ids were given is remembered by where it stood.
                        string lost = LostKey(zdo.GetPosition());
                        if (!ZoneSystem.instance.GetGlobalKey(lost))
                        {
                            ZoneSystem.instance.SetGlobalKey(lost);
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not note a destroyed Grounding Stone: " + ex);
                }
            }
        }
    }
}
