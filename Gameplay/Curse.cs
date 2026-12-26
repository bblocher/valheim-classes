using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Necromancer Curse, the level 16 spell on the curse button.
    /// Each Curse stack on a creature picks one random damage type from all of its resisted and neutral types together.
    /// The modifier for a damage type is always the creature's modifier before Curse plus the number of Curse stacks of that type currently on it.
    /// A type that was Resistant or VeryResistant becomes Normal with 1 stack and Weak with 2 or more stacks.
    /// A type that was Normal becomes Weak with 1 or more stacks.
    /// Immune, Weak, and VeryWeak types are never picked and stay unchanged.
    /// A creature holds up to 5 stacks. The stacks last 10 seconds and the timer restarts whenever a stack is placed or refreshed.
    /// Recasting Curse at 5 stacks drops the oldest stack's affinity and rolls a new one from the combined pool, preferring a different affinity when another eligible type remains.
    /// Curse costs eitr plus health: 5% of the caster's current health, plus 1% of the caster's max health for each Curse stack already on that same target.
    /// Each caster keeps Curse on one target at a time. Casting it on a new target removes every Curse stack from the old one.
    /// The stacks, their changes, the end time, and the caster are written to the creature's ZDO by its owner, so the debuff applies on whichever client owns the creature.
    /// </summary>
    public static class Curse
    {
        private const string UntilKey = "vc_curse_until";
        private const string StacksKey = "vc_curse_stacks";
        private const string ChangesKey = "vc_curse_changes";
        private const string CasterKey = "vc_curse_caster";
        private const string ApplyRpc = "VC_CurseApply";
        private const string ClearRpc = "VC_CurseClear";

        /// <summary>
        /// Most Curse stacks one creature can hold.
        /// </summary>
        public const int MaxStacks = 5;

        /// <summary>
        /// Seconds a Curse lasts. Placing or refreshing a stack restarts this timer.
        /// </summary>
        public const float Seconds = 10f;

        private const int NoChange = 0x10;
        private const float CurrentHealthShare = 0.05f;
        private const float MaxHealthPerStack = 0.01f;

        private static readonly HitData.DamageType[] CombatTypes =
        {
            HitData.DamageType.Blunt,
            HitData.DamageType.Slash,
            HitData.DamageType.Pierce,
            HitData.DamageType.Fire,
            HitData.DamageType.Frost,
            HitData.DamageType.Lightning,
            HitData.DamageType.Poison
        };

        private static readonly Dictionary<long, ZDOID> casterTargets = new Dictionary<long, ZDOID>();
        private static ZRoutedRpc listening;

        private struct State
        {
            public int Stacks;
            public int Changes;
            public long Caster;
        }

        /// <summary>
        /// True when this skill row is the Necromancer's Curse.
        /// </summary>
        /// <param name="skill">The skill being cast.</param>
        /// <returns>True for the necromancer curse button.</returns>
        public static bool IsCurse(SkillDef skill)
        {
            return skill != null && skill.ClassId == "necromancer" && skill.Button == "curse";
        }

        /// <summary>
        /// Registers the routed messages that let the creature's owner write or clear Curse. Each world joined brings a new message router, so this registers once on each.
        /// </summary>
        public static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(ApplyRpc, OnApply);
            listening.Register<ZDOID>(ClearRpc, OnClear);
            casterTargets.Clear();
        }

        /// <summary>
        /// Casts Curse on the foe the necromancer is looking at.
        /// </summary>
        /// <param name="player">The necromancer casting Curse.</param>
        /// <param name="skill">The Curse skill.</param>
        /// <param name="target">The foe in reach.</param>
        /// <returns>True when Curse landed and the cast should spend eitr and start its cooldown.</returns>
        public static bool Cast(Player player, SkillDef skill, Character target)
        {
            if (player == null || skill == null || target == null || target.IsDead())
            {
                return false;
            }

            // Refused before any cost, and before the caster's Curse on another creature is touched.
            if (target.IsBoss())
            {
                EffectVisuals.Say(player, "Bosses cannot be cursed.");
                return false;
            }

            ZDO zdo = ZdoOf(target);
            if (zdo == null || ZNet.instance == null)
            {
                return false;
            }

            Register();
            long casterId = player.GetPlayerID();
            State state = Read(zdo);
            float cost = HealthCost(player, state.Stacks);
            if (player.GetHealth() <= cost)
            {
                EffectVisuals.Say(player, "Not enough health.");
                return false;
            }

            ZDOID targetId = zdo.m_uid;
            ZDOID oldId;
            if (casterTargets.TryGetValue(casterId, out oldId) && oldId != targetId)
            {
                ClearIfCaster(oldId, casterId);
            }

            string change = AddStack(target, ref state);
            state.Caster = casterId;
            SendApply(zdo, state);
            casterTargets[casterId] = targetId;
            player.SetHealth(player.GetHealth() - cost);

            EffectVisuals.Flash(target.transform.position, "green", 3f);
            EffectVisuals.Say(player, "Curse " + state.Stacks + "/" + MaxStacks + change + ".");
            Debug.Log("VC Curse " + player.GetPlayerName() + " stacks " + state.Stacks + " health cost " + cost.ToString("0.#") + change);
            return true;
        }

        /// <summary>
        /// Health Curse costs: 5% of the caster's current health plus 1% of the caster's max health for each Curse stack already on the target.
        /// </summary>
        /// <param name="player">The necromancer casting Curse.</param>
        /// <param name="stacks">Curse stacks already on the target.</param>
        /// <returns>The health the cast spends.</returns>
        public static float HealthCost(Player player, int stacks)
        {
            if (player == null)
            {
                return 0f;
            }

            return (player.GetHealth() * CurrentHealthShare) + (player.GetMaxHealth() * MaxHealthPerStack * Mathf.Clamp(stacks, 0, MaxStacks));
        }

        /// <summary>
        /// Curse stacks on a creature now, or 0 when Curse is not on it or has run out.
        /// </summary>
        /// <param name="target">The creature to check.</param>
        /// <returns>The stack count from 0 to 5.</returns>
        public static int Stacks(Character target)
        {
            return Read(ZdoOf(target)).Stacks;
        }

        /// <summary>
        /// Applies the creature's active Curse changes on top of the damage modifiers the game worked out for a hit.
        /// </summary>
        /// <param name="target">The creature being hit.</param>
        /// <param name="mods">The modifiers from Character.GetDamageModifiers, changed in place.</param>
        public static void ApplyToHit(Character target, ref HitData.DamageModifiers mods)
        {
            if (readingWithoutCurse)
            {
                return;
            }

            ZDO zdo = ZdoOf(target);
            if (zdo == null || target.IsBoss())
            {
                return;
            }

            State state = Read(zdo);
            if (state.Stacks <= 0)
            {
                return;
            }

            // mods is the hit's modifiers before Curse. Each type is set from that base and the stacks of that type now on the creature.
            ApplyCounts(ref mods, state, state.Stacks);
        }

        /// <summary>
        /// Lists the damage types Curse has changed on a creature, one entry per type in the order first changed.
        /// </summary>
        /// <param name="target">The creature to read.</param>
        /// <param name="types">Filled with damage type indexes.</param>
        /// <param name="weak">Filled with true where that type is now a weakness, false where only its resistance was removed.</param>
        /// <returns>True when at least one type is changed.</returns>
        internal static bool ReadChanges(Character target, List<int> types, List<bool> weak)
        {
            types.Clear();
            weak.Clear();
            State state = Read(ZdoOf(target));
            if (state.Stacks <= 0 || target == null)
            {
                return false;
            }

            HitData.DamageModifiers bases = ModifiersWithoutCurse(target);
            int[] counts = CountTypes(state, state.Stacks);
            for (int i = 0; i < state.Stacks; i++)
            {
                int change = (state.Changes >> (i * 5)) & 0x1F;
                int type = change & 0x7;
                if (change == NoChange || type >= CombatTypes.Length || types.Contains(type))
                {
                    continue;
                }

                HitData.DamageModifier before = bases.GetModifier(CombatTypes[type]);
                HitData.DamageModifier now = Effective(before, counts[type]);
                if (now == before)
                {
                    continue;
                }

                types.Add(type);
                weak.Add(now == HitData.DamageModifier.Weak);
            }

            return types.Count > 0;
        }

        /// <summary>
        /// Clears Curse from a creature that died, and forgets it as any caster's current Curse target.
        /// </summary>
        /// <param name="dead">The creature that died.</param>
        public static void OnDeath(Character dead)
        {
            ZDO zdo = ZdoOf(dead);
            if (zdo == null)
            {
                return;
            }

            List<long> forget = new List<long>();
            foreach (KeyValuePair<long, ZDOID> pair in casterTargets)
            {
                if (pair.Value == zdo.m_uid)
                {
                    forget.Add(pair.Key);
                }
            }

            for (int i = 0; i < forget.Count; i++)
            {
                casterTargets.Remove(forget[i]);
            }

            if (zdo.IsOwner() && zdo.GetInt(StacksKey, 0) > 0)
            {
                WriteClear(zdo);
            }
        }

        private static bool readingWithoutCurse;

        private static string AddStack(Character target, ref State state)
        {
            if (state.Stacks >= MaxStacks)
            {
                return ReplaceOldest(target, ref state);
            }

            HitData.DamageModifiers bases = ModifiersWithoutCurse(target);
            HitData.DamageModifiers mods = bases;
            ApplyCounts(ref mods, state, state.Stacks);
            // One combined pool: every type whose current effective modifier is resisted or neutral is equally likely.
            List<int> pool = Eligible(mods);

            int change;
            string text;
            if (pool.Count > 0)
            {
                int pick = pool[Random.Range(0, pool.Count)];
                change = pick;
                int[] counts = CountTypes(state, state.Stacks);
                HitData.DamageModifier after = Effective(bases.GetModifier(CombatTypes[pick]), counts[pick] + 1);
                text = after == HitData.DamageModifier.Weak ? ": weak to " + Name(pick) : ": lost " + Name(pick) + " resistance";
            }
            else
            {
                change = NoChange;
                text = string.Empty;
            }

            state.Changes = (state.Changes & ~(0x1F << (state.Stacks * 5))) | (change << (state.Stacks * 5));
            state.Stacks++;
            return text;
        }


        // At 5 stacks, drop the oldest recorded stack (index 0), shift the rest down, and roll a new affinity into the freed slot.
        // The pool is built from the modifiers produced by the 4 remaining stacks, counted by damage type against the creature's modifiers before Curse.
        private static string ReplaceOldest(Character target, ref State state)
        {
            int oldest = state.Changes & 0x1F;
            int remaining = (state.Changes >> 5) & 0xFFFFF;
            const int kept = MaxStacks - 1;

            State keptState = state;
            keptState.Changes = remaining;
            keptState.Stacks = kept;

            HitData.DamageModifiers bases = ModifiersWithoutCurse(target);
            HitData.DamageModifiers mods = bases;
            ApplyCounts(ref mods, keptState, kept);
            List<int> pool = Eligible(mods);

            // Prefer a different affinity than the one just dropped when any other eligible type remains.
            int oldestType = oldest & 0x7;
            if (oldest != NoChange && oldestType < CombatTypes.Length && pool.Count > 1)
            {
                pool.Remove(oldestType);
            }

            int change;
            string text;
            if (pool.Count > 0)
            {
                int pick = pool[Random.Range(0, pool.Count)];
                change = pick;
                int[] counts = CountTypes(keptState, kept);
                HitData.DamageModifier after = Effective(bases.GetModifier(CombatTypes[pick]), counts[pick] + 1);
                text = after == HitData.DamageModifier.Weak ? ": replaced oldest, weak to " + Name(pick) : ": replaced oldest, lost " + Name(pick) + " resistance";
            }
            else
            {
                change = NoChange;
                text = ": replaced oldest";
            }

            state.Changes = remaining | (change << (kept * 5));
            state.Stacks = MaxStacks;
            return text;
        }

        // The modifiers a hit would use before any Curse change, including armor and status effects.
        private static HitData.DamageModifiers ModifiersWithoutCurse(Character target)
        {
            readingWithoutCurse = true;
            try
            {
                return target.GetDamageModifiers();
            }
            finally
            {
                readingWithoutCurse = false;
            }
        }

        private static List<int> Eligible(HitData.DamageModifiers mods)
        {
            List<int> pool = new List<int>();
            for (int i = 0; i < CombatTypes.Length; i++)
            {
                HitData.DamageModifier mod = mods.GetModifier(CombatTypes[i]);
                if (mod == HitData.DamageModifier.Resistant || mod == HitData.DamageModifier.VeryResistant || mod == HitData.DamageModifier.Normal)
                {
                    pool.Add(i);
                }
            }

            return pool;
        }

        private static int[] CountTypes(State state, int stacks)
        {
            int[] counts = new int[CombatTypes.Length];
            int n = Mathf.Clamp(stacks, 0, state.Stacks);
            for (int i = 0; i < n; i++)
            {
                int change = (state.Changes >> (i * 5)) & 0x1F;
                int type = change & 0x7;
                if (change == NoChange || type >= CombatTypes.Length)
                {
                    continue;
                }

                counts[type]++;
            }

            return counts;
        }

        // Base Resistant or VeryResistant: 1 stack becomes Normal, 2 or more become Weak.
        // Base Normal: 1 or more stacks become Weak.
        // Immune, Weak, and VeryWeak stay as they are.
        private static HitData.DamageModifier Effective(HitData.DamageModifier basis, int count)
        {
            if (count <= 0)
            {
                return basis;
            }

            if (basis == HitData.DamageModifier.Resistant || basis == HitData.DamageModifier.VeryResistant)
            {
                return count >= 2 ? HitData.DamageModifier.Weak : HitData.DamageModifier.Normal;
            }

            if (basis == HitData.DamageModifier.Normal)
            {
                return HitData.DamageModifier.Weak;
            }

            return basis;
        }

        private static void ApplyCounts(ref HitData.DamageModifiers mods, State state, int stacks)
        {
            int[] counts = CountTypes(state, stacks);
            for (int i = 0; i < CombatTypes.Length; i++)
            {
                HitData.DamageModifier before = mods.GetModifier(CombatTypes[i]);
                HitData.DamageModifier after = Effective(before, counts[i]);
                if (after != before)
                {
                    SetModifier(ref mods, i, after);
                }
            }
        }

        private static void SetModifier(ref HitData.DamageModifiers mods, int type, HitData.DamageModifier value)
        {
            switch (CombatTypes[type])
            {
                case HitData.DamageType.Blunt:
                    mods.m_blunt = value;
                    break;
                case HitData.DamageType.Slash:
                    mods.m_slash = value;
                    break;
                case HitData.DamageType.Pierce:
                    mods.m_pierce = value;
                    break;
                case HitData.DamageType.Fire:
                    mods.m_fire = value;
                    break;
                case HitData.DamageType.Frost:
                    mods.m_frost = value;
                    break;
                case HitData.DamageType.Lightning:
                    mods.m_lightning = value;
                    break;
                case HitData.DamageType.Poison:
                    mods.m_poison = value;
                    break;
            }
        }

        private static string Name(int index)
        {
            return CombatTypes[index].ToString().ToLowerInvariant();
        }

        private static State Read(ZDO zdo)
        {
            State state = new State();
            if (zdo == null || ZNet.instance == null)
            {
                return state;
            }

            float until = zdo.GetFloat(UntilKey, 0f);
            if (until <= 0f || ZNet.instance.GetTimeSeconds() >= until)
            {
                return state;
            }

            state.Stacks = Mathf.Clamp(zdo.GetInt(StacksKey, 0), 0, MaxStacks);
            state.Changes = zdo.GetInt(ChangesKey, 0);
            state.Caster = zdo.GetLong(CasterKey, 0L);
            return state;
        }

        private static void SendApply(ZDO zdo, State state)
        {
            if (zdo.IsOwner())
            {
                WriteApply(zdo, state);
                return;
            }

            if (ZRoutedRpc.instance == null)
            {
                return;
            }

            ZPackage package = new ZPackage();
            package.Write(zdo.m_uid);
            package.Write(state.Stacks);
            package.Write(state.Changes);
            package.Write(state.Caster);
            ZRoutedRpc.instance.InvokeRoutedRPC(zdo.GetOwner(), ApplyRpc, package);
        }

        private static void OnApply(long sender, ZPackage package)
        {
            if (package == null || ZDOMan.instance == null)
            {
                return;
            }

            ZDOID id = package.ReadZDOID();
            State state = new State();
            state.Stacks = package.ReadInt();
            state.Changes = package.ReadInt();
            state.Caster = package.ReadLong();
            ZDO zdo = ZDOMan.instance.GetZDO(id);
            if (zdo == null)
            {
                return;
            }

            if (!zdo.IsOwner())
            {
                zdo.SetOwner(ZDOMan.GetSessionID());
            }

            WriteApply(zdo, state);
        }

        private static void WriteApply(ZDO zdo, State state)
        {
            if (ZNet.instance == null)
            {
                return;
            }

            zdo.Set(UntilKey, (float)(ZNet.instance.GetTimeSeconds() + Seconds));
            zdo.Set(StacksKey, Mathf.Clamp(state.Stacks, 0, MaxStacks));
            zdo.Set(ChangesKey, state.Changes);
            zdo.Set(CasterKey, state.Caster);
        }

        private static void ClearIfCaster(ZDOID id, long casterId)
        {
            if (ZDOMan.instance == null)
            {
                return;
            }

            ZDO zdo = ZDOMan.instance.GetZDO(id);
            if (zdo == null)
            {
                return;
            }

            State state = Read(zdo);
            if (state.Stacks <= 0 || state.Caster != casterId)
            {
                return;
            }

            if (zdo.IsOwner())
            {
                WriteClear(zdo);
                return;
            }

            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(zdo.GetOwner(), ClearRpc, id);
            }
        }

        private static void OnClear(long sender, ZDOID id)
        {
            if (ZDOMan.instance == null)
            {
                return;
            }

            ZDO zdo = ZDOMan.instance.GetZDO(id);
            if (zdo == null)
            {
                return;
            }

            if (!zdo.IsOwner())
            {
                zdo.SetOwner(ZDOMan.GetSessionID());
            }

            WriteClear(zdo);
        }

        private static void WriteClear(ZDO zdo)
        {
            zdo.Set(UntilKey, 0f);
            zdo.Set(StacksKey, 0);
            zdo.Set(ChangesKey, 0);
            zdo.Set(CasterKey, 0L);
        }

        private static ZDO ZdoOf(Character target)
        {
            ZNetView view = GameRefs.View(target);
            if (view == null || !view.IsValid())
            {
                return null;
            }

            return view.GetZDO();
        }
    }

    /// <summary>
    /// Adds the active Necromancer Curse changes to the damage modifiers a hit uses.
    /// Character.RPC_Damage, which runs on the creature's owner, reads Character.GetDamageModifiers and passes the result to HitData.ApplyResistance, so changing that result changes the damage the hit deals.
    /// </summary>
    [HarmonyPatch(typeof(Character), nameof(Character.GetDamageModifiers))]
    public static class CurseDamageModsPatch
    {
        /// <summary>
        /// Applies the creature's Curse stacks to the returned modifiers.
        /// </summary>
        /// <param name="__instance">The creature whose modifiers were read.</param>
        /// <param name="__result">The modifiers the game worked out, including armor and status effect changes.</param>
        public static void Postfix(Character __instance, ref HitData.DamageModifiers __result)
        {
            Curse.ApplyToHit(__instance, ref __result);
        }
    }
}
