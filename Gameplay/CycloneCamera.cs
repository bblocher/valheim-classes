using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Holds the locked top-down camera, independent mouse ground steering, and visible ground cursor reticle
    /// while the local Druid controls an active Cyclone.
    /// </summary>
    internal static class CycloneCamera
    {
        private const float TopHeight = 36f;
        private const float TopBack = 6f;
        private const float MinZoom = 4f;
        private const float MaxZoom = 45f;
        private const float ZoomPerNotch = 3f;
        private const float ZoomRate = 10f;
        private const float WindowsNotch = 120f;
        private const float BlendInRate = 8f;
        private const float BlendOutRate = 10f;
        private const float CastReach = 28f;
        private const float ReticleRadius = 1.35f;
        private const float ReticleInnerRadius = 0.32f;
        private const float ReticleLift = 0.18f;
        private const int ReticleSegments = 36;
        private const int RangeSegments = 72;

        private static float blend;
        private static Vector3 lockedForward = Vector3.forward;
        private static bool hasLockedForward;
        private static Vector3 cursorPoint;
        private static bool hasCursorPoint;
        private static Vector3 lastTopPos;
        private static Quaternion lastTopRot = Quaternion.identity;
        private static bool wasControlling;
        private static bool zoomActive;
        private static float zoomDistance = TopHeight;
        private static float zoomTarget = TopHeight;
        private static bool hasSavedGameDistance;
        private static float savedGameDistance;
        private static readonly AccessTools.FieldRef<GameCamera, float> gameDistanceRef =
            AccessTools.FieldRefAccess<GameCamera, float>("m_distance");

        private static GameObject reticleRoot;
        private static LineRenderer outerReticle;
        private static LineRenderer innerReticle;
        private static LineRenderer[] ticks;
        private static LineRenderer rangeRing;
        private static Light reticleGlow;

        /// <summary>
        /// True while the local Druid is actively steering Cyclone in the locked top-down view.
        /// </summary>
        internal static bool IsControlling()
        {
            Player local = Player.m_localPlayer;
            if (local == null || local.IsDead() || !WildSpells.HasLocalCyclone(local))
            {
                return false;
            }

            if (UiBlocking() || GameCamera.InFreeFly() || ZInput.IsExclusiveGamepadActive())
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Provides the ground point currently under the Druid's mouse cursor while controlling Cyclone.
        /// </summary>
        /// <param name="point">The terrain-snapped target point within Cyclone reach.</param>
        /// <returns>True when top-down cursor steering has a valid ground point.</returns>
        internal static bool TryGetAimPoint(out Vector3 point)
        {
            if (IsControlling() && hasCursorPoint)
            {
                point = cursorPoint;
                return true;
            }

            point = Vector3.zero;
            return false;
        }

        /// <summary>
        /// Called when the local player's Cyclone ends so the cursor unlocks back to normal immediately
        /// while allowing a smooth camera blend back when safe.
        /// </summary>
        internal static void OnCycloneEnded()
        {
            wasControlling = false;
            hasCursorPoint = false;
            DestroyReticle();
            Player local = Player.m_localPlayer;
            if (local == null || local.IsDead() || UiBlocking())
            {
                blend = 0f;
                hasLockedForward = false;
            }

            if (GameCamera.instance != null)
            {
                GameCamera.instance.UpdateMouseCapture();
            }
        }

        /// <summary>
        /// Immediately restores vanilla camera control, mouse capture, and destroys the reticle visuals.
        /// </summary>
        internal static void Restore()
        {
            EndZoom();
            blend = 0f;
            wasControlling = false;
            hasLockedForward = false;
            hasCursorPoint = false;
            DestroyReticle();
            if (GameCamera.instance != null)
            {
                GameCamera.instance.UpdateMouseCapture();
            }
        }

        /// <summary>
        /// Updates the locked top-down camera, ground cursor raycast, and reticle visuals after GameCamera.UpdateCamera.
        /// </summary>
        /// <param name="cam">The active GameCamera instance.</param>
        /// <param name="dt">Unscaled frame delta time.</param>
        internal static void ApplyCamera(GameCamera cam, float dt)
        {
            if (cam == null)
            {
                return;
            }

            Player local = Player.m_localPlayer;
            bool active = IsControlling();
            if (active && ZInput.GetMouseButtonDown(1))
            {
                WildSpells.CancelLocalCyclone(local);
                active = false;
            }

            if (active)
            {
                if (!zoomActive)
                {
                    BeginZoom(cam, local);
                }

                UpdateZoom(cam, dt);

                if (!hasLockedForward)
                {
                    Vector3 fwd = cam.transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 0.01f && local != null)
                    {
                        fwd = local.transform.forward;
                        fwd.y = 0f;
                    }

                    lockedForward = fwd.sqrMagnitude >= 0.01f ? fwd.normalized : Vector3.forward;
                    hasLockedForward = true;
                }

                float step = 1f - Mathf.Exp(-BlendInRate * Mathf.Max(0.0001f, dt));
                blend = Mathf.Lerp(blend, 1f, step);
                if (blend > 0.995f)
                {
                    blend = 1f;
                }

                Vector3 anchor = local.transform.position;
                // Keep the original top-down pitch (36 m up, 6 m back) and scale the whole offset by the current zoom distance.
                float baseLength = Mathf.Sqrt((TopHeight * TopHeight) + (TopBack * TopBack));
                float scale = zoomDistance / baseLength;
                Vector3 topPos = anchor + (Vector3.up * (TopHeight * scale)) - (lockedForward * (TopBack * scale));
                Quaternion topRot = Quaternion.LookRotation((anchor - topPos).normalized, lockedForward);
                lastTopPos = topPos;
                lastTopRot = topRot;

                cam.transform.position = Vector3.Lerp(cam.transform.position, topPos, blend);
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, topRot, blend);

                UpdateCursorPoint(cam, local);
                UpdateReticle(local);
                wasControlling = true;
                return;
            }

            if (wasControlling)
            {
                wasControlling = false;
                hasCursorPoint = false;
                DestroyReticle();
                cam.UpdateMouseCapture();
            }

            if (local == null || local.IsDead() || UiBlocking() || GameCamera.InFreeFly())
            {
                EndZoom();
                blend = 0f;
                hasLockedForward = false;
                hasCursorPoint = false;
                DestroyReticle();
                return;
            }

            if (blend > 0.001f)
            {
                float step = 1f - Mathf.Exp(-BlendOutRate * Mathf.Max(0.0001f, dt));
                blend = Mathf.Lerp(blend, 0f, step);
                if (blend <= 0.01f)
                {
                    blend = 0f;
                    hasLockedForward = false;
                    EndZoom();
                    return;
                }

                cam.transform.position = Vector3.Lerp(cam.transform.position, lastTopPos, blend);
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, lastTopRot, blend);
                HoldGameDistance(cam);
            }
            else
            {
                EndZoom();
            }
        }

        private static void BeginZoom(GameCamera cam, Player local)
        {
            zoomActive = true;
            float start = TopHeight;
            if (local != null)
            {
                start = Vector3.Distance(cam.transform.position, local.GetHeadPoint());
            }

            zoomDistance = Mathf.Clamp(start, MinZoom, MaxZoom);
            zoomTarget = zoomDistance;
            try
            {
                savedGameDistance = gameDistanceRef(cam);
                hasSavedGameDistance = true;
            }
            catch (System.Exception)
            {
                hasSavedGameDistance = false;
            }
        }

        private static void UpdateZoom(GameCamera cam, float dt)
        {
            float scroll = ZInput.GetMouseScrollWheel();
            if (Mathf.Abs(scroll) > 0.0001f)
            {
                // ZInput scales the raw wheel delta by 0.15, so one notch is about 0.15, or about 18 on Windows (raw 120).
                float raw = scroll / 0.15f;
                float notches = Mathf.Abs(raw) > 10f ? raw / WindowsNotch : raw;
                notches = Mathf.Clamp(notches, -3f, 3f);
                // Scroll up (positive) zooms in, matching the normal Valheim camera.
                zoomTarget = Mathf.Clamp(zoomTarget - (notches * ZoomPerNotch), MinZoom, MaxZoom);
            }

            float step = 1f - Mathf.Exp(-ZoomRate * Mathf.Max(0.0001f, dt));
            zoomDistance = Mathf.Lerp(zoomDistance, zoomTarget, step);
            if (Mathf.Abs(zoomDistance - zoomTarget) < 0.01f)
            {
                zoomDistance = zoomTarget;
            }

            // Vanilla already applied this scroll to its own camera distance before this postfix; undo it so the
            // normal camera comes back at the zoom it had before Cyclone.
            HoldGameDistance(cam);
        }

        private static void HoldGameDistance(GameCamera cam)
        {
            if (!hasSavedGameDistance || cam == null)
            {
                return;
            }

            try
            {
                gameDistanceRef(cam) = savedGameDistance;
            }
            catch (System.Exception)
            {
                hasSavedGameDistance = false;
            }
        }

        private static void EndZoom()
        {
            if (hasSavedGameDistance)
            {
                HoldGameDistance(GameCamera.instance);
            }

            zoomActive = false;
            hasSavedGameDistance = false;
        }

        private static bool UiBlocking()
        {
            if (Menu.IsVisible() || Menu.IsActive() || InventoryGui.IsVisible() || Minimap.IsOpen()
                || StoreGui.IsVisible() || Console.IsVisible() || TextInput.IsVisible()
                || Hud.IsPieceSelectionVisible() || Hud.InRadial() || UnifiedPopup.IsVisible())
            {
                return true;
            }

            return Chat.instance != null && Chat.instance.HasFocus();
        }

        private static void UpdateCursorPoint(GameCamera cam, Player local)
        {
            Camera unityCam = cam.GetComponent<Camera>();
            if (unityCam == null)
            {
                unityCam = Camera.main;
            }

            if (unityCam == null)
            {
                return;
            }

            Vector3 pointer = ZInput.pointerPosition;
            if (pointer.sqrMagnitude < 0.001f)
            {
                pointer = Input.mousePosition;
            }

            Ray ray = unityCam.ScreenPointToRay(pointer);
            int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
            Vector3 hitPoint;
            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, 220f, mask, QueryTriggerInteraction.Ignore))
            {
                hitPoint = hit.point;
            }
            else
            {
                Plane plane = new Plane(Vector3.up, local.transform.position);
                float enter;
                if (!plane.Raycast(ray, out enter) || enter <= 0f)
                {
                    return;
                }

                hitPoint = ray.GetPoint(enter);
            }

            Vector3 origin = local.transform.position;
            Vector3 flat = hitPoint - origin;
            flat.y = 0f;
            if (flat.magnitude > CastReach)
            {
                flat = flat.normalized * CastReach;
                hitPoint = new Vector3(origin.x + flat.x, hitPoint.y, origin.z + flat.z);
            }

            cursorPoint = SnapToGround(hitPoint, origin.y);
            hasCursorPoint = true;
        }

        private static Vector3 SnapToGround(Vector3 point, float fallbackY)
        {
            int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
            RaycastHit floor;
            if (Physics.Raycast(new Vector3(point.x, Mathf.Max(point.y, fallbackY) + 18f, point.z), Vector3.down, out floor, 60f, mask, QueryTriggerInteraction.Ignore))
            {
                point.y = floor.point.y;
            }

            return point;
        }

        private static void EnsureReticle()
        {
            if (reticleRoot != null)
            {
                return;
            }

            reticleRoot = new GameObject("vc-cyclone-reticle");
            outerReticle = MakeLine(reticleRoot.transform, "outer", new Color(0.35f, 1f, 0.85f, 0.95f), 0.14f, ReticleSegments + 1);
            innerReticle = MakeLine(reticleRoot.transform, "inner", new Color(0.85f, 1f, 0.95f, 0.95f), 0.10f, 17);
            ticks = new LineRenderer[4];
            for (int i = 0; i < 4; i++)
            {
                ticks[i] = MakeLine(reticleRoot.transform, "tick-" + i, new Color(0.65f, 1f, 0.9f, 0.95f), 0.12f, 2);
            }

            rangeRing = MakeLine(reticleRoot.transform, "range", new Color(0.35f, 0.9f, 0.78f, 0.34f), 0.16f, RangeSegments + 1);

            GameObject lightGo = new GameObject("glow");
            lightGo.transform.SetParent(reticleRoot.transform, false);
            reticleGlow = lightGo.AddComponent<Light>();
            reticleGlow.type = LightType.Point;
            reticleGlow.color = new Color(0.45f, 1f, 0.85f);
            reticleGlow.range = 6f;
            reticleGlow.intensity = 2.4f;
        }

        private static LineRenderer MakeLine(Transform parent, string name, Color color, float width, int count)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = StormArt.Plain();
            line.positionCount = count;
            line.widthMultiplier = width;
            line.startColor = color;
            line.endColor = color;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private static void UpdateReticle(Player local)
        {
            if (!hasCursorPoint || local == null)
            {
                return;
            }

            EnsureReticle();
            float t = Time.unscaledTime;
            float pulse = 1f + (0.08f * Mathf.Sin(t * 5.5f));
            float outerR = ReticleRadius * pulse;
            float spin = t * 1.4f;

            FillGroundRing(outerReticle, cursorPoint, outerR, ReticleSegments, ReticleLift);
            FillGroundRing(innerReticle, cursorPoint, ReticleInnerRadius, 16, ReticleLift + 0.02f);

            for (int i = 0; i < 4; i++)
            {
                float angle = spin + (i * Mathf.PI * 0.5f);
                Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 p0 = SnapToGround(cursorPoint + (dir * (outerR * 0.45f)), cursorPoint.y) + (Vector3.up * (ReticleLift + 0.02f));
                Vector3 p1 = SnapToGround(cursorPoint + (dir * (outerR * 1.38f)), cursorPoint.y) + (Vector3.up * (ReticleLift + 0.02f));
                ticks[i].SetPosition(0, p0);
                ticks[i].SetPosition(1, p1);
            }

            FillGroundRing(rangeRing, local.transform.position, CastReach, RangeSegments, 0.22f);

            if (reticleGlow != null)
            {
                reticleGlow.transform.position = cursorPoint + (Vector3.up * 0.9f);
            }
        }

        private static void FillGroundRing(LineRenderer line, Vector3 center, float radius, int segments, float lift)
        {
            if (line == null)
            {
                return;
            }

            for (int i = 0; i <= segments; i++)
            {
                float angle = ((float)i / segments) * Mathf.PI * 2f;
                Vector3 sample = new Vector3(center.x + (Mathf.Cos(angle) * radius), center.y, center.z + (Mathf.Sin(angle) * radius));
                sample = SnapToGround(sample, center.y);
                sample.y += lift;
                line.SetPosition(i, sample);
            }
        }

        private static void DestroyReticle()
        {
            if (reticleRoot != null)
            {
                Object.Destroy(reticleRoot);
                reticleRoot = null;
            }

            outerReticle = null;
            innerReticle = null;
            ticks = null;
            rangeRing = null;
            reticleGlow = null;
        }
    }

    /// <summary>
    /// Overrides GameCamera positioning into the locked top-down view while controlling Cyclone.
    /// </summary>
    [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
    public static class CycloneCameraUpdatePatch
    {
        /// <summary>
        /// Applies the locked top-down Cyclone camera after vanilla camera positioning.
        /// </summary>
        /// <param name="__instance">The active GameCamera.</param>
        /// <param name="dt">Unscaled delta time.</param>
        public static void Postfix(GameCamera __instance, float dt)
        {
            CycloneCamera.ApplyCamera(__instance, dt);
        }
    }

    /// <summary>
    /// Unlocks and shows the mouse cursor while steering Cyclone in top-down view.
    /// </summary>
    [HarmonyPatch(typeof(GameCamera), nameof(GameCamera.UpdateMouseCapture))]
    public static class CycloneCameraCursorPatch
    {
        /// <summary>
        /// Confines and shows the cursor when the local Druid is steering Cyclone.
        /// </summary>
        public static void Postfix()
        {
            if (CycloneCamera.IsControlling())
            {
                ZCursor.LockState = CursorLockMode.Confined;
                ZCursor.Show();
            }
        }
    }

    /// <summary>
    /// Locks camera mouse-look rotation while steering Cyclone independently with the mouse.
    /// </summary>
    [HarmonyPatch(typeof(PlayerController), "LateUpdate")]
    public static class CycloneCameraLookLockPatch
    {
        /// <summary>
        /// Suppresses mouse-look camera rotation while Cyclone top-down steering is active.
        /// </summary>
        /// <returns>False to skip mouse-look while controlling Cyclone, otherwise true.</returns>
        public static bool Prefix()
        {
            if (!CycloneCamera.IsControlling())
            {
                return true;
            }

            Player local = Player.m_localPlayer;
            if (local != null)
            {
                local.SetMouseLook(Vector2.zero);
            }

            return false;
        }
    }

    /// <summary>
    /// Enforces Cyclone vortex containment after Character.CustomFixedUpdate so non-boss foes cannot walk out.
    /// </summary>
    [HarmonyPatch(typeof(Character), nameof(Character.CustomFixedUpdate))]
    public static class CycloneTrapFixedPatch
    {
        /// <summary>
        /// Pulls, swirls, and contains trapped non-boss foes inside any active Cyclone on their owning client.
        /// </summary>
        /// <param name="__instance">The character updated this physics step.</param>
        /// <param name="dt">Physics step duration.</param>
        public static void Postfix(Character __instance, float dt)
        {
            WildSpells.HoldCycloneFoe(__instance, dt);
        }
    }

    /// <summary>
    /// Restores camera and cursor state if the local player dies while controlling Cyclone.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.OnDeath))]
    public static class CycloneCameraDeathPatch
    {
        /// <summary>
        /// Restores the camera immediately on local player death.
        /// </summary>
        /// <param name="__instance">The player that died.</param>
        public static void Postfix(Player __instance)
        {
            if (__instance != null && __instance == Player.m_localPlayer)
            {
                CycloneCamera.Restore();
            }
        }
    }

    /// <summary>
    /// Restores camera and cursor state if the local player is destroyed on unload or disconnect.
    /// </summary>
    [HarmonyPatch(typeof(Player), "OnDestroy")]
    public static class CycloneCameraPlayerDestroyPatch
    {
        /// <summary>
        /// Restores the camera immediately when the local player object is destroyed.
        /// </summary>
        /// <param name="__instance">The player being destroyed.</param>
        public static void Postfix(Player __instance)
        {
            if (__instance != null && __instance == Player.m_localPlayer)
            {
                CycloneCamera.Restore();
            }
        }
    }

    /// <summary>
    /// Restores camera and cursor state on logout.
    /// </summary>
    [HarmonyPatch(typeof(Game), nameof(Game.Logout))]
    public static class CycloneCameraLogoutPatch
    {
        /// <summary>
        /// Restores the camera before logging out.
        /// </summary>
        public static void Prefix()
        {
            CycloneCamera.Restore();
        }
    }

    /// <summary>
    /// Restores camera and cursor state on game shutdown.
    /// </summary>
    [HarmonyPatch(typeof(Game), nameof(Game.Shutdown))]
    public static class CycloneCameraShutdownPatch
    {
        /// <summary>
        /// Restores the camera before shutting down.
        /// </summary>
        public static void Prefix()
        {
            CycloneCamera.Restore();
        }
    }
}
