using System.Collections.Generic;
using HarmonyLib;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Ends meditation when damage takes health from the meditating player, for every class.
    /// </summary>
    internal static class MeditationDamage
    {
        internal sealed class Incoming
        {
            internal Character Target;
            internal bool External;
        }

        private sealed class TickContext
        {
            internal Character Target;
            internal bool External;
        }

        private static readonly List<Incoming> incoming = new List<Incoming>();
        private static readonly List<TickContext> ticks = new List<TickContext>();
        private static readonly Dictionary<int, StatusEffect> externalDots = new Dictionary<int, StatusEffect>();

        private static bool IsLocal(Character character)
        {
            return character != null && character == Player.m_localPlayer;
        }

        internal static Incoming BeginIncoming(Character target, HitData hit)
        {
            if (!IsLocal(target))
            {
                return null;
            }

            Incoming context = new Incoming();
            context.Target = target;
            context.External = hit != null && ExternalAttacker(target, hit);
            incoming.Add(context);
            return context;
        }

        internal static void EndIncoming(Incoming context)
        {
            if (context != null)
            {
                incoming.Remove(context);
            }
        }

        private static bool ExternalAttacker(Character target, HitData hit)
        {
            Character attacker = hit.GetAttacker();
            return attacker != null && attacker != target && hit.m_hitType != HitData.HitType.Self;
        }

        // Vanilla burning and poison ticks carry no attacker, so remember which status came from another character.
        internal static void RecordDot(Character target, float damage, int hash)
        {
            if (!IsLocal(target) || damage <= 0f || incoming.Count == 0)
            {
                return;
            }

            Incoming context = incoming[incoming.Count - 1];
            if (context.Target != target || !context.External)
            {
                return;
            }

            SEMan seman = target.GetSEMan();
            StatusEffect effect = seman != null ? seman.GetStatusEffect(hash) : null;
            if (effect != null)
            {
                externalDots[hash] = effect;
            }
        }

        internal static void Stop(StatusEffect effect)
        {
            if (object.ReferenceEquals(effect, null))
            {
                return;
            }

            int found = 0;
            bool remove = false;
            foreach (KeyValuePair<int, StatusEffect> pair in externalDots)
            {
                if (object.ReferenceEquals(pair.Value, effect))
                {
                    found = pair.Key;
                    remove = true;
                    break;
                }
            }

            if (remove)
            {
                externalDots.Remove(found);
            }
        }

        internal static void BeginStatusTick(StatusEffect effect, out bool pushed)
        {
            pushed = false;
            if (effect == null || !Meditation.Active || !IsLocal(effect.m_character))
            {
                return;
            }

            StatusEffect recorded;
            bool external = externalDots.TryGetValue(effect.NameHash(), out recorded)
                && object.ReferenceEquals(recorded, effect);
            PushTick(effect.m_character, external);
            pushed = true;
        }

        internal static bool BeginClassTick(ClassStatus status)
        {
            if (status == null || !Meditation.Active || !IsLocal(status.m_character))
            {
                return false;
            }

            Player player = (Player)status.m_character;
            bool external = status.name != BleedDrips.Status && status.CasterId != 0 && status.CasterId != player.GetPlayerID();
            if (status.name == BleedDrips.Status || status.name == "vc_bleed")
            {
                // These bleeds are only applied by one character to another.
                external = true;
            }

            PushTick(player, external);
            return true;
        }

        private static void PushTick(Character target, bool external)
        {
            TickContext context = new TickContext();
            context.Target = target;
            context.External = external;
            ticks.Add(context);
        }

        internal static void EndTick(bool pushed)
        {
            if (pushed && ticks.Count > 0)
            {
                ticks.RemoveAt(ticks.Count - 1);
            }
        }

        internal sealed class DamageContext
        {
            internal Character Target;
            internal HitData Hit;
            internal float Before;
        }

        private static readonly List<DamageContext> damaging = new List<DamageContext>();

        internal static DamageContext BeginDamage(Character target, HitData hit)
        {
            if (!Meditation.Active || !IsLocal(target) || hit == null)
            {
                return null;
            }

            DamageContext context = new DamageContext();
            context.Target = target;
            context.Hit = hit;
            context.Before = target.GetHealth();
            damaging.Add(context);
            return context;
        }

        internal static void EndDamage(DamageContext context)
        {
            if (context != null)
            {
                damaging.Remove(context);
                AfterDamage(context.Target, context.Hit, context.Before);
            }
        }

        private static bool Counts(Character target, HitData hit)
        {
            if (hit.m_hitType == HitData.HitType.Self)
            {
                return false;
            }

            return hit.GetAttacker() != target;
        }

        internal static void HealthChanged(Character target, float before)
        {
            if (!Meditation.Active || !IsLocal(target) || damaging.Count == 0 || !(target.GetHealth() < before))
            {
                return;
            }

            DamageContext context = damaging[damaging.Count - 1];
            if (context.Target == target && Counts(target, context.Hit))
            {
                Meditation.End();
            }
        }

        internal static void AfterDamage(Character target, HitData hit, float before)
        {
            if (!Meditation.Active || !IsLocal(target) || hit == null)
            {
                return;
            }

            ZNetView view = target.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return;
            }

            if (target.GetHealth() < before && Counts(target, hit))
            {
                Meditation.End();
            }
        }

        internal static void CheckHealth(Player player, ref float health, ref float maxHealth)
        {
            if (!Meditation.Active || !IsLocal(player))
            {
                return;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return;
            }

            float now = player.GetHealth();
            float max = player.GetMaxHealth();
            bool hurt = now < health - 0.001f && max >= maxHealth - 0.001f;
            health = now;
            maxHealth = max;
            if (hurt)
            {
                Meditation.End();
            }
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
    internal static class MeditationDamagePatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Character __instance, HitData hit, out MeditationDamage.DamageContext __state)
        {
            __state = MeditationDamage.BeginDamage(__instance, hit);
        }

        private static void Finalizer(MeditationDamage.DamageContext __state)
        {
            MeditationDamage.EndDamage(__state);
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.SetHealth))]
    internal static class MeditationHealthPatch
    {
        private static void Prefix(Character __instance, out float? __state)
        {
            __state = null;
            if (Meditation.Active && __instance != null && __instance == Player.m_localPlayer)
            {
                ZNetView view = __instance.GetComponent<ZNetView>();
                if (view != null && view.IsValid())
                {
                    __state = __instance.GetHealth();
                }
            }
        }

        private static void Postfix(Character __instance, float? __state)
        {
            if (__state.HasValue)
            {
                MeditationDamage.HealthChanged(__instance, __state.Value);
            }
        }
    }

    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    internal static class MeditationIncomingPatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Character __instance, HitData hit, out MeditationDamage.Incoming __state)
        {
            __state = MeditationDamage.BeginIncoming(__instance, hit);
        }

        private static void Finalizer(MeditationDamage.Incoming __state)
        {
            MeditationDamage.EndIncoming(__state);
        }
    }

    [HarmonyPatch(typeof(Character), "AddFireDamage")]
    internal static class MeditationFireAddedPatch
    {
        private static void Postfix(Character __instance, float __0)
        {
            MeditationDamage.RecordDot(__instance, __0, SEMan.s_statusEffectBurning);
        }
    }

    [HarmonyPatch(typeof(Character), "AddSpiritDamage")]
    internal static class MeditationSpiritAddedPatch
    {
        private static void Postfix(Character __instance, float __0)
        {
            MeditationDamage.RecordDot(__instance, __0, SEMan.s_statusEffectSpirit);
        }
    }

    [HarmonyPatch(typeof(Character), "AddPoisonDamage")]
    internal static class MeditationPoisonAddedPatch
    {
        private static void Postfix(Character __instance, float __0)
        {
            MeditationDamage.RecordDot(__instance, __0, SEMan.s_statusEffectPoison);
        }
    }

    [HarmonyPatch(typeof(SE_Burning), nameof(SE_Burning.UpdateStatusEffect))]
    internal static class MeditationSE_BurningTickPatch
    {
        private static void Prefix(SE_Burning __instance, out bool __state)
        {
            MeditationDamage.BeginStatusTick(__instance, out __state);
        }

        private static void Finalizer(bool __state)
        {
            MeditationDamage.EndTick(__state);
        }
    }

    [HarmonyPatch(typeof(SE_Poison), nameof(SE_Poison.UpdateStatusEffect))]
    internal static class MeditationSE_PoisonTickPatch
    {
        private static void Prefix(SE_Poison __instance, out bool __state)
        {
            MeditationDamage.BeginStatusTick(__instance, out __state);
        }

        private static void Finalizer(bool __state)
        {
            MeditationDamage.EndTick(__state);
        }
    }

    [HarmonyPatch(typeof(StatusEffect), nameof(StatusEffect.Stop))]
    internal static class MeditationDotStopPatch
    {
        private static void Prefix(StatusEffect __instance)
        {
            MeditationDamage.Stop(__instance);
        }
    }
}
