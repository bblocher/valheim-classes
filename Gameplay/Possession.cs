using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Necromancer Possession. A living enemy is marked on its network record, which no cleanse can reach.
    /// When it dies it rises for the caster and loses 1% of its max health each second.
    /// Each possession still waiting on its target holds 20 concentration on the caster's client.
    /// </summary>
    public static class Possession
    {
        private const string MarkKey = "vc_possess";
        // Set once and never cleared, so one creature is only ever possessed one time.
        private const string TakenKey = "vc_possess_taken";
        internal const string BossLine = "Possession doesn't work on bosses.";
        private const string RisenKey = "vc_risen";
        private const string RisenDamageKey = "vc_risen_dmg";
        // Set on a skeleton Convert Undead is killing, with the health it had at that moment.
        private const string ConvertKey = "vc_convert";
        private const string ConvertHealthKey = "vc_convert_hp";
        private const string StatusName = "vc_possess";
        private const string RisenName = "Possessed";
        internal const float MeterAdd = 20f;
        private const float DecayShare = 0.01f;

        private class Hold
        {
            public long CasterId;
            public ZDOID Target;
            public System.Action End;
        }

        private static readonly List<Hold> holds = new List<Hold>();
        private static readonly Dictionary<ZDOID, PossessionSkull> skulls = new Dictionary<ZDOID, PossessionSkull>();
        private static readonly Dictionary<long, ZDOID> aimed = new Dictionary<long, ZDOID>();

        /// <summary>Possessions this player may hold at once: 1, plus 1 at each of levels 40, 50, and 60.</summary>
        /// <param name="player">The necromancer.</param>
        /// <returns>1 to 4.</returns>
        public static int Limit(Player player)
        {
            int level = Progress.GetLevel(player);
            return 1 + (level >= 40 ? 1 : 0) + (level >= 50 ? 1 : 0) + (level >= 60 ? 1 : 0);
        }

        /// <summary>Possessions this player is still holding.</summary>
        /// <param name="player">The necromancer.</param>
        /// <returns>The number of targets that have not died yet.</returns>
        public static int Count(Player player)
        {
            if (player == null)
            {
                return 0;
            }

            long id = player.GetPlayerID();
            int count = 0;
            for (int i = 0; i < holds.Count; i++)
            {
                if (holds[i].CasterId == id)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>True when this creature can be possessed: a wild fighter that is not a boss and has never been possessed.</summary>
        /// <param name="target">The creature under the crosshair.</param>
        /// <returns>True when Possession may be placed on it.</returns>
        public static bool CanTarget(Character target)
        {
            if (target == null || target is Player || target.IsDead() || target.IsBoss() || target.IsTamed())
            {
                return false;
            }

            ZDO zdo = ZdoOf(target);
            return zdo != null
                && zdo.GetLong(MarkKey, 0L) == 0L
                && !zdo.GetBool(TakenKey, false)
                && zdo.GetLong(RisenKey, 0L) == 0L
                && zdo.GetLong(ConvertKey, 0L) == 0L
                && target.GetComponent<MonsterAI>() != null
                && target.GetComponent<GrimShade>() == null;
        }

        // Who raised this creature, or 0 when it was never reanimated.
        internal static long RisenOwner(ZDO zdo)
        {
            return zdo == null ? 0L : zdo.GetLong(RisenKey, 0L);
        }

        /// <summary>True when this network record belongs to a reanimated creature.</summary>
        /// <param name="zdo">The creature's record.</param>
        /// <returns>True when it already serves a necromancer.</returns>
        internal static bool IsRisen(ZDO zdo)
        {
            return zdo != null && zdo.GetLong(RisenKey, 0L) != 0L;
        }

        /// <summary>
        /// Checks the cap, the target, and the health price before the cast starts, and remembers the target.
        /// </summary>
        /// <param name="player">The necromancer.</param>
        /// <param name="target">The creature under the crosshair.</param>
        /// <returns>True when the cast may start.</returns>
        public static bool Start(Player player, Character target)
        {
            float price;
            if (!Allowed(player, target, out price))
            {
                return false;
            }

            aimed[player.GetPlayerID()] = ZdoOf(target).m_uid;
            return true;
        }

        /// <summary>The creature chosen when the cast started, or null when it is gone.</summary>
        /// <param name="player">The necromancer finishing the cast.</param>
        /// <returns>The chosen creature, or null.</returns>
        public static Character Chosen(Player player)
        {
            ZDOID id;
            if (player == null || !aimed.TryGetValue(player.GetPlayerID(), out id) || ZNetScene.instance == null)
            {
                return null;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            return go != null ? go.GetComponent<Character>() : null;
        }

        /// <summary>
        /// Places Possession: takes the health price, marks the target, and holds 20 concentration.
        /// </summary>
        /// <param name="player">The necromancer.</param>
        /// <param name="target">The chosen creature.</param>
        /// <param name="skill">The Possession skill.</param>
        /// <returns>True when the mark was placed.</returns>
        public static bool Place(Player player, Character target, SkillDef skill)
        {
            float price;
            if (!Allowed(player, target, out price))
            {
                return false;
            }

            ZNetView view = GameRefs.View(target);
            view.ClaimOwnership();
            ZDO zdo = view.GetZDO();
            long casterId = player.GetPlayerID();
            zdo.Set(MarkKey, casterId);
            zdo.Set(TakenKey, true);
            aimed.Remove(casterId);
            player.UseHealth(price);

            Hold hold = new Hold { CasterId = casterId, Target = zdo.m_uid };
            hold.End = delegate
            {
                holds.Remove(hold);
                Unmark(hold);
            };
            // Listed before the meter is charged, because a full meter ends it at once.
            holds.Add(hold);
            ShowSkull(target);
            Statuses.FromSkill(player, StatusName, "grim", 99999f, 1f, skill, false);
            Concentration.Remember(player, StatusName, hold.End, MeterAdd);
            EffectVisuals.Flash(target.transform.position, "violet", 4f);
            EffectVisuals.Say(player, skill.Name + " (-" + price.ToString("0") + " health).");
            SkillAudit.Detail("possess " + target.name + " price " + price.ToString("0.#"));
            return true;
        }

        /// <summary>
        /// Queues the reanimation of a possessed or converted creature. Runs on the creature's owner as it
        /// dies; the death itself, with its effects and loot, carries on untouched.
        /// </summary>
        /// <param name="dead">The creature that is dying.</param>
        public static void OnDeath(Character dead)
        {
            if (dead == null || dead is Player || dead.IsBoss() || ZNetScene.instance == null)
            {
                return;
            }

            ZNetView view = GameRefs.View(dead);
            ZDO zdo = ZdoOf(dead);
            if (zdo == null || !view.IsOwner() || dead.GetComponent<DyingForRaise>() != null)
            {
                return;
            }

            long converterId = zdo.GetLong(ConvertKey, 0L);
            long casterId = zdo.GetLong(MarkKey, 0L);
            if (converterId != 0L)
            {
                zdo.Set(ConvertKey, 0L);
                Player converter = FindPlayer(converterId);
                if (converter != null && !converter.IsDead())
                {
                    float before = Mathf.Max(1f, zdo.GetFloat(ConvertHealthKey, 1f));
                    Reanimation.Queue(dead, converter, before, dead.GetMaxHealth(), null);
                }

                return;
            }

            if (casterId == 0L)
            {
                return;
            }

            zdo.Set(MarkKey, 0L);
            Player owner = FindPlayer(casterId);
            if (owner == null || owner.IsDead())
            {
                return;
            }

            float health = Mathf.Max(1f, dead.GetMaxHealth() * NecroFormula.HealthScale(owner));
            Reanimation.Queue(dead, owner, health, health, RisenName);
        }

        /// <summary>
        /// Kills a wild creature so it dies and drops its loot as usual, then comes back on the necromancer's
        /// side with its level and the health it had just before.
        /// </summary>
        /// <param name="owner">The local necromancer.</param>
        /// <param name="target">The hostile creature to take over.</param>
        /// <returns>True when the creature was killed for conversion.</returns>
        internal static bool Convert(Player owner, Character target)
        {
            ZDO zdo = ZdoOf(target);
            if (owner == null || zdo == null || zdo.GetLong(RisenKey, 0L) != 0L || zdo.GetLong(MarkKey, 0L) != 0L
                || zdo.GetLong(ConvertKey, 0L) != 0L || zdo.GetLong(PetService.OwnerKey, 0L) != 0L)
            {
                return false;
            }

            ZNetView view = GameRefs.View(target);
            view.ClaimOwnership();
            zdo.Set(ConvertKey, owner.GetPlayerID());
            zdo.Set(ConvertHealthKey, target.GetHealth());
            // The owner's next physics step sees no health and runs the normal death.
            target.SetHealth(0f);
            return true;
        }

        /// <summary>Spawns the reanimated copy of a creature that has died.</summary>
        /// <param name="raise">What to bring back, and for whom.</param>
        internal static void Spawn(PendingRaise raise)
        {
            Player owner = FindPlayer(raise.CasterId);
            if (owner == null || owner.IsDead() || raise.Prefab == null)
            {
                return;
            }

            GameObject go = Object.Instantiate(raise.Prefab, raise.At, raise.Facing);
            Character risen = go.GetComponent<Character>();
            ZDO made = ZdoOf(risen);
            if (made == null)
            {
                Object.Destroy(go);
                return;
            }

            made.Set(RisenKey, raise.CasterId);
            made.Set(RisenDamageKey, raise.DamageScale);
            if (raise.Name != null)
            {
                made.Set(ZDOVars.s_tamedName, raise.Name);
            }

            if (raise.Level > 1)
            {
                risen.SetLevel(raise.Level);
            }

            risen.SetMaxHealth(raise.MaxHealth);
            risen.SetHealth(raise.Health);
            risen.SetTamed(true);
            Enlist(risen, made, owner);
        }

        /// <summary>
        /// Once a second on every client: releases finished possessions, shows the marks, and rots the risen.
        /// </summary>
        public static void Tick()
        {
            if (ZNet.instance == null || ZDOMan.instance == null)
            {
                return;
            }

            TickHolds();
            Player local = Player.m_localPlayer;
            long localId = local != null ? local.GetPlayerID() : 0L;
            List<Character> all = Character.GetAllCharacters();
            for (int i = all.Count - 1; i >= 0; i--)
            {
                Character character = all[i];
                if (character == null || character is Player || character.IsDead())
                {
                    continue;
                }

                ZDO zdo = ZdoOf(character);
                if (zdo == null)
                {
                    continue;
                }

                long casterId = zdo.GetLong(MarkKey, 0L);
                if (casterId != 0L && casterId == localId && !Holds(casterId, zdo.m_uid))
                {
                    // A mark left from before a relog is no longer held by anyone.
                    GameRefs.View(character).ClaimOwnership();
                    zdo.Set(MarkKey, 0L);
                    casterId = 0L;
                }

                // A caster who has left the game takes the skull with them.
                if (casterId != 0L && FindPlayer(casterId) != null)
                {
                    ShowSkull(character);
                }
                else
                {
                    HideSkull(zdo.m_uid);
                }

                long ownerId = zdo.GetLong(RisenKey, 0L);
                if (ownerId == 0L)
                {
                    continue;
                }

                Enlist(character, zdo, FindPlayer(ownerId));
                if (GameRefs.View(character).IsOwner())
                {
                    character.SetHealth(Mathf.Max(0f, character.GetHealth() - (character.GetMaxHealth() * DecayShare)));
                }
            }
        }

        /// <summary>
        /// Cancels this necromancer's possession of the creature they are looking at, which removes its mark.
        /// </summary>
        /// <param name="player">The necromancer.</param>
        /// <param name="target">The creature under the crosshair.</param>
        /// <returns>True when that creature was possessed by this necromancer and the possession was cancelled.</returns>
        public static bool CancelOn(Player player, Character target)
        {
            ZDO zdo = ZdoOf(target);
            if (player == null || zdo == null)
            {
                return false;
            }

            long id = player.GetPlayerID();
            for (int i = 0; i < holds.Count; i++)
            {
                Hold hold = holds[i];
                if (hold.CasterId != id || hold.Target != zdo.m_uid)
                {
                    continue;
                }

                if (!Concentration.Release(player, hold.End))
                {
                    hold.End();
                }

                EffectVisuals.Say(player, "Possession ends.");
                return true;
            }

            return false;
        }

        /// <summary>Ends every possession this player is holding, as when they die.</summary>
        /// <param name="player">The necromancer.</param>
        public static void EndAll(Player player)
        {
            if (player == null || holds.Count == 0)
            {
                return;
            }

            long id = player.GetPlayerID();
            List<Hold> mine = holds.FindAll(hold => hold.CasterId == id);
            for (int i = 0; i < mine.Count; i++)
            {
                if (!Concentration.Release(player, mine[i].End))
                {
                    mine[i].End();
                }
            }
        }

        private static bool Allowed(Player player, Character target, out float price)
        {
            price = 0f;
            if (player == null)
            {
                return false;
            }

            if (Count(player) >= Limit(player))
            {
                EffectVisuals.Say(player, "You cannot hold another Possession.");
                return false;
            }

            if (target != null && target.IsBoss())
            {
                EffectVisuals.Say(player, BossLine);
                return false;
            }

            if (!CanTarget(target))
            {
                EffectVisuals.Say(player, "You cannot possess that.");
                return false;
            }

            float share = Mathf.Clamp01(target.GetHealth() / Mathf.Max(1f, target.GetMaxHealth()));
            price = player.GetMaxHealth() * share / (Count(player) + 1);
            if (price >= player.GetHealth())
            {
                EffectVisuals.Say(player, "Possession would kill you (" + price.ToString("0") + " health).");
                return false;
            }

            return true;
        }

        private static void TickHolds()
        {
            Player local = Player.m_localPlayer;
            for (int i = holds.Count - 1; i >= 0; i--)
            {
                if (i >= holds.Count)
                {
                    continue;
                }

                Hold hold = holds[i];
                if (local == null || local.GetPlayerID() != hold.CasterId)
                {
                    continue;
                }

                // The record is gone once the target has died, or if the world removed the creature.
                ZDO zdo = ZDOMan.instance.GetZDO(hold.Target);
                bool over = zdo == null || zdo.GetLong(MarkKey, 0L) != hold.CasterId;
                if (!over && !local.IsDead() && ClassSave.GetClassId(local) == "necromancer")
                {
                    continue;
                }

                if (!Concentration.Release(local, hold.End))
                {
                    hold.End();
                }

                if (!local.IsDead())
                {
                    EffectVisuals.Say(local, "Possession ends.");
                }
            }
        }

        private static void Unmark(Hold hold)
        {
            ZDO zdo = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(hold.Target) : null;
            if (zdo == null || zdo.GetLong(MarkKey, 0L) != hold.CasterId)
            {
                return;
            }

            zdo.SetOwner(ZDOMan.GetSessionID());
            zdo.Set(MarkKey, 0L);
            HideSkull(hold.Target);
        }

        private static bool Holds(long casterId, ZDOID target)
        {
            for (int i = 0; i < holds.Count; i++)
            {
                if (holds[i].CasterId == casterId && holds[i].Target == target)
                {
                    return true;
                }
            }

            return false;
        }

        // Faction and follow target are not saved by the game, so each client restores them from the record.
        private static void Enlist(Character risen, ZDO zdo, Player owner)
        {
            risen.m_faction = Character.Faction.Players;
            GrimShade shade = risen.GetComponent<GrimShade>();
            if (shade == null)
            {
                shade = risen.gameObject.AddComponent<GrimShade>();
                ConvertFlash.Show(risen.transform.position);
            }

            shade.OwnerId = zdo.GetLong(RisenKey, 0L);
            shade.DamageScale = zdo.GetFloat(RisenDamageKey, 1f);
            MonsterAI ai = risen.GetComponent<MonsterAI>();
            if (ai != null && owner != null && ai.GetFollowTarget() == null && GameRefs.View(risen).IsOwner())
            {
                ai.SetFollowTarget(owner.gameObject);
                ai.MakeTame();
            }
        }

        private static void ShowSkull(Character target)
        {
            ZDO zdo = ZdoOf(target);
            if (zdo == null)
            {
                return;
            }

            PossessionSkull skull;
            if (!skulls.TryGetValue(zdo.m_uid, out skull) || skull == null)
            {
                skulls[zdo.m_uid] = PossessionSkull.Create(target);
            }
        }

        private static void HideSkull(ZDOID id)
        {
            PossessionSkull skull;
            if (!skulls.TryGetValue(id, out skull))
            {
                return;
            }

            if (skull != null)
            {
                Object.Destroy(skull.gameObject);
            }

            skulls.Remove(id);
        }

        private static ZDO ZdoOf(Character character)
        {
            ZNetView view = character != null ? GameRefs.View(character) : null;
            return view != null && view.IsValid() ? view.GetZDO() : null;
        }

        private static Player FindPlayer(long id)
        {
            foreach (Player player in Player.GetAllPlayers())
            {
                if (player != null && player.GetPlayerID() == id)
                {
                    return player;
                }
            }

            return null;
        }

        /// <summary>A reanimated creature drops nothing, since the living one already dropped its loot.</summary>
        [HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList))]
        private static class NoSecondLoot
        {
            private static bool Prefix(CharacterDrop __instance, ref List<KeyValuePair<GameObject, int>> __result)
            {
                ZDO zdo = ZdoOf(__instance.GetComponent<Character>());
                if (zdo == null || zdo.GetLong(RisenKey, 0L) == 0L)
                {
                    return true;
                }

                __result = new List<KeyValuePair<GameObject, int>>();
                return false;
            }
        }
    }
}
