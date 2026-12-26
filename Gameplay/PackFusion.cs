using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Beastlord Pack Fusion, the skill that replaced Savage Lord on the lord button. The living pack becomes one
    /// alpha wolf until it dies or its time runs out. Wolves summoned in the two minutes after are weaker.
    /// The server owns the wolves and both timers.
    /// </summary>
    public static class PackFusion
    {
        /// <summary>Seconds the alpha wolf lasts.</summary>
        public const float Duration = 45f;

        /// <summary>Seconds after the alpha wolf ends during which summoned pack wolves are weakened.</summary>
        public const float WeakSeconds = 120f;

        /// <summary>Damage kept by a weakened pack wolf.</summary>
        public const float WeakDamage = 0.65f;

        /// <summary>Max health kept by a weakened pack wolf.</summary>
        public const float WeakHealth = 0.70f;

        private const string CastRpc = "VC_Fusion";
        private const string StateRpc = "VC_FusionState";
        private const string FusedStatus = "vc_fusion";
        private const string WeakStatus = "vc_fusion_weak";

        private sealed class Alpha
        {
            public PetMark Mark;
            public float Ends;
        }

        private static readonly Dictionary<long, Alpha> alphas = new Dictionary<long, Alpha>();
        private static readonly Dictionary<long, float> weakUntil = new Dictionary<long, float>();
        private static bool registered;

        /// <summary>
        /// Health and damage of the alpha wolf, as a multiple of one pack wolf.
        /// </summary>
        /// <param name="wolves">How many wolves were combined, 2 to 5.</param>
        /// <returns>1.25 for two wolves, rising by 0.25 per wolf to 2 for five.</returns>
        public static float Strength(int wolves)
        {
            return 1f + ((Mathf.Clamp(wolves, 2, 5) - 1) * 0.25f);
        }

        /// <summary>
        /// Body size of the alpha wolf, as a multiple of a normal wolf.
        /// </summary>
        /// <param name="wolves">How many wolves were combined, 2 to 5.</param>
        /// <returns>1.5 for two wolves, rising evenly to 2 for five.</returns>
        public static float Size(int wolves)
        {
            return 1.5f + ((Mathf.Clamp(wolves, 2, 5) - 2) / 6f);
        }

        /// <summary>
        /// Registers the cast request and the message that shows the timers on the caster.
        /// </summary>
        public static void Register()
        {
            if (registered || ZRoutedRpc.instance == null)
            {
                return;
            }

            ZRoutedRpc.instance.Register<long>(CastRpc, OnCast);
            ZRoutedRpc.instance.Register<long, int>(StateRpc, OnState);
            registered = true;
        }

        /// <summary>
        /// Combines the caster's pack. Needs at least two living pack wolves.
        /// </summary>
        /// <param name="player">The Beastlord using the skill.</param>
        /// <returns>True when the request was made, so the cost and cooldown apply.</returns>
        public static bool Request(Player player)
        {
            if (player == null)
            {
                return false;
            }

            if (PetService.CountPack(player.GetPlayerID()) < 2)
            {
                EffectVisuals.Say(player, "You need at least two pack wolves.");
                return false;
            }

            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                Combine(player.GetPlayerID());
                return true;
            }

            if (ZRoutedRpc.instance == null)
            {
                return false;
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(CastRpc, player.GetPlayerID());
            return true;
        }

        private static void OnCast(long sender, long ownerId)
        {
            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                Combine(ownerId);
            }
        }

        private static void Combine(long ownerId)
        {
            PetMark mark = PetService.FusePack(ownerId);
            if (mark == null)
            {
                return;
            }

            alphas[ownerId] = new Alpha { Mark = mark, Ends = Time.time + Duration };
            Send(ownerId, 1);
        }

        /// <summary>
        /// Ends this Beastlord's alpha wolf, if one is up, and starts the weakened window. The pack does not return.
        /// </summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        public static void End(long ownerId)
        {
            Alpha alpha;
            if (!alphas.TryGetValue(ownerId, out alpha))
            {
                return;
            }

            alphas.Remove(ownerId);
            weakUntil[ownerId] = Time.time + WeakSeconds;
            if (alpha.Mark != null)
            {
                PetService.RemoveFused(alpha.Mark);
            }

            Send(ownerId, 0);
        }

        /// <summary>
        /// Ends alpha wolves that died, vanished, or ran out of time. Runs on the server.
        /// </summary>
        public static void Tick()
        {
            if (alphas.Count == 0)
            {
                return;
            }

            List<long> over = new List<long>();
            foreach (KeyValuePair<long, Alpha> pair in alphas)
            {
                Character wolf = pair.Value.Mark != null ? pair.Value.Mark.GetComponent<Character>() : null;
                if (wolf == null || wolf.IsDead() || Time.time >= pair.Value.Ends)
                {
                    over.Add(pair.Key);
                }
            }

            for (int i = 0; i < over.Count; i++)
            {
                End(over[i]);
            }
        }

        /// <summary>
        /// True while wolves summoned by this Beastlord are weakened.
        /// </summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        /// <returns>True inside the two minutes after an alpha wolf ended.</returns>
        public static bool Weakened(long ownerId)
        {
            float until;
            return weakUntil.TryGetValue(ownerId, out until) && Time.time < until;
        }

        /// <summary>
        /// The multiplier this skill puts on a pack wolf's hits.
        /// </summary>
        /// <param name="mark">The attacking pack wolf.</param>
        /// <returns>The alpha wolf's strength, the weakened share, or 1.</returns>
        public static float DamageFactor(PetMark mark)
        {
            if (mark == null)
            {
                return 1f;
            }

            if (mark.Fused > 0f)
            {
                return mark.Fused;
            }

            return Weakened(mark.OwnerId) ? WeakDamage : 1f;
        }

        private static void Send(long ownerId, int fused)
        {
            if (ZRoutedRpc.instance != null)
            {
                Register();
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, StateRpc, ownerId, fused);
            }
        }

        private static void OnState(long sender, long ownerId, int fused)
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.GetPlayerID() != ownerId)
            {
                return;
            }

            SkillDef skill = SkillMath.Best(player, "lord");
            if (fused == 1)
            {
                Statuses.Clear(player, WeakStatus);
                Show(player, FusedStatus, "pet", Duration, skill);
                return;
            }

            Statuses.Clear(player, FusedStatus);
            Show(player, WeakStatus, "slow", WeakSeconds, null);
        }

        private static void Show(Player player, string name, string token, float seconds, SkillDef skill)
        {
            Statuses.FromSkill(player, name, token, seconds, 1f, skill, true, delegate (ClassStatus status)
            {
                status.m_ttl = seconds;
            });
        }
    }
}
