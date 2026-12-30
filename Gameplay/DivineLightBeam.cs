using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Paladin Divine Light fires a beam from the paladin's hand into one foe and clears all aggression of that foe and nearby enemies for the blind's duration.
    /// </summary>
    internal static class DivineLightBeam
    {
        private const string Rpc = "VC_DivineLight";
        private const string SpreadRpc = "VC_DivineLightSpread";

        /// <summary>Meters around the struck target within which other enemies are also affected.</summary>
        internal const float SpreadRadius = 3.5f;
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
        // BaseAI.UpdateAI is virtual, so invoking it by reflection runs MonsterAI.UpdateAI or AnimalAI.UpdateAI again
        // and re-enters the prefix below without end. Only the non-virtual steps of that method are called here.
        private static readonly MethodInfo TakeoffLanding = NonVirtual("UpdateTakeoffLanding");
        private static readonly MethodInfo Regeneration = NonVirtual("UpdateRegeneration");
        private static readonly FieldInfo JumpTimer = TimerField("m_jumpTimer");
        private static readonly FieldInfo MoveTimer = TimerField("m_randomMoveUpdateTimer");
        private static readonly FieldInfo HurtTimer = TimerField("m_timeSinceHurt");
        private static bool idling;
        private static readonly MethodInfo Idle = AccessTools.Method(typeof(BaseAI), "IdleMovement", new[] { typeof(float) });
        private static bool warned;

        private static MethodInfo NonVirtual(string name)
        {
            MethodInfo method = AccessTools.Method(typeof(BaseAI), name, new[] { typeof(float) });
            return method != null && !method.IsVirtual ? method : null;
        }

        private static FieldInfo TimerField(string name)
        {
            FieldInfo field = AccessTools.Field(typeof(BaseAI), name);
            return field != null && field.FieldType == typeof(float) ? field : null;
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(Rpc, OnReceive);
            listening.Register<ZPackage>(SpreadRpc, OnSpread);
        }

        /// <summary>Blinds the adjacent enemies of a Divine Light hit on every client, without drawing extra beams.</summary>
        internal static void Spread(Player caster, List<Character> foes, float seconds)
        {
            if (foes == null || foes.Count == 0)
            {
                return;
            }

            Register();
            if (ZRoutedRpc.instance == null)
            {
                foreach (Character foe in foes)
                {
                    if (CanSpread(caster, foe))
                    {
                        Blind(foe, seconds);
                    }
                }

                return;
            }

            ZPackage package = new ZPackage();
            package.Write(seconds);
            package.Write(foes.Count);
            foreach (Character foe in foes)
            {
                package.Write(foe.GetZDOID());
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, SpreadRpc, package);
        }

        /// <summary>True for a living enemy that Divine Light may spread to.</summary>
        internal static bool CanSpread(Player caster, Character foe)
        {
            if (foe == null || foe == caster || foe.IsDead() || foe is Player || foe.IsTamed()
                || foe.GetFaction() == Character.Faction.Players)
            {
                return false;
            }

            BaseAI ai = foe.GetBaseAI();
            if (ai == null)
            {
                return false;
            }

            return caster == null || BaseAI.IsEnemy(caster, foe) || ai.IsAggravatable();
        }

        private static void OnSpread(long sender, ZPackage package)
        {
            float seconds = package.ReadSingle();
            int count = package.ReadInt();
            if (!Finite(seconds) || seconds <= 0f || ZNetScene.instance == null)
            {
                return;
            }

            HashSet<Character> done = new HashSet<Character>();
            for (int i = 0; i < count; i++)
            {
                ZDOID id = package.ReadZDOID();
                GameObject go = !id.IsNone() ? ZNetScene.instance.FindInstance(id) : null;
                Character foe = go != null ? go.GetComponent<Character>() : null;
                if (CanSpread(null, foe) && done.Add(foe))
                {
                    Blind(foe, seconds);
                }
            }
        }

        private static void Blind(Character target, float seconds)
        {
            if (!Finite(seconds) || seconds <= 0f)
            {
                return;
            }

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
        }

        internal static void Cast(Player caster, Character target, float seconds)
        {
            if (target == null)
            {
                return;
            }

            Register();
            ZDOID casterId = caster != null ? caster.GetZDOID() : ZDOID.None;
            Vector3 from = caster != null ? caster.GetCenterPoint() + (caster.transform.forward * 0.5f) : target.GetCenterPoint() + (Vector3.up * 10f);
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
                package.Write(casterId);
                package.Write(from);
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, package);
                return;
            }

            Apply(target, point, seconds, size, ZNet.instance == null || !ZNet.instance.IsDedicated(), caster, from, true);
        }

        private static void OnReceive(long sender, ZPackage package)
        {
            ZDOID id = package.ReadZDOID();
            Vector3 point = package.ReadVector3();
            float seconds = package.ReadSingle();
            float size = package.ReadSingle();
            Player caster = null;
            Vector3 from = point + (Vector3.up * 12f);
            if (package.GetPos() < package.Size())
            {
                ZDOID casterId = package.ReadZDOID();
                from = package.ReadVector3();
                GameObject source = ZNetScene.instance != null && !casterId.IsNone() ? ZNetScene.instance.FindInstance(casterId) : null;
                caster = source != null ? source.GetComponent<Player>() : null;
            }

            GameObject go = ZNetScene.instance != null && !id.IsNone() ? ZNetScene.instance.FindInstance(id) : null;
            Character target = go != null ? go.GetComponent<Character>() : null;
            Apply(target, point, seconds, size, ZNet.instance == null || !ZNet.instance.IsDedicated(), caster, from, State.ClassAudio.IsLocalSender(sender));
        }

        private static void Apply(Character target, Vector3 point, float seconds, float size, bool visible, Player caster, Vector3 from, bool local)
        {
            if (!Finite(seconds) || seconds <= 0f)
            {
                return;
            }

            size = Finite(size) ? Mathf.Clamp(size, 1f, 2.5f) : 1f;
            Blind(target, seconds);

            if (!visible || !Finite(point.x) || !Finite(point.y) || !Finite(point.z))
            {
                return;
            }

            if (!Finite(from.x) || !Finite(from.y) || !Finite(from.z))
            {
                from = point + (Vector3.up * 12f);
            }

            HolyBlast.DivineLight(caster, from, target, point, size, local);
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

            if (idling)
            {
                result = true;
                return false;
            }

            idling = true;
            try
            {
                Clear(ai, false);
                object[] step = { dt };
                Upkeep(ai, dt, step);

                Character self = ai.GetComponent<Character>();
                if (self != null && !self.IsDead())
                {
                    if (Idle != null)
                    {
                        Idle.Invoke(ai, step);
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
            finally
            {
                idling = false;
            }
        }

        // The same upkeep BaseAI.UpdateAI does for an owned creature, without calling that virtual method.
        private static void Upkeep(BaseAI ai, float dt, object[] step)
        {
            TakeoffLanding?.Invoke(ai, step);
            if (JumpTimer != null && ai.m_jumpInterval > 0f)
            {
                JumpTimer.SetValue(ai, (float)JumpTimer.GetValue(ai) + dt);
            }

            if (MoveTimer != null)
            {
                float wait = (float)MoveTimer.GetValue(ai);
                if (wait > 0f)
                {
                    MoveTimer.SetValue(ai, wait - dt);
                }
            }

            Regeneration?.Invoke(ai, step);
            if (HurtTimer != null)
            {
                HurtTimer.SetValue(ai, (float)HurtTimer.GetValue(ai) + dt);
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
