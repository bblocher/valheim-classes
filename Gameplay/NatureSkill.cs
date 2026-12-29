using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Druid's Nature skill in the vanilla Skills panel. It is saved with the character's other skills.
    /// The Druid's weapons, spells, and Nature Spirit train it, and every Druid number that grows with class level also grows with it.
    /// </summary>
    public static class NatureSkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.nature";
        private const string LevelKey = "vc_nature";
        private const string XpRpc = "VC_NatureXp";

        // Experience for one hit, where 1 is what a weapon hit gives its own skill.
        private const float HitExperience = 1f;
        private const float PetExperience = 0.5f;
        private const float TickExperience = 0.25f;

        // Many targets ticking at once cannot train faster than this.
        private const float ExperiencePerSecond = 1.5f;
        private const float ExperienceBurst = 3f;

        private static Skills.SkillType type = Skills.SkillType.None;
        /// <summary>The vanilla skill type Jotunn assigned to this custom skill, or None before it is registered.</summary>
        internal static Skills.SkillType SkillType
        {
            get { return type; }
        }

        private static bool registered;
        private static float budget = ExperienceBurst;
        private static float budgetTime;

        /// <summary>
        /// Adds the Nature skill once. Call it when the plugin starts.
        /// </summary>
        public static void Register()
        {
            if (registered)
            {
                return;
            }

            registered = true;
            SkillConfig config = new SkillConfig();
            config.Identifier = Identifier;
            config.Name = "Nature";
            config.Description = "Grows as a Druid's strikes and spells hurt foes. It strengthens Druid skills.";
            config.IncreaseStep = 1f;
            foreach (SkillDef row in SkillCatalog.ForClass("druid"))
            {
                if (row.Button == "nature")
                {
                    Sprite icon = SkillIcons.SpriteFor(row);
                    if (icon != null)
                    {
                        config.Icon = icon;
                    }

                    break;
                }
            }

            type = SkillManager.Instance.AddSkill(config);
        }

        /// <summary>
        /// The player's Nature skill level. Skills only exist on their owner's client, so another player is read from the value that client published.
        /// </summary>
        /// <param name="player">The player whose skill is read. Null reads as 0.</param>
        /// <returns>The level, from 0 to 100.</returns>
        public static float Level(Player player)
        {
            if (player == null)
            {
                return 0f;
            }

            if (player == Player.m_localPlayer)
            {
                return type == Skills.SkillType.None || player.GetSkills() == null ? 0f : Mathf.Clamp(player.GetSkills().GetSkillLevel(type), 0f, 100f);
            }

            ZNetView view = GameRefs.View(player);
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo == null ? 0f : Mathf.Clamp(zdo.GetFloat(LevelKey, 0f), 0f, 100f);
        }

        /// <summary>
        /// The multiplier Nature puts on a Druid number that grows with class level: 1 at skill 0 and 1.5 at skill 100.
        /// </summary>
        /// <param name="player">The caster. Null, or any other class, is 1.</param>
        /// <returns>A multiplier from 1 to 1.5.</returns>
        public static float Factor(Player player)
        {
            return IsDruid(player) ? 1f + (Level(player) / 200f) : 1f;
        }

        /// <summary>
        /// The multiplier Nature puts on how long Creeping Vines and Entangle last: 1 at skill 0 and 4/3 at skill 100,
        /// which takes their level 80 length from three times to four times the starting length.
        /// </summary>
        /// <param name="player">The caster. Null, or any other class, is 1.</param>
        /// <returns>A multiplier from 1 to 4/3.</returns>
        public static float DurationFactor(Player player)
        {
            return IsDruid(player) ? 1f + (Level(player) / 300f) : 1f;
        }

        /// <summary>
        /// Writes the local player's Nature level where other clients and the host can read it.
        /// </summary>
        /// <param name="player">The local player, or null before one exists.</param>
        public static void Publish(Player player)
        {
            if (player == null || player != Player.m_localPlayer || player.GetSkills() == null)
            {
                return;
            }

            ZNetView view = GameRefs.View(player);
            ZDO zdo = view != null && view.IsValid() && view.IsOwner() ? view.GetZDO() : null;
            if (zdo == null)
            {
                return;
            }

            float level = Level(player);
            if (Mathf.Abs(zdo.GetFloat(LevelKey, -1f) - level) > 0.01f)
            {
                zdo.Set(LevelKey, level);
            }
        }

        /// <summary>
        /// Registers the message that tells a Druid's client to train Nature.
        /// </summary>
        /// <param name="rpc">The message router of the world just joined.</param>
        public static void Register(ZRoutedRpc rpc)
        {
            rpc.Register<long, float>(XpRpc, OnXp);
        }

        /// <summary>
        /// Trains Nature for a hit from a player or a player's companion. The receiving client ignores it unless it is a Druid.
        /// </summary>
        /// <param name="victim">The foe being hit, on the client that owns it.</param>
        /// <param name="hit">The incoming hit.</param>
        public static void NoteHit(Character victim, HitData hit)
        {
            if (!Trains(victim) || hit == null || hit.m_attacker.IsNone() || ZDOMan.instance == null || !ElementalSkill.Lands(victim, hit))
            {
                return;
            }

            if (hit.m_statusEffectHash == EffectVisuals.ConcentrationHitHash && GameRefs.IsTrainingDummy(victim))
            {
                return;
            }

            ZDO attacker = ZDOMan.instance.GetZDO(hit.m_attacker);
            if (attacker == null)
            {
                return;
            }

            long owner = attacker.GetLong(PetService.OwnerKey, 0L);
            if (owner != 0L)
            {
                Grant(owner, PetExperience);
                return;
            }

            Grant(attacker.GetLong(ZDOVars.s_playerID, 0L), HitExperience);
        }

        /// <summary>
        /// Trains Nature for one damage tick. Ticks carry no attacker, so the status says who cast it.
        /// </summary>
        /// <param name="victim">The foe taking the tick.</param>
        /// <param name="element">The damage element of the tick.</param>
        /// <param name="casterId">The player who applied the damage over time.</param>
        public static void NoteTick(Character victim, string element, long casterId)
        {
            if (Trains(victim) && EffectVisuals.ElementFactor(victim, element) > 0f)
            {
                Grant(casterId, TickExperience);
            }
        }

        private static bool Trains(Character victim)
        {
            if (victim == null || victim.IsPlayer() || victim.IsTamed() || victim.IsDead() || victim.GetHealth() <= 0f
                || victim.GetFaction() == Character.Faction.Players || CrowSwarm.IsCrow(victim))
            {
                return false;
            }

            ZNetView view = GameRefs.View(victim);
            return view != null && view.IsValid() && view.IsOwner();
        }

        private static bool IsDruid(Player player)
        {
            return player != null && ClassSave.GetClassId(player) == "druid";
        }

        private static void Grant(long playerId, float amount)
        {
            if (playerId == 0L)
            {
                return;
            }

            if (Player.m_localPlayer != null && Player.m_localPlayer.GetPlayerID() == playerId)
            {
                Train(Player.m_localPlayer, amount);
            }
            else if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, XpRpc, playerId, amount);
            }
        }

        private static void OnXp(long sender, long playerId, float amount)
        {
            Player player = Player.m_localPlayer;
            if (player != null && player.GetPlayerID() == playerId)
            {
                Train(player, amount);
            }
        }

        private static void Train(Player player, float amount)
        {
            if (type == Skills.SkillType.None || !IsDruid(player))
            {
                return;
            }

            budget = Mathf.Min(ExperienceBurst, budget + ((Time.time - budgetTime) * ExperiencePerSecond));
            budgetTime = Time.time;
            float gain = Mathf.Min(amount, budget);
            if (gain <= 0f)
            {
                return;
            }

            budget -= gain;
            player.RaiseSkill(type, gain);
        }
    }

    /// <summary>
    /// Watches hits where they are applied, so weapon hits, spells, Thorns, and companions all train Nature.
    /// </summary>
    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    public static class NatureXpPatch
    {
        /// <summary>
        /// Trains Nature before the game splits the hit into damage over time.
        /// </summary>
        /// <param name="__instance">The character being hit.</param>
        /// <param name="hit">The incoming hit.</param>
        public static void Prefix(Character __instance, HitData hit)
        {
            NatureSkill.NoteHit(__instance, hit);
        }
    }
}
