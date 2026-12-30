using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Syncs Cleric Holy Barrier's orbiting white-gold shields to all clients via RPC
    /// so allies and enemies see the barrier while active and see it vanish when broken or expired.
    /// </summary>
    internal static class HolyBarrierVisual
    {
        private const string Rpc = "VC_HolyBarrierVisual";
        private static ZRoutedRpc listening;
        private static readonly Dictionary<ZDOID, GameObject> active = new Dictionary<ZDOID, GameObject>();

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, bool>(Rpc, OnRpc);
        }

        internal static void Broadcast(Character target, bool on)
        {
            if (target == null)
            {
                return;
            }

            Register();
            ZDOID id = target.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, on);
                return;
            }

            ApplyLocal(target, id, on);
        }

        private static void OnRpc(long sender, ZDOID id, bool on)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Character target = go != null ? go.GetComponent<Character>() : null;
            if (!on)
            {
                Remove(id);
                return;
            }

            if (target != null)
            {
                ApplyLocal(target, id, true);
            }
        }

        private static void ApplyLocal(Character target, ZDOID id, bool on)
        {
            if (!on)
            {
                Remove(id);
                return;
            }

            GameObject existing;
            if (active.TryGetValue(id, out existing) && existing != null)
            {
                return;
            }

            GameObject vfx = EffectVisuals.AttachBarrierGlow(target);
            if (vfx != null)
            {
                active[id] = vfx;
            }
        }

        private static void Remove(ZDOID id)
        {
            GameObject existing;
            if (active.TryGetValue(id, out existing))
            {
                active.Remove(id);
                if (existing != null)
                {
                    SoftGlow soft = existing.GetComponent<SoftGlow>();
                    if (soft != null)
                    {
                        soft.Release();
                    }
                    else
                    {
                        Object.Destroy(existing);
                    }
                }
            }
        }
    }
}
