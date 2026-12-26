using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The wizard's Spire Portal: its timing, the blue portal it opens, and the concentration that holds it open.
    /// </summary>
    internal static class SpirePortal
    {
        internal const string PrefabName = "vc_spire_portal";
        internal const string DestinationKey = "vc_portal_dest";
        internal const string EndKey = "vc_portal_end";

        private const string HoldName = "vc_spireportal";
        private const float ArrivalDistance = 10f;
        private const float CloseSeconds = 0.6f;

        private static GameObject holder;
        private static GameObject prefab;
        private static Vector3 destination;
        private static bool choosing;

        private static Player caster;
        private static ZDOID openId = ZDOID.None;
        private static float openedAt;
        private static float openFor;
        private static System.Action hold;
        private static ZDOID doomed = ZDOID.None;
        private static float doomedAt;

        /// <summary>
        /// True for the Spire Portal row.
        /// </summary>
        /// <param name="skill">The row being checked.</param>
        /// <returns>True when it is Spire Portal.</returns>
        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.Op == "spireportal";
        }

        /// <summary>
        /// True while the click on the map is being turned into a cast.
        /// </summary>
        internal static bool Chosen
        {
            get { return choosing; }
        }

        // Half from the levels past 20, half from Elemental Magic.
        private static float Strength(Player player)
        {
            if (player == null)
            {
                return 0f;
            }

            float level = Mathf.Clamp01((Progress.GetLevel(player) - 20f) / 60f);
            float skill = player.GetSkills() != null ? Mathf.Clamp01(player.GetSkills().GetSkillLevel(Skills.SkillType.ElementalMagic) / 100f) : 0f;
            return (level * 0.5f) + (skill * 0.5f);
        }

        /// <summary>
        /// The cast time, from 60 seconds down to 10.
        /// </summary>
        /// <param name="player">The wizard. Null reads as the weakest cast.</param>
        /// <returns>Seconds to cast.</returns>
        internal static float CastSeconds(Player player)
        {
            return Mathf.Lerp(60f, 10f, Strength(player));
        }

        /// <summary>
        /// How long an empty concentration bar holds the portal, from 3 seconds up to 30.
        /// </summary>
        /// <param name="player">The wizard. Null reads as the weakest cast.</param>
        /// <returns>Seconds the portal can stay open.</returns>
        private static float OpenSeconds(Player player)
        {
            return Mathf.Lerp(3f, 30f, Strength(player));
        }

        /// <summary>
        /// Starts the cast toward the spire that was clicked on the map.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <param name="skill">The Spire Portal row.</param>
        /// <param name="spire">Where the chosen spire stands.</param>
        internal static void CastTo(Player player, SkillDef skill, Vector3 spire)
        {
            if (player == null || skill == null)
            {
                return;
            }

            destination = spire;
            choosing = true;
            try
            {
                SkillCast.Use(player, skill, false);
            }
            finally
            {
                choosing = false;
            }
        }

        /// <summary>
        /// Opens the portal in front of the wizard once the cast is done.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <returns>True when the portal opened.</returns>
        internal static bool Open(Player player)
        {
            if (player == null || prefab == null || ZNet.instance == null || player.InInterior())
            {
                return false;
            }

            Close(player);
            Vector3 forward = player.transform.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 point = player.transform.position + (forward * 3f);
            float floor;
            if (ZoneSystem.instance != null && ZoneSystem.instance.FindFloor(point + (Vector3.up * 2f), out floor) && Mathf.Abs(floor - point.y) < 3f)
            {
                point.y = floor;
            }

            float seconds = OpenSeconds(player);
            GameObject portal = Object.Instantiate(prefab, point, Quaternion.LookRotation(forward));
            ZNetView view = portal.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                Object.Destroy(portal);
                return false;
            }

            ZDO zdo = view.GetZDO();
            zdo.Set(DestinationKey, Arrival(destination));
            zdo.Set(EndKey, Now() + (long)(seconds * 1000f));
            openId = zdo.m_uid;
            caster = player;
            openedAt = Time.time;
            openFor = seconds;
            // The meter fills over the open time. At 100 the game's own break ends this and every other concentration spell.
            hold = Collapse;
            Concentration.Remember(player, HoldName, hold, 0f);
            return true;
        }

        /// <summary>
        /// Recasting while the portal is open closes it.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <returns>True when a portal was open and is now closing.</returns>
        internal static bool Close(Player player)
        {
            if (hold == null || player == null)
            {
                return false;
            }

            if (!Concentration.Release(player, hold))
            {
                Collapse();
            }

            return true;
        }

        /// <summary>
        /// Fills the concentration meter while the portal is open and finishes off a closed one. Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            if (doomed != ZDOID.None && Time.time >= doomedAt)
            {
                Remove(doomed);
                doomed = ZDOID.None;
            }

            if (hold == null)
            {
                return;
            }

            Player player = Player.m_localPlayer;
            // After a logout the spell stays recorded until the character is back, and is released then.
            if (player == null)
            {
                return;
            }

            if (player != caster || player.IsDead() || ClassSave.GetClassId(player) != "wizard")
            {
                if (!Concentration.Release(player, hold))
                {
                    Collapse();
                }

                return;
            }

            float elapsed = Time.time - openedAt;
            System.Action current = hold;
            Concentration.SetMeter(player, current, Mathf.Min(Concentration.MeterMax, Concentration.MeterMax * elapsed / openFor));
            if (hold == current && elapsed >= openFor)
            {
                Close(player);
            }
        }

        // Runs when concentration breaks or the portal is released. Every client sees the new end time and shrinks it.
        private static void Collapse()
        {
            hold = null;
            caster = null;
            ZDO zdo = ZDOMan.instance != null && openId != ZDOID.None ? ZDOMan.instance.GetZDO(openId) : null;
            if (zdo != null)
            {
                if (doomed != ZDOID.None)
                {
                    Remove(doomed);
                }

                zdo.SetOwner(ZDOMan.GetSessionID());
                zdo.Set(EndKey, Now());
                doomed = openId;
                doomedAt = Time.time + CloseSeconds;
            }

            openId = ZDOID.None;
        }

        private static void Remove(ZDOID id)
        {
            ZDO zdo = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(id) : null;
            if (zdo == null || ZNetScene.instance == null)
            {
                return;
            }

            zdo.SetOwner(ZDOMan.GetSessionID());
            ZNetView view = ZNetScene.instance.FindInstance(zdo);
            if (view != null)
            {
                ZNetScene.instance.Destroy(view.gameObject);
            }
            else
            {
                ZDOMan.instance.DestroyZDO(zdo);
            }
        }

        /// <summary>
        /// The shared game clock in milliseconds.
        /// </summary>
        /// <returns>Milliseconds of world time.</returns>
        internal static long Now()
        {
            return ZNet.instance != null ? (long)(ZNet.instance.GetTimeSeconds() * 1000.0) : 0L;
        }

        // A clear spot beside the spire, never inside its stone: the flattest dry side.
        private static Vector3 Arrival(Vector3 spire)
        {
            Vector3 best = spire + new Vector3(ArrivalDistance, 1f, 0f);
            float score = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                float turn = i * Mathf.PI / 4f;
                Vector3 point = spire + (new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * ArrivalDistance);
                float height = WorldGenerator.instance != null ? WorldGenerator.instance.GetHeight(point.x, point.z) : spire.y;
                float water = ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f;
                float cost = Mathf.Abs(height - spire.y) + (height < water ? 100f : 0f);
                if (cost < score)
                {
                    score = cost;
                    point.y = Mathf.Max(height, water) + 1f;
                    best = point;
                }
            }

            return best;
        }

        [HarmonyPatch(typeof(ZNetScene), "Awake")]
        private static class Register
        {
            private static void Prefix(ZNetScene __instance)
            {
                if (prefab == null)
                {
                    holder = new GameObject("vc-spire-portal-holder");
                    holder.SetActive(false);
                    Object.DontDestroyOnLoad(holder);
                    prefab = new GameObject(PrefabName);
                    prefab.transform.SetParent(holder.transform, false);
                    ZNetView view = prefab.AddComponent<ZNetView>();
                    // Persistent, or the game would destroy it the moment its caster walks through and unloads it.
                    view.m_persistent = true;
                    view.m_type = ZDO.ObjectType.Default;
                    prefab.AddComponent<SpirePortalBody>();
                }

                if (__instance.m_prefabs != null && !__instance.m_prefabs.Contains(prefab))
                {
                    __instance.m_prefabs.Add(prefab);
                }
            }
        }
    }
}
