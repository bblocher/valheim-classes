using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Keeps a fatally injured player alive as an interactable ragdoll until a resurrection brings them back
    /// or they choose to Give In and Respawn. A synced invisible container (tagged tombstone) follows the
    /// ragdoll so teammates can press [E] to drag the corpse or [Shift + E] to access the downed player's inventory.
    /// </summary>
    public static partial class DownedBody
    {
        private const string DownedKey = "vc_downed";
        private const string BodyUserKey = "vc_downed_body_user";
        private const string BodyIdKey = "vc_downed_body_id";
        private const string BagUserKey = "vc_downed_bag_user";
        private const string BagIdKey = "vc_downed_bag_id";

        private const string BagFlagKey = "vc_downed_bag";
        private const string BagOwnerIdKey = "vc_downed_owner_id";
        private const string BagOwnerNameKey = "vc_downed_owner_name";
        private const string BagRagdollUserKey = "vc_downed_ragdoll_user";
        private const string BagRagdollIdKey = "vc_downed_ragdoll_id";

        private const string ReviveRpc = "VC_DownedRevive";
        private const string CloseBagRpc = "VC_DownedCloseBag";
        private const string DragRpc = "VC_DownedDrag";
        private const string DragKey = "vc_downed_dragger";

        private const float ToppleSpeed = 1.5f;
        private const float GiveInHoldSeconds = 1.5f;
        private const float ReviveGraceSeconds = 0.6f;
        private const float OrphanGraceSeconds = 6f;
        private const float DragReach = 8f;
        private const float DragLead = 1.4f;
        private const float DragSpeed = 8f;

        private static readonly FieldInfo CharacterDeadField = AccessTools.Field(typeof(Character), "m_isDead");
        private static readonly MethodInfo OnRagdollCreatedMethod = AccessTools.Method(typeof(Humanoid), "OnRagdollCreated");
        private static readonly MethodInfo ContainerLoadMethod = AccessTools.Method(typeof(Container), "Load");
        private static readonly FieldInfo CurrentContainerField = AccessTools.Field(typeof(InventoryGui), "m_currentContainer");

        private sealed class EquippedSlot
        {
            public string SharedName;
            public int Quality;
            public int Variant;
            public Vector2i GridPos;
        }

        private sealed class LocalState
        {
            public Player Player;
            public Ragdoll Body;
            public TombStone Bag;
            public Container BagContainer;
            public float Started;
            public float GiveInHeld;
            public long DraggerId;
            public SavedDown Saved;
            public readonly List<EquippedSlot> Equipped = new List<EquippedSlot>();
        }

        private sealed class HiddenPlayer
        {
            public readonly HashSet<Renderer> Renderers = new HashSet<Renderer>();
            public bool PartedBody;
            public bool PartedBag;
        }

        private sealed class TrackedBag
        {
            public TombStone Stone;
            public float FirstSeen;
            public readonly HashSet<Renderer> Renderers = new HashSet<Renderer>();
        }

        private static readonly Dictionary<Player, HiddenPlayer> hidden = new Dictionary<Player, HiddenPlayer>();
        private static readonly List<Player> gonePlayers = new List<Player>();
        private static readonly List<TrackedBag> trackedBags = new List<TrackedBag>();
        private static LocalState local;
        private static Vector3? follow;
        private static Vector3 followVel;
        private static ZRoutedRpc rpcOwner;
        private static bool loggingOut;

        /// <summary>
        /// Registers the multiplayer RPCs for reviving a downed player and closing their inventory bag.
        /// </summary>
        public static void Register()
        {
            // Each world session creates a new ZRoutedRpc, so register again after logging back in.
            if (ZRoutedRpc.instance == null || ReferenceEquals(rpcOwner, ZRoutedRpc.instance))
            {
                return;
            }

            ZRoutedRpc.instance.Register<long, string, float, float>(ReviveRpc, OnReviveRpc);
            ZRoutedRpc.instance.Register<ZDOID>(CloseBagRpc, OnCloseBagRpc);
            ZRoutedRpc.instance.Register<long, long>(DragRpc, OnDragRpc);
            rpcOwner = ZRoutedRpc.instance;
        }

        /// <summary>
        /// True when this player is currently in the downed ragdoll state on this client.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True while the player is downed.</returns>
        public static bool IsDowned(Player player)
        {
            if (player == null)
            {
                return false;
            }

            if (IsPracticeDowned(player))
            {
                return true;
            }

            if (local != null && local.Player == player)
            {
                return true;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || view.GetZDO() == null)
            {
                return false;
            }

            return view.GetZDO().GetBool(DownedKey, false);
        }

        /// <summary>
        /// True while this player's controls and abilities should stay locked because they are downed.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True while downed.</returns>
        public static bool Active(Player player)
        {
            return IsDowned(player) || AwaitingRestore(player);
        }

        /// <summary>
        /// True when the local player is currently downed and awaiting revival or Give In.
        /// </summary>
        /// <returns>True while the local player is downed.</returns>
        public static bool IsLocalDowned()
        {
            return local != null && local.Player != null && local.Player == Player.m_localPlayer;
        }

        /// <summary>
        /// How far the local player has held Backspace to Give In and Respawn, from 0 to 1.
        /// </summary>
        public static float GiveInProgress
        {
            get
            {
                if (!IsLocalDowned())
                {
                    return 0f;
                }

                return Mathf.Clamp01(local.GiveInHeld / GiveInHoldSeconds);
            }
        }

        /// <summary>
        /// True when this tombstone is currently acting as a downed player's synced body bag.
        /// </summary>
        /// <param name="stone">The tombstone to inspect.</param>
        /// <returns>True when it belongs to an active downed body.</returns>
        public static bool IsDownedBag(TombStone stone)
        {
            if (stone == null)
            {
                return false;
            }

            ZNetView view = stone.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || view.GetZDO() == null)
            {
                return false;
            }

            return view.GetZDO().GetBool(BagFlagKey, false);
        }

        /// <summary>
        /// World position of a downed player's ragdoll, or the player's own position when no ragdoll is found.
        /// </summary>
        /// <param name="player">The downed player.</param>
        /// <returns>The ragdoll's resting position when available.</returns>
        public static Vector3 BodyPosition(Player player)
        {
            if (player == null)
            {
                return Vector3.zero;
            }

            Vector3 practicePoint;
            if (IsPracticeDowned(player) && BodyPoint(practice.Body, out practicePoint))
            {
                return practicePoint;
            }

            if (local != null && local.Player == player)
            {
                Vector3 localPoint;
                if (BodyPoint(local.Body, out localPoint))
                {
                    return localPoint;
                }
            }

            ZDOID bodyId = PublishedZdoId(player, BodyUserKey, BodyIdKey);
            if (bodyId != ZDOID.None && ZNetScene.instance != null)
            {
                GameObject go = ZNetScene.instance.FindInstance(bodyId);
                if (go != null)
                {
                    Ragdoll ragdoll = go.GetComponent<Ragdoll>();
                    Vector3 point;
                    if (BodyPoint(ragdoll, out point))
                    {
                        return point;
                    }

                    return go.transform.position;
                }
            }

            return player.transform.position;
        }

        /// <summary>
        /// Clears Character.m_isDead after intercepting a lethal hit in CheckDeath/OnDeath so future deaths still trigger.
        /// </summary>
        /// <param name="player">The player whose death was intercepted.</param>
        public static void ClearDeadFlag(Player player)
        {
            if (player == null || CharacterDeadField == null)
            {
                return;
            }

            try
            {
                CharacterDeadField.SetValue(player, false);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not clear dead flag: " + ex.Message);
            }
        }

        /// <summary>
        /// Places the local player into the downed ragdoll state with a synced interactable inventory bag.
        /// </summary>
        /// <param name="player">The local player who took lethal damage.</param>
        /// <returns>True when the player entered the downed state.</returns>
        public static bool Begin(Player player)
        {
            return Enter(player, null);
        }

        // Enters the downed state. A saved record restores an earlier downed state after logging back in.
        private static bool Enter(Player player, SavedDown saved)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return false;
            }

            if (local != null && local.Player == player)
            {
                ClearDeadFlag(player);
                player.SetHealth(1f);
                return true;
            }

            Step("clear feign before downed", delegate { FeignBody.Finish(player); });
            Step("end meditation before downed", delegate { Meditation.End(); });
            Step("release sphere shrink before downed", delegate { SphereShrink.Release(player); });
            Step("end possession before downed", delegate { Possession.EndAll(player); });
            Step("end concentration before downed", delegate { Concentration.EndAll(player); });
            Step("close inventory before downed", delegate
            {
                if (InventoryGui.instance != null && InventoryGui.IsVisible())
                {
                    InventoryGui.instance.Hide();
                }
            });

            ClearDeadFlag(player);
            player.SetHealth(1f);

            Vector3 momentum = player.GetVelocity();
            Ragdoll ragdoll = SpawnRagdoll(player, momentum);
            if (ragdoll == null)
            {
                return false;
            }

            if (saved != null)
            {
                SavedDown earlier = saved;
                Step("reclaim downed bag left by a crash", delegate { ReclaimBag(player, earlier); });
            }

            List<EquippedSlot> equipped = CaptureEquipped(player);
            if (saved != null)
            {
                for (int i = 0; i < saved.Equipped.Count; i++)
                {
                    equipped.Add(saved.Equipped[i]);
                }
            }

            Step("unequip items into downed bag", delegate { player.UnequipAllItems(); });

            TombStone bag = SpawnBag(player, ragdoll);
            Container bagContainer = bag != null ? bag.GetComponent<Container>() : null;
            if (bagContainer != null && bagContainer.GetInventory() != null && player.GetInventory() != null)
            {
                bagContainer.GetInventory().MoveInventoryToGrave(player.GetInventory());
            }

            LocalState state = new LocalState
            {
                Player = player,
                Body = ragdoll,
                Bag = bag,
                BagContainer = bagContainer,
                Started = Time.time,
                GiveInHeld = 0f
            };
            state.Equipped.AddRange(equipped);
            state.Saved = saved ?? CaptureDown(player, equipped);
            WriteDown(player, state.Saved);
            if (bag != null)
            {
                ZNetView tagView = bag.GetComponent<ZNetView>();
                if (tagView != null && tagView.IsValid())
                {
                    tagView.GetZDO().Set(BagTokenKey, state.Saved.Token);
                }
            }

            local = state;
            follow = null;
            Step("freeze cooldowns while downed", DownedCooldowns.Sync);

            ZNetView bodyView = ragdoll.GetComponent<ZNetView>();
            ZNetView bagView = bag != null ? bag.GetComponent<ZNetView>() : null;
            ZDOID bodyZdo = bodyView != null && bodyView.IsValid() ? bodyView.GetZDO().m_uid : ZDOID.None;
            ZDOID bagZdo = bagView != null && bagView.IsValid() ? bagView.GetZDO().m_uid : ZDOID.None;

            Publish(player, true, bodyZdo, bagZdo);
            Statuses.Apply(player, "vc_down", "slow", 0f, 1f, null, "Downed", false);
            EffectVisuals.Say(player, "You are downed. Hold [Backspace] to Give In.");
            return true;
        }

        /// <summary>
        /// Broadcasts a revive request for the given downed player so their owning client stands them back up.
        /// </summary>
        /// <param name="targetPlayerId">The downed player's profile ID.</param>
        /// <param name="reviverName">Display name of the player reviving them.</param>
        /// <param name="healFraction">Fraction of max health to restore (clamped to at least 10 HP).</param>
        public static void RequestRevive(long targetPlayerId, string reviverName, float healFraction)
        {
            RequestRevive(targetPlayerId, reviverName, healFraction, 0f);
        }

        /// <summary>
        /// Broadcasts a revive request that also carries the share of lost skill experience the revive gives back.
        /// </summary>
        /// <param name="targetPlayerId">The downed player's profile ID.</param>
        /// <param name="reviverName">Display name of the player reviving them.</param>
        /// <param name="healFraction">Fraction of max health to restore (clamped to at least 10 HP).</param>
        /// <param name="skillRestore">Share of lost skill experience given back, from 0 for none to 1 for all. Applied on the revived player's client.</param>
        public static void RequestRevive(long targetPlayerId, string reviverName, float healFraction, float skillRestore)
        {
            if (targetPlayerId == 0L)
            {
                return;
            }

            string who = string.IsNullOrEmpty(reviverName) ? "an ally" : reviverName;
            float clamped = Mathf.Clamp(healFraction, 0.1f, 1f);
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ReviveRpc, targetPlayerId, who, clamped, skillRestore);
            }
            else
            {
                OnReviveRpc(0L, targetPlayerId, who, clamped, skillRestore);
            }
        }

        /// <summary>
        /// Ends the local player's downed state and triggers a normal Valheim death and respawn at the ragdoll's resting spot.
        /// </summary>
        public static void GiveIn()
        {
            if (!IsLocalDowned())
            {
                return;
            }

            DownedCooldowns.Sync();
            LocalState state = local;
            local = null;
            follow = null;
            Player player = state.Player;

            CloseRemoteBag(state.Bag);
            Step("move player to ragdoll for death", delegate { Rise(player, state.Body); });
            Step("restore inventory before death", delegate { RestoreInventory(player, state.Bag, state.BagContainer, state.Equipped, true); });
            Step("destroy downed bag", delegate { DestroyNetObject(state.Bag != null ? state.Bag.gameObject : null); });
            Step("destroy downed ragdoll", delegate { DestroyNetObject(state.Body != null ? state.Body.gameObject : null); });
            Step("clear downed status", delegate { Statuses.Clear(player, "vc_down"); });
            Step("clear downed ZDO flags", delegate { Publish(player, false, ZDOID.None, ZDOID.None); });
            Step("restore player model", delegate { ShowPlayer(player); });

            SettleDeath(player, state.Saved);
            DownedCooldowns.Sync();
        }

        /// <summary>
        /// Per-frame update for the local downed state, hidden downed models across all clients, and synced downed bags.
        /// </summary>
        public static void Tick()
        {
            DownedCooldowns.Sync();
            Step("update downed practice ally", TickPractice);
            Register();
            Step("restore saved downed state", TickRestore);

            if (local != null)
            {
                Player player = local.Player;
                if (player == null)
                {
                    Ragdoll orphanBody = local.Body;
                    local = null;
                    follow = null;
                    Step("remove orphaned downed ragdoll", delegate { DestroyNetObject(orphanBody != null ? orphanBody.gameObject : null); });
                }
                else
                {
                    ClearDeadFlag(player);
                    if (player.GetHealth() < 1f)
                    {
                        player.SetHealth(1f);
                    }

                    Concentration.EndAll(player);

                    if (Time.time - local.Started >= ReviveGraceSeconds && HoldingGiveIn())
                    {
                        local.GiveInHeld += Time.unscaledDeltaTime;
                        if (local.GiveInHeld >= GiveInHoldSeconds)
                        {
                            GiveIn();
                        }
                    }
                    else
                    {
                        local.GiveInHeld = Mathf.Max(0f, local.GiveInHeld - (Time.unscaledDeltaTime * 2f));
                    }

                    Step("drag downed corpse", delegate { TickDrag(player); });
                }
            }

            List<Player> players = Player.GetAllPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player == null)
                {
                    continue;
                }

                if (IsDowned(player) && !player.IsDead())
                {
                    ZDOID bodyId = PublishedZdoId(player, BodyUserKey, BodyIdKey);
                    ZDOID bagId = PublishedZdoId(player, BagUserKey, BagIdKey);
                    HidePlayer(player, bodyId, bagId);
                }
                else if (hidden.ContainsKey(player))
                {
                    ShowPlayer(player);
                }

                // Clear a stale local flag if no local state exists (for example after a script reload or odd state).
                if (player == Player.m_localPlayer && local == null && IsDowned(player))
                {
                    Step("clear stale local downed flag", delegate { Publish(player, false, ZDOID.None, ZDOID.None); });
                    Step("clear stale downed status", delegate { Statuses.Clear(player, "vc_down"); });
                    Step("show player model", delegate { ShowPlayer(player); });
                }
            }

            foreach (Player player in hidden.Keys)
            {
                if (player == null)
                {
                    gonePlayers.Add(player);
                }
            }

            for (int i = 0; i < gonePlayers.Count; i++)
            {
                hidden.Remove(gonePlayers[i]);
            }

            gonePlayers.Clear();
            TickBags(players);
            DownedCooldowns.Sync();
        }

        /// <summary>
        /// Clears static caches when the plugin is destroyed.
        /// </summary>
        public static void Clear()
        {
            RemovePractice();
            local = null;
            follow = null;
            hidden.Clear();
            gonePlayers.Clear();
            trackedBags.Clear();
            rpcOwner = null;
            restoreFor = null;
            leftPlayer = null;
        }

        private static bool HoldingGiveIn()
        {
            if (Menu.IsVisible() || !SkillBar.AcceptingKeys())
            {
                return false;
            }

            try
            {
                return Input.GetKey(KeyCode.Backspace);
            }
            catch (Exception)
            {
                return false;
            }
        }


        private static long PublishedDragger(long ownerId)
        {
            Player owner = FindPlayer(Player.GetAllPlayers(), ownerId);
            ZNetView view = owner != null ? owner.GetComponent<ZNetView>() : null;
            if (view == null || !view.IsValid() || view.GetZDO() == null)
            {
                return 0L;
            }

            return view.GetZDO().GetLong(DragKey, 0L);
        }

        private static void RequestDrag(long ownerId, long draggerId)
        {
            if (ownerId == 0L)
            {
                return;
            }

            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, DragRpc, ownerId, draggerId);
            }
            else
            {
                OnDragRpc(0L, ownerId, draggerId);
            }
        }

        private static void OnDragRpc(long sender, long ownerId, long draggerId)
        {
            if (!IsLocalDowned() || local.Player.GetPlayerID() != ownerId)
            {
                return;
            }

            local.DraggerId = draggerId;
            PublishDragger(local.Player, draggerId);
        }

        private static void PublishDragger(Player player, long draggerId)
        {
            ZNetView view = player != null ? player.GetComponent<ZNetView>() : null;
            if (view == null || !view.IsValid() || !view.IsOwner() || view.GetZDO() == null)
            {
                return;
            }

            view.GetZDO().Set(DragKey, draggerId);
        }

        private static void TickDrag(Player player)
        {
            if (local == null || player == null || local.DraggerId == 0L)
            {
                return;
            }

            Player dragger = FindPlayer(Player.GetAllPlayers(), local.DraggerId);
            Vector3 point;
            if (dragger == null || dragger.IsDead() || IsDowned(dragger) || !BodyPoint(local.Body, out point)
                || Vector3.Distance(dragger.transform.position, point) > DragReach)
            {
                local.DraggerId = 0L;
                PublishDragger(player, 0L);
                return;
            }

            Vector3 dest = dragger.transform.position + (dragger.transform.forward * DragLead);
            Vector3 delta = dest - point;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < 0.08f)
            {
                return;
            }

            float step = Mathf.Min(distance, DragSpeed * Time.deltaTime);
            Vector3 move = delta * (step / distance);
            Rigidbody[] bodies = local.Body.GetComponentsInChildren<Rigidbody>();
            bool moved = false;
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody body = bodies[i];
                if (body == null)
                {
                    continue;
                }

                body.position += move;
                moved = true;
                if (!body.isKinematic)
                {
                    body.linearVelocity = new Vector3(0f, body.linearVelocity.y, 0f);
                }
            }

            if (!moved)
            {
                local.Body.transform.position += move;
            }
        }

        private static void OnReviveRpc(long sender, long targetPlayerId, string reviverName, float healFraction, float skillRestore)
        {
            if (!IsLocalDowned() || local.Player.GetPlayerID() != targetPlayerId)
            {
                return;
            }

            DownedCooldowns.Sync();
            LocalState state = local;
            local = null;
            reviving = state.Player;
            try
            {
                follow = null;
                Player player = state.Player;

                CloseRemoteBag(state.Bag);
                Step("stand player up at ragdoll", delegate { Rise(player, state.Body); });
                Step("restore inventory on revive", delegate { RestoreInventory(player, state.Bag, state.BagContainer, state.Equipped, true); });
                Step("destroy downed bag", delegate { DestroyNetObject(state.Bag != null ? state.Bag.gameObject : null); });
                Step("destroy downed ragdoll", delegate { DestroyNetObject(state.Body != null ? state.Body.gameObject : null); });
                Step("clear downed status", delegate { Statuses.Clear(player, "vc_down"); });
                Step("clear downed ZDO flags", delegate { Publish(player, false, ZDOID.None, ZDOID.None); });
                Step("restore player model", delegate { ShowPlayer(player); });

                ClearDeadFlag(player);
                float restored = Mathf.Max(10f, player.GetMaxHealth() * Mathf.Clamp(healFraction, 0.1f, 1f));
                player.SetHealth(restored);
                EffectVisuals.Flash(player.transform.position, "gold", 6f);
                EffectVisuals.Say(player, "Revived by " + reviverName + "!");
                Step("apply revive skill restore", delegate { SettleRevive(player, state.Saved, skillRestore); });
                ForgetDown(player);
            }
            finally
            {
                reviving = null;
            }

            DownedCooldowns.Sync();
        }

        private static void OnCloseBagRpc(long sender, ZDOID bagId)
        {
            if (bagId == ZDOID.None || InventoryGui.instance == null || !InventoryGui.IsVisible() || CurrentContainerField == null)
            {
                return;
            }

            try
            {
                Container open = CurrentContainerField.GetValue(InventoryGui.instance) as Container;
                if (open == null)
                {
                    return;
                }

                ZNetView view = open.GetComponent<ZNetView>();
                if (view != null && view.IsValid() && view.GetZDO().m_uid == bagId)
                {
                    InventoryGui.instance.Hide();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not close downed inventory view: " + ex.Message);
            }
        }

        private static void CloseRemoteBag(TombStone bag)
        {
            if (bag == null || ZRoutedRpc.instance == null)
            {
                return;
            }

            ZNetView view = bag.GetComponent<ZNetView>();
            if (view != null && view.IsValid())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, CloseBagRpc, view.GetZDO().m_uid);
            }
        }

        private static Ragdoll SpawnRagdoll(Player player, Vector3 momentum)
        {
            GameObject prefab = RagdollPrefab(player);
            if (prefab == null)
            {
                return null;
            }

            GameObject body = UnityEngine.Object.Instantiate(prefab, player.transform.position, player.transform.rotation);
            Ragdoll ragdoll = body.GetComponent<Ragdoll>();
            ZNetView view = body.GetComponent<ZNetView>();
            if (ragdoll == null || view == null || !view.IsValid())
            {
                UnityEngine.Object.Destroy(body);
                return null;
            }

            ragdoll.CancelInvoke("DestroyNow");
            ragdoll.m_dropItems = false;
            view.GetZDO().Persistent = false;
            Vector3 carried = Carry(momentum, player.transform.forward);
            ragdoll.Setup(carried, 0f, 0f, 0f, null);
            DownedMomentum carry = body.AddComponent<DownedMomentum>();
            carry.Velocity = carried;

            if (OnRagdollCreatedMethod != null)
            {
                OnRagdollCreatedMethod.Invoke(player, new object[] { ragdoll });
            }

            Part(player.gameObject, body);
            return ragdoll;
        }

        private static TombStone SpawnBag(Player player, Ragdoll ragdoll)
        {
            if (player.m_tombstone == null)
            {
                return null;
            }

            GameObject go = UnityEngine.Object.Instantiate(player.m_tombstone, player.GetCenterPoint(), player.transform.rotation);
            TombStone stone = go.GetComponent<TombStone>();
            Container container = go.GetComponent<Container>();
            ZNetView view = go.GetComponent<ZNetView>();
            if (stone == null || container == null || view == null || !view.IsValid())
            {
                UnityEngine.Object.Destroy(go);
                return null;
            }

            string ownerName = player.GetPlayerName();
            long ownerId = player.GetPlayerID();
            ZNetView bodyView = ragdoll.GetComponent<ZNetView>();
            ZDOID bodyId = bodyView != null && bodyView.IsValid() ? bodyView.GetZDO().m_uid : ZDOID.None;

            ZDO zdo = view.GetZDO();
            // Persistent so even a hard crash/power loss turns this bag into a normal TombStone with zero item loss.
            zdo.Persistent = true;
            zdo.Set(BagFlagKey, true);
            zdo.Set(BagOwnerIdKey, ownerId);
            zdo.Set(BagOwnerNameKey, ownerName);
            zdo.Set(BagRagdollUserKey, bodyId.UserID);
            zdo.Set(BagRagdollIdKey, (long)bodyId.ID);

            stone.Setup(ownerName, ownerId);
            container.m_name = ownerName;
            container.m_autoDestroyEmpty = false;

            Part(player.gameObject, go);
            Part(ragdoll.gameObject, go);
            RegisterBag(stone);
            return stone;
        }

        private static List<EquippedSlot> CaptureEquipped(Player player)
        {
            List<EquippedSlot> result = new List<EquippedSlot>();
            Inventory inv = player != null ? player.GetInventory() : null;
            if (inv == null)
            {
                return result;
            }

            List<ItemDrop.ItemData> items = inv.GetAllItems();
            for (int i = 0; i < items.Count; i++)
            {
                ItemDrop.ItemData item = items[i];
                if (item != null && item.m_equipped && item.m_shared != null)
                {
                    result.Add(new EquippedSlot
                    {
                        SharedName = item.m_shared.m_name,
                        Quality = item.m_quality,
                        Variant = item.m_variant,
                        GridPos = item.m_gridPos
                    });
                }
            }

            return result;
        }

        private static void RestoreInventory(Player player, TombStone bag, Container bagContainer, List<EquippedSlot> equipped, bool reequip)
        {
            if (player == null || bag == null || bagContainer == null || player.GetInventory() == null)
            {
                return;
            }

            ZNetView view = bag.GetComponent<ZNetView>();
            if (view != null && view.IsValid())
            {
                if (!view.IsOwner())
                {
                    view.ClaimOwnership();
                }

                if (ContainerLoadMethod != null)
                {
                    ContainerLoadMethod.Invoke(bagContainer, null);
                }
            }

            Inventory bagInv = bagContainer.GetInventory();
            if (bagInv != null && bagInv.NrOfItems() > 0)
            {
                player.GetInventory().MoveAll(bagInv);
            }

            if (!reequip || equipped == null || equipped.Count == 0)
            {
                return;
            }

            List<ItemDrop.ItemData> items = player.GetInventory().GetAllItems();
            for (int i = 0; i < equipped.Count; i++)
            {
                EquippedSlot slot = equipped[i];
                ItemDrop.ItemData best = null;
                for (int j = 0; j < items.Count; j++)
                {
                    ItemDrop.ItemData cand = items[j];
                    if (cand == null || cand.m_equipped || cand.m_shared == null || cand.m_shared.m_name != slot.SharedName)
                    {
                        continue;
                    }

                    if (cand.m_gridPos == slot.GridPos && cand.m_quality == slot.Quality && cand.m_variant == slot.Variant)
                    {
                        best = cand;
                        break;
                    }

                    if (best == null && cand.m_quality == slot.Quality && cand.m_variant == slot.Variant)
                    {
                        best = cand;
                    }
                }

                if (best != null)
                {
                    player.EquipItem(best, triggerEquipEffects: false);
                }
            }
        }

        private static void RegisterBag(TombStone stone)
        {
            if (stone == null)
            {
                return;
            }

            for (int i = 0; i < trackedBags.Count; i++)
            {
                if (trackedBags[i].Stone == stone)
                {
                    return;
                }
            }

            trackedBags.Add(new TrackedBag { Stone = stone, FirstSeen = Time.time });
        }

        private static void TickBags(List<Player> players)
        {
            for (int i = trackedBags.Count - 1; i >= 0; i--)
            {
                TrackedBag entry = trackedBags[i];
                TombStone stone = entry.Stone;
                if (stone == null)
                {
                    trackedBags.RemoveAt(i);
                    continue;
                }

                if (!IsDownedBag(stone))
                {
                    RestoreBagVisuals(entry);
                    trackedBags.RemoveAt(i);
                    continue;
                }

                HideBagVisuals(entry);

                ZNetView view = stone.GetComponent<ZNetView>();
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                if (zdo == null)
                {
                    continue;
                }

                ZDOID bodyId = new ZDOID(zdo.GetLong(BagRagdollUserKey, 0L), (uint)zdo.GetLong(BagRagdollIdKey, 0L));
                Vector3 point;
                if (LiveBodyPoint(stone, bodyId, out point))
                {
                    Vector3 targetPos = point + (Vector3.up * 0.25f);
                    stone.transform.position = targetPos;
                    Rigidbody rb = stone.GetComponent<Rigidbody>();
                    if (rb != null)
                    {
                        rb.position = targetPos;
                    }

                    if (view.IsOwner())
                    {
                        zdo.SetPosition(targetPos);
                    }

                    continue;
                }

                // No ragdoll means the downed session is over. Do not chase the player: Valheim
                // snaps a tombstone back to its spawn point, and that fight is what makes it jump.
                if (!view.IsOwner())
                {
                    continue;
                }

                long ownerId = zdo.GetLong(BagOwnerIdKey, 0L);
                Player owner = FindPlayer(players, ownerId);
                if (owner != null && owner == Player.m_localPlayer && local == null && IsDowned(owner))
                {
                    Publish(owner, false, ZDOID.None, ZDOID.None);
                }

                int items = BagItemCount(stone);
                if (items < 0)
                {
                    continue;
                }

                bool loaded = items > 0 || Time.time - entry.FirstSeen >= OrphanGraceSeconds;
                if (!loaded)
                {
                    continue;
                }

                if (items > 0)
                {
                    zdo.Set(BagFlagKey, false);
                    RestoreBagVisuals(entry);
                }
                else
                {
                    DestroyNetObject(stone.gameObject);
                }

                trackedBags.RemoveAt(i);
            }
        }

        /// <summary>
        /// World position of the ragdoll this bag is following, when that body still exists.
        /// </summary>
        /// <param name="stone">The downed inventory bag.</param>
        /// <param name="bodyId">The ragdoll network id stored on the bag.</param>
        /// <param name="point">The ragdoll's resting position when one is found.</param>
        /// <returns>True when a live ragdoll should keep the bag hidden and moving with it.</returns>
        private static bool LiveBodyPoint(TombStone stone, ZDOID bodyId, out Vector3 point)
        {
            if (IsPracticeBag(stone) && BodyPoint(practice.Body, out point))
            {
                return true;
            }

            if (local != null && local.Bag == stone && BodyPoint(local.Body, out point))
            {
                return true;
            }

            point = Vector3.zero;
            if (bodyId == ZDOID.None || ZNetScene.instance == null)
            {
                return false;
            }

            GameObject ragdollGo = ZNetScene.instance.FindInstance(bodyId);
            if (ragdollGo == null)
            {
                return false;
            }

            Ragdoll ragdoll = ragdollGo.GetComponent<Ragdoll>();
            return BodyPoint(ragdoll, out point);
        }

        /// <summary>
        /// How many items are stored in a downed bag. Loads the container from its ZDO first.
        /// </summary>
        /// <param name="stone">The downed inventory bag.</param>
        /// <returns>The number of items currently in the bag, or -1 when the container could not be read.</returns>
        private static int BagItemCount(TombStone stone)
        {
            Container container = stone != null ? stone.GetComponent<Container>() : null;
            if (container == null)
            {
                return 0;
            }

            if (ContainerLoadMethod != null)
            {
                try
                {
                    ContainerLoadMethod.Invoke(container, null);
                }
                catch (Exception)
                {
                    return -1;
                }
            }

            Inventory inventory = container.GetInventory();
            if (inventory == null)
            {
                return 0;
            }

            return inventory.NrOfItems();
        }

        /// <summary>
        /// Clears the downed-bag flag and leaves the tombstone where it is, so a quit that fails to
        /// destroy it still saves an ordinary lootable tombstone.
        /// </summary>
        /// <param name="bag">The downed inventory bag.</param>
        private static void ReleaseBag(TombStone bag)
        {
            if (bag == null)
            {
                return;
            }

            ZNetView view = bag.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || view.GetZDO() == null)
            {
                return;
            }

            if (!view.IsOwner())
            {
                view.ClaimOwnership();
            }

            view.GetZDO().Set(BagFlagKey, false);
        }

        /// <summary>
        /// Ends the local downed session on quit. Gear goes back to the player. The bag is unmarked
        /// before it is destroyed, so a copy that still gets saved is a normal tombstone.
        /// </summary>
        public static void Leave()
        {
            if (practice != null)
            {
                Player practicePlayer = practice.Player;
                RemovePractice();
                if (practicePlayer != null)
                {
                    Step("remove practice ally on logout", delegate { DestroyPracticeObject(practicePlayer.gameObject); });
                }
            }

            if (loggingOut || !IsLocalDowned())
            {
                return;
            }

            loggingOut = true;
            try
            {
                DownedCooldowns.Sync();
                DownedCooldowns.Store(local.Player);
                LocalState state = local;
                local = null;
                follow = null;
                Player player = state.Player;
                // The saved record stays on the character, so the next login puts them back down.
                leftPlayer = player;
                leftAt = Time.unscaledTime;
                WriteDown(player, state.Saved);
                CloseRemoteBag(state.Bag);
                Step("move player to ragdoll for logout", delegate { Rise(player, state.Body); });
                Step("restore inventory on logout", delegate { RestoreInventory(player, state.Bag, state.BagContainer, state.Equipped, true); });
                Step("release downed bag on logout", delegate { ReleaseBag(state.Bag); });
                Step("destroy downed bag on logout", delegate { DestroyNetObject(state.Bag != null ? state.Bag.gameObject : null); });
                Step("destroy downed ragdoll on logout", delegate { DestroyNetObject(state.Body != null ? state.Body.gameObject : null); });
                Step("clear downed status on logout", delegate { Statuses.Clear(player, "vc_down"); });
                Step("clear downed ZDO flags on logout", delegate { Publish(player, false, ZDOID.None, ZDOID.None); });
                Step("show player model on logout", delegate { ShowPlayer(player); });
            }
            finally
            {
                loggingOut = false;
            }
        }

        private static void HideBagVisuals(TrackedBag entry)
        {
            TombStone stone = entry.Stone;
            Renderer[] renderers = stone.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (!renderers[i].forceRenderingOff)
                {
                    renderers[i].forceRenderingOff = true;
                    entry.Renderers.Add(renderers[i]);
                }
            }

            if (stone.m_worldText != null && stone.m_worldText.gameObject.activeSelf)
            {
                stone.m_worldText.gameObject.SetActive(false);
            }

            if (stone.m_floater != null && stone.m_floater.activeSelf)
            {
                stone.m_floater.SetActive(false);
            }

            Rigidbody rb = stone.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.isKinematic = true;
                }

                rb.useGravity = false;
            }
        }

        private static void RestoreBagVisuals(TrackedBag entry)
        {
            foreach (Renderer renderer in entry.Renderers)
            {
                if (renderer != null)
                {
                    renderer.forceRenderingOff = false;
                }
            }

            entry.Renderers.Clear();
            TombStone stone = entry.Stone;
            if (stone == null)
            {
                return;
            }

            if (stone.m_worldText != null)
            {
                stone.m_worldText.gameObject.SetActive(true);
            }

            Rigidbody rb = stone.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.useGravity = true;
            }
        }

        private static Player FindPlayer(List<Player> players, long id)
        {
            if (id == 0L || players == null)
            {
                return null;
            }

            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != null && players[i].GetPlayerID() == id)
                {
                    return players[i];
                }
            }

            return null;
        }

        private static void Publish(Player player, bool downed, ZDOID body, ZDOID bag)
        {
            ZNetView view = player != null ? player.GetComponent<ZNetView>() : null;
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            zdo.Set(DownedKey, downed);
            zdo.Set(BodyUserKey, body.UserID);
            zdo.Set(BodyIdKey, (long)body.ID);
            zdo.Set(BagUserKey, bag.UserID);
            zdo.Set(BagIdKey, (long)bag.ID);
            if (!downed)
            {
                zdo.Set(DragKey, 0L);
            }
        }

        private static ZDOID PublishedZdoId(Player player, string userKey, string idKey)
        {
            ZNetView view = player == null ? null : player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return ZDOID.None;
            }

            long id = view.GetZDO().GetLong(idKey, 0L);
            return id == 0L ? ZDOID.None : new ZDOID(view.GetZDO().GetLong(userKey, 0L), (uint)id);
        }

        private static void HidePlayer(Player player, ZDOID bodyId, ZDOID bagId)
        {
            HiddenPlayer state;
            if (!hidden.TryGetValue(player, out state))
            {
                state = new HiddenPlayer();
                hidden[player] = state;
            }

            if (!state.PartedBody && bodyId != ZDOID.None && ZNetScene.instance != null)
            {
                GameObject ragdoll = ZNetScene.instance.FindInstance(bodyId);
                if (ragdoll != null)
                {
                    Part(player.gameObject, ragdoll);
                    state.PartedBody = true;
                }
            }

            if (bagId != ZDOID.None && ZNetScene.instance != null)
            {
                GameObject bag = ZNetScene.instance.FindInstance(bagId);
                if (bag != null)
                {
                    RegisterBag(bag.GetComponent<TombStone>());
                    if (!state.PartedBag)
                    {
                        Part(player.gameObject, bag);
                        state.PartedBag = true;
                    }
                }
            }

            GameObject visual = player.GetVisual();
            if (visual == null)
            {
                return;
            }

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

        private static void ShowPlayer(Player player)
        {
            HiddenPlayer state;
            if (player == null || !hidden.TryGetValue(player, out state))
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

        private static void Part(GameObject a, GameObject b)
        {
            if (a == null || b == null)
            {
                return;
            }

            Collider[] ca = a.GetComponentsInChildren<Collider>(true);
            Collider[] cb = b.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < ca.Length; i++)
            {
                for (int j = 0; j < cb.Length; j++)
                {
                    Physics.IgnoreCollision(ca[i], cb[j], true);
                }
            }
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

        private static void DestroyNetObject(GameObject go)
        {
            if (go == null || ZNetScene.instance == null)
            {
                return;
            }

            ZNetView view = go.GetComponent<ZNetView>();
            if (view != null && view.IsValid())
            {
                view.ClaimOwnership();
                ZNetScene.instance.Destroy(go);
            }
        }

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

            float liquid = Mathf.Max(Floating.GetLiquidLevel(point), Floating.GetLiquidLevel(point + (Vector3.down * 1.5f)));
            if (liquid > -9000f && landing.y < liquid - 1.2f && point.y > landing.y + 0.5f)
            {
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

        private static void FollowCamera(GameCamera cam, float dt)
        {
            Player player = Player.m_localPlayer;
            Vector3 point;
            if (cam == null || local == null || player == null || local.Player != player || GameCamera.InFreeFly()
                || !BodyPoint(local.Body, out point))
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

        private static Vector3 Carry(Vector3 momentum, Vector3 forward)
        {
            Vector3 flat = new Vector3(momentum.x, 0f, momentum.z);
            if (flat.magnitude < 0.35f && Mathf.Abs(momentum.y) < 0.35f)
            {
                return forward * -ToppleSpeed;
            }

            return momentum;
        }

        private static void Step(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not " + what + ": " + ex.Message);
            }
        }

        private sealed class DownedMomentum : MonoBehaviour
        {
            public Vector3 Velocity;
            private int lateFrames;

            private void LateUpdate()
            {
                lateFrames++;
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

        [HarmonyPatch(typeof(TombStone), "Awake")]
        private static class TombStoneAwakePatch
        {
            private static void Postfix(TombStone __instance)
            {
                if (IsDownedBag(__instance))
                {
                    RegisterBag(__instance);
                }
            }
        }

        [HarmonyPatch(typeof(TombStone), "UpdateDespawn")]
        private static class TombStoneDespawnPatch
        {
            private static bool Prefix(TombStone __instance)
            {
                return !IsDownedBag(__instance);
            }
        }

        [HarmonyPatch(typeof(TombStone), nameof(TombStone.GetHoverText))]
        private static class TombStoneHoverPatch
        {
            private static bool Prefix(TombStone __instance, ref string __result)
            {
                if (!IsDownedBag(__instance))
                {
                    return true;
                }

                ZNetView view = __instance.GetComponent<ZNetView>();
                if (view == null || !view.IsValid())
                {
                    __result = string.Empty;
                    return false;
                }

                if (IsPracticeBag(__instance))
                {
                    string practiceVerb = practice.DraggerId != 0L ? "Release" : "Drag";
                    string progress = practicePressing
                        ? " (" + Mathf.Clamp(Mathf.RoundToInt(100f * practiceHeld / PracticeRescueSeconds), 0, 100) + "%)"
                        : string.Empty;
                    __result = Localization.instance.Localize(
                        "Ally (Downed)\n[<color=yellow><b>$KEY_Use</b></color>] Tap to " + practiceVerb
                        + "\n[Hold <color=yellow><b>$KEY_Use</b></color>] Revive" + progress
                        + "\n[<color=yellow><b>Shift + $KEY_Use</b></color>] Open Inventory");
                    return false;
                }

                long ownerId = view.GetZDO().GetLong(BagOwnerIdKey, 0L);
                if (Player.m_localPlayer != null && Player.m_localPlayer.GetPlayerID() == ownerId)
                {
                    __result = string.Empty;
                    return false;
                }

                string ownerName = view.GetZDO().GetString(BagOwnerNameKey, __instance.GetOwnerName());
                if (string.IsNullOrEmpty(ownerName))
                {
                    ownerName = "Player";
                }

                string verb = "Drag";
                Player owner = FindPlayer(Player.GetAllPlayers(), ownerId);
                if (owner != null && Player.m_localPlayer != null)
                {
                    ZNetView ownerView = owner.GetComponent<ZNetView>();
                    if (ownerView != null && ownerView.IsValid() && ownerView.GetZDO() != null
                        && ownerView.GetZDO().GetLong(DragKey, 0L) == Player.m_localPlayer.GetPlayerID())
                    {
                        verb = "Release";
                    }
                }

                __result = Localization.instance.Localize(
                    ownerName + " (Downed)\n[<color=yellow><b>$KEY_Use</b></color>] " + verb + "\n[<color=yellow><b>Shift + $KEY_Use</b></color>] Open Inventory");
                return false;
            }
        }

        [HarmonyPatch(typeof(TombStone), nameof(TombStone.Interact))]
        private static class TombStoneInteractPatch
        {
            private static bool Prefix(TombStone __instance, Humanoid character, bool hold, bool alt, ref bool __result)
            {
                if (!IsDownedBag(__instance))
                {
                    return true;
                }

                if (hold)
                {
                    __result = false;
                    return false;
                }

                ZNetView view = __instance.GetComponent<ZNetView>();
                if (view == null || !view.IsValid())
                {
                    __result = false;
                    return false;
                }

                long ownerId = view.GetZDO().GetLong(BagOwnerIdKey, 0L);
                Player actor = character as Player;
                if (IsPracticeBag(__instance))
                {
                    __result = false;
                    if (actor == null || actor != Player.m_localPlayer || IsDowned(actor) || actor.IsDead())
                    {
                        return false;
                    }

                    if (alt)
                    {
                        Container practiceContainer = __instance.GetComponent<Container>();
                        __result = practiceContainer != null && practiceContainer.Interact(character, false, false);
                        return false;
                    }

                    practicePressing = true;
                    practiceHeld = 0f;
                    return false;
                }

                if (actor != null && actor.GetPlayerID() == ownerId)
                {
                    __result = false;
                    return false;
                }

                if (alt)
                {
                    Container container = __instance.GetComponent<Container>();
                    __result = container != null && container.Interact(character, false, false);
                    return false;
                }

                if (actor == null || IsDowned(actor) || actor.IsDead())
                {
                    __result = false;
                    return false;
                }

                long draggerId = actor.GetPlayerID();
                long current = PublishedDragger(ownerId);
                long next = current == draggerId ? 0L : draggerId;
                RequestDrag(ownerId, next);
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        private static class ControlsPatch
        {
            private static void Prefix(Player __instance, ref Vector3 movedir, ref bool attack, ref bool attackHold, ref bool secondaryAttack, ref bool secondaryAttackHold, ref bool block, ref bool blockHold, ref bool jump, ref bool crouch, ref bool run, ref bool autoRun, ref bool dodge)
            {
                if (!Active(__instance))
                {
                    return;
                }

                try
                {
                    movedir = Vector3.zero;
                    attack = attackHold = secondaryAttack = secondaryAttackHold = false;
                    block = blockHold = jump = crouch = run = autoRun = dodge = false;
                    __instance.m_autoRun = false;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not hold controls while downed: " + ex.Message);
                }
            }
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
        private static class AttackPatch
        {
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

        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class DamageImmunityPatch
        {
            private static bool Prefix(Character __instance)
            {
                Player player = __instance as Player;
                if (player != null && IsDowned(player))
                {
                    return false;
                }

                return true;
            }
        }

        // Every way out of a world, including quitting the application, runs Shutdown before the profile is saved.
        // Hooking Shutdown rather than Logout leaves the downed state alone when a logout is cancelled.
        [HarmonyPatch(typeof(Game), "Shutdown")]
        private static class ShutdownPatch
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(Game __instance)
            {
                if (__instance != null && !__instance.IsShuttingDown())
                {
                    Leave();
                }
            }
        }

        [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
        private static class CameraPatch
        {
            private static void Postfix(GameCamera __instance, float dt)
            {
                FollowCamera(__instance, dt);
            }
        }
    }
}
