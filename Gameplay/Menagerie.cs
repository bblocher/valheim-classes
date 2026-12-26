using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Beastlord Primal Menagerie. The first cast calls a wolf, bear, snow leopard, lox, and Asksvin. A second cast while
    /// all five live fuses them into one giant beast that keeps their combined health and damage.
    /// The server owns the animals and the windup.
    /// </summary>
    public static class Menagerie
    {
        internal const int LeopardSlot = 11;
        internal const int WolfSlot = 12;
        internal const int BearSlot = 13;
        internal const int SpottedSlot = 14;
        internal const int LoxSlot = 15;
        internal const int AsksvinSlot = 16;
        internal const int FusedSlot = 17;

        /// <summary>The five animals of the first cast.</summary>
        internal static readonly int[] MemberSlots = { WolfSlot, BearSlot, SpottedSlot, LoxSlot, AsksvinSlot };

        /// <summary>The five animals and the giant they become.</summary>
        internal static readonly int[] AllSlots = { WolfSlot, BearSlot, SpottedSlot, LoxSlot, AsksvinSlot, FusedSlot };

        private const string CastRpc = "VC_Menagerie";
        private const string StateRpc = "VC_MenagerieState";
        private const float Windup = 1.5f;
        private const int Fused = 1;
        private const int Gathering = 2;

        private static readonly Dictionary<long, float> gathering = new Dictionary<long, float>();
        private static bool registered;

        /// <summary>
        /// Registers the fusion request and the aura message.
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
        /// True while all five animals of this Beastlord are alive.
        /// </summary>
        /// <param name="player">The Beastlord.</param>
        /// <returns>True when the next cast fuses them.</returns>
        public static bool AllAlive(Player player)
        {
            return PetService.LivingIn(player, MemberSlots) >= MemberSlots.Length;
        }

        /// <summary>
        /// Asks the server to fuse the five animals.
        /// </summary>
        /// <param name="player">The Beastlord using the skill.</param>
        /// <returns>True when the request was made, so the cost and cooldown apply.</returns>
        public static bool Request(Player player)
        {
            if (player == null)
            {
                return false;
            }

            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                Gather(player.GetPlayerID());
                return true;
            }

            if (ZRoutedRpc.instance == null)
            {
                return false;
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(CastRpc, player.GetPlayerID());
            return true;
        }

        /// <summary>
        /// Fuses the animals whose aura has finished. Runs every frame on the server.
        /// </summary>
        public static void Frame()
        {
            if (gathering.Count == 0)
            {
                return;
            }

            List<long> ready = new List<long>();
            foreach (KeyValuePair<long, float> pair in gathering)
            {
                if (Time.time >= pair.Value)
                {
                    ready.Add(pair.Key);
                }
            }

            for (int i = 0; i < ready.Count; i++)
            {
                gathering.Remove(ready[i]);
                if (PetService.FuseMenagerie(ready[i]))
                {
                    Send(ready[i], Fused);
                }
            }
        }

        private static void OnCast(long sender, long ownerId)
        {
            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                Gather(ownerId);
            }
        }

        private static void Gather(long ownerId)
        {
            if (gathering.ContainsKey(ownerId))
            {
                return;
            }

            gathering[ownerId] = Time.time + Windup;
            Send(ownerId, Gathering);
        }

        private static void Send(long ownerId, int phase)
        {
            if (ZRoutedRpc.instance != null)
            {
                Register();
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, StateRpc, ownerId, phase);
            }
        }

        // Everyone nearby sees the same aura Pack Fusion uses.
        private static void OnState(long sender, long ownerId, int phase)
        {
            if (phase == Gathering)
            {
                List<Character> members = PetService.Stamped(ownerId, MemberSlots);
                for (int i = 0; i < members.Count; i++)
                {
                    Character member = members[i];
                    FusionAura.Around(() => member, Windup + 0.2f);
                }

                return;
            }

            FusionAura.Around(delegate
            {
                List<Character> giant = PetService.Stamped(ownerId, new int[] { FusedSlot });
                return giant.Count > 0 ? giant[0] : null;
            }, 2.5f);
        }
    }
}
