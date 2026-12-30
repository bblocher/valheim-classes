using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Sentinel Intercept (level 21): a fast visible dash, with no teleport and no black screen.
    /// The Sentinel dashes over 0.4 s to the nearest ally within 18 m and stops 1.3 m beside them,
    /// or dashes 6 m forward when no ally is in reach. From the start of the dash until 4 s after
    /// arriving, while the Sentinel is within 3 m of that ally (any distance while still dashing),
    /// 100% of the damage the ally would take is moved onto the Sentinel, who takes it through
    /// their own block, armor, and resistances. Both players see an Intercept status.
    /// The link is broadcast to every client, and the redirected hit is sent to the Sentinel's owner.
    /// </summary>
    public class InterceptDash : MonoBehaviour
    {
        private const string StartRpc = "VC_InterceptStart";
        private const string HitRpc = "VC_InterceptHit";
        internal const float DashTime = 0.4f;
        internal const float GuardTime = 4f;
        internal const float GuardReach = 3f;
        private const float Beside = 1.3f;
        private const float ForwardDash = 6f;

        private sealed class Link
        {
            public ZDOID Sentinel;
            public ZDOID Ally;
            public float Start;
            public float Arrive;
            public float End;
        }

        private static ZRoutedRpc listening;
        private static readonly List<Link> links = new List<Link>();
        private static bool redirecting;

        private Player player;
        private ZDOID allyId = ZDOID.None;
        private Vector3 from;
        private Vector3 forwardDest;
        private Vector3 lastDest;
        private float elapsed;
        private bool dashing;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, ZDOID, float>(StartRpc, OnStart);
            listening.Register<ZDOID, ZPackage>(HitRpc, OnHit);
        }

        /// <summary>Starts the dash on the Sentinel and tells every client about the ally link.</summary>
        internal static void Begin(Player sentinel, Player ally, float reach, SkillDef skill)
        {
            if (sentinel == null)
            {
                return;
            }

            Register();
            ZDOID sid = sentinel.GetZDOID();
            ZDOID aid = ally != null ? ally.GetZDOID() : ZDOID.None;
            if (ZRoutedRpc.instance != null && !sid.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, StartRpc, sid, aid, DashTime);
            }
            else
            {
                AddLink(sid, aid, DashTime);
            }

            InterceptDash dash = sentinel.GetComponent<InterceptDash>();
            if (dash == null)
            {
                dash = sentinel.gameObject.AddComponent<InterceptDash>();
            }

            dash.StartDash(sentinel, aid, skill);
        }

        private static void OnStart(long sender, ZDOID sentinel, ZDOID ally, float dashTime)
        {
            AddLink(sentinel, ally, dashTime);
            Player s = Find(sentinel);
            Player a = Find(ally);
            float seconds = dashTime + GuardTime;
            if (s != null)
            {
                SkillDef row = SkillMath.Best(s, "intercept");
                Statuses.Apply(s, "vc_intercept", "gold", seconds, 1f, row != null ? SkillIcons.StatusSprite(row) : null, "Intercept", true, null);
            }

            if (a != null)
            {
                SkillDef row = s != null ? SkillMath.Best(s, "intercept") : null;
                Statuses.Apply(a, "vc_intercepted", "gold", seconds, 1f, row != null ? SkillIcons.StatusSprite(row) : null, "Intercepted", true, null);
            }
        }

        private static void AddLink(ZDOID sentinel, ZDOID ally, float dashTime)
        {
            if (ally.IsNone())
            {
                return;
            }

            links.RemoveAll(l => l.Sentinel == sentinel || l.Ally == ally);
            float now = Time.time;
            links.Add(new Link
            {
                Sentinel = sentinel,
                Ally = ally,
                Start = now,
                Arrive = now + dashTime,
                End = now + dashTime + GuardTime
            });
        }

        private static Player Find(ZDOID id)
        {
            if (id.IsNone() || ZNetScene.instance == null)
            {
                return null;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            return go != null ? go.GetComponent<Player>() : null;
        }

        private void StartDash(Player sentinel, ZDOID ally, SkillDef row)
        {
            player = sentinel;
            allyId = ally;
            from = sentinel.transform.position;
            Vector3 look = sentinel.GetLookDir();
            look.y = 0f;
            if (look.sqrMagnitude < 0.01f)
            {
                look = sentinel.transform.forward;
            }

            forwardDest = from + (look.normalized * ForwardDash);
            lastDest = from;
            elapsed = 0f;
            dashing = true;
        }

        private Vector3 Destination()
        {
            Player ally = Find(allyId);
            if (ally == null)
            {
                return allyId.IsNone() ? forwardDest : lastDest;
            }

            Vector3 away = from - ally.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.04f)
            {
                away = -ally.transform.forward;
            }

            Vector3 dest = ally.transform.position + (away.normalized * Beside);
            dest.y = ally.transform.position.y;
            lastDest = dest;
            return dest;
        }

        private void FixedUpdate()
        {
            if (!dashing || player == null)
            {
                return;
            }

            if (player.IsDead())
            {
                dashing = false;
                return;
            }

            elapsed += Time.fixedDeltaTime;
            float t = Mathf.Clamp01(elapsed / DashTime);
            // Fast start, easing into the stop beside the ally.
            float eased = 1f - ((1f - t) * (1f - t));
            Vector3 dest = Destination();
            Vector3 next = Vector3.Lerp(from, dest, eased);
            Rigidbody body = player.GetComponent<Rigidbody>();
            player.transform.position = next;
            if (body != null)
            {
                body.position = next;
                body.linearVelocity = Vector3.zero;
            }

            Vector3 face = dest - from;
            face.y = 0f;
            if (face.sqrMagnitude > 0.01f)
            {
                Quaternion rot = Quaternion.LookRotation(face.normalized);
                player.transform.rotation = rot;
                if (body != null)
                {
                    body.rotation = rot;
                }
            }

            if (t >= 1f)
            {
                dashing = false;
                player.SetVelocity(Vector3.zero);
            }
        }

        private static bool Covers(Link link, Player ally, out Player sentinel)
        {
            sentinel = null;
            float now = Time.time;
            if (now > link.End)
            {
                return false;
            }

            sentinel = Find(link.Sentinel);
            if (sentinel == null || sentinel.IsDead() || ally == null || sentinel == ally)
            {
                return false;
            }

            bool dashingNow = now < link.Arrive;
            float dist = Vector3.Distance(sentinel.transform.position, ally.transform.position);
            return dashingNow || dist <= GuardReach;
        }

        /// <summary>
        /// Called from the Character.Damage prefix on the machine that deals the hit, before the hit
        /// is sent to the ally's owner. Zeroes the ally's hit and passes it to the Sentinel's owner.
        /// </summary>
        internal static void TryRedirect(Character victim, HitData hit)
        {
            if (redirecting || victim == null || hit == null || links.Count == 0)
            {
                return;
            }

            Player ally = victim as Player;
            if (ally == null || hit.GetTotalDamage() <= 0f)
            {
                return;
            }

            ZDOID allyId = ally.GetZDOID();
            float now = Time.time;
            links.RemoveAll(l => now > l.End + 1f);
            for (int i = 0; i < links.Count; i++)
            {
                Link link = links[i];
                if (link.Ally != allyId)
                {
                    continue;
                }

                Player sentinel;
                if (!Covers(link, ally, out sentinel))
                {
                    continue;
                }

                ZPackage pkg = new ZPackage();
                hit.Serialize(ref pkg);
                ClearDamage(hit);
                SendToSentinel(sentinel, pkg);
                return;
            }
        }

        private static void ClearDamage(HitData hit)
        {
            hit.m_damage.m_damage = 0f;
            hit.m_damage.m_blunt = 0f;
            hit.m_damage.m_slash = 0f;
            hit.m_damage.m_pierce = 0f;
            hit.m_damage.m_chop = 0f;
            hit.m_damage.m_pickaxe = 0f;
            hit.m_damage.m_fire = 0f;
            hit.m_damage.m_frost = 0f;
            hit.m_damage.m_lightning = 0f;
            hit.m_damage.m_poison = 0f;
            hit.m_damage.m_spirit = 0f;
        }

        private static void SendToSentinel(Player sentinel, ZPackage pkg)
        {
            Register();
            ZNetView view = GameRefs.View(sentinel);
            if (ZRoutedRpc.instance != null && view != null && view.IsValid() && !view.IsOwner())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(view.GetZDO().GetOwner(), HitRpc, sentinel.GetZDOID(), pkg);
                return;
            }

            ApplyToSentinel(sentinel, pkg);
        }

        private static void OnHit(long sender, ZDOID sentinelId, ZPackage pkg)
        {
            Player sentinel = Find(sentinelId);
            if (sentinel == null)
            {
                return;
            }

            ZNetView view = GameRefs.View(sentinel);
            if (view != null && view.IsValid() && !view.IsOwner())
            {
                return;
            }

            ApplyToSentinel(sentinel, pkg);
        }

        private static void ApplyToSentinel(Player sentinel, ZPackage pkg)
        {
            if (sentinel == null || sentinel.IsDead() || pkg == null)
            {
                return;
            }

            HitData hit = new HitData();
            pkg.SetPos(0);
            hit.Deserialize(ref pkg);
            // Character.Damage hands the hit to the owner, where block, armor, and resistances apply.
            redirecting = true;
            try
            {
                sentinel.Damage(hit);
            }
            finally
            {
                redirecting = false;
            }

            EffectVisuals.Flash(sentinel.transform.position + Vector3.up, "gold", 1.2f);
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    [HarmonyPriority(Priority.First)]
    internal static class InterceptDamagePatch
    {
        private static void Prefix(Character __instance, HitData hit)
        {
            InterceptDash.TryRedirect(__instance, hit);
        }
    }
}
