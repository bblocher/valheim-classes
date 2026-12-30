using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Plays the weapon's vanilla hit effects at each enemy Paladin Cleave strikes, for every nearby player.
    /// </summary>
    internal static class CleaveHitEffect
    {
        private const string Rpc = "VC_CleaveHitEffect";
        private static ZRoutedRpc listening;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(Rpc, OnRemote);
        }

        /// <summary>Plays the item's and its primary attack's hit effects at one target, as a normal weapon hit does.</summary>
        /// <param name="player">The paladin using Cleave.</param>
        /// <param name="weapon">The weapon that started the Cleave.</param>
        /// <param name="point">World position of the hit.</param>
        internal static void Play(Player player, ItemDrop.ItemData weapon, Vector3 point)
        {
            if (player == null || weapon == null || weapon.m_shared == null)
            {
                return;
            }

            try
            {
                EffectList item = weapon.m_shared.m_hitEffect;
                EffectList attack = weapon.m_shared.m_attack != null ? weapon.m_shared.m_attack.m_hitEffect : null;
                bool local = HasLocal(item) || HasLocal(attack);
                if (!local)
                {
                    // Vanilla weapon hit effects carry a ZNetView, which replicates them to every nearby client.
                    ZDOID owner = player.GetZDOID();
                    CreateAll(item, point, owner);
                    CreateAll(attack, point, owner);
                    return;
                }

                CreatePart(item, point, player.GetZDOID(), true);
                CreatePart(attack, point, player.GetZDOID(), true);
                CreatePart(item, point, player.GetZDOID(), false);
                CreatePart(attack, point, player.GetZDOID(), false);

                Register();
                if (ZRoutedRpc.instance != null)
                {
                    ZPackage package = new ZPackage();
                    package.Write(weapon.m_dropPrefab != null ? weapon.m_dropPrefab.name.Replace("(Clone)", string.Empty) : string.Empty);
                    package.Write(player.GetZDOID());
                    package.Write(point);
                    ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, package);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not play the Cleave hit effect: " + ex.Message);
            }
        }

        private static void CreateAll(EffectList effects, Vector3 point, ZDOID owner)
        {
            if (effects != null && effects.m_effectPrefabs != null && effects.m_effectPrefabs.Length > 0)
            {
                effects.Create(point, Quaternion.identity, null, 1f, -1, owner);
            }
        }

        private static bool HasLocal(EffectList effects)
        {
            if (effects == null || effects.m_effectPrefabs == null)
            {
                return false;
            }

            foreach (EffectList.EffectData data in effects.m_effectPrefabs)
            {
                if (data != null && data.m_enabled && data.m_prefab != null && data.m_prefab.GetComponent<ZNetView>() == null)
                {
                    return true;
                }
            }

            return false;
        }

        private static void CreatePart(EffectList effects, Vector3 point, ZDOID owner, bool networked)
        {
            if (effects == null || effects.m_effectPrefabs == null)
            {
                return;
            }

            List<EffectList.EffectData> selected = new List<EffectList.EffectData>();
            foreach (EffectList.EffectData data in effects.m_effectPrefabs)
            {
                if (data != null && data.m_enabled && data.m_prefab != null
                    && (data.m_prefab.GetComponent<ZNetView>() != null) == networked)
                {
                    selected.Add(data);
                }
            }

            if (selected.Count > 0)
            {
                EffectList copy = new EffectList();
                copy.m_effectPrefabs = selected.ToArray();
                CreateAll(copy, point, owner);
            }
        }

        private static void OnRemote(long sender, ZPackage package)
        {
            if (ZNet.instance == null || sender == ZNet.GetUID() || ZNet.instance.IsDedicated())
            {
                return;
            }

            string name = package.ReadString();
            ZDOID id = package.ReadZDOID();
            Vector3 point = package.ReadVector3();
            ItemDrop.ItemData weapon = null;
            if (!string.IsNullOrEmpty(name) && ObjectDB.instance != null)
            {
                GameObject prefab = ObjectDB.instance.GetItemPrefab(name);
                ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                if (drop != null)
                {
                    weapon = drop.m_itemData;
                }
            }

            if (weapon == null && ZNetScene.instance != null)
            {
                GameObject go = ZNetScene.instance.FindInstance(id);
                Player player = go != null ? go.GetComponent<Player>() : null;
                if (player != null)
                {
                    weapon = PaladinCleave.RequiredWeapon(player);
                }
            }

            if (weapon != null && weapon.m_shared != null)
            {
                CreatePart(weapon.m_shared.m_hitEffect, point, id, false);
                if (weapon.m_shared.m_attack != null)
                {
                    CreatePart(weapon.m_shared.m_attack.m_hitEffect, point, id, false);
                }
            }
        }
    }
}
