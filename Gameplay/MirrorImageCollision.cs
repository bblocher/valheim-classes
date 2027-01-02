using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>Lets every player walk through Mirror Image copies while keeping the copies solid to terrain and enemies.</summary>
    internal sealed class MirrorImageCollision : MonoBehaviour
    {
        private Collider[] own = new Collider[0];
        private readonly Dictionary<Player, Collider[]> players = new Dictionary<Player, Collider[]>();
        private float refresh;
        private int playerCount;

        internal static void Attach(GameObject body)
        {
            if (body == null)
            {
                return;
            }

            MirrorImageCollision collision = body.GetComponent<MirrorImageCollision>();
            if (collision == null)
            {
                collision = body.AddComponent<MirrorImageCollision>();
            }
            collision.Refresh();
            collision.Apply();
        }

        private void Refresh()
        {
            refresh = 0.2f;
            playerCount = Player.GetAllPlayers().Count;
            own = GetComponentsInChildren<Collider>(true);
            players.Clear();
            List<Player> all = Player.GetAllPlayers();
            for (int i = 0; i < all.Count; i++)
            {
                Add(all[i]);
            }
            Add(Player.m_localPlayer);
        }

        private void Add(Player player)
        {
            if (player != null && !players.ContainsKey(player))
            {
                players.Add(player, player.GetComponentsInChildren<Collider>(true));
            }
        }

        private void FixedUpdate()
        {
            refresh -= Time.fixedDeltaTime;
            if (refresh <= 0f || playerCount != Player.GetAllPlayers().Count)
            {
                Refresh();
            }
            Apply();
        }

        private void Apply()
        {
            foreach (KeyValuePair<Player, Collider[]> pair in players)
            {
                if (pair.Key == null)
                {
                    continue;
                }

                Collider[] theirs = pair.Value;
                for (int i = 0; i < own.Length; i++)
                {
                    Collider a = own[i];
                    if (a == null || !a.enabled || !a.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    for (int j = 0; j < theirs.Length; j++)
                    {
                        Collider b = theirs[j];
                        if (b == null || b == a || !b.enabled || !b.gameObject.activeInHierarchy)
                        {
                            continue;
                        }

                        if (!Physics.GetIgnoreCollision(a, b))
                        {
                            Physics.IgnoreCollision(a, b, true);
                        }
                    }
                }
            }
        }
    }

    [HarmonyPatch(typeof(ZNetScene), "CreateObject")]
    internal static class MirrorImageCollisionCreatePatch
    {
        private static void Postfix(ZDO __0, GameObject __result)
        {
            if (__0 != null && __result != null && __0.GetBool("vc_mirror_image", false))
            {
                MirrorImageCollision.Attach(__result);
            }
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.ApplyPushback), typeof(HitData))]
    internal static class MirrorImagePushbackPatch
    {
        private static bool Prefix(Character __instance, HitData __0)
        {
            if (!(__instance is Player) || __0 == null)
            {
                return true;
            }

            Character attacker = __0.GetAttacker();
            return attacker == null || !MirrorImageVanish.IsMirror(attacker);
        }
    }
}
