using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    // Local downed state for the practice ally, separate from the local player's own downed state.
    public static partial class DownedBody
    {
        private const float PracticeRescueSeconds = 2f;
        private static LocalState practice;
        private static Player practiceOwner;
        private static bool practicePressing;
        private static float practiceHeld;

        internal static bool IsPracticeDowned(Player player)
        {
            return player != null && practice != null && practice.Player == player;
        }

        internal static Player PracticeDowned()
        {
            return practice != null && practice.Player != null ? practice.Player : null;
        }

        internal static bool BeginPractice(Player player, Player owner)
        {
            if (player == null || owner == null || player == Player.m_localPlayer
                || player.GetComponent<PracticeAlly>() == null)
            {
                return false;
            }

            if (IsPracticeDowned(player))
            {
                return true;
            }

            RemovePractice();
            ClearDeadFlag(player);
            player.SetHealth(1f);

            Ragdoll ragdoll = SpawnRagdoll(player, player.GetVelocity());
            if (ragdoll == null)
            {
                return false;
            }

            List<EquippedSlot> equipped = CaptureEquipped(player);
            Step("unequip practice ally items", delegate { player.UnequipAllItems(); });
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
            practice = state;
            practiceOwner = owner;
            practicePressing = false;
            practiceHeld = 0f;

            ZNetView playerView = player.GetComponent<ZNetView>();
            ZNetView bodyView = ragdoll.GetComponent<ZNetView>();
            ZNetView bagView = bag != null ? bag.GetComponent<ZNetView>() : null;
            if (playerView != null && playerView.IsValid())
            {
                playerView.GetZDO().Persistent = false;
            }
            if (bagView != null && bagView.IsValid())
            {
                // A test body must not leave a tombstone behind after a crash.
                bagView.GetZDO().Persistent = false;
            }

            ZDOID bodyZdo = bodyView != null && bodyView.IsValid() ? bodyView.GetZDO().m_uid : ZDOID.None;
            ZDOID bagZdo = bagView != null && bagView.IsValid() ? bagView.GetZDO().m_uid : ZDOID.None;
            Publish(player, true, bodyZdo, bagZdo);
            Statuses.Apply(player, "vc_down", "slow", 0f, 1f, null, "Downed", false);
            HidePlayer(player, bodyZdo, bagZdo);
            return true;
        }

        internal static void RevivePractice(Player target, string reviverName, float healFraction, float skillRestore = 0f)
        {
            if (!IsPracticeDowned(target) || target == Player.m_localPlayer)
            {
                return;
            }

            LocalState state = practice;
            practice = null;
            practiceOwner = null;
            practicePressing = false;
            practiceHeld = 0f;
            Player player = state.Player;

            CloseLocalPracticeBag(state.Bag);
            Step("stand practice ally up at ragdoll", delegate { Rise(player, state.Body); });
            Step("restore practice ally inventory", delegate { RestoreInventory(player, state.Bag, state.BagContainer, state.Equipped, true); });
            Step("destroy practice downed bag", delegate { DestroyPracticeObject(state.Bag != null ? state.Bag.gameObject : null); });
            Step("destroy practice downed ragdoll", delegate { DestroyPracticeObject(state.Body != null ? state.Body.gameObject : null); });
            Step("clear practice downed status", delegate { Statuses.Clear(player, "vc_down"); });
            Step("clear practice downed flags", delegate { Publish(player, false, ZDOID.None, ZDOID.None); });
            Step("restore practice ally model", delegate { ShowPlayer(player); });
            ClearDeadFlag(player);
            player.SetHealth(Mathf.Max(10f, player.GetMaxHealth() * Mathf.Clamp(healFraction, 0.1f, 1f)));
            Step("flash practice revival", delegate { EffectVisuals.Flash(player.transform.position, "gold", 6f); });
            if (Player.m_localPlayer != null)
            {
                string who = string.IsNullOrEmpty(reviverName) ? "an ally" : reviverName;
                EffectVisuals.Say(Player.m_localPlayer, "Ally revived by " + who + ".");
                if (skillRestore > 0f)
                {
                    EffectVisuals.Say(Player.m_localPlayer, "Restored " + Mathf.RoundToInt(Mathf.Clamp01(skillRestore) * 100f) + "% of lost skill experience.");
                }
            }
        }

        internal static void RemovePractice()
        {
            if (practice == null)
            {
                return;
            }

            LocalState state = practice;
            practice = null;
            practiceOwner = null;
            practicePressing = false;
            practiceHeld = 0f;
            Step("close practice downed bag", delegate { CloseLocalPracticeBag(state.Bag); });
            Step("clear practice downed bag items", delegate
            {
                if (state.BagContainer != null && state.BagContainer.GetInventory() != null)
                {
                    state.BagContainer.GetInventory().RemoveAll();
                }
            });
            Step("destroy practice downed bag", delegate { DestroyPracticeObject(state.Bag != null ? state.Bag.gameObject : null); });
            Step("destroy practice downed ragdoll", delegate { DestroyPracticeObject(state.Body != null ? state.Body.gameObject : null); });
            if (state.Player != null)
            {
                Step("show removed practice ally", delegate { ShowPlayer(state.Player); });
            }
        }

        internal static void RemovePracticeFor(Player player)
        {
            if (practice != null && ReferenceEquals(practice.Player, player))
            {
                RemovePractice();
            }
        }

        private static void DestroyPracticeObject(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            ZNetView view = go.GetComponent<ZNetView>();
            if (ZNetScene.instance != null && view != null && view.IsValid())
            {
                DestroyNetObject(go);
            }
            else
            {
                UnityEngine.Object.Destroy(go);
            }
        }

        private static void CloseLocalPracticeBag(TombStone bag)
        {
            if (bag == null || InventoryGui.instance == null || CurrentContainerField == null)
            {
                return;
            }

            Container open = CurrentContainerField.GetValue(InventoryGui.instance) as Container;
            if (open != null && open == bag.GetComponent<Container>())
            {
                InventoryGui.instance.Hide();
            }
        }

        private static bool IsPracticeBag(TombStone stone)
        {
            return stone != null && practice != null && practice.Bag == stone;
        }

        private static bool IsPracticeHover(GameObject hover)
        {
            if (hover == null || practice == null)
            {
                return false;
            }

            Transform t = hover.transform;
            return (practice.Bag != null && t.IsChildOf(practice.Bag.transform))
                || (practice.Body != null && t.IsChildOf(practice.Body.transform))
                || (practice.Player != null && t.IsChildOf(practice.Player.transform));
        }

        private static void TickPractice()
        {
            if (practice == null)
            {
                return;
            }

            Player player = practice.Player;
            if (player == null || practiceOwner == null || Player.m_localPlayer != practiceOwner)
            {
                Player remaining = player;
                RemovePractice();
                if (remaining != null)
                {
                    DestroyPracticeObject(remaining.gameObject);
                }
                return;
            }

            ClearDeadFlag(player);
            if (player.GetHealth() < 1f)
            {
                player.SetHealth(1f);
            }

            ZNetView playerView = player.GetComponent<ZNetView>();
            if (playerView != null && playerView.IsValid())
            {
                HidePlayer(player, PublishedZdoId(player, BodyUserKey, BodyIdKey), PublishedZdoId(player, BagUserKey, BagIdKey));
            }

            TickPracticeDrag(player);
            TickPracticeRescue();
        }

        private static void TogglePracticeDrag(Player actor)
        {
            if (practice == null || actor == null || actor != Player.m_localPlayer || IsDowned(actor) || actor.IsDead())
            {
                return;
            }

            long id = actor.GetPlayerID();
            practice.DraggerId = practice.DraggerId != 0L ? 0L : (id != 0L ? id : 1L);
            PublishDragger(practice.Player, practice.DraggerId);
        }

        private static void TickPracticeDrag(Player player)
        {
            if (practice == null || practice.DraggerId == 0L)
            {
                return;
            }

            Player dragger = practiceOwner;
            Vector3 point;
            if (dragger == null || dragger.IsDead() || IsDowned(dragger) || !BodyPoint(practice.Body, out point)
                || Vector3.Distance(dragger.transform.position, point) > DragReach)
            {
                practice.DraggerId = 0L;
                PublishDragger(player, 0L);
                return;
            }

            Vector3 dest = dragger.transform.position + (dragger.transform.forward * DragLead);
            Vector3 delta = dest - point;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < 0.05f)
            {
                return;
            }

            Vector3 move = delta * (Mathf.Min(distance, DragSpeed * Time.deltaTime) / distance);
            Rigidbody[] bodies = practice.Body.GetComponentsInChildren<Rigidbody>();
            for (int i = 0; i < bodies.Length; i++)
            {
                if (bodies[i] != null)
                {
                    bodies[i].position += move;
                    if (!bodies[i].isKinematic)
                    {
                        bodies[i].linearVelocity = new Vector3(0f, bodies[i].linearVelocity.y, 0f);
                    }
                }
            }

            if (bodies.Length == 0)
            {
                practice.Body.transform.position += move;
            }
        }

        private static void TickPracticeRescue()
        {
            if (practice == null || !practicePressing)
            {
                return;
            }

            Player actor = Player.m_localPlayer;
            if (actor == null || actor.IsDead() || IsDowned(actor) || !SkillBar.AcceptingKeys())
            {
                practicePressing = false;
                practiceHeld = 0f;
                return;
            }

            bool holding = ZInput.GetButton("Use") || ZInput.GetButton("JoyUse");
            GameObject hover = actor.GetHoverObject();
            bool aimed = IsPracticeHover(hover)
                || (practice.Bag != null && hover == practice.Bag.gameObject);
            Vector3 point = BodyPosition(practice.Player);
            if (!aimed || Vector3.Distance(actor.transform.position, point) > DragReach)
            {
                practicePressing = false;
                practiceHeld = 0f;
                return;
            }

            if (!holding)
            {
                practicePressing = false;
                practiceHeld = 0f;
                TogglePracticeDrag(actor);
                return;
            }

            practiceHeld += Time.deltaTime;
            if (practiceHeld >= PracticeRescueSeconds)
            {
                RevivePractice(practice.Player, actor.GetPlayerName(), 0.25f);
            }
        }

        // An owned Player that is not the local player is destroyed on the next FixedUpdate.
        // The practice body is that case, so the ragdoll flashed and vanished. Skip both loops.
        [HarmonyPatch(typeof(Player), nameof(Player.FixedUpdate))]
        private static class PracticeFixedUpdatePatch
        {
            private static bool Prefix(Player __instance)
            {
                return __instance == null || PracticeAlly.Live == 0 || __instance.GetComponent<PracticeAlly>() == null;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Update))]
        private static class PracticeUpdatePatch
        {
            private static bool Prefix(Player __instance)
            {
                return __instance == null || PracticeAlly.Live == 0 || __instance.GetComponent<PracticeAlly>() == null;
            }
        }

        [HarmonyPatch(typeof(Player), "FindHoverObject")]
        private static class PracticeHoverPatch
        {
            private static void Postfix(Player __instance, ref GameObject hover)
            {
                if (practice == null || practice.Bag == null || __instance == null || __instance != Player.m_localPlayer)
                {
                    return;
                }

                if (IsPracticeHover(hover))
                {
                    hover = practice.Bag.gameObject;
                }
            }
        }
    }
}
