using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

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
        private const float CancelGraceSeconds = 0.3f;

        private sealed class Lie
        {
            public Player Player;
            public Ragdoll Body;
            public float Started;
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
        /// Drops the local player's ragdoll and hides their model. Without a ragdoll prefab the rest pose stays.
        /// </summary>
        /// <param name="player">The local player who is feigning death.</param>
        /// <param name="seconds">How long the lie lasts.</param>
        public static void Begin(Player player, float seconds)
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
            ragdoll.CancelInvoke("DestroyNow");
            ragdoll.InvokeRepeating("DestroyNow", seconds + SpareSeconds, 1f);
            ragdoll.m_dropItems = false;
            view.GetZDO().Persistent = false;
            ragdoll.Setup(player.transform.forward * -ToppleSpeed, 0f, 0f, 0f, null);

            // The same call death uses to put this player's body, hair, colors, and armor on the ragdoll.
            AccessTools.Method(typeof(Humanoid), "OnRagdollCreated").Invoke(player, new object[] { ragdoll });
            Part(player, body);

            lie = new Lie { Player = player, Body = ragdoll, Started = Time.time };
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
            Publish(player, ZDOID.None);
            Show(player);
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

            Statuses.Clear(player, "vc_feign");
            End(player);
            player.StopEmote();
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
                    lie = null;
                }
                else
                {
                    bool feigning = Statuses.Has(player, "vc_feign");
                    lie.Seen |= feigning;
                    if (player.IsDead() || (!feigning && (lie.Seen || Time.time - lie.Started > StatusGraceSeconds)))
                    {
                        End(player);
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

        // After a short grace, so the cast press itself never stands the player straight back up,
        // a jump, movement input, or a mouse button gets the player up.
        private static bool WantsUp(Lie state)
        {
            Player player = state.Player;
            if (player != Player.m_localPlayer || Time.time - state.Started < CancelGraceSeconds)
            {
                return false;
            }

            if (!ValheimClasses.UI.SkillBar.AcceptingKeys())
            {
                return false;
            }

            if (MoveInput())
            {
                return true;
            }

            if (ZInput.GetButtonDown("Jump") || ZInput.GetButtonDown("JoyJump"))
            {
                return true;
            }

            return ZInput.GetMouseButtonDown(0) || ZInput.GetMouseButtonDown(1) || ZInput.GetMouseButtonDown(2);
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
                if (!Lying(__instance))
                {
                    return;
                }

                movedir = Vector3.zero;
                attack = attackHold = secondaryAttack = secondaryAttackHold = false;
                block = blockHold = jump = crouch = run = autoRun = dodge = false;
                __instance.m_autoRun = false;
                __instance.m_blocking = false;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Interact))]
        private static class InteractPatch
        {
            private static bool Prefix(Player __instance)
            {
                return !Lying(__instance);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.UseHotbarItem))]
        private static class HotbarPatch
        {
            private static bool Prefix(Player __instance)
            {
                return !Lying(__instance);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.StartGuardianPower))]
        private static class PowerPatch
        {
            private static bool Prefix(Player __instance)
            {
                return !Lying(__instance);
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
                End(Player.m_localPlayer);
            }
        }
    }
}
