using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Paladin Divine Light puts a large beam directly on one foe and clears all of its aggression for the blind's duration.
    /// </summary>
    internal static class DivineLightBeam
    {
        private const string Rpc = "VC_DivineLight";
        private const string UntilKey = "vc_divine_light_until";
        private static readonly int UntilHash = UntilKey.GetStableHashCode();
        private static ZRoutedRpc listening;

        private static readonly FieldInfo MonsterTarget = AccessTools.Field(typeof(MonsterAI), "m_targetCreature");
        private static readonly FieldInfo StaticTarget = AccessTools.Field(typeof(MonsterAI), "m_targetStatic");
        private static readonly FieldInfo LastKnown = AccessTools.Field(typeof(MonsterAI), "m_lastKnownTargetPos");
        private static readonly FieldInfo AnimalTarget = AccessTools.Field(typeof(AnimalAI), "m_target");
        private static readonly FieldInfo AnimalDanger = AccessTools.Field(typeof(AnimalAI), "m_inDangerTimer");
        private static readonly FieldInfo Alerted = AccessTools.Field(typeof(BaseAI), "m_alerted");
        private static readonly MethodInfo SetAlerted = AccessTools.Method(typeof(BaseAI), "SetAlerted", new[] { typeof(bool) });
        private static readonly MethodInfo SetTargetInfo = AccessTools.Method(typeof(BaseAI), "SetTargetInfo", new[] { typeof(ZDOID) });
        private static readonly MethodInfo BaseUpdate = AccessTools.Method(typeof(BaseAI), "UpdateAI", new[] { typeof(float) });
        private static readonly MethodInfo Idle = AccessTools.Method(typeof(BaseAI), "IdleMovement", new[] { typeof(float) });
        private static bool warned;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(Rpc, OnReceive);
        }

        internal static void Cast(Character target, float seconds)
        {
            if (target == null)
            {
                return;
            }

            Register();
            ZDOID id = target.GetZDOID();
            Vector3 point = target.transform.position;
            float size = Mathf.Clamp(Mathf.Max(target.GetRadius(), target.GetHeight() * 0.35f) / 0.8f, 1f, 2.5f);
            if (ZRoutedRpc.instance != null)
            {
                ZPackage package = new ZPackage();
                package.Write(id);
                package.Write(point);
                package.Write(seconds);
                package.Write(size);
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, package);
                return;
            }

            Apply(target, point, seconds, size, ZNet.instance == null || !ZNet.instance.IsDedicated());
        }

        private static void OnReceive(long sender, ZPackage package)
        {
            ZDOID id = package.ReadZDOID();
            Vector3 point = package.ReadVector3();
            float seconds = package.ReadSingle();
            float size = package.ReadSingle();
            GameObject go = ZNetScene.instance != null && !id.IsNone() ? ZNetScene.instance.FindInstance(id) : null;
            Character target = go != null ? go.GetComponent<Character>() : null;
            Apply(target, point, seconds, size, ZNet.instance == null || !ZNet.instance.IsDedicated());
        }

        private static void Apply(Character target, Vector3 point, float seconds, float size, bool visible)
        {
            if (target != null && !target.IsDead())
            {
                DivineLightCalm calm = target.GetComponent<DivineLightCalm>();
                if (calm == null)
                {
                    calm = target.gameObject.AddComponent<DivineLightCalm>();
                }

                calm.Until = Time.time + seconds;
                ZNetView view = State.GameRefs.View(target);
                if (view != null && view.IsValid() && view.IsOwner() && ZNet.instance != null)
                {
                    view.GetZDO().Set(UntilHash, (float)(ZNet.instance.GetTimeSeconds() + seconds));
                }

                Clear(target.GetComponent<BaseAI>(), true);
            }

            if (!visible)
            {
                return;
            }

            GameObject root = new GameObject("vc-divine-light-beam");
            root.transform.position = point;
            SmiteBeam beam = root.AddComponent<SmiteBeam>();
            beam.ConfigureDivineLight(target, size);
            beam.Build();
        }

        internal static bool Active(BaseAI ai)
        {
            if (ai == null)
            {
                return false;
            }

            DivineLightCalm calm = ai.GetComponent<DivineLightCalm>();
            if (calm != null && Time.time < calm.Until)
            {
                return true;
            }

            ZNetView view = ai.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || ZNet.instance == null)
            {
                return false;
            }

            float until = view.GetZDO().GetFloat(UntilHash, 0f);
            return until > 0f && ZNet.instance.GetTimeSeconds() < until;
        }

        internal static void Clear(BaseAI ai, bool stop)
        {
            if (ai == null)
            {
                return;
            }

            try
            {
                ZNetView view = ai.GetComponent<ZNetView>();
                bool owner = view != null && view.IsValid() && view.IsOwner();
                MonsterAI monster = ai as MonsterAI;
                if (monster != null)
                {
                    MonsterTarget?.SetValue(monster, null);
                    StaticTarget?.SetValue(monster, null);
                    LastKnown?.SetValue(monster, monster.transform.position);
                }

                AnimalAI animal = ai as AnimalAI;
                if (animal != null)
                {
                    AnimalTarget?.SetValue(animal, null);
                    AnimalDanger?.SetValue(animal, 0f);
                }

                if (owner)
                {
                    SetAlerted?.Invoke(ai, new object[] { false });
                    SetTargetInfo?.Invoke(ai, new object[] { ZDOID.None });
                    ai.ChargeStop();
                    if (stop)
                    {
                        ai.StopMoving();
                    }
                }
                else
                {
                    Alerted?.SetValue(ai, false);
                }
            }
            catch (Exception ex)
            {
                Warn(ex);
            }
        }

        internal static bool IdleWhileBlind(BaseAI ai, float dt, ref bool result)
        {
            if (!Active(ai))
            {
                return true;
            }

            ZNetView view = ai.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return true;
            }

            try
            {
                Clear(ai, false);
                bool running = BaseUpdate == null || (bool)BaseUpdate.Invoke(ai, new object[] { dt });
                if (!running)
                {
                    result = false;
                    return false;
                }

                Character self = ai.GetComponent<Character>();
                if (self != null && !self.IsDead())
                {
                    if (Idle != null)
                    {
                        Idle.Invoke(ai, new object[] { dt });
                    }
                    else
                    {
                        ai.StopMoving();
                    }
                }

                result = true;
                return false;
            }
            catch (Exception ex)
            {
                Warn(ex);
                ai.StopMoving();
                result = true;
                return false;
            }
        }

        private static void Warn(Exception ex)
        {
            if (!warned)
            {
                warned = true;
                Debug.LogWarning("Valheim Classes could not fully clear Divine Light aggression: " + ex.Message);
            }
        }
    }

    /// <summary>
    /// Marks a creature that Divine Light has calmed.
    /// </summary>
    internal sealed class DivineLightCalm : MonoBehaviour
    {
        internal float Until;
    }

    /// <summary>
    /// Keeps a monster under Divine Light idle instead of fighting.
    /// </summary>
    [HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI))]
    internal static class DivineLightMonsterPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(MonsterAI __instance, float dt, ref bool __result)
        {
            return DivineLightBeam.IdleWhileBlind(__instance, dt, ref __result);
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(MonsterAI __instance)
        {
            if (DivineLightBeam.Active(__instance))
            {
                DivineLightBeam.Clear(__instance, false);
            }
        }
    }

    /// <summary>
    /// Keeps an animal under Divine Light from fleeing or becoming alerted.
    /// </summary>
    [HarmonyPatch(typeof(AnimalAI), nameof(AnimalAI.UpdateAI))]
    internal static class DivineLightAnimalPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(AnimalAI __instance, float dt, ref bool __result)
        {
            return DivineLightBeam.IdleWhileBlind(__instance, dt, ref __result);
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(AnimalAI __instance)
        {
            if (DivineLightBeam.Active(__instance))
            {
                DivineLightBeam.Clear(__instance, false);
            }
        }
    }

    /// <summary>
    /// Prevents damage or nearby creatures from alerting a foe under Divine Light.
    /// </summary>
    [HarmonyPatch(typeof(BaseAI), "SetAlerted")]
    internal static class DivineLightAlertPatch
    {
        private static bool Prefix(BaseAI __instance, bool alert)
        {
            return !alert || !DivineLightBeam.Active(__instance);
        }
    }

    /// <summary>
    /// Stops a damaged monster under Divine Light from acquiring its attacker.
    /// </summary>
    [HarmonyPatch(typeof(MonsterAI), "SetTarget")]
    internal static class DivineLightTargetPatch
    {
        private static bool Prefix(MonsterAI __instance)
        {
            return !DivineLightBeam.Active(__instance);
        }
    }

    /// <summary>
    /// Hides every enemy from a creature under Divine Light.
    /// </summary>
    [HarmonyPatch(typeof(BaseAI), "FindEnemy")]
    internal static class DivineLightFindPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(BaseAI __instance, ref Character __result)
        {
            if (DivineLightBeam.Active(__instance))
            {
                __result = null;
            }
        }
    }
}
