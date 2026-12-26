using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Wizard Blink: how far it reaches, where under the crosshair it lands, and the move itself.
    /// </summary>
    public static class BlinkStep
    {
        private const float MaxRange = 40f;
        private const float BodyRadius = 0.35f;
        private const float BackStep = 0.5f;

        private static readonly AccessTools.FieldRef<Character, float> altitudeRef = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");
        private static Player guarded;
        private static float guardUntil;

        /// <summary>
        /// Blink distance. It grows from the catalog base toward 40 meters with class level times Elemental Magic.
        /// </summary>
        /// <param name="player">The wizard. Null leaves the catalog base.</param>
        /// <param name="baseRange">The catalog distance.</param>
        /// <returns>The distance in meters.</returns>
        public static float Range(Player player, float baseRange)
        {
            if (player == null)
            {
                return baseRange;
            }

            float along = Mathf.Clamp01(Progress.GetLevel(player) / 80f);
            return baseRange + ((MaxRange - baseRange) * along * ElementalSkill.Factor(player));
        }

        /// <summary>
        /// Finds open ground at the crosshair, or as far toward it as the range allows.
        /// </summary>
        /// <param name="player">The wizard.</param>
        /// <param name="range">Longest distance in meters.</param>
        /// <param name="landing">Where the wizard's feet go.</param>
        /// <returns>False when there is no open ground that way.</returns>
        public static bool FindLanding(Player player, float range, out Vector3 landing)
        {
            landing = Vector3.zero;
            if (player == null)
            {
                return false;
            }

            int mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");
            Vector3 eye = player.GetEyePoint();
            Vector3 origin = eye;
            Vector3 dir = player.GetLookDir().normalized;
            if (GameCamera.instance != null)
            {
                Transform view = GameCamera.instance.transform;
                dir = view.forward;
                // Start level with the player, so nothing between the camera and the wizard counts.
                origin = view.position + (dir * Mathf.Max(0f, Vector3.Dot(eye - view.position, dir)));
            }

            RaycastHit[] hits = Physics.RaycastAll(origin, dir, range + 8f, mask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, delegate (RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            });

            Vector3 point = eye + (dir * range);
            Vector3 first = point;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null || hits[i].collider.GetComponentInParent<Character>() != null)
                {
                    continue;
                }

                if (Vector3.Distance(eye, hits[i].point) <= range)
                {
                    point = hits[i].point;
                    Vector3 normal = hits[i].normal;
                    first = point;
                    if (normal.y < 0.6f)
                    {
                        first += normal * 0.6f;
                        if (normal.y < -0.3f)
                        {
                            first.y -= 1.4f;
                        }
                    }
                }

                break;
            }

            if (Stand(first, mask, out landing))
            {
                return true;
            }

            float length = Vector3.Distance(eye, point);
            for (float back = BackStep; back < length - 1f; back += BackStep)
            {
                if (Stand(point - (dir * back), mask, out landing))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Moves the wizard to the landing spot at once, without the portal teleport and its black screen,
        /// and without fall damage from the height left behind. Facing and camera direction stay as they are.
        /// </summary>
        /// <param name="player">The wizard.</param>
        /// <param name="landing">Where the wizard's feet go.</param>
        /// <returns>True when the wizard was moved.</returns>
        public static bool Go(Player player, Vector3 landing)
        {
            if (player == null || player.IsDead() || player.IsTeleporting())
            {
                return false;
            }

            // Player.TeleportTo sets m_teleporting, which holds the move for two seconds and fades the screen to black.
            // Moving the body directly skips both.
            Rigidbody body = player.GetComponent<Rigidbody>();
            player.transform.position = landing;
            if (body != null)
            {
                body.position = landing;
            }

            player.SetVelocity(Vector3.zero);
            Physics.SyncTransforms();

            ZNetView view = player.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.GetZDO() != null)
            {
                view.GetZDO().SetPosition(landing);
            }

            altitudeRef(player) = landing.y;
            guarded = player;
            guardUntil = Time.time + 3f;
            return true;
        }

        /// <summary>
        /// Forgets the height a blinking wizard came from for a few seconds after the move.
        /// </summary>
        /// <param name="character">The character about to check for ground.</param>
        public static void Guard(Character character)
        {
            if (guarded == null || character != guarded)
            {
                return;
            }

            if (Time.time > guardUntil)
            {
                guarded = null;
                return;
            }

            altitudeRef(character) = character.transform.position.y;
        }

        private static bool Stand(Vector3 spot, int mask, out Vector3 feet)
        {
            feet = Vector3.zero;
            RaycastHit ground;
            if (!Physics.Raycast(spot + (Vector3.up * 0.6f), Vector3.down, out ground, 500f, mask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            feet = ground.point + (Vector3.up * 0.1f);
            // Over deep water the wizard arrives swimming at the surface instead of on the sea floor.
            if (ZoneSystem.instance != null && feet.y < ZoneSystem.instance.m_waterLevel - 1.2f && feet.y > -1000f)
            {
                feet.y = ZoneSystem.instance.m_waterLevel - 1.2f;
            }

            return !Physics.CheckCapsule(feet + (Vector3.up * 0.6f), feet + (Vector3.up * 1.45f), BodyRadius, mask, QueryTriggerInteraction.Ignore);
        }
    }

    /// <summary>
    /// Runs the blink fall guard just before the game measures a fall.
    /// </summary>
    [HarmonyPatch(typeof(Character), "UpdateGroundContact")]
    public static class BlinkFallPatch
    {
        /// <summary>
        /// Resets the fall height of a character who is blinking.
        /// </summary>
        /// <param name="__instance">The character checking for ground.</param>
        public static void Prefix(Character __instance)
        {
            BlinkStep.Guard(__instance);
        }
    }
}
