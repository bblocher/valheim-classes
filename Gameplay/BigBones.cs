using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Big Bones: the Necromancer's level 75 summon that replaces Grave Army.
    /// One giant crowned skeleton in plate with a huge sword. It costs 100 eitr and a share of the caster's current health.
    /// In combat it calls Tiny Bones, and every Tiny Bones of that Necromancer that dies heals it.
    /// </summary>
    public static class BigBones
    {
        internal const string Look = "bigbones";
        internal const string Key = "vc_bigbones";
        internal const string PainKey = "vc_bb_pain";
        internal const string TetherKey = "vc_bb_tether";
        internal const int Slot = 1;
        internal const int UnlockLevel = 75;
        private const float Size = 2f;
        private const float CallSeconds = 45f;
        private const int MaxCalled = 5;
        private const string CalledKey = "vc_bb_called";
        private const string CoolKey = "vc_bb_cool";
        private const string FightKey = "vc_bb_fight";
        private const string StampKey = "vc_bb_stamp";
        /// <summary>Status id of the Tiny Bones summon cooldown row on the Necromancer's HUD.</summary>
        internal const string CooldownStatus = "vc_bb_cooldown";
        private const float KeepSeconds = 3f;
        private static ZDO shownZdo;
        private static float shownLeft;
        private static bool shownFight;
        private static float shownStamp;
        private static float shownAt;
        private static readonly int RedirectMark = "vc_bb_redirect".GetStableHashCode();

        /// <summary>Share of current health spent to summon, from 50% at level 75 down to 40% at level 80 and after.</summary>
        /// <param name="level">The Necromancer's class level.</param>
        /// <returns>A fraction of current health, 0.40 to 0.50.</returns>
        public static float HealthShare(int level)
        {
            return Mathf.Max(0.40f, 0.50f - (0.02f * Mathf.Max(0, level - UnlockLevel)));
        }

        private static float BloodLevel(Player owner)
        {
            if (owner == null)
            {
                return 0f;
            }

            if (owner == Player.m_localPlayer)
            {
                return GrimPossession.BloodMagic(owner) * 100f;
            }

            ZNetView view = GameRefs.View(owner);
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo == null ? 0f : zdo.GetFloat("vc_blood", 0f) * 100f;
        }

        /// <summary>Big Bones' maximum health: 2200 x level / 80 x (Blood Magic / 80 x 1.3).</summary>
        /// <param name="owner">The Necromancer who summoned it.</param>
        /// <returns>The maximum health, at least 1.</returns>
        public static float Health(Player owner)
        {
            float level = owner == null ? 1f : Mathf.Max(1, Progress.GetLevel(owner));
            return Mathf.Max(1f, 2200f * (level / 80f) * (BloodLevel(owner) / 80f * 1.3f));
        }

        /// <summary>Big Bones' slash damage: 120 x level / 80 x (Blood Magic / 80 x 1.1).</summary>
        /// <param name="owner">The Necromancer who summoned it.</param>
        /// <returns>The slash damage of one swing.</returns>
        public static float Damage(Player owner)
        {
            float level = owner == null ? 1f : Mathf.Max(1, Progress.GetLevel(owner));
            return Mathf.Max(0f, 120f * (level / 80f) * (BloodLevel(owner) / 80f * 1.1f));
        }

        /// <summary>True when this creature is a Big Bones.</summary>
        /// <param name="character">The creature to check.</param>
        /// <returns>True for Big Bones.</returns>
        public static bool Is(Character character)
        {
            if (character == null)
            {
                return false;
            }

            PetMark mark = character.GetComponent<PetMark>();
            if (mark != null && mark.Look == Look)
            {
                return true;
            }

            ZNetView view = character.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo != null && zdo.GetBool(Key, false);
        }

        private static ZDO Zdo(Component c)
        {
            ZNetView view = c != null ? c.GetComponent<ZNetView>() : null;
            return view != null && view.IsValid() ? view.GetZDO() : null;
        }

        /// <summary>
        /// Builds Big Bones on the server in the second pet slot, replacing whatever stood there.
        /// </summary>
        /// <param name="go">The fresh skeleton.</param>
        /// <param name="owner">The Necromancer.</param>
        internal static void SetUp(GameObject go, Player owner)
        {
            long ownerId = owner.GetPlayerID();
            PetMark mark = go.AddComponent<PetMark>();
            mark.OwnerId = ownerId;
            mark.Slot = Slot;
            mark.Element = "slash";
            mark.PrefabName = PetService.TinyPrefab;
            mark.Look = Look;
            mark.BaseScale = go.transform.localScale;
            mark.AppliedLevel = Progress.GetLevel(owner);

            float health = Health(owner);
            Character character = go.GetComponent<Character>();
            if (character != null)
            {
                mark.BaseHealth = health;
                character.m_faction = Character.Faction.Players;
                character.SetTamed(true);
                character.SetMaxHealth(health);
                character.SetHealth(health);
                character.m_name = "Big Bones";
            }

            MonsterAI ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.SetFollowTarget(owner.gameObject);
                ai.MakeTame();
            }

            PetService.Remember(mark);
            ZDO zdo = Zdo(go.transform);
            if (zdo != null)
            {
                zdo.Set(PetService.OwnerKey, ownerId);
                zdo.Set(Key, true);
                if (ZNet.instance != null)
                {
                    zdo.Set(RoyalTrumpet.BornKey, (float)ZNet.instance.GetTimeSeconds());
                }
                zdo.Set("vc_size", Size);
                zdo.Set(ZDOVars.s_tamedName, "Big Bones");
                zdo.Set(ZDOVars.s_overrideHoverName, "Big Bones");
            }

            go.transform.localScale = mark.BaseScale * Size;
            PetService.TinyBonesSword(go);
            BigBonesBody body = go.AddComponent<BigBonesBody>();
            body.OwnerId = ownerId;
            WriteCooldown(go.transform, body, false);
            EffectVisuals.Flash(go.transform.position, "slash", 5f);
        }

        private static Player FindPlayer(long id)
        {
            foreach (Player p in Player.GetAllPlayers())
            {
                if (p != null && p.GetPlayerID() == id)
                {
                    return p;
                }
            }

            return null;
        }

        private static bool Server()
        {
            return ZNet.instance != null && ZNet.instance.IsServer();
        }

        /// <summary>
        /// Writes whether this Necromancer's Pain Distribution or Blood Tether is on their Big Bones, where the server can read it.
        /// </summary>
        /// <param name="player">The local player.</param>
        public static void Publish(Player player)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }

            ZDO zdo = Zdo(player);
            if (zdo == null || !zdo.IsOwner())
            {
                return;
            }

            bool pain = Is(PainDistribution.Linked(player));
            bool tether = BloodTether.OnBigBones(player);
            if (zdo.GetBool(PainKey, false) != pain)
            {
                zdo.Set(PainKey, pain);
            }

            if (zdo.GetBool(TetherKey, false) != tether)
            {
                zdo.Set(TetherKey, tether);
            }
        }

        private static bool OwnerFlag(long ownerId, string key)
        {
            Player owner = FindPlayer(ownerId);
            ZDO zdo = owner != null ? Zdo(owner) : null;
            if (zdo != null && zdo.GetBool(key, false))
            {
                return true;
            }

            // The host's own Necromancer keeps the link in memory even before it is written.
            if (owner != null && owner == Player.m_localPlayer)
            {
                return key == PainKey ? Is(PainDistribution.Linked(owner)) : BloodTether.OnBigBones(owner);
            }

            return false;
        }

        private static List<PetMark> AllMarks()
        {
            return new List<PetMark>(Object.FindObjectsOfType<PetMark>());
        }

        private static bool Alive(PetMark mark)
        {
            Character c = mark != null ? mark.GetComponent<Character>() : null;
            return c != null && !c.IsDead();
        }

        private static bool IsTiny(PetMark mark)
        {
            if (mark == null)
            {
                return false;
            }

            if (mark.Look == PetService.TinyLook)
            {
                return true;
            }

            ZDO zdo = Zdo(mark);
            return zdo != null && zdo.GetFloat(PetService.TinyDamageKey, 0f) > 0f;
        }

        /// <summary>A Tiny Bones of this Necromancer died: each of their living Big Bones heals.</summary>
        /// <param name="tiny">The Tiny Bones that died.</param>
        internal static void TinyDied(PetMark tiny)
        {
            if (!Server() || tiny == null)
            {
                return;
            }

            foreach (PetMark mark in AllMarks())
            {
                if (mark == null || mark.Look != Look || mark.OwnerId != tiny.OwnerId || mark == tiny || !Alive(mark))
                {
                    continue;
                }

                Character big = mark.GetComponent<Character>();
                float share = OwnerFlag(mark.OwnerId, TetherKey) ? 0.03f : 0.02f;
                big.Heal(big.GetMaxHealth() * share, true);
                EffectVisuals.Flash(big.transform.position, "heal", 4f);
            }
        }

        private static int CountCalled(long ownerId)
        {
            int n = 0;
            foreach (PetMark mark in AllMarks())
            {
                if (mark != null && mark.OwnerId == ownerId && IsTiny(mark) && Alive(mark))
                {
                    ZDO zdo = Zdo(mark);
                    if (zdo != null && zdo.GetBool(CalledKey, false))
                    {
                        n++;
                    }
                }
            }

            return n;
        }

        private static void CallTiny(Character big, Player owner, long ownerId)
        {
            if (ZNetScene.instance == null || owner == null)
            {
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(PetService.TinyPrefab);
            if (prefab == null)
            {
                return;
            }

            int room = MaxCalled - CountCalled(ownerId);
            int want = Mathf.Min(5, room);
            for (int i = 0; i < want; i++)
            {
                Vector2 circle = Random.insideUnitCircle.normalized * Random.Range(1.5f, 3f);
                Vector3 pos = big.transform.position + new Vector3(circle.x, 0.5f, circle.y);
                GameObject go = Object.Instantiate(prefab, pos, big.transform.rotation);
                PetMark mark = go.AddComponent<PetMark>();
                mark.OwnerId = ownerId;
                mark.Slot = PetService.TinySlot;
                mark.Element = "pierce";
                mark.PrefabName = PetService.TinyPrefab;
                mark.Look = PetService.TinyLook;
                mark.BaseScale = go.transform.localScale;
                Character character = go.GetComponent<Character>();
                if (character != null)
                {
                    mark.BaseHealth = character.GetMaxHealth();
                    mark.AppliedLevel = Progress.GetLevel(owner);
                    mark.AppliedSkill = NecroFormula.HealthScale(owner);
                    float health = Mathf.Max(1f, mark.BaseHealth * mark.AppliedSkill);
                    character.m_faction = Character.Faction.Players;
                    character.SetTamed(true);
                    character.SetMaxHealth(health);
                    character.SetHealth(health);
                    character.m_name = "Tiny Bones";
                }

                MonsterAI ai = go.GetComponent<MonsterAI>();
                if (ai != null)
                {
                    ai.SetFollowTarget(owner.gameObject);
                    ai.MakeTame();
                }

                go.transform.localScale = mark.BaseScale * 0.5f;
                ZDO zdo = Zdo(go.transform);
                if (zdo != null)
                {
                    zdo.Set(PetService.OwnerKey, ownerId);
                    zdo.Set("vc_size", 0.5f);
                    zdo.Set(PetService.TinyDamageKey, NecroFormula.DamageScale(owner));
                    zdo.Set(CalledKey, true);
                    zdo.Set(ZDOVars.s_tamedName, "Tiny Bones");
                    zdo.Set(ZDOVars.s_overrideHoverName, "Tiny Bones");
                }

                PetService.TinyBonesSword(go);
                TinyReach.Attach(go);
                EffectVisuals.Flash(pos, "pierce", 3f);
            }
        }

        /// <summary>Server tick for one Big Bones: keeps its health current and calls Tiny Bones in combat.</summary>
        /// <param name="body">The Big Bones.</param>
        /// <param name="dt">Seconds since the last tick.</param>
        internal static void Tick(BigBonesBody body, float dt)
        {
            if (!Server() || body == null)
            {
                return;
            }

            Character big = body.GetComponent<Character>();
            if (big == null || big.IsDead())
            {
                return;
            }

            Player owner = FindPlayer(body.OwnerId);
            if (owner != null)
            {
                float want = Health(owner);
                if (Mathf.Abs(big.GetMaxHealth() - want) > 0.5f)
                {
                    float ratio = big.GetHealth() / Mathf.Max(1f, big.GetMaxHealth());
                    big.SetMaxHealth(want);
                    big.SetHealth(Mathf.Max(1f, want * ratio));
                }
            }

            MonsterAI ai = body.GetComponent<MonsterAI>();
            bool fighting = ai != null && (ai.IsAlerted() || ai.GetTargetCreature() != null);
            if (!fighting || (owner != null && DownedBody.Active(owner)))
            {
                WriteCooldown(big.transform, body, false);
                return;
            }

            body.Combat += dt;
            if (body.Combat >= CallSeconds)
            {
                body.Combat -= CallSeconds;
                CallTiny(big, owner, body.OwnerId);
            }

            WriteCooldown(big.transform, body, true);
        }

        // The server shares the Tiny Bones call timer on Big Bones' ZDO so the owner's HUD can show it.
        private static void WriteCooldown(Component big, BigBonesBody body, bool fighting)
        {
            ZDO zdo = Zdo(big);
            if (zdo == null || body == null)
            {
                return;
            }

            float left = Mathf.Clamp(CallSeconds - body.Combat, 0f, CallSeconds);
            if (Mathf.Abs(zdo.GetFloat(CoolKey, -1f) - left) > 0.01f)
            {
                zdo.Set(CoolKey, left);
            }

            if (zdo.GetBool(FightKey, false) != fighting)
            {
                zdo.Set(FightKey, fighting);
            }

            zdo.Set(StampKey, Time.time);
        }

        /// <summary>
        /// Shows the Tiny Bones summon cooldown as a passive status row while the local Necromancer's Big Bones is alive.
        /// The number counts down only while Big Bones is in combat, matching the server timer, and the row goes away when Big Bones dies or is dismissed.
        /// </summary>
        /// <param name="player">The local player.</param>
        public static void ShowCooldown(Player player)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }

            ZDO zdo = null;
            if (!player.IsDead() && ClassSave.GetClassId(player) == "necromancer")
            {
                zdo = FindOwnBigBones(player.GetPlayerID());
            }

            if (zdo == null)
            {
                shownZdo = null;
                if (Statuses.Has(player, CooldownStatus))
                {
                    Statuses.Clear(player, CooldownStatus);
                }

                return;
            }

            float left = Mathf.Clamp(zdo.GetFloat(CoolKey, CallSeconds), 0f, CallSeconds);
            bool fighting = zdo.GetBool(FightKey, false);
            float stamp = zdo.GetFloat(StampKey, 0f);
            if (zdo != shownZdo || fighting != shownFight || Mathf.Abs(stamp - shownStamp) > 0.0001f || Mathf.Abs(left - shownLeft) > 0.01f)
            {
                shownZdo = zdo;
                shownLeft = left;
                shownFight = fighting;
                shownStamp = stamp;
                shownAt = Time.time;
            }

            float display = shownFight ? Mathf.Max(0f, shownLeft - (Time.time - shownAt)) : shownLeft;
            string text = display > 0.05f ? StatusEffect.GetTimeString(display) : string.Empty;
            SkillDef skill = SkillMath.Best(player, "pet2");
            Sprite icon = skill != null && skill.Name == "Big Bones" ? SkillIcons.StatusSprite(skill) : null;
            Statuses.Apply(player, CooldownStatus, "army", KeepSeconds, 1f, icon, "Tiny Bones Summon", false, row => row.IconText = text);
        }

        private static ZDO FindOwnBigBones(long ownerId)
        {
            foreach (Character c in Character.GetAllCharacters())
            {
                if (c == null || c is Player || c.IsDead() || !Is(c))
                {
                    continue;
                }

                ZDO zdo = Zdo(c);
                if (zdo != null && zdo.GetLong(PetService.OwnerKey, 0L) == ownerId)
                {
                    return zdo;
                }
            }

            return null;
        }

        /// <summary>Sets a Big Bones swing to its formula damage, all slash.</summary>
        /// <param name="hit">The hit from Big Bones.</param>
        /// <param name="mark">Its pet mark.</param>
        internal static void Strike(HitData hit, PetMark mark)
        {
            Player owner = FindPlayer(mark.OwnerId);
            float damage = Damage(owner);
            hit.m_damage = new HitData.DamageTypes { m_slash = damage };
        }

        /// <summary>
        /// Pain Distribution on Big Bones: a hit over 5% of its max health goes to a random living Tiny Bones instead.
        /// </summary>
        /// <param name="victim">The creature hit.</param>
        /// <param name="hit">The hit.</param>
        internal static void Redirect(Character victim, HitData hit)
        {
            if (victim == null || hit == null || hit.m_statusEffectHash == RedirectMark || !Is(victim) || victim.IsDead())
            {
                return;
            }

            PetMark mark = victim.GetComponent<PetMark>();
            if (mark == null || !OwnerFlag(mark.OwnerId, PainKey))
            {
                return;
            }

            float total = hit.GetTotalDamage();
            if (total <= victim.GetMaxHealth() * 0.05f)
            {
                return;
            }

            List<Character> tiny = new List<Character>();
            foreach (PetMark other in AllMarks())
            {
                if (other != null && other.OwnerId == mark.OwnerId && IsTiny(other) && Alive(other))
                {
                    tiny.Add(other.GetComponent<Character>());
                }
            }

            if (tiny.Count == 0)
            {
                return;
            }

            Character taker = tiny[Random.Range(0, tiny.Count)];
            HitData copy = hit.Clone();
            copy.m_statusEffectHash = RedirectMark;
            hit.m_damage = new HitData.DamageTypes();
            taker.Damage(copy);
            EffectVisuals.Flash(taker.transform.position, "violet", 3f);
        }

        /// <summary>Dresses Big Bones on every client that draws it: plate armor, crown, and a huge sword.</summary>
        internal static void Sweep()
        {
            foreach (Character c in Character.GetAllCharacters())
            {
                if (c == null || c is Player || c.GetComponent<BigBonesDress>() != null || !Is(c))
                {
                    continue;
                }

                c.gameObject.AddComponent<BigBonesDress>();
                TinyReach.AttachBig(c.gameObject);
            }
        }
    }

    /// <summary>Server-side combat timer for Big Bones.</summary>
    public sealed class BigBonesBody : MonoBehaviour
    {
        /// <summary>The Necromancer who summoned it.</summary>
        public long OwnerId;
        /// <summary>Seconds spent in combat since the last Tiny Bones call.</summary>
        public float Combat;

        private float wait;

        private void Update()
        {
            wait += Time.deltaTime;
            if (wait < 0.5f)
            {
                return;
            }

            BigBones.Tick(this, wait);
            wait = 0f;
        }
    }

    /// <summary>Lifts Big Bones' nametag and health bar above his head and crown.</summary>
    [HarmonyPatch(typeof(Character), nameof(Character.GetTopPoint))]
    public static class BigBonesTopPatch
    {
        /// <summary>
        /// The game adds half the body's height without its scale, which puts the top of a doubled body in its chest.
        /// </summary>
        /// <param name="__instance">The creature asked about.</param>
        /// <param name="__result">The point the game hangs the nametag and health bar on.</param>
        public static void Postfix(Character __instance, ref Vector3 __result)
        {
            if (__instance is Player || !BigBones.Is(__instance))
            {
                return;
            }

            CapsuleCollider body = __instance.GetComponent<CapsuleCollider>();
            if (body != null)
            {
                Transform root = __instance.transform;
                float head = root.position.y + ((body.center.y + (body.height * 0.5f)) * root.lossyScale.y);
                __result.y = Mathf.Max(__result.y, head + 0.5f);
            }

            BigBonesDress dress = __instance.GetComponent<BigBonesDress>();
            if (dress != null)
            {
                __result.y = Mathf.Max(__result.y, dress.CrownTop + 0.3f);
            }
        }
    }

    /// <summary>Redirects big hits off Big Bones while Pain Distribution is on it.</summary>
    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    public static class BigBonesDamagePatch
    {
        /// <summary>Moves a big hit onto a Tiny Bones when Pain Distribution is on Big Bones.</summary>
        /// <param name="__instance">The creature being hit.</param>
        /// <param name="hit">The hit.</param>
        public static void Prefix(Character __instance, HitData hit)
        {
            BigBones.Redirect(__instance, hit);
        }
    }
}
