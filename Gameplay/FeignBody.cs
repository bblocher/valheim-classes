using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The limp body shown while a player feigns death. The live player never dies: a copy of the vanilla
    /// player ragdoll, dressed like them, falls where they are while their own model is not drawn.
    /// The player's ZDO names that ragdoll, so every client hides the same model.
    /// </summary>
    public static class FeignBody
    {
        private const string UserKey = "vc_feign_body_user";
        private const string IdKey = "vc_feign_body_id";
        private const float SpareSeconds = 5f;
        private const float ToppleSpeed = 1.5f;
        private const float StatusGraceSeconds = 0.5f;
        private const float CancelGraceSeconds = 1.5f;
        private const float OverdueSeconds = 1f;
        private static float restSince = -1f;
        private static bool loggingOut;
        private static Vector3? follow;
        private static Vector3 followVel;

        private sealed class Lie
        {
            public Player Player;
            public Ragdoll Body;
            public float Started;
            public float Seconds;
            public bool Seen;
        }

        private sealed class Hidden
        {
            public readonly HashSet<Renderer> Renderers = new HashSet<Renderer>();
            public bool Parted;
        }

        private static readonly Dictionary<Player, Hidden> hidden = new Dictionary<Player, Hidden>();
        private static readonly List<Player> gone = new List<Player>();
        private static Lie lie;

        /// <summary>
        /// True while this player is lying as a ragdoll on this client.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True when their controls should stay locked.</returns>
        public static bool Lying(Player player)
        {
            return lie != null && player != null && lie.Player == player;
        }

        /// <summary>
        /// True while this player is feigning death, as a ragdoll or in the rest pose of Death Peace.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True while the Feign Death status is on them or their feign ragdoll is still down.</returns>
        public static bool Active(Player player)
        {
            return player != null && (Lying(player) || Statuses.Has(player, "vc_feign"));
        }

        /// <summary>
        /// True during the first moments of Feign Death or Death Peace, when pressing keys does not end it.
        /// </summary>
        /// <param name="player">The player who is feigning death.</param>
        /// <returns>True while key presses are ignored.</returns>
        public static bool InCancelGrace(Player player)
        {
            if (player == null)
            {
                return false;
            }

            if (Lying(player))
            {
                return Time.time - lie.Started < CancelGraceSeconds;
            }

            // The rest pose timer starts on the first tick after the cast, so an unset timer is still inside the grace.
            return restSince < 0f || Time.time - restSince < CancelGraceSeconds;
        }

        /// <summary>
        /// Drops the local player's ragdoll and hides their model. Without a ragdoll prefab the rest pose stays.
        /// </summary>
        /// <param name="player">The local player who is feigning death.</param>
        /// <param name="seconds">How long the lie lasts.</param>
        public static void Begin(Player player, float seconds)
        {
            Begin(player, seconds, Vector3.zero);
        }

        /// <summary>
        /// Drops the local player's ragdoll and hides their model. Without a ragdoll prefab the rest pose stays.
        /// The ragdoll keeps the velocity the player had before Feign Death stopped them.
        /// </summary>
        /// <param name="player">The local player who is feigning death.</param>
        /// <param name="seconds">How long the lie lasts.</param>
        /// <param name="momentum">The player's world velocity from just before Feign Death stopped them.</param>
        public static void Begin(Player player, float seconds, Vector3 momentum)
        {
            if (player == null || player != Player.m_localPlayer || player.IsDead())
            {
                return;
            }

            End(player);
            GameObject prefab = RagdollPrefab(player);
            if (prefab == null)
            {
                return;
            }

            GameObject body = Object.Instantiate(prefab, player.transform.position, player.transform.rotation);
            Ragdoll ragdoll = body.GetComponent<Ragdoll>();
            ZNetView view = body.GetComponent<ZNetView>();
            if (ragdoll == null || view == null || !view.IsValid())
            {
                Object.Destroy(body);
                return;
            }

            // The prefab's own lifetime is replaced, so the body outlasts the lie and never drops anything.
            // An untimed lie (seconds 0 or less) keeps its body until the player gets up.
            ragdoll.CancelInvoke("DestroyNow");
            if (seconds > 0f)
            {
                ragdoll.InvokeRepeating("DestroyNow", seconds + SpareSeconds, 1f);
            }
            ragdoll.m_dropItems = false;
            view.GetZDO().Persistent = false;
            Vector3 carried = Carry(momentum, player.transform.forward);
            ragdoll.Setup(carried, 0f, 0f, 0f, null);
            FeignMomentum carry = body.AddComponent<FeignMomentum>();
            carry.Velocity = carried;

            // The same call death uses to put this player's body, hair, colors, and armor on the ragdoll.
            AccessTools.Method(typeof(Humanoid), "OnRagdollCreated").Invoke(player, new object[] { ragdoll });
            Part(player, body);

            lie = new Lie { Player = player, Body = ragdoll, Started = Time.time, Seconds = seconds > 0f ? Mathf.Max(0.5f, seconds) : 0f };
            Publish(player, view.GetZDO().m_uid);
            Concentration.EndDamaging(player);
        }

        /// <summary>
        /// Removes this player's feign ragdoll and draws their model again. Does nothing when they are not lying.
        /// A real death ragdoll is never touched.
        /// </summary>
        /// <param name="player">The player who is getting up.</param>
        public static void End(Player player)
        {
            if (!Lying(player))
            {
                return;
            }

            Ragdoll body = lie.Body;
            lie = null;
            follow = null;
            // Get up where the ragdoll landed, before it is removed. A dead or logged-out player stays where they are.
            if (player == Player.m_localPlayer && !player.IsDead() && !loggingOut)
            {
                Step("move the player to where the ragdoll landed", delegate { Rise(player, body); });
            }

            Step("clear the feign ragdoll flag", delegate { Publish(player, ZDOID.None); });
            Step("draw the player model again", delegate { Show(player); });
            Step("remove the feign ragdoll", delegate
            {
                if (body == null || ZNetScene.instance == null)
                {
                    return;
                }

                ZNetView view = body.GetComponent<ZNetView>();
                if (view != null && view.IsValid())
                {
                    view.ClaimOwnership();
                    ZNetScene.instance.Destroy(body.gameObject);
                }
            });
        }

        /// <summary>
        /// Stands a player up from the Feign Death rest pose: ends the lay-down emote and the crouch fallback.
        /// Each step is guarded, so one failure cannot leave the other pose in place.
        /// </summary>
        /// <param name="player">The player who is getting up.</param>
        public static void StandUp(Player player)
        {
            if (player == null)
            {
                return;
            }

            Step("end the rest emote", delegate { GameRefs.StopEmote(player); });
            Step("stand up from the crouch", delegate { GameRefs.SetCrouch(player, false); });
        }

        /// <summary>
        /// Fully ends Feign Death on the Feign Death status: removes the ragdoll, draws the model again,
        /// clears the hidden-model flag, and stands the player up from the rest pose or crouch.
        /// </summary>
        /// <param name="player">The player whose Feign Death status stopped.</param>
        public static void Finish(Player player)
        {
            Step("remove the feign ragdoll", delegate { End(player); });
            StandUp(player);
        }

        // Runs one cleanup step and logs a failure instead of letting it stop the steps after it.
        private static void Step(string what, System.Action action)
        {
            try
            {
                action();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not " + what + " after Feign Death: " + ex.Message);
            }
        }

        /// <summary>
        /// Gets the local player up from Feign Death early: clears the Feign Death status, which removes the
        /// ragdoll, draws the player model again, and ends the rest pose so normal controls return.
        /// </summary>
        /// <param name="player">The local player who is feigning death.</param>
        public static void Cancel(Player player)
        {
            if (!Lying(player))
            {
                return;
            }

            Step("clear the Feign Death status", delegate { Statuses.Clear(player, "vc_feign"); });
            // Clearing the status already runs Finish from its Stop. These steps cover a status that was already gone
            // or could not be removed, and do nothing extra when it was.
            Step("remove the feign ragdoll", delegate { End(player); });
            StandUp(player);
            Step("clear a stuck Feign Death status", delegate
            {
                if (Statuses.Has(player, "vc_feign"))
                {
                    Statuses.Clear(player, "vc_feign");
                }
            });
        }

        /// <summary>
        /// Ends a lie whose status is gone, and keeps every feigning player's model hidden on this client.
        /// </summary>
        public static void Tick()
        {
            if (lie != null)
            {
                Player player = lie.Player;
                if (player == null)
                {
                    // The local player is gone without a logout, so drop the leftover ragdoll and stop following it.
                    Ragdoll orphan = lie.Body;
                    lie = null;
                    follow = null;
                    Step("remove the feign ragdoll", delegate
                    {
                        if (orphan != null && ZNetScene.instance != null)
                        {
                            ZNetView view = orphan.GetComponent<ZNetView>();
                            if (view != null && view.IsValid())
                            {
                                view.ClaimOwnership();
                                ZNetScene.instance.Destroy(orphan.gameObject);
                            }
                        }
                    });
                }
                else
                {
                    bool feigning = Statuses.Has(player, "vc_feign");
                    lie.Seen |= feigning;
                    if (player.IsDead() || (!feigning && (lie.Seen || Time.time - lie.Started > StatusGraceSeconds)))
                    {
                        End(player);
                    }
                    else if (lie.Seconds > 0f && Time.time - lie.Started > lie.Seconds + OverdueSeconds)
                    {
                        // The lie outlasted its own time, so the status is stuck or gone without ending it. Get up anyway.
                        Cancel(player);
                    }
                    else if (WantsUp(lie))
                    {
                        Cancel(player);
                    }
                    else
                    {
                        Concentration.EndDamaging(player);
                    }
                }
            }

            WatchRestPose();

            List<Player> players = Player.GetAllPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                ZDOID body = Published(player);
                if (body != ZDOID.None && !player.IsDead())
                {
                    Hide(player, body);
                }
                else if (hidden.ContainsKey(player))
                {
                    Show(player);
                }

                // A local flag left behind with no lie and no Feign Death status would keep the model hidden.
                if (player != null && player == Player.m_localPlayer && body != ZDOID.None && !Lying(player)
                    && !Statuses.Has(player, "vc_feign"))
                {
                    Step("clear the feign ragdoll flag", delegate { Publish(player, ZDOID.None); });
                    Step("draw the player model again", delegate { Show(player); });
                }
            }

            foreach (Player player in hidden.Keys)
            {
                if (player == null)
                {
                    gone.Add(player);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                hidden.Remove(gone[i]);
            }

            gone.Clear();
        }

        // Death Peace, and a Feign Death whose ragdoll could not be made, keep the rest pose with no lie.
        // They have no timer either, so the same key press gets the player up.
        private static void WatchRestPose()
        {
            Player player = Player.m_localPlayer;
            if (player == null || Lying(player) || player.IsDead() || !Statuses.Has(player, "vc_feign"))
            {
                restSince = -1f;
                return;
            }

            if (restSince < 0f)
            {
                restSince = Time.time;
            }

            Concentration.EndDamaging(player);
            if (Pressed(player, restSince))
            {
                Step("clear the Feign Death status", delegate { Statuses.Clear(player, "vc_feign"); });
                Finish(player);
                restSince = -1f;
            }
        }

        // After a short grace, so the cast press itself never stands the player straight back up,
        // any key, a jump, movement input, or a mouse button gets the player up.
        private static bool WantsUp(Lie state)
        {
            return Pressed(state.Player, state.Started);
        }

        // True when the local player pressed something that should end an untimed feign that began at started.
        private static bool Pressed(Player player, float started)
        {
            if (player != Player.m_localPlayer || Time.time - started < CancelGraceSeconds)
            {
                return false;
            }

            // Keys typed into chat, the console, a text field, the inventory, or the menu do not count.
            if (!ValheimClasses.UI.SkillBar.AcceptingKeys())
            {
                return false;
            }

            if (AnyKeyDown())
            {
                return true;
            }

            if (MoveInput())
            {
                return true;
            }

            if (Held("Jump") || Held("JoyJump") || Held("Attack") || Held("SecondaryAttack") || Held("Block"))
            {
                return true;
            }

            return ZInput.GetMouseButton(0) || ZInput.GetMouseButton(1) || ZInput.GetMouseButton(2);
        }

        // Any keyboard key, mouse button, or controller button pressed this frame.
        private static bool AnyKeyDown()
        {
            try
            {
                return Input.anyKeyDown;
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        // A missing button name must not throw out of the lie tick.
        private static bool Held(string button)
        {
            try
            {
                return ZInput.GetButton(button);
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        private static bool MoveInput()
        {
            if (ZInput.GetButton("Forward") || ZInput.GetButton("Backward") || ZInput.GetButton("Left") || ZInput.GetButton("Right"))
            {
                return true;
            }

            Vector2 stick = ZInput.GetJoyLeftStick();
            return stick.sqrMagnitude > 0.09f;
        }

        private static GameObject RagdollPrefab(Player player)
        {
            EffectList.EffectData[] effects = player.m_deathEffects.m_effectPrefabs;
            for (int i = 0; i < effects.Length; i++)
            {
                if (effects[i].m_enabled && effects[i].m_prefab != null && effects[i].m_prefab.GetComponent<Ragdoll>() != null)
                {
                    return effects[i].m_prefab;
                }
            }

            return null;
        }

        private static void Publish(Player player, ZDOID body)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            view.GetZDO().Set(UserKey, body.UserID);
            view.GetZDO().Set(IdKey, (long)body.ID);
        }

        private static ZDOID Published(Player player)
        {
            ZNetView view = player == null ? null : player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return ZDOID.None;
            }

            long id = view.GetZDO().GetLong(IdKey, 0L);
            return id == 0L ? ZDOID.None : new ZDOID(view.GetZDO().GetLong(UserKey, 0L), (uint)id);
        }

        private static void Hide(Player player, ZDOID body)
        {
            Hidden state;
            if (!hidden.TryGetValue(player, out state))
            {
                state = new Hidden();
                hidden[player] = state;
            }

            // The ragdoll can reach another client a moment after the flag does.
            if (!state.Parted && ZNetScene.instance != null)
            {
                GameObject ragdoll = ZNetScene.instance.FindInstance(body);
                if (ragdoll != null)
                {
                    Part(player, ragdoll);
                    state.Parted = true;
                }
            }

            GameObject visual = player.GetVisual();
            if (visual == null)
            {
                return;
            }

            // Gear can change while lying, so new pieces are hidden too.
            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (!renderers[i].forceRenderingOff)
                {
                    renderers[i].forceRenderingOff = true;
                    state.Renderers.Add(renderers[i]);
                }
            }
        }

        private static void Show(Player player)
        {
            Hidden state;
            if (!hidden.TryGetValue(player, out state))
            {
                return;
            }

            foreach (Renderer renderer in state.Renderers)
            {
                if (renderer != null)
                {
                    renderer.forceRenderingOff = false;
                }
            }

            hidden.Remove(player);
        }

        // The ragdoll starts inside the standing player's capsule, which would otherwise fling it away.
        private static void Part(Player player, GameObject body)
        {
            Collider[] mine = player.GetComponentsInChildren<Collider>(true);
            Collider[] limbs = body.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < mine.Length; i++)
            {
                for (int j = 0; j < limbs.Length; j++)
                {
                    Physics.IgnoreCollision(mine[i], limbs[j], true);
                }
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        private static class ControlsPatch
        {
            /// <summary>
            /// Holds every movement and combat input while the body is lying.
            /// </summary>
            private static void Prefix(Player __instance, ref Vector3 movedir, ref bool attack, ref bool attackHold, ref bool secondaryAttack, ref bool secondaryAttackHold, ref bool block, ref bool blockHold, ref bool jump, ref bool crouch, ref bool run, ref bool autoRun, ref bool dodge)
            {
                if (!Active(__instance))
                {
                    return;
                }

                // The lie tick reads the raw keys and buttons itself, so zeroing these does not hide a cancel.
                // A failure here must never break SetControls, which would lock movement and the UI.
                try
                {
                    movedir = Vector3.zero;
                    attack = attackHold = secondaryAttack = secondaryAttackHold = false;
                    block = blockHold = jump = crouch = run = autoRun = dodge = false;
                    __instance.m_autoRun = false;
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not hold controls during Feign Death: " + ex.Message);
                }
            }
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
        private static class AttackPatch
        {
            /// <summary>
            /// Starts no weapon swing, bow draw, or staff attack while Feign Death or Death Peace is active.
            /// </summary>
            /// <param name="__instance">The character trying to attack.</param>
            /// <param name="__result">False while feigning, since no attack starts.</param>
            /// <returns>False while feigning, so the game starts no attack.</returns>
            private static bool Prefix(Humanoid __instance, ref bool __result)
            {
                Player player = __instance as Player;
                if (player == null || player != Player.m_localPlayer || !Active(player))
                {
                    return true;
                }

                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Interact))]
        private static class InteractPatch
        {
            private static bool Prefix(Player __instance)
            {
                return !Active(__instance);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.UseHotbarItem))]
        private static class HotbarPatch
        {
            private static bool Prefix(Player __instance)
            {
                return !Active(__instance);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.StartGuardianPower))]
        private static class PowerPatch
        {
            private static bool Prefix(Player __instance)
            {
                return !Active(__instance);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.OnDeath))]
        private static class DeathPatch
        {
            private static void Prefix(Player __instance)
            {
                End(__instance);
            }
        }

        [HarmonyPatch(typeof(Game), nameof(Game.Logout))]
        private static class LogoutPatch
        {
            private static void Prefix()
            {
                loggingOut = true;
                try
                {
                    End(Player.m_localPlayer);
                }
                finally
                {
                    loggingOut = false;
                }
            }
        }

        /// <summary>
        /// Moves the camera with the local player's Feign Death ragdoll after the game has placed the camera.
        /// </summary>
        [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
        private static class CameraPatch
        {
            /// <summary>
            /// Follows the feign ragdoll while the local player is lying as one.
            /// </summary>
            /// <param name="__instance">The active game camera.</param>
            /// <param name="dt">The unscaled frame time.</param>
            private static void Postfix(GameCamera __instance, float dt)
            {
                FollowCamera(__instance, dt);
            }
        }

        // Where the feign ragdoll is: the average of its limbs, or its root when it has none.
        private static bool BodyPoint(Ragdoll body, out Vector3 point)
        {
            point = Vector3.zero;
            if (body == null)
            {
                return false;
            }

            point = body.GetAverageBodyPosition();
            if (float.IsNaN(point.x) || float.IsNaN(point.y) || float.IsNaN(point.z))
            {
                point = body.transform.position;
            }

            return true;
        }

        // Moves the hidden player to where the ragdoll landed, standing on the ground or floor under it,
        // or swimming at the surface when it floated in deep water. Velocity is cleared so no old momentum carries over.
        private static void Rise(Player player, Ragdoll body)
        {
            Vector3 point;
            if (player == null || !BodyPoint(body, out point))
            {
                return;
            }

            Vector3 landing = point;
            int mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");
            RaycastHit ground;
            bool found = Physics.Raycast(point + (Vector3.up * 1.0f), Vector3.down, out ground, 60f, mask, QueryTriggerInteraction.Ignore);
            if (found)
            {
                landing.y = ground.point.y + 0.1f;
            }
            else if (ZoneSystem.instance != null)
            {
                float terrain;
                if (ZoneSystem.instance.GetGroundHeight(point, out terrain))
                {
                    landing.y = terrain + 0.1f;
                }
            }

            // A floating body can sit just above the water volume, so also sample a little below it.
            float liquid = Mathf.Max(Floating.GetLiquidLevel(point), Floating.GetLiquidLevel(point + (Vector3.down * 1.5f)));
            if (liquid > -9000f && landing.y < liquid - 1.2f && point.y > landing.y + 0.5f)
            {
                // Deep water: the ragdoll floated, so the player gets up swimming at the surface.
                landing.y = liquid - 1.2f;
            }

            if (ZoneSystem.instance != null)
            {
                float terrain;
                if (ZoneSystem.instance.GetGroundHeight(landing, out terrain) && landing.y < terrain + 0.05f && liquid < terrain)
                {
                    landing.y = terrain + 0.1f;
                }
            }

            // Too far to be the same fall, such as a ragdoll that fell out of the world: stay put.
            if ((landing - player.transform.position).sqrMagnitude > 500f * 500f || landing.y < -2000f)
            {
                return;
            }

            Rigidbody rigid = player.GetComponent<Rigidbody>();
            player.transform.position = landing;
            if (rigid != null)
            {
                rigid.position = landing;
                rigid.linearVelocity = Vector3.zero;
                rigid.angularVelocity = Vector3.zero;
            }

            player.SetVelocity(Vector3.zero);
            Physics.SyncTransforms();
            ZNetView view = player.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.GetZDO() != null)
            {
                view.GetZDO().SetPosition(landing);
            }
        }

        // Shifts the camera by the smoothed gap between the hidden player and the feign ragdoll,
        // so it keeps the player's view direction and zoom while moving with the body.
        private static void FollowCamera(GameCamera cam, float dt)
        {
            Player player = Player.m_localPlayer;
            Vector3 point;
            if (cam == null || lie == null || player == null || lie.Player != player || GameCamera.InFreeFly()
                || !BodyPoint(lie.Body, out point))
            {
                follow = null;
                return;
            }

            if (!follow.HasValue)
            {
                follow = player.transform.position;
                followVel = Vector3.zero;
            }

            follow = Vector3.SmoothDamp(follow.Value, point, ref followVel, 0.12f, 999f, Mathf.Max(dt, 0f));
            cam.transform.position += follow.Value - player.transform.position;
        }

        // Keeps the player's own speed. A player who was standing still still topples backward, as before.
        private static Vector3 Carry(Vector3 momentum, Vector3 forward)
        {
            Vector3 flat = new Vector3(momentum.x, 0f, momentum.z);
            if (flat.magnitude < 0.35f && Mathf.Abs(momentum.y) < 0.35f)
            {
                return forward * -ToppleSpeed;
            }

            return momentum;
        }

        // Puts the carried velocity on every ragdoll limb after the vanilla ragdoll start has scattered its own initial speed.
        private sealed class FeignMomentum : MonoBehaviour
        {
            public Vector3 Velocity;
            private int lateFrames;

            private void LateUpdate()
            {
                lateFrames++;
                // Start on the ragdoll runs before the next Update, and can run after the first LateUpdate when it is spawned mid-frame.
                if (lateFrames < 2)
                {
                    return;
                }

                Rigidbody[] bodies = GetComponentsInChildren<Rigidbody>();
                for (int i = 0; i < bodies.Length; i++)
                {
                    if (bodies[i] != null && !bodies[i].isKinematic)
                    {
                        bodies[i].linearVelocity = Velocity;
                    }
                }

                Destroy(this);
            }
        }
    }
}
