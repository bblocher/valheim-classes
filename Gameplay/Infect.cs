using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Necromancer Infect, the level 11 poison dot on the plague button.
    /// While Infect is on a non-boss creature, that creature cannot regain health.
    /// Casting Infect again while it is still on the creature restarts its duration and adds a stack; each stack adds half as much damage as the one before.
    /// When an infected creature dies while Infect is still on it, the necromancer who applied it heals a small share of max health.
    /// The creature's owner writes the Infect end time and caster to its ZDO so the health block and the death heal also work when another client applied it.
    /// </summary>
    public static class Infect
    {
        private const string UntilKey = "vc_infect_until";
        private const string CasterKey = "vc_infect_caster";
        private const string StacksKey = "vc_infect_stacks";

        // Past this the added damage and growth are far too small to see.
        private const int MaxStacks = 20;
        private const string HealRpc = "VC_InfectHeal";

        /// <summary>
        /// Share of the caster's max health restored when an infected creature dies with Infect still active.
        /// </summary>
        public const float DeathHealShare = 0.06f;

        private static bool registered;

        /// <summary>
        /// True when this skill row is the Necromancer's Infect.
        /// </summary>
        /// <param name="skill">The skill being cast.</param>
        /// <returns>True for the necromancer plague button.</returns>
        public static bool IsInfect(SkillDef skill)
        {
            return skill != null && skill.ClassId == "necromancer" && skill.Button == "plague";
        }

        /// <summary>
        /// Registers the routed RPC that heals a remote necromancer when an infected creature dies.
        /// </summary>
        public static void Register()
        {
            if (registered || ZRoutedRpc.instance == null)
            {
                return;
            }

            ZRoutedRpc.instance.Register<float>(HealRpc, OnHeal);
            registered = true;
        }

        /// <summary>
        /// Takes ownership of the target so this client can write the Infect mark and run the dot.
        /// </summary>
        /// <param name="target">The creature being infected.</param>
        public static void Claim(Character target)
        {
            ZNetView view = GameRefs.View(target);
            if (view != null && view.IsValid() && !view.IsOwner())
            {
                view.ClaimOwnership();
            }
        }

        /// <summary>
        /// Marks the creature as infected until the dot's duration runs out.
        /// Only the creature's owner writes the mark.
        /// </summary>
        /// <param name="target">The infected creature.</param>
        /// <param name="caster">The necromancer who applied Infect.</param>
        /// <param name="seconds">How long Infect lasts.</param>
        /// <param name="stacks">Infect stacks on the creature after this cast.</param>
        public static void Mark(Character target, Player caster, float seconds, int stacks)
        {
            ZNetView view = GameRefs.View(target);
            if (view == null || !view.IsValid() || view.GetZDO() == null || !view.IsOwner() || ZNet.instance == null)
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            zdo.Set(UntilKey, (float)(ZNet.instance.GetTimeSeconds() + Mathf.Max(0.1f, seconds)));
            zdo.Set(CasterKey, caster != null ? caster.GetPlayerID() : 0L);
            zdo.Set(StacksKey, Mathf.Clamp(stacks, 1, MaxStacks));
        }

        /// <summary>
        /// Infect stacks on a creature now, read from its synced state, or 0 when Infect is not on it or has run out.
        /// </summary>
        /// <param name="target">The creature to check.</param>
        /// <returns>The stack count.</returns>
        public static int Stacks(Character target)
        {
            ZNetView view = GameRefs.View(target);
            if (view == null || !view.IsValid() || view.GetZDO() == null || ZNet.instance == null)
            {
                return 0;
            }

            float until = view.GetZDO().GetFloat(UntilKey, 0f);
            if (until <= 0f || ZNet.instance.GetTimeSeconds() >= until)
            {
                return 0;
            }

            return Mathf.Clamp(view.GetZDO().GetInt(StacksKey, 1), 1, MaxStacks);
        }

        /// <summary>
        /// The stack count one more cast would leave on a creature.
        /// </summary>
        /// <param name="target">The creature about to be infected.</param>
        /// <returns>1 on a clean creature, otherwise one more than it has, up to the cap.</returns>
        public static int NextStacks(Character target)
        {
            return Mathf.Min(MaxStacks, Stacks(target) + 1);
        }

        /// <summary>
        /// Damage multiplier for a stack count: 1, 1.5, 1.75, 1.875, and so on, always under 2.
        /// </summary>
        /// <param name="stacks">Infect stacks. Values under 1 count as 1.</param>
        /// <returns>The multiplier on one Infect's damage.</returns>
        public static float Multiplier(int stacks)
        {
            return 2f - Mathf.Pow(0.5f, Mathf.Max(1, stacks) - 1);
        }

        /// <summary>
        /// Removes the Infect mark when Infect ends or another dot replaces it.
        /// Only the creature's owner clears the mark.
        /// </summary>
        /// <param name="target">The creature whose Infect ended.</param>
        public static void Clear(Character target)
        {
            ZNetView view = GameRefs.View(target);
            if (view == null || !view.IsValid() || view.GetZDO() == null || !view.IsOwner())
            {
                return;
            }

            view.GetZDO().Set(UntilKey, 0f);
            view.GetZDO().Set(CasterKey, 0L);
            view.GetZDO().Set(StacksKey, 0);
        }

        /// <summary>
        /// True while Infect is active on this creature, from the local status row or from the ZDO mark.
        /// </summary>
        /// <param name="target">The creature to check.</param>
        /// <returns>True when Infect is still on the creature.</returns>
        public static bool IsActive(Character target)
        {
            if (target == null)
            {
                return false;
            }

            ClassStatus dot = Statuses.Find(target, "vc_dot");
            if (dot != null && dot.Infected)
            {
                return true;
            }

            ZNetView view = GameRefs.View(target);
            if (view == null || !view.IsValid() || view.GetZDO() == null || ZNet.instance == null)
            {
                return false;
            }

            float until = view.GetZDO().GetFloat(UntilKey, 0f);
            return until > 0f && ZNet.instance.GetTimeSeconds() < until;
        }

        /// <summary>
        /// True when Infect should stop this creature from regaining health.
        /// Bosses and players keep their regeneration.
        /// </summary>
        /// <param name="target">The creature about to be healed.</param>
        /// <returns>True when the heal should be skipped.</returns>
        public static bool BlocksHeal(Character target)
        {
            if (target == null || target.IsPlayer() || target.IsBoss())
            {
                return false;
            }

            return IsActive(target);
        }

        /// <summary>
        /// Heals the necromancer who applied Infect when the infected creature dies with Infect still active.
        /// Runs on the creature's owner, which is where OnDeath applies the death.
        /// </summary>
        /// <param name="dead">The creature that died.</param>
        public static void OnDeath(Character dead)
        {
            if (dead == null || dead.IsPlayer())
            {
                return;
            }

            ZNetView view = GameRefs.View(dead);
            if (view != null && view.IsValid() && !view.IsOwner())
            {
                return;
            }

            if (!IsActive(dead))
            {
                return;
            }

            long casterId = 0L;
            ClassStatus dot = Statuses.Find(dead, "vc_dot");
            if (dot != null && dot.Infected)
            {
                casterId = dot.CasterId;
            }

            if (casterId == 0L && view != null && view.IsValid() && view.GetZDO() != null)
            {
                casterId = view.GetZDO().GetLong(CasterKey, 0L);
            }

            Player caster = FindPlayer(casterId);
            if (caster != null)
            {
                HealCaster(caster);
                return;
            }

            if (casterId == 0L || ZRoutedRpc.instance == null || view == null || view.GetZDO() == null)
            {
                return;
            }

            Register();
            ZRoutedRpc.instance.InvokeRoutedRPC(view.GetZDO().GetOwner(), HealRpc, 0f);
            foreach (Player player in Player.GetAllPlayers())
            {
                if (player == null || player.GetPlayerID() != casterId)
                {
                    continue;
                }

                ZNetView playerView = GameRefs.View(player);
                if (playerView != null && playerView.IsValid() && playerView.GetZDO() != null)
                {
                    ZRoutedRpc.instance.InvokeRoutedRPC(playerView.GetZDO().GetOwner(), HealRpc, DeathHealShare);
                }

                return;
            }

            // The caster is not loaded here. Ask every peer; only the matching local player heals.
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, HealRpc, (float)casterId);
        }

        private static void OnHeal(long sender, float payload)
        {
            Player local = Player.m_localPlayer;
            if (local == null || local.IsDead())
            {
                return;
            }

            if (Mathf.Approximately(payload, DeathHealShare))
            {
                HealCaster(local);
                return;
            }

            if (payload > 1f && Mathf.Approximately((float)local.GetPlayerID(), payload))
            {
                HealCaster(local);
            }
        }

        private static void HealCaster(Player caster)
        {
            if (caster == null || caster.IsDead())
            {
                return;
            }

            float amount = caster.GetMaxHealth() * DeathHealShare;
            if (amount <= 0f)
            {
                return;
            }

            DarkArts.BeginOwn();
            try
            {
                caster.Heal(amount, true);
            }
            finally
            {
                DarkArts.EndOwn();
            }
            Debug.Log("VC Infect death heal " + caster.GetPlayerName() + " " + amount.ToString("0.#"));
        }

        private static Player FindPlayer(long id)
        {
            if (id == 0L)
            {
                return null;
            }

            foreach (Player player in Player.GetAllPlayers())
            {
                if (player != null && player.GetPlayerID() == id)
                {
                    return player;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Skips health gains on a non-boss creature while Necromancer Infect is active on it.
    /// Every creature health gain in the game, including BaseAI regeneration and status-effect heals, goes through Character.Heal.
    /// </summary>
    [HarmonyPatch(typeof(Character), nameof(Character.Heal))]
    public static class InfectHealPatch
    {
        /// <summary>
        /// Blocks the heal while Infect is active on a non-boss, non-player creature.
        /// </summary>
        /// <param name="__instance">The creature being healed.</param>
        /// <returns>False to skip the heal, true to let it happen.</returns>
        public static bool Prefix(Character __instance)
        {
            return !Infect.BlocksHeal(__instance);
        }
    }
}
