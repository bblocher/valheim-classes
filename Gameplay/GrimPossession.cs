using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// A creature reanimated by Grim Possesion. It fights for the caster and loses 1% of its max health each second.
    /// </summary>
    public class GrimShade : MonoBehaviour
    {
        public long OwnerId;
        public float DamageScale = 1f;
    }

    /// <summary>
    /// Grim Possesion: while the concentration spell is up, a creature that dies within 10 m of the caster
    /// is reanimated as a friendly unit and loses 1% of its max health each second.
    /// </summary>
    public static class GrimPossession
    {
        private const float Range = 10f;
        private const float MeterAdd = 60f;
        private static readonly HashSet<long> active = new HashSet<long>();
        private static readonly Dictionary<long, ValheimClasses.Catalog.SkillDef> skills = new Dictionary<long, ValheimClasses.Catalog.SkillDef>();
        private static readonly List<GrimShade> shades = new List<GrimShade>();
        private static readonly Dictionary<long, System.Action> ends = new Dictionary<long, System.Action>();

        /// <summary>
        /// True while this player has Grim Possesion up.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True when Grim Possesion is active.</returns>
        public static bool IsActive(Player player)
        {
            return player != null && active.Contains(player.GetPlayerID());
        }

        /// <summary>
        /// Starts Grim Possesion for this player and adds 40 to the concentration meter.
        /// </summary>
        /// <param name="player">The necromancer who cast Grim Possesion.</param>
        /// <param name="skill">The Grim Possesion skill.</param>
        public static void Begin(Player player, ValheimClasses.Catalog.SkillDef skill)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            if (active.Contains(id))
            {
                EffectVisuals.Say(player, "Grim Possesion.");
                return;
            }

            active.Add(id);
            skills[id] = skill;
            Statuses.FromSkill(player, "vc_grim", "grim", 99999f, 1f, skill, false);
            System.Action end = delegate
            {
                EndEffect(player, id);
            };
            ends[id] = end;
            Concentration.Remember(player, "vc_grim", end, MeterAdd);
            EffectVisuals.Say(player, "Grim Possesion.");
        }


        /// <summary>
        /// Ends Grim Possesion when it is already active, removes its concentration entry, and starts its cooldown.
        /// </summary>
        /// <param name="player">The necromancer who cast Grim Possesion again while it was up.</param>
        /// <returns>True when Grim Possesion was active and was cancelled.</returns>
        public static bool Cancel(Player player)
        {
            if (!IsActive(player))
            {
                return false;
            }

            long id = player.GetPlayerID();
            System.Action end;
            if (!ends.TryGetValue(id, out end) || end == null || !Concentration.Release(player, end))
            {
                EndEffect(player, id);
            }

            ends.Remove(id);
            EffectVisuals.Say(player, "Grim Possesion ends.");
            return true;
        }

        /// <summary>
        /// Starts the Grim Possesion cooldown if the effect is still marked active after concentration has ended.
        /// </summary>
        /// <param name="player">The local necromancer to check.</param>
        public static void SyncCooldown(Player player)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            if (!active.Contains(id))
            {
                return;
            }

            if (Concentration.Holding(player, "vc_grim"))
            {
                return;
            }

            EndEffect(player, id);
        }

        private static void EndEffect(Player player, long id)
        {
            if (!active.Contains(id))
            {
                return;
            }

            active.Remove(id);
            ends.Remove(id);
            ValheimClasses.Catalog.SkillDef cast;
            skills.TryGetValue(id, out cast);
            skills.Remove(id);
            if (player != null)
            {
                Statuses.Clear(player, "vc_grim");
            }

            SkillCast.StartGrimCooldown(player, cast);
        }

        /// <summary>
        /// Reanimates a creature that died while a nearby caster has Grim Possesion up.
        /// </summary>
        /// <param name="dead">The creature that just died.</param>
        public static void OnDeath(Character dead)
        {
            if (dead == null || dead is Player || ZNetScene.instance == null)
            {
                return;
            }

            if (dead.GetComponent<GrimShade>() != null || dead.IsBoss())
            {
                return;
            }

            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            string prefabName = dead.gameObject.name;
            int cut = prefabName.IndexOf('(');
            if (cut > 0)
            {
                prefabName = prefabName.Substring(0, cut);
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (prefab == null)
            {
                return;
            }

            Vector3 at = dead.transform.position;
            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player == null || player.IsDead() || !active.Contains(player.GetPlayerID()))
                {
                    continue;
                }

                if (Vector3.Distance(player.transform.position, at) > Range)
                {
                    continue;
                }

                Raise(player, prefab, dead, at);
            }
        }

        /// <summary>
        /// Removes 1% of max health from each reanimated unit, once a second.
        /// </summary>
        public static void Tick()
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            for (int i = shades.Count - 1; i >= 0; i--)
            {
                GrimShade shade = shades[i];
                if (shade == null)
                {
                    shades.RemoveAt(i);
                    continue;
                }

                Character character = shade.GetComponent<Character>();
                if (character == null || character.IsDead())
                {
                    shades.RemoveAt(i);
                    continue;
                }

                float loss = character.GetMaxHealth() * 0.01f;
                float next = character.GetHealth() - loss;
                if (next <= 0f)
                {
                    shades.RemoveAt(i);
                    character.SetHealth(0f);
                    HitData hit = new HitData();
                    hit.m_damage.m_damage = 99999f;
                    character.Damage(hit);
                    continue;
                }

                character.SetHealth(next);
            }
        }

        private static void Raise(Player owner, GameObject prefab, Character dead, Vector3 at)
        {
            GameObject go = Object.Instantiate(prefab, at, dead.transform.rotation);
            Character character = go.GetComponent<Character>();
            if (character == null)
            {
                Object.Destroy(go);
                return;
            }

            character.m_faction = Character.Faction.Players;
            character.SetTamed(true);
            float blood = BloodMagic(owner);
            float healthScale = 0.5f + blood;
            float damageScale = 0.75f + (blood * 0.5f);
            float hp = Mathf.Max(1f, dead.GetMaxHealth() * healthScale);
            character.SetMaxHealth(hp);
            character.SetHealth(hp);

            MonsterAI ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.SetFollowTarget(owner.gameObject);
                ai.MakeTame();
            }

            GrimShade shade = go.AddComponent<GrimShade>();
            shade.OwnerId = owner.GetPlayerID();
            shade.DamageScale = damageScale;
            shades.Add(shade);
        }

        /// <summary>Blood magic level as a share of 100, or 0.5 when it cannot be read.</summary>
        /// <param name="owner">The player to read.</param>
        /// <returns>A value from 0 to 1.</returns>
        internal static float BloodMagic(Player owner)
        {
            if (owner == null || owner.GetSkills() == null)
            {
                return 0.5f;
            }

            float level = owner.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic);
            return Mathf.Clamp01(level / 100f);
        }

    }
}
