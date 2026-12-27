using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Ties the magician's and wizard's elemental spells to the vanilla Elemental Magic skill and trains that skill from elemental damage.
    /// </summary>
    public static class ElementalSkill
    {
        /// <summary>
        /// The smallest share of a level value a low skill keeps.
        /// </summary>
        public const float Floor = 0.1f;

        private const string FactorKey = "vc_elem";
        private const string XpRpc = "VC_ElementalXp";

        /// <summary>
        /// The share of a level value this player's Elemental Magic keeps: skill 100 is 1, and skill 10 or less is 0.1.
        /// Skills only exist on their owner's client, so another player is read from the value that client published.
        /// </summary>
        /// <param name="player">The magician. Null is 1, so an empty tooltip shows the catalog number.</param>
        /// <returns>A multiplier from 0.1 to 1.</returns>
        public static float Factor(Player player)
        {
            if (player == null)
            {
                return 1f;
            }

            if (player == Player.m_localPlayer && player.GetSkills() != null)
            {
                return Mathf.Clamp(player.GetSkills().GetSkillLevel(Skills.SkillType.ElementalMagic) / 100f, Floor, 1f);
            }

            ZNetView view = GameRefs.View(player);
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo == null ? Floor : Mathf.Clamp(zdo.GetFloat(FactorKey, Floor), Floor, 1f);
        }

        /// <summary>
        /// The multiplier for one spell row. Magician bolts, projection, sacrifice, and elementals follow Elemental Magic,
        /// as do the wizard's earth, frost, lightning, and fire spells.
        /// </summary>
        /// <param name="player">The caster.</param>
        /// <param name="skill">The row being measured.</param>
        /// <returns>The Elemental Magic multiplier, or 1 for every other row.</returns>
        public static float For(Player player, SkillDef skill)
        {
            if (skill == null)
            {
                return 1f;
            }

            if (skill.ClassId == "wizard")
            {
                return WizardElemental(skill) ? Factor(player) : 1f;
            }

            if (skill.ClassId != "magician")
            {
                return 1f;
            }

            string op = skill.Op;
            return op == "bolt" || op == "manifest" || op == "explode" || op == "pet" ? Factor(player) : 1f;
        }

        // Hex is not an element, so it stays on level alone.
        private static bool WizardElemental(SkillDef skill)
        {
            if (skill.Op == "triad" || skill.Op == "storm" || skill.Button == "earthbolt" || skill.Button == "earthgrasp")
            {
                return true;
            }

            if (skill.Op != "bolt" && skill.Op != "burst" && skill.Op != "beam")
            {
                return false;
            }

            string arg = skill.Arg ?? string.Empty;
            return arg.IndexOf("fire") >= 0 || arg.IndexOf("frost") >= 0 || arg.IndexOf("lightning") >= 0;
        }

        /// <summary>
        /// Writes the local player's multiplier where the host can read it for that player's elemental.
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

            float factor = Factor(player);
            if (Mathf.Abs(zdo.GetFloat(FactorKey, -1f) - factor) > 0.0001f)
            {
                zdo.Set(FactorKey, factor);
            }
        }

        /// <summary>
        /// Registers the message that tells a caster's client to train Elemental Magic.
        /// </summary>
        public static void Register()
        {
            ZRoutedRpc.instance.Register<long>(XpRpc, OnXp);
        }

        /// <summary>
        /// Finds the magician or wizard behind a hit that is about to land and trains their Elemental Magic.
        /// Runs on the client that owns the creature being hit, which sees every hit on it.
        /// </summary>
        /// <param name="victim">The creature being hit.</param>
        /// <param name="hit">The hit about to be applied.</param>
        public static void NoteHit(Character victim, HitData hit)
        {
            if (victim == null || hit == null || victim.IsPlayer() || victim.IsTamed() || ZDOMan.instance == null || hit.m_attacker.IsNone())
            {
                return;
            }

            if (hit.m_statusEffectHash == EffectVisuals.ConcentrationHitHash && GameRefs.IsTrainingDummy(victim))
            {
                return;
            }

            ZNetView view = GameRefs.View(victim);
            if (view == null || !view.IsValid() || !view.IsOwner() || victim.IsDead() || victim.GetHealth() <= 0f || !Lands(victim, hit))
            {
                return;
            }

            ZDO attacker = ZDOMan.instance.GetZDO(hit.m_attacker);
            if (attacker == null)
            {
                return;
            }

            // Every hit from a magician's elemental trains its owner, whatever the damage type.
            long owner = attacker.GetLong(PetService.OwnerKey, 0L);
            if (owner == 0L)
            {
                // A vanilla Elemental Magic weapon already trains the skill itself.
                bool elemental = EffectVisuals.IsClassHit(hit.m_statusEffectHash) || hit.m_damage.m_fire + hit.m_damage.m_frost + hit.m_damage.m_lightning > 0f;
                if (!elemental || hit.m_skill == Skills.SkillType.ElementalMagic)
                {
                    return;
                }

                owner = attacker.GetLong(ZDOVars.s_playerID, 0L);
            }

            if (owner == 0L)
            {
                return;
            }

            if (Player.m_localPlayer != null && Player.m_localPlayer.GetPlayerID() == owner)
            {
                Train(Player.m_localPlayer);
            }
            else if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, XpRpc, owner);
            }
        }

        internal static bool Lands(Character victim, HitData hit)
        {
            HitData.DamageTypes damage = hit.m_damage;
            if (damage.m_damage + damage.m_blunt + damage.m_slash + damage.m_pierce > 0f)
            {
                return true;
            }

            return Part(victim, "fire", damage.m_fire) || Part(victim, "frost", damage.m_frost) || Part(victim, "lightning", damage.m_lightning) || Part(victim, "poison", damage.m_poison) || Part(victim, "spirit", damage.m_spirit);
        }

        private static bool Part(Character victim, string element, float amount)
        {
            return amount > 0f && EffectVisuals.ElementFactor(victim, element) > 0f;
        }

        private static void OnXp(long sender, long playerId)
        {
            Player player = Player.m_localPlayer;
            if (player != null && player.GetPlayerID() == playerId)
            {
                Train(player);
            }
        }

        private static void Train(Player player)
        {
            string classId = ClassSave.GetClassId(player);
            if (classId == "magician" || classId == "wizard")
            {
                player.RaiseSkill(Skills.SkillType.ElementalMagic, 1f);
            }
        }
    }

    /// <summary>
    /// Watches hits where they are applied, so direct hits, spells, and elementals all count.
    /// </summary>
    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    public static class ElementalXpPatch
    {
        /// <summary>
        /// Trains Elemental Magic before the game splits the hit into damage over time.
        /// </summary>
        /// <param name="__instance">The character being hit.</param>
        /// <param name="hit">The incoming hit.</param>
        public static void Prefix(Character __instance, HitData hit)
        {
            ElementalSkill.NoteHit(__instance, hit);
        }
    }
}
