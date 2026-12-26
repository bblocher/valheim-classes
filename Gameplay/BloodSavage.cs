using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Beastlord Blood Savage, the passive that replaced Winter Bond on the winter button.
    /// Kills by the Beastlord or the wolf pack add stacks. Each stack adds 1% * level/80 attack damage and attack speed,
    /// up to 10 stacks, and the stacks fade 20 seconds after the last kill.
    /// The stacks live on the Beastlord's network record so the wolves' machines can read them.
    /// </summary>
    public static class BloodSavage
    {
        /// <summary>Status id of the Blood Savage row.</summary>
        public const string Status = "vc_blood_savage";

        private const string StacksKey = "vc_blood_savage";
        private const string TimeKey = "vc_blood_savage_time";
        private const string KillRpc = "VC_BloodSavageKill";
        private const int MaxStacks = 10;
        private const double LastSeconds = 20.0;
        private static bool registered;

        /// <summary>
        /// True when this Beastlord has learned Blood Savage.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True when Blood Savage is learned.</returns>
        public static bool Learned(Player player)
        {
            if (player == null || ClassSave.GetClassId(player) != "beastlord")
            {
                return false;
            }

            SkillDef skill = SkillMath.Best(player, "winter");
            return skill != null && skill.Name == "Blood Savage";
        }

        /// <summary>
        /// Current Blood Savage bonus as a fraction, for both attack damage and attack speed.
        /// </summary>
        /// <param name="player">The Beastlord.</param>
        /// <returns>The bonus, 0 when there are no stacks.</returns>
        public static float Bonus(Player player)
        {
            if (player == null)
            {
                return 0f;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo == null)
            {
                return 0f;
            }

            int stacks = zdo.GetInt(StacksKey, 0);
            if (stacks <= 0 || ZNet.instance == null)
            {
                return 0f;
            }

            double at = zdo.GetFloat(TimeKey, 0f);
            double now = ZNet.instance.GetTimeSeconds();
            if (now - at > LastSeconds || at - now > 5.0)
            {
                return 0f;
            }

            int level = Mathf.Clamp(Progress.GetLevel(player), 0, 80);
            return Mathf.Min(stacks, MaxStacks) * 0.01f * (level / 80f);
        }

        /// <summary>
        /// Current stack count, for the status text.
        /// </summary>
        /// <param name="player">The Beastlord.</param>
        /// <returns>The stacks still active.</returns>
        public static int Stacks(Player player)
        {
            if (player == null)
            {
                return 0;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo == null || Bonus(player) <= 0f)
            {
                return 0;
            }

            return Mathf.Min(zdo.GetInt(StacksKey, 0), MaxStacks);
        }

        /// <summary>
        /// Registers the message that carries a kill to the Beastlord's own machine.
        /// </summary>
        public static void Register()
        {
            if (registered || ZRoutedRpc.instance == null)
            {
                return;
            }

            ZRoutedRpc.instance.Register<long>(KillRpc, OnKillRpc);
            registered = true;
        }

        /// <summary>
        /// Credits a kill to the Beastlord who made it, or who owns the pack wolf that made it.
        /// </summary>
        /// <param name="dead">The creature that died.</param>
        public static void OnDeath(Character dead)
        {
            if (dead == null || dead is Player)
            {
                return;
            }

            ZNetView deadView = dead.GetComponent<ZNetView>();
            if (deadView == null || !deadView.IsValid() || !deadView.IsOwner())
            {
                return;
            }

            HitData last = GameRefs.LastHit(dead);
            Character attacker = last != null ? last.GetAttacker() : null;
            if (attacker == null)
            {
                return;
            }

            Player player = attacker as Player;
            if (player == null)
            {
                PetMark mark = attacker.GetComponent<PetMark>();
                if (!PetService.IsPackWolf(mark))
                {
                    return;
                }

                player = PetService.Owner(attacker);
            }

            if (player == null || ClassSave.GetClassId(player) != "beastlord")
            {
                return;
            }

            if (player == Player.m_localPlayer)
            {
                AddStack(player);
                return;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && ZRoutedRpc.instance != null)
            {
                Register();
                ZRoutedRpc.instance.InvokeRoutedRPC(view.GetZDO().GetOwner(), KillRpc, player.GetPlayerID());
            }
        }

        private static void OnKillRpc(long sender, long playerId)
        {
            Player local = Player.m_localPlayer;
            if (local != null && local.GetPlayerID() == playerId)
            {
                AddStack(local);
            }
        }

        private static void AddStack(Player player)
        {
            if (!Learned(player) || ZNet.instance == null)
            {
                return;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo == null)
            {
                return;
            }

            int stacks = Bonus(player) > 0f ? zdo.GetInt(StacksKey, 0) : 0;
            stacks = Mathf.Min(MaxStacks, stacks + 1);
            zdo.Set(StacksKey, stacks);
            zdo.Set(TimeKey, (float)ZNet.instance.GetTimeSeconds());
            Show(player);
        }

        /// <summary>
        /// Keeps the Blood Savage status icon in step with the stacks.
        /// </summary>
        /// <param name="player">The local Beastlord.</param>
        public static void Tick(Player player)
        {
            if (player == null)
            {
                return;
            }

            Show(player);
        }

        private static void Show(Player player)
        {
            int stacks = Stacks(player);
            ClassStatus current = Statuses.Find(player, Status);
            if (stacks <= 0)
            {
                if (current != null)
                {
                    Statuses.Clear(player, Status);
                }

                return;
            }

            float bonus = Bonus(player);
            SkillDef skill = SkillMath.Best(player, "winter");
            Statuses.FromSkill(player, Status, "damage", 1.5f, bonus, skill, false, delegate (ClassStatus status)
            {
                status.AttackSpeedAdd = bonus;
                status.Power = bonus;
            });
        }

        private const string HasteKey = "vc_feral_haste";

        /// <summary>
        /// Writes the Beastlord's Feral Haste attack speed to their network record, so their wolves can attack faster too.
        /// </summary>
        /// <param name="player">The local player.</param>
        public static void PublishHaste(Player player)
        {
            if (player == null)
            {
                return;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() && view.IsOwner() ? view.GetZDO() : null;
            if (zdo == null)
            {
                return;
            }

            float haste = 0f;
            if (ClassSave.GetClassId(player) == "beastlord")
            {
                ClassStatus buff = Statuses.Find(player, "vc_buff");
                if (buff != null && buff.Token == "haste")
                {
                    haste = buff.Power;
                }
            }

            if (Mathf.Abs(zdo.GetFloat(HasteKey, 0f) - haste) > 0.0001f)
            {
                zdo.Set(HasteKey, haste);
            }
        }

        /// <summary>
        /// Feral Haste attack speed published by this wolf's Beastlord.
        /// </summary>
        /// <param name="owner">The wolf's owner.</param>
        /// <returns>The attack speed bonus, or 0.</returns>
        public static float OwnerHaste(Player owner)
        {
            if (owner == null)
            {
                return 0f;
            }

            ZNetView view = owner.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo != null ? Mathf.Max(0f, zdo.GetFloat(HasteKey, 0f)) : 0f;
        }
    }

    /// <summary>
    /// Counts kills for Blood Savage.
    /// </summary>
    [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
    public static class BloodSavageDeathPatch
    {
        /// <summary>
        /// Credits the kill to a Beastlord or their pack.
        /// </summary>
        /// <param name="__instance">The creature that died.</param>
        public static void Postfix(Character __instance)
        {
            BloodSavage.OnDeath(__instance);
        }
    }

    /// <summary>
    /// Speeds up a pack wolf's attacks while its Beastlord's Feral Haste or Blood Savage is up.
    /// </summary>
    [HarmonyPatch(typeof(Character), "CustomFixedUpdate")]
    public static class PackWolfSpeedPatch
    {
        private static readonly Dictionary<int, float> written = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> clip = new Dictionary<int, float>();

        /// <summary>
        /// Scales the wolf's animator while it attacks.
        /// </summary>
        /// <param name="__instance">The creature that just updated.</param>
        public static void Postfix(Character __instance)
        {
            if (__instance == null || __instance is Player)
            {
                return;
            }

            PetMark mark = __instance.GetComponent<PetMark>();
            if (!PetService.IsPackWolf(mark))
            {
                return;
            }

            Animator animator = __instance.GetComponentInChildren<Animator>();
            if (animator == null)
            {
                return;
            }

            int id = __instance.GetInstanceID();
            Player owner = PetService.Owner(__instance);
            float bonus = owner != null ? BloodSavage.OwnerHaste(owner) + BloodSavage.Bonus(owner) : 0f;
            float previous;
            if (!__instance.InAttack() || bonus <= 0.001f)
            {
                if (written.TryGetValue(id, out previous))
                {
                    animator.speed = 1f;
                    written.Remove(id);
                    clip.Remove(id);
                }

                return;
            }

            float current = animator.speed;
            if (current < 0.05f)
            {
                return;
            }

            float baseSpeed;
            if (!written.TryGetValue(id, out previous) || Mathf.Abs(current - previous) > 0.02f)
            {
                baseSpeed = current;
                clip[id] = baseSpeed;
            }
            else
            {
                baseSpeed = clip[id];
            }

            float next = baseSpeed * (1f + bonus);
            animator.speed = next;
            written[id] = next;
        }
    }
}
