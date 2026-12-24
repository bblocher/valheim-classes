using System.Collections.Generic;
using Splatform;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Local mist sight and short-lived creature pings. Nothing is written onto the saved map.
    /// </summary>
    public static class Sense
    {
        private static GameObject demister;
        private static long demisterOwner;
        private static bool demisterFailed;
        private static float pinWait = 3f;
        private static readonly List<Minimap.PinData> pins = new List<Minimap.PinData>();

        /// <summary>
        /// Keeps the local player's mist sight and creature pings in step with their skills.
        /// </summary>
        /// <param name="player">The local player. Other clients draw their own.</param>
        public static void Tick(Player player)
        {
            if (player == null)
            {
                ClearDemister();
                ClearPins();
                return;
            }

            if (SeesMist(player))
            {
                EnsureDemister(player);
            }
            else
            {
                ClearDemister();
            }

            pinWait += Time.deltaTime;
            float range = Mathf.Max(SkillMath.Stat(player, "ping"), SkillMath.Aura(player, "pingAura"));
            if (range <= 0f)
            {
                ClearPins();
                return;
            }

            if (pinWait < 3f)
            {
                return;
            }

            pinWait = 0f;
            RefreshPins(player, range);
        }

        private static bool SeesMist(Player player)
        {
            if (SkillMath.Aura(player, "mist") >= 1f)
            {
                return true;
            }

            if (GameRefs.Players == null)
            {
                return false;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player bard = GameRefs.Players[i];
                if (bard == null || Vector3.Distance(bard.transform.position, player.transform.position) > 20f)
                {
                    continue;
                }

                if (SkillCast.AnySong(bard, "mist"))
                {
                    return true;
                }
            }

            return false;
        }

        private static void EnsureDemister(Player player)
        {
            long owner = player.GetPlayerID();
            if (demister != null && demisterOwner == owner)
            {
                return;
            }

            // Stripping the wisp's net view can destroy the object. Do not spawn that prefab again.
            if (demister == null && demisterOwner == owner)
            {
                demisterFailed = true;
            }

            if (demisterFailed)
            {
                if (demister == null || demisterOwner != owner)
                {
                    if (demister != null)
                    {
                        Object.Destroy(demister);
                    }

                    demisterOwner = owner;
                    AttachLight(player);
                }

                return;
            }

            ClearDemister();
            demisterOwner = owner;
            GameObject prefab = FindDemister();
            if (prefab != null)
            {
                try
                {
                    demister = Object.Instantiate(prefab, player.transform);
                    demister.transform.localPosition = Vector3.up * 0.6f;
                    ZNetView view = demister.GetComponent<ZNetView>();
                    if (view != null)
                    {
                        Object.Destroy(view);
                    }

                    ZSyncTransform sync = demister.GetComponent<ZSyncTransform>();
                    if (sync != null)
                    {
                        Object.Destroy(sync);
                    }

                    return;
                }
                catch (System.Exception)
                {
                    demisterFailed = true;
                    if (demister != null)
                    {
                        Object.Destroy(demister);
                        demister = null;
                    }
                }
            }

            AttachLight(player);
        }

        private static void AttachLight(Player player)
        {
            demister = new GameObject("vc-demister");
            demister.transform.SetParent(player.transform, false);
            demister.transform.localPosition = Vector3.up * 1.2f;
            Light light = demister.AddComponent<Light>();
            light.color = new Color(0.75f, 0.88f, 1f);
            light.range = 24f;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;
        }

        private static GameObject FindDemister()
        {
            if (ZNetScene.instance == null)
            {
                return null;
            }

            string[] names = { "demister", "Demister", "piece_demister" };
            for (int i = 0; i < names.Length; i++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(names[i]);
                if (prefab != null)
                {
                    return prefab;
                }
            }

            return null;
        }

        private static void ClearDemister()
        {
            if (demister != null)
            {
                Object.Destroy(demister);
                demister = null;
            }

            demisterOwner = 0;
        }

        private static void RefreshPins(Player player, float range)
        {
            ClearPins();
            Minimap map = Minimap.instance;
            if (map == null)
            {
                return;
            }

            List<Character> near = new List<Character>();
            Character.GetCharactersInRange(player.transform.position, range, near);
            for (int i = 0; i < near.Count; i++)
            {
                Character creature = near[i];
                if (creature == null || creature.IsDead() || creature is Player)
                {
                    continue;
                }

                string label = creature.GetHoverName();
                if (string.IsNullOrEmpty(label))
                {
                    label = "Creature";
                }

                Minimap.PinData pin = map.AddPin(creature.transform.position, Minimap.PinType.Ping, label, false, false, 0L, default(PlatformUserID));
                if (pin != null)
                {
                    pins.Add(pin);
                }
            }
        }

        private static void ClearPins()
        {
            Minimap map = Minimap.instance;
            if (map != null)
            {
                for (int i = 0; i < pins.Count; i++)
                {
                    if (pins[i] != null)
                    {
                        map.RemovePin(pins[i]);
                    }
                }
            }

            pins.Clear();
        }
    }
}
