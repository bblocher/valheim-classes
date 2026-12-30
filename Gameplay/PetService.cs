using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Marks a summoned creature and keeps it beside its owner.
    /// </summary>
    public class PetMark : MonoBehaviour
    {
        public long OwnerId;
        public float Bonus;
        public float BaseHealth;
        public float BaseBonus;
        public int AppliedLevel;
        public float AppliedSkill = 1f;
        public string Element = "blunt";
        public bool Bleed;
        public bool Elite;
        // Pack Fusion strength for the alpha wolf; 0 for every other pet.
        public float Fused;
        public bool AppliedWeak;
        // Charisma share already folded into a Beastlord companion's health; 1 until it is applied.
        public float AppliedCha = 1f;
        public int Slot;
        public string PrefabName = string.Empty;
        public string Look = string.Empty;
        public Vector3 BaseScale;

        private void OnDestroy()
        {
            Character self = GetComponent<Character>();
            if (self == null || !self.IsDead())
            {
                return;
            }

            Player owner = null;
            if (GameRefs.Players != null)
            {
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    if (GameRefs.Players[i] != null && GameRefs.Players[i].GetPlayerID() == OwnerId)
                    {
                        owner = GameRefs.Players[i];
                        break;
                    }
                }
            }

            if (owner == null)
            {
                return;
            }

            PetMark dying = GetComponent<PetMark>();
            if (dying != null && dying.Look == PetService.TinyLook)
            {
                BigBones.TinyDied(dying);
            }

            // Spirit Bond answers the Warder's pack, not the Asksvin or the Lox.
            float heal = SkillMath.Stat(owner, "petDeath");
            if (heal > 0f && !BeastCompanions.IsBeast(GetComponent<PetMark>()))
            {
                owner.Heal(heal, true);
                List<Character> near = new List<Character>();
                Character.GetCharactersInRange(transform.position, 6f, near);
                for (int i = 0; i < near.Count; i++)
                {
                    Character foe = near[i];
                    if (foe == null || foe == self || foe.IsDead() || foe is Player || foe.IsTamed())
                    {
                        continue;
                    }

                    EffectVisuals.Hit(foe, owner, "spirit", heal, false);
                }

                EffectVisuals.Flash(transform.position, "spirit", 6f);
            }

            PetService.NotePackDeath(GetComponent<PetMark>());
            PetService.OnCompanionDied(owner);
        }
    }

    /// <summary>
    /// Gives Tiny Bones its gear itself, so the Meadows skeleton's random bow, shield, or other weapon never appears.
    /// </summary>
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.GiveDefaultItems))]
    public static class TinyBonesGearPatch
    {
        /// <summary>
        /// Replaces the random skeleton gear with the single skeleton sword on Tiny Bones.
        /// </summary>
        /// <param name="__instance">The creature receiving its default gear.</param>
        /// <returns>False for Tiny Bones, which gets only the sword.</returns>
        public static bool Prefix(Humanoid __instance)
        {
            if (__instance == null)
            {
                return true;
            }

            PetMark mark = __instance.GetComponent<PetMark>();
            ZNetView view = __instance.GetComponent<ZNetView>();
            bool bones = mark != null && mark.Look == PetService.BonesLook;
            if (!bones && view != null && view.IsValid() && view.GetZDO() != null && view.GetZDO().GetBool(PetService.BonesKey, false))
            {
                bones = true;
            }

            if (bones)
            {
                PetService.BonesGear(__instance.gameObject);
                return false;
            }

            bool knight = mark != null && mark.Look == ClericSummons.KnightLook;
            if (!knight && view != null && view.IsValid() && view.GetZDO() != null && view.GetZDO().GetString("vc_pet", string.Empty) == ClericSummons.KnightLook)
            {
                knight = true;
            }

            if (knight)
            {
                PetService.TinyBonesSword(__instance.gameObject);
                return false;
            }

            bool big = mark != null && mark.Look == BigBones.Look;
            if (!big && view != null && view.IsValid() && view.GetZDO() != null && view.GetZDO().GetBool(BigBones.Key, false))
            {
                big = true;
            }

            if (big)
            {
                PetService.TinyBonesSword(__instance.gameObject);
                return false;
            }

            bool tiny = mark != null && mark.Look == PetService.TinyLook;
            if (!tiny && view != null && view.IsValid() && view.GetZDO() != null && view.GetZDO().GetFloat(PetService.TinyDamageKey, 0f) > 0f)
            {
                tiny = true;
            }

            if (!tiny)
            {
                return true;
            }

            PetService.TinyBonesSword(__instance.gameObject);
            TinyReach.Attach(__instance.gameObject);
            return false;
        }
    }

    /// <summary>
    /// Spawns, replaces, and leashes class pets. The server owns the creature.
    /// </summary>
    public static class PetService
    {
        private const string Rpc = "VC_Pet";
        private const string DismissRpc = "VC_PetDismiss";
        private const string DismissLookRpc = "VC_PetDismissLook";
        internal const string OwnerKey = "vc_owner";
        private const string SlotKey = "vc_slot";
        private const string DismissSlotsRpc = "vc_pet_dismiss_slots";
        private const string SizeKey = "vc_size";
        private const string PetLookKey = "vc_pet";
        internal const string TinyPrefab = "Skeleton_Meadows";
        internal const string TinyLook = "tiny";
        internal const string TinyDamageKey = "vc_tiny_damage";
        internal const int TinySlot = 2;
        private const string TinyName = "Tiny Bones";
        private const float TinySize = 0.5f;
        internal const string BonesLook = "bones";
        internal const string BonesKey = "vc_bones";
        private const string BonesHelmet = "HelmetIron";
        private const string FusedKey = "vc_fused";
        private static readonly Dictionary<int, Vector3> remoteBaseScale = new Dictionary<int, Vector3>();
        private static bool registered;
        private static int legacyLeft = 20;
        private static readonly Dictionary<long, PetMark> primary = new Dictionary<long, PetMark>();
        private static readonly Dictionary<long, PetMark> second = new Dictionary<long, PetMark>();
        private static readonly Dictionary<long, PetMark> tiny = new Dictionary<long, PetMark>();
        private static readonly Dictionary<long, PetMark> pack3 = new Dictionary<long, PetMark>();
        private static readonly Dictionary<long, PetMark> pack4 = new Dictionary<long, PetMark>();
        private static readonly Dictionary<long, PetMark> pack5 = new Dictionary<long, PetMark>();
        private static readonly Dictionary<long, PetMark> pack6 = new Dictionary<long, PetMark>();

        /// <summary>
        /// Slots of a Beastlord pack: the Warder itself, then up to four more wolves.
        /// </summary>
        internal static readonly int[] PackSlots = { 0, 3, 4, 5, 6 };

        private static readonly Dictionary<int, Dictionary<long, PetMark>> beasts = new Dictionary<int, Dictionary<long, PetMark>>
        {
            { 7, new Dictionary<long, PetMark>() },
            { 8, new Dictionary<long, PetMark>() },
            { 9, new Dictionary<long, PetMark>() },
            { BeastCompanions.LoxSlot, new Dictionary<long, PetMark>() },
            { Menagerie.LeopardSlot, new Dictionary<long, PetMark>() },
            { Menagerie.WolfSlot, new Dictionary<long, PetMark>() },
            { Menagerie.BearSlot, new Dictionary<long, PetMark>() },
            { Menagerie.SpottedSlot, new Dictionary<long, PetMark>() },
            { Menagerie.LoxSlot, new Dictionary<long, PetMark>() },
            { Menagerie.AsksvinSlot, new Dictionary<long, PetMark>() },
            { Menagerie.FusedSlot, new Dictionary<long, PetMark>() },
            { BeastCompanions.CrocodileSlot, new Dictionary<long, PetMark>() },
            { ClericSummons.HammerSlot, new Dictionary<long, PetMark>() },
            { ClericSummons.KnightSlot, new Dictionary<long, PetMark>() }
        };

        private static Dictionary<long, PetMark> MapFor(int slot)
        {
            Dictionary<long, PetMark> beast;
            if (beasts.TryGetValue(slot, out beast))
            {
                return beast;
            }

            switch (slot)
            {
                case 0: return primary;
                case TinySlot: return tiny;
                case 3: return pack3;
                case 4: return pack4;
                case 5: return pack5;
                case 6: return pack6;
                default: return second;
            }
        }

        /// <summary>
        /// How many wolves a Beastlord has: 1 before level 20, then one more at levels 20, 40, 60, and 80, up to 5.
        /// </summary>
        /// <param name="level">The Beastlord's level.</param>
        /// <returns>The pack size, from 1 to 5.</returns>
        public static int PackSize(int level)
        {
            if (level >= 80)
            {
                return 5;
            }

            if (level >= 60)
            {
                return 4;
            }

            if (level >= 40)
            {
                return 3;
            }

            if (level >= 20)
            {
                return 2;
            }

            return 1;
        }

        /// <summary>
        /// True for a Beastlord's Warder or another wolf in that Beastlord's pack.
        /// </summary>
        /// <param name="mark">The pet mark to check. Null is not a pack wolf.</param>
        /// <returns>True when the mark belongs to a Beastlord pack wolf.</returns>
        public static bool IsPackWolf(PetMark mark)
        {
            if (mark == null || mark.PrefabName != "Wolf" || mark.Look == "nature" || System.Array.IndexOf(PackSlots, mark.Slot) < 0)
            {
                return false;
            }

            Player owner = FindPlayer(mark.OwnerId);
            return owner == null || ClassSave.GetClassId(owner) == "beastlord";
        }

        /// <summary>
        /// Living wolves in this Beastlord's pack, the Warder first.
        /// </summary>
        /// <param name="player">The Beastlord.</param>
        /// <returns>The living pack wolves. Empty when none are alive.</returns>
        public static List<Character> PackWolves(Player player)
        {
            List<Character> wolves = new List<Character>();
            if (player == null)
            {
                return wolves;
            }

            for (int i = 0; i < PackSlots.Length; i++)
            {
                PetMark mark = Get(player, PackSlots[i]);
                if (mark == null || !IsPackWolf(mark))
                {
                    continue;
                }

                Character wolf = mark.GetComponent<Character>();
                if (wolf != null && !wolf.IsDead())
                {
                    wolves.Add(wolf);
                }
            }

            return wolves;
        }

        public static void Register()
        {
            if (registered || ZRoutedRpc.instance == null)
            {
                return;
            }

            ZRoutedRpc.instance.Register<string>(Rpc, OnRpc);
            ZRoutedRpc.instance.Register<long>(DismissRpc, OnDismissRpc);
            ZRoutedRpc.instance.Register<long, string>(DismissLookRpc, OnDismissLookRpc);
            ZRoutedRpc.instance.Register<long, string>(DismissSlotsRpc, OnDismissSlotsRpc);
            registered = true;
        }

        /// <summary>
        /// Removes this player's class pets. Death does not call this.
        /// </summary>
        /// <param name="player">The owner who logged out or changed class.</param>
        public static void Dismiss(Player player)
        {
            if (player == null)
            {
                return;
            }

            Statuses.Clear(player, "vc_elite");
            Statuses.Clear(player, "vc_orb");
            long id = player.GetPlayerID();
            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                RemoveOwned(id);
                return;
            }

            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(DismissRpc, id);
            }
        }


        /// <summary>
        /// True when this druid's Nature Spirit animal is still alive. Works on the server and on a client.
        /// </summary>
        /// <param name="player">The druid who summoned Nature Spirit.</param>
        /// <returns>True when a living Nature Spirit companion belongs to this player.</returns>
        public static bool NatureSpiritAlive(Player player)
        {
            if (player == null)
            {
                return false;
            }

            long id = player.GetPlayerID();
            PetMark mark = Get(player, 0);
            if (mark != null && mark.Look == "nature")
            {
                Character marked = mark.GetComponent<Character>();
                if (marked != null && !marked.IsDead())
                {
                    return true;
                }
            }

            Character[] creatures = Object.FindObjectsOfType<Character>();
            for (int i = 0; i < creatures.Length; i++)
            {
                Character creature = creatures[i];
                if (creature == null || creature is Player || creature.IsDead())
                {
                    continue;
                }

                ZNetView view = creature.GetComponent<ZNetView>();
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                if (zdo == null || zdo.GetLong(OwnerKey, 0L) != id)
                {
                    continue;
                }

                PetMark pet = creature.GetComponent<PetMark>();
                if (pet != null)
                {
                    if (pet.Look == "nature")
                    {
                        return true;
                    }

                    continue;
                }

                string prefab = creature.name ?? string.Empty;
                if (prefab.StartsWith("Boar") || prefab.StartsWith("Wolf") || prefab.StartsWith("Neck"))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsAlive(Player player)
        {
            if (player != null && ClassSave.GetClassId(player) == "beastlord" && PackWolves(player).Count > 0)
            {
                return true;
            }

            PetMark mark = Get(player, 0);
            if (mark == null)
            {
                return false;
            }

            Character character = mark.GetComponent<Character>();
            return character != null && !character.IsDead();
        }

        /// <summary>
        /// Drops the elite and orb buffs once this owner has no living companion.
        /// </summary>
        /// <param name="owner">The player whose companion just died.</param>
        public static void OnCompanionDied(Player owner)
        {
            if (owner == null || AnyLiving(owner))
            {
                return;
            }

            Statuses.Clear(owner, "vc_elite");
            Statuses.Clear(owner, "vc_orb");
        }

        /// <summary>
        /// True when this player still has a living class pet in either slot.
        /// </summary>
        /// <param name="player">The owner to check.</param>
        /// <returns>True when a companion is alive.</returns>
        public static bool AnyLiving(Player player)
        {
            if (player != null && ClassSave.GetClassId(player) == "beastlord" && PackWolves(player).Count > 0)
            {
                return true;
            }

            return player != null && (Living(player, 0) || Living(player, 1));
        }

        private static bool Living(Player player, int slot)
        {
            Character pet = Pet(player, slot);
            return pet != null && !pet.IsDead();
        }

        private static readonly int[] SavageSlots =
        {
            0, 3, 4, 5, 6, 7, 8, 9, Menagerie.LeopardSlot, Menagerie.WolfSlot, Menagerie.SpottedSlot, Menagerie.AsksvinSlot, BeastCompanions.CrocodileSlot
        };

        // Savage is shared with wolves, the snow leopard, the crocodile, and Asksvin; not the Lox, the bear, or the Behemoth.
        internal static bool SharesSavage(PetMark mark)
        {
            return mark != null && System.Array.IndexOf(SavageSlots, mark.Slot) >= 0;
        }

        internal static bool CompanionSharesTarget(Player player, Character victim)
        {
            for (int i = 0; i < SavageSlots.Length; i++)
            {
                Character pet = Pet(player, SavageSlots[i]);
                MonsterAI ai = pet != null && !pet.IsDead() ? pet.GetComponent<MonsterAI>() : null;
                if (ai != null && ai.GetTargetCreature() == victim)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Marks this player's living pets elite and raises their health once.
        /// </summary>
        /// <param name="owner">The caster who used an elite skill.</param>
        public static void MakeElite(Player owner)
        {
            if (owner == null)
            {
                return;
            }

            long id = owner.GetPlayerID();
            PetMark[] all = Object.FindObjectsOfType<PetMark>();
            for (int i = 0; i < all.Length; i++)
            {
                PetMark mark = all[i];
                if (mark == null || mark.OwnerId != id || mark.Elite)
                {
                    continue;
                }

                mark.Elite = true;
                mark.BaseHealth *= 1.45f;
                Character character = mark.GetComponent<Character>();
                if (character == null || character.IsDead())
                {
                    continue;
                }

                float max = character.GetMaxHealth();
                float fraction = max > 1f ? character.GetHealth() / max : 1f;
                float next = Mathf.Max(20f, max * 1.45f);
                character.SetMaxHealth(next);
                character.SetHealth(Mathf.Max(1f, next * fraction));
            }
        }

        public static Character Pet(Player player, int slot)
        {
            PetMark mark = Get(player, slot);
            return mark == null ? null : mark.GetComponent<Character>();
        }

        /// <summary>
        /// Asks the server to spawn a class pet.
        /// </summary>
        /// <param name="player">The caster who owns the pet.</param>
        /// <param name="prefab">Creature prefab name.</param>
        /// <param name="hp">Health before level scaling, or the current health when <paramref name="scales"/> is false.</param>
        /// <param name="bonus">Bonus damage before level scaling.</param>
        /// <param name="element">Damage element added on each hit.</param>
        /// <param name="slot">0 for the main pet, 1 for a second pet, 2 for Tiny Bones.</param>
        /// <param name="bleed">True when the pet also applies a slash bleed.</param>
        /// <param name="scales">True when health and damage should follow the caster's level.</param>
        /// <param name="look">Elemental body to show: air, water, fire, earth, or empty.</param>
        public static void Request(Player player, string prefab, float hp, float bonus, string element, int slot, bool bleed, bool scales, string look = "")
        {
            if (player == null || string.IsNullOrEmpty(prefab))
            {
                return;
            }

            string packed = string.Join("|", new string[]
            {
                player.GetPlayerID().ToString(CultureInfo.InvariantCulture),
                prefab,
                hp.ToString(CultureInfo.InvariantCulture),
                bonus.ToString(CultureInfo.InvariantCulture),
                element ?? "blunt",
                slot.ToString(CultureInfo.InvariantCulture),
                bleed ? "1" : "0",
                scales ? "1" : "0",
                look ?? string.Empty
            });
            if (CastSpot != null)
            {
                packed += "|" + string.Join(";", new string[]
                {
                    CastSpot.Position.x.ToString(CultureInfo.InvariantCulture),
                    CastSpot.Position.y.ToString(CultureInfo.InvariantCulture),
                    CastSpot.Position.z.ToString(CultureInfo.InvariantCulture),
                    CastSpot.Forward.x.ToString(CultureInfo.InvariantCulture),
                    CastSpot.Forward.z.ToString(CultureInfo.InvariantCulture)
                });
            }

            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                SpawnPacked(packed);
                return;
            }

            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(Rpc, packed);
            }
        }

        /// <summary>
        /// Sends an idle Beastlord Warder after the nearest hostile creature within 20 m of it.
        /// Players, tamed creatures, and other class pets are never picked.
        /// </summary>
        /// <param name="ai">The creature AI that just thought.</param>
        internal static void HuntForWarder(MonsterAI ai)
        {
            if (ai == null)
            {
                return;
            }

            Character self = ai.GetComponent<Character>();
            if (self == null || self.IsDead() || !self.IsOwner())
            {
                return;
            }

            PetMark mark = self.GetComponent<PetMark>();
            bool wolf = IsPackWolf(mark) && mark.PrefabName == "Wolf" && mark.Look != "nature";
            if (!wolf && !BeastCompanions.IsBeast(mark))
            {
                return;
            }

            Player owner = Owner(self);
            if (owner == null || ClassSave.GetClassId(owner) != "beastlord")
            {
                return;
            }

            // A tame drops a target more than its alert range from the player it follows, so give the warder room to fight near its owner.
            if (ai.m_alertRange < 40f)
            {
                ai.m_alertRange = 40f;
            }

            Character current = ai.GetTargetCreature();
            if (current != null && !current.IsDead() && WarderFoe(ai, current))
            {
                return;
            }

            Character best = null;
            float bestDistance = 20f;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == self || foe.IsDead() || !WarderFoe(ai, foe))
                {
                    continue;
                }

                float distance = Vector3.Distance(foe.transform.position, self.transform.position);
                if (distance <= bestDistance)
                {
                    best = foe;
                    bestDistance = distance;
                }
            }

            if (best != null)
            {
                SkillCast.PointAt(ai, best);
            }
        }

        private static bool WarderFoe(MonsterAI ai, Character foe)
        {
            if (foe is Player || foe.IsTamed() || foe.GetComponent<PetMark>() != null)
            {
                return false;
            }

            if (foe.GetFaction() == Character.Faction.Players)
            {
                return false;
            }

            return ai.IsEnemy(foe);
        }

        public static void Leash(Player player)
        {
            Pull(player, 0);
            Pull(player, 1);
            Pull(player, TinySlot);
            for (int i = 1; i < PackSlots.Length; i++)
            {
                Pull(player, PackSlots[i]);
            }

            for (int i = 0; i < BeastCompanions.Slots.Length; i++)
            {
                Pull(player, BeastCompanions.Slots[i]);
            }

            EnsurePack(player);
            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                StampLivingLook(player);
            }
        }

        /// <summary>
        /// True when this player's living elemental is already this form.
        /// </summary>
        /// <param name="player">The magician who pressed the summon.</param>
        /// <param name="look">The form button, such as fire or gfire.</param>
        /// <returns>True when that same elemental is alive.</returns>
        public static bool SameLook(Player player, string look)
        {
            if (player == null || string.IsNullOrEmpty(look))
            {
                return false;
            }

            PetMark mark = Get(player, 0);
            if (mark != null)
            {
                Character character = mark.GetComponent<Character>();
                if (character == null || character.IsDead())
                {
                    return false;
                }

                return mark.Look == look;
            }

            ZNetView view = GameRefs.View(player);
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo != null && zdo.GetString(PetLookKey, string.Empty) == look;
        }

        /// <summary>
        /// Living creatures this player summoned that are loaded here. Read from the network record, so it works on any client.
        /// </summary>
        /// <param name="player">The owner.</param>
        /// <returns>The living summons.</returns>
        public static List<Character> Summons(Player player)
        {
            List<Character> found = new List<Character>();
            if (player == null)
            {
                return found;
            }

            long id = player.GetPlayerID();
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character creature = all[i];
                if (creature == null || creature is Player || creature.IsDead())
                {
                    continue;
                }

                ZNetView view = creature.GetComponent<ZNetView>();
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                if (zdo != null && zdo.GetLong(OwnerKey, 0L) == id)
                {
                    found.Add(creature);
                }
            }

            return found;
        }

        /// <summary>
        /// How many of this player's summons are alive in these pet slots.
        /// </summary>
        /// <param name="player">The owner.</param>
        /// <param name="slots">The pet slots to count.</param>
        /// <returns>The number alive.</returns>
        public static int LivingIn(Player player, int[] slots)
        {
            int count = 0;
            List<Character> summons = Summons(player);
            for (int i = 0; i < summons.Count; i++)
            {
                if (System.Array.IndexOf(slots, summons[i].GetComponent<ZNetView>().GetZDO().GetInt(SlotKey, -1)) >= 0)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Sends away this player's summons in these pet slots.
        /// </summary>
        /// <param name="player">The owner.</param>
        /// <param name="slots">The pet slots to clear.</param>
        public static void DismissSlots(Player player, int[] slots)
        {
            if (player == null || slots == null)
            {
                return;
            }

            string packed = string.Join(",", System.Array.ConvertAll(slots, slot => slot.ToString(CultureInfo.InvariantCulture)));
            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                OnDismissSlotsRpc(0L, player.GetPlayerID(), packed);
                return;
            }

            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(DismissSlotsRpc, player.GetPlayerID(), packed);
            }
        }

        private static void OnDismissSlotsRpc(long sender, long ownerId, string packed)
        {
            Player owner = FindPlayer(ownerId);
            if (ZNet.instance == null || !ZNet.instance.IsServer() || owner == null || string.IsNullOrEmpty(packed))
            {
                return;
            }

            string[] parts = packed.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                int slot;
                if (int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out slot))
                {
                    Get(owner, slot);
                    Clear(ownerId, slot);
                }
            }

            OnCompanionDied(owner);
        }

        /// <summary>
        /// The Warder's slot and every pack wolf slot.
        /// </summary>
        /// <returns>A new array of pet slots.</returns>
        public static int[] WarderSlots()
        {
            return (int[])PackSlots.Clone();
        }

        /// <summary>
        /// Sends away the living elemental when it is this same form.
        /// </summary>
        /// <param name="player">The magician who pressed the summon again.</param>
        /// <param name="look">The form button, such as fire or gfire.</param>
        public static void DismissLook(Player player, string look)
        {
            if (player == null || string.IsNullOrEmpty(look))
            {
                return;
            }

            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                DismissLookServer(player.GetPlayerID(), look);
                return;
            }

            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(DismissLookRpc, player.GetPlayerID(), look);
            }
        }

        /// <summary>
        /// The player this creature belongs to. A class pet is matched by its mark, then by who it follows.
        /// </summary>
        /// <param name="creature">The attacker that landed the hit.</param>
        public static Player Owner(Character creature)
        {
            if (creature == null)
            {
                return null;
            }

            PetMark mark = creature.GetComponent<PetMark>();
            if (mark == null)
            {
                mark = creature.GetComponentInParent<PetMark>();
            }

            if (mark != null)
            {
                Player owner = FindPlayer(mark.OwnerId);
                if (owner != null)
                {
                    return owner;
                }
            }

            if (!creature.IsTamed())
            {
                return null;
            }

            MonsterAI ai = creature.GetComponent<MonsterAI>();
            GameObject follow = ai != null ? ai.GetFollowTarget() : null;
            return follow == null ? null : follow.GetComponent<Player>();
        }

        private static void ClearPack(long ownerId)
        {
            for (int i = 1; i < PackSlots.Length; i++)
            {
                Clear(ownerId, PackSlots[i]);
            }
        }

        private static readonly HashSet<long> packLost = new HashSet<long>();

        // Keeps a Beastlord's pack at the size for their level while the Warder is alive.
        private static void EnsurePack(Player owner)
        {
            if (owner == null || ZNet.instance == null || !ZNet.instance.IsServer() || ClassSave.GetClassId(owner) != "beastlord")
            {
                return;
            }

            long id = owner.GetPlayerID();
            PetMark lead = Get(owner, 0);
            Character leadWolf = lead != null ? lead.GetComponent<Character>() : null;
            if (lead == null || leadWolf == null || leadWolf.IsDead() || lead.PrefabName != "Wolf" || lead.Look == "nature" || lead.Fused > 0f)
            {
                return;
            }

            int want = PackSize(Progress.GetLevel(owner));
            for (int i = 1; i < PackSlots.Length; i++)
            {
                int slot = PackSlots[i];
                PetMark extra = Get(owner, slot);
                Character wolf = extra != null ? extra.GetComponent<Character>() : null;
                bool alive = wolf != null && !wolf.IsDead();
                if (i >= want)
                {
                    if (extra != null)
                    {
                        Clear(id, slot);
                    }

                    continue;
                }

                if (alive || extra != null || packLost.Contains((id * 10) + slot))
                {
                    // A dead pack wolf stays gone until the Warder is summoned again.
                    continue;
                }

                SpawnPackWolf(owner, lead, slot, i);
            }
        }

        private static void SpawnPackWolf(Player owner, PetMark lead, int slot, int index)
        {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Wolf") : null;
            if (prefab == null)
            {
                return;
            }

            Vector3 pos;
            Quaternion facing;
            PackSpot(owner, index, out pos, out facing);
            GameObject go = Object.Instantiate(prefab, pos, facing);
            int level = Progress.GetLevel(owner);
            UnifyWolfCharisma(lead, owner);
            float shownHp = Mathf.Max(20f, lead.BaseHealth * HealthScale(level)) * CharismaFactor(owner);
            Character character = go.GetComponent<Character>();
            if (character != null)
            {
                character.m_faction = Character.Faction.Players;
                character.SetTamed(true);
                character.SetMaxHealth(shownHp);
                character.SetHealth(shownHp);
            }

            MonsterAI ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.SetFollowTarget(owner.gameObject);
                ai.MakeTame();
            }

            PetMark mark = go.AddComponent<PetMark>();
            mark.OwnerId = owner.GetPlayerID();
            mark.Bonus = lead.BaseBonus;
            mark.BaseBonus = lead.BaseBonus;
            mark.BaseHealth = lead.BaseHealth;
            mark.AppliedLevel = level < 1 ? 1 : level;
            mark.Element = lead.Element;
            mark.Bleed = lead.Bleed;
            mark.Slot = slot;
            mark.PrefabName = "Wolf";
            mark.Look = string.Empty;
            mark.Elite = lead.Elite;
            Remember(mark);
            Stamp(go, owner.GetPlayerID());
            MarkBeastSummon(go);
            MarkCharisma(go);
            mark.AppliedCha = CharismaFactor(owner);
            NameWolf(go, owner.GetPlayerID());
        }

        /// <summary>
        /// Notes that a pack wolf died, so the pack does not replace it until the Warder is summoned again.
        /// </summary>
        /// <param name="mark">The pack wolf that was destroyed.</param>
        public static void NotePackDeath(PetMark mark)
        {
            if (mark != null && mark.Slot >= 3 && mark.Slot <= 6)
            {
                packLost.Add((mark.OwnerId * 10) + mark.Slot);
            }
        }

        private const string TinySword = "skeleton_sword";

        /// <summary>The damage of one swing of the sword Tiny Bones and Bones carry, before the Necromancer formula.</summary>
        /// <returns>0 before the item database is loaded.</returns>
        internal static float SkeletonSwordDamage()
        {
            GameObject prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(TinySword) : null;
            ItemDrop item = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
            return item != null ? item.m_itemData.m_shared.m_damages.GetTotalDamage() : 0f;
        }

        /// <summary>
        /// Leaves Tiny Bones with only the skeleton sword: removes bows, shields, and other gear, and equips the sword.
        /// </summary>
        /// <param name="go">The Tiny Bones skeleton.</param>
        internal static void TinyBonesSword(GameObject go)
        {
            SwordOnly(go, null);
        }

        /// <summary>
        /// Gives Bones only the skeleton sword and an iron helmet.
        /// </summary>
        /// <param name="go">The Bones skeleton.</param>
        internal static void BonesGear(GameObject go)
        {
            SwordOnly(go, BonesHelmet);
            Humanoid human = go != null ? go.GetComponent<Humanoid>() : null;
            GameObject prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(BonesHelmet) : null;
            if (human == null || prefab == null || human.GetInventory() == null)
            {
                return;
            }

            ItemDrop.ItemData helmet = null;
            List<ItemDrop.ItemData> items = human.GetInventory().GetAllItems();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].m_dropPrefab != null && items[i].m_dropPrefab.name == BonesHelmet)
                {
                    helmet = items[i];
                    break;
                }
            }

            if (helmet == null)
            {
                helmet = human.PickupPrefab(prefab, 0, false);
            }

            if (helmet != null)
            {
                human.EquipItem(helmet, false);
            }
        }

        // Removes every item but one skeleton sword and, when named, one kept piece of gear.
        private static void SwordOnly(GameObject go, string keep)
        {
            Humanoid human = go != null ? go.GetComponent<Humanoid>() : null;
            if (human == null || ObjectDB.instance == null)
            {
                return;
            }

            Inventory inventory = human.GetInventory();
            if (inventory == null)
            {
                return;
            }

            ItemDrop.ItemData sword = null;
            List<ItemDrop.ItemData> items = new List<ItemDrop.ItemData>(inventory.GetAllItems());
            for (int i = 0; i < items.Count; i++)
            {
                ItemDrop.ItemData item = items[i];
                string name = item != null && item.m_dropPrefab != null ? item.m_dropPrefab.name : string.Empty;
                if (name == TinySword && sword == null)
                {
                    sword = item;
                    continue;
                }

                if (keep != null && name == keep)
                {
                    continue;
                }

                inventory.RemoveItem(item);
            }

            if (sword == null)
            {
                GameObject prefab = ObjectDB.instance.GetItemPrefab(TinySword);
                if (prefab != null)
                {
                    sword = human.PickupPrefab(prefab, 0, false);
                }
            }

            if (sword != null && human.RightItem != sword)
            {
                human.EquipItem(sword, false);
            }
        }

        public static void Remember(PetMark mark)
        {
            if (mark == null)
            {
                return;
            }

            Dictionary<long, PetMark> map = MapFor(mark.Slot);
            map[mark.OwnerId] = mark;
        }

        private static void OnRpc(long sender, string packed)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            SpawnPacked(packed);
        }

        private static void OnDismissRpc(long sender, long ownerId)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            RemoveOwned(ownerId);
        }

        private static void OnDismissLookRpc(long sender, long ownerId, string look)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            DismissLookServer(ownerId, look);
        }

        private static void DismissLookServer(long ownerId, string look)
        {
            Player owner = FindPlayer(ownerId);
            if (owner == null || !SameLook(owner, look))
            {
                return;
            }

            Clear(ownerId, 0);
            OnCompanionDied(owner);
        }

        /// <summary>
        /// Destroys class pets before the world is written, so a quit does not leave them behind.
        /// </summary>
        public static void DismissBeforeSave()
        {
            if (ZNet.instance == null)
            {
                return;
            }

            if (!ZNet.instance.IsServer())
            {
                Dismiss(Player.m_localPlayer);
                return;
            }

            primary.Clear();
            second.Clear();
            tiny.Clear();
            pack3.Clear();
            pack4.Clear();
            pack5.Clear();
            pack6.Clear();
            foreach (Dictionary<long, PetMark> map in beasts.Values)
            {
                map.Clear();
            }

            DestroyMatches(0L, true);
        }

        // Reptile Master is gone, so its Asksvin in slots 7, 8, and 9 have no button left to dismiss them.
        private static int retiredAsksvinSweeps = 60;

        /// <summary>
        /// Sends away any Asksvin left over from the removed Reptile Master summon.
        /// Checked once a second for the first minute after players are present.
        /// Primal Menagerie's Asksvin and the Primal Behemoth are not touched.
        /// </summary>
        public static void DismissRetiredAsksvin()
        {
            if (retiredAsksvinSweeps <= 0 || ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            if (GameRefs.Players.Count == 0)
            {
                return;
            }

            retiredAsksvinSweeps--;
            PetMark[] marks = Object.FindObjectsOfType<PetMark>();
            for (int i = 0; i < marks.Length; i++)
            {
                PetMark mark = marks[i];
                if (mark == null || System.Array.IndexOf(BeastCompanions.AsksvinSlots, mark.Slot) < 0)
                {
                    continue;
                }

                long ownerId = mark.OwnerId;
                Dictionary<long, PetMark> map = MapFor(mark.Slot);
                PetMark held;
                bool tracked = map.TryGetValue(ownerId, out held) && held == mark;
                DestroyPet(mark.gameObject);
                if (tracked)
                {
                    map.Remove(ownerId);
                }
            }
        }

        /// <summary>
        /// Removes class pets that were saved before a quit. Live pets summoned this session are left alone.
        /// Called once a second for a short time after players are present.
        /// </summary>
        public static void SweepLegacy()
        {
            if (legacyLeft <= 0 || ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            if (GameRefs.Players.Count == 0)
            {
                return;
            }

            legacyLeft--;
            DestroyMatches(0L, false);
        }

        private static void RemoveOwned(long ownerId)
        {
            Clear(ownerId, 0);
            Clear(ownerId, 1);
            Clear(ownerId, TinySlot);
            ClearPack(ownerId);
            for (int i = 0; i < BeastCompanions.Slots.Length; i++)
            {
                Clear(ownerId, BeastCompanions.Slots[i]);
            }

            DestroyMatches(ownerId, true);
        }

        private static void DestroyMatches(long ownerId, bool includeLive)
        {
            Character[] creatures = Object.FindObjectsOfType<Character>();
            for (int i = 0; i < creatures.Length; i++)
            {
                Character creature = creatures[i];
                bool match = includeLive ? SavedPet(creature, ownerId) : LegacyPet(creature, ownerId);
                if (match)
                {
                    DestroyPet(creature.gameObject);
                }
            }
        }

        private static void Name(GameObject go, string name, string flag)
        {
            ZNetView view = go.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo != null)
            {
                zdo.Set(flag, true);
                zdo.Set(ZDOVars.s_tamedName, name);
                zdo.Set(ZDOVars.s_overrideHoverName, name);
            }
        }

        private const string NamedKey = "vc_named";

        private static readonly string[] WolfNames =
        {
            "Ash", "Bruna", "Fang", "Freki", "Geri", "Garm", "Grim", "Hati", "Skoll", "Frost", "Ember", "Shadow",
            "Storm", "Rune", "Saga", "Tyra", "Ulf", "Vali", "Sif", "Bjarka", "Runa", "Kara", "Thorn", "Hrim",
            "Sunna", "Loki", "Nott", "Ylva", "Orm", "Brandr"
        };

        // Gives a freshly summoned Beastlord wolf a random name no other wolf of that pack is using.
        private static void NameWolf(GameObject go, long ownerId)
        {
            HashSet<string> taken = new HashSet<string>();
            List<Character> pack = StampedWolves(ownerId, false);
            for (int i = 0; i < pack.Count; i++)
            {
                if (pack[i].gameObject != go)
                {
                    ZNetView other = pack[i].GetComponent<ZNetView>();
                    taken.Add(other.GetZDO().GetString(ZDOVars.s_overrideHoverName, string.Empty));
                }
            }

            List<string> free = new List<string>();
            for (int i = 0; i < WolfNames.Length; i++)
            {
                if (!taken.Contains(WolfNames[i]))
                {
                    free.Add(WolfNames[i]);
                }
            }

            string name = free.Count > 0 ? free[UnityEngine.Random.Range(0, free.Count)] : WolfNames[0];
            Character character = go.GetComponent<Character>();
            if (character != null)
            {
                character.m_name = name;
            }

            Name(go, name, NamedKey);
        }

        // Gives a freshly summoned Ranger Companion or Druid Nature Spirit a random name from the Beastlord wolves' pool.
        private static void NameNatureCompanion(GameObject go, long ownerId)
        {
            HashSet<string> taken = new HashSet<string>();
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character other = all[i];
                if (other == null || other.IsDead() || other.gameObject == go || !StampedBy(other, ownerId))
                {
                    continue;
                }

                ZNetView view = other.GetComponent<ZNetView>();
                taken.Add(view.GetZDO().GetString(ZDOVars.s_overrideHoverName, string.Empty));
            }

            List<string> free = new List<string>();
            for (int i = 0; i < WolfNames.Length; i++)
            {
                if (!taken.Contains(WolfNames[i]))
                {
                    free.Add(WolfNames[i]);
                }
            }

            string name = free.Count > 0 ? free[UnityEngine.Random.Range(0, free.Count)] : WolfNames[0];
            Character character = go.GetComponent<Character>();
            if (character != null)
            {
                character.m_name = name;
            }

            Name(go, name, NamedKey);
        }

        /// <summary>
        /// Living unfused pack wolves stamped with this owner. Works on any client.
        /// </summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        /// <returns>The number of wolves.</returns>
        private const string FusedCountKey = "vc_fusedcount";

        // Living wolves for the Pack aura. The alpha counts as the wolves that went into it.
        internal static int LivingWolves(long ownerId)
        {
            int count = CountPack(ownerId);
            List<Character> alpha = StampedWolves(ownerId, true);
            for (int i = 0; i < alpha.Count; i++)
            {
                ZNetView view = alpha[i].GetComponent<ZNetView>();
                count += view.GetZDO().GetInt(FusedCountKey, 1);
            }

            return count;
        }

        internal static int CountPack(long ownerId)
        {
            return StampedWolves(ownerId, false).Count;
        }

        /// <summary>
        /// This owner's living wolves found by their network stamp, which every client can read.
        /// </summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        /// <param name="fused">True for the alpha wolf, false for ordinary pack wolves.</param>
        /// <returns>The wolves.</returns>
        internal static List<Character> StampedWolves(long ownerId, bool fused)
        {
            List<Character> found = new List<Character>();
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character wolf = all[i];
                if (wolf == null || wolf.IsDead() || !wolf.name.StartsWith("Wolf"))
                {
                    continue;
                }

                ZNetView view = wolf.GetComponent<ZNetView>();
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                // Other Beastlord beasts are built on the wolf too, so only the pack's own slots count.
                if (zdo != null && zdo.GetLong(OwnerKey, 0L) == ownerId && zdo.GetBool(FusedKey, false) == fused
                    && System.Array.IndexOf(PackSlots, zdo.GetInt(SlotKey, 0)) >= 0)
                {
                    found.Add(wolf);
                }
            }

            return found;
        }

        /// <summary>
        /// Replaces the living pack with one alpha wolf in the Warder's slot. Runs on the server.
        /// </summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        /// <returns>The alpha wolf's mark, or null when there were fewer than two wolves.</returns>
        internal static PetMark FusePack(long ownerId)
        {
            Player owner = FindPlayer(ownerId);
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Wolf") : null;
            if (owner == null || prefab == null)
            {
                return null;
            }

            List<Character> pack = PackWolves(owner);
            if (pack.Count < PackFusion.Wolves)
            {
                return null;
            }

            PetMark source = pack[0].GetComponent<PetMark>();
            UnifyWolfCharisma(source, owner);
            float baseHealth = source.BaseHealth;
            float baseBonus = source.BaseBonus;
            string element = source.Element;
            bool bleed = source.Bleed;
            Vector3 pos = pack[0].transform.position;
            float strength = PackFusion.Strength(pack.Count);
            float size = PackFusion.Size(pack.Count);
            for (int i = 0; i < pack.Count; i++)
            {
                EffectVisuals.Flash(pack[i].transform.position, "blood", 3f);
            }

            for (int i = 0; i < PackSlots.Length; i++)
            {
                Clear(ownerId, PackSlots[i]);
            }

            GameObject go = Object.Instantiate(prefab, pos, owner.transform.rotation);
            int level = Progress.GetLevel(owner);
            float health = Mathf.Max(20f, baseHealth * HealthScale(level)) * strength * CharismaFactor(owner);
            Character character = go.GetComponent<Character>();
            if (character != null)
            {
                character.m_faction = Character.Faction.Players;
                character.SetTamed(true);
                character.SetMaxHealth(health);
                character.SetHealth(health);
                character.m_name = "Alpha Wolf";
            }

            MonsterAI ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.SetFollowTarget(owner.gameObject);
                ai.MakeTame();
            }

            PetMark mark = go.AddComponent<PetMark>();
            mark.OwnerId = ownerId;
            mark.Bonus = baseBonus;
            mark.BaseBonus = baseBonus;
            mark.BaseHealth = baseHealth * strength;
            mark.AppliedLevel = level < 1 ? 1 : level;
            mark.Element = element;
            mark.Bleed = bleed;
            mark.Slot = 0;
            mark.PrefabName = "Wolf";
            mark.Fused = strength;
            mark.BaseScale = go.transform.localScale;
            go.transform.localScale = mark.BaseScale * size;
            Remember(mark);
            Stamp(go, ownerId);
            MarkBeastSummon(go);
            MarkCharisma(go);
            mark.AppliedCha = CharismaFactor(owner);
            Name(go, "Alpha Wolf", FusedKey);
            ZNetView view = go.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.GetZDO() != null)
            {
                view.GetZDO().Set(SizeKey, size);
                view.GetZDO().Set(FusedCountKey, pack.Count);
            }

            EffectVisuals.Flash(pos, "blood", 6f);
            return mark;
        }

        /// <summary>
        /// Takes a finished alpha wolf out of the world.
        /// </summary>
        /// <param name="mark">The alpha wolf.</param>
        internal static void RemoveFused(PetMark mark)
        {
            Character wolf = mark != null ? mark.GetComponent<Character>() : null;
            if (wolf == null || wolf.IsDead())
            {
                return;
            }

            long ownerId = mark.OwnerId;
            PetMark current;
            if (primary.TryGetValue(ownerId, out current) && current == mark)
            {
                Clear(ownerId, 0);
            }

            OnCompanionDied(FindPlayer(ownerId));
        }

        // Marks a summoned Beastlord wolf so it leaves no loot behind, like the other Beastlord companions.
        private static void MarkBeastSummon(GameObject go)
        {
            ZNetView view = go != null ? go.GetComponent<ZNetView>() : null;
            if (view != null && view.IsValid() && view.GetZDO() != null)
            {
                view.GetZDO().Set(BeastCompanions.Key, "Wolf");
            }
        }

        private static void Stamp(GameObject go, long ownerId)
        {
            ZNetView view = go.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            if (zdo == null)
            {
                return;
            }

            zdo.Set(OwnerKey, ownerId);
            PetMark mark = go.GetComponent<PetMark>();
            if (mark != null)
            {
                zdo.Set(SlotKey, mark.Slot);
            }

            zdo.Set(ZDOVars.s_tamedName, "Companion");
        }

        private static bool SavedPet(Character creature, long ownerId)
        {
            if (creature == null || creature is Player)
            {
                return false;
            }

            PetMark mark = creature.GetComponent<PetMark>();
            if (mark != null)
            {
                return ownerId == 0L || mark.OwnerId == ownerId;
            }

            return LegacyPet(creature, ownerId);
        }

        private static bool LegacyPet(Character creature, long ownerId)
        {
            if (creature == null || creature is Player || creature.GetComponent<PetMark>() != null)
            {
                return false;
            }

            ZNetView view = creature.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            long stamped = zdo != null ? zdo.GetLong(OwnerKey, 0L) : 0L;
            if (stamped != 0L)
            {
                return ownerId == 0L || stamped == ownerId;
            }

            string tameName = zdo != null ? zdo.GetString(ZDOVars.s_tamedName, string.Empty) : string.Empty;
            if (tameName == "Companion" || creature.m_name == "Companion")
            {
                return ownerId == 0L || Follows(creature, ownerId);
            }

            if (!creature.IsTamed() || tameName.Length > 0 || !ClassPrefab(creature))
            {
                return false;
            }

            if (Follows(creature, ownerId))
            {
                return true;
            }

            if (ownerId != 0L || zdo == null)
            {
                return false;
            }

            ZDOID follow = zdo.GetZDOID("follow");
            return !follow.IsNone();
        }

        private static bool Follows(Character creature, long ownerId)
        {
            MonsterAI ai = creature.GetComponent<MonsterAI>();
            GameObject follow = ai == null ? null : ai.GetFollowTarget();
            Player owner = follow == null ? null : follow.GetComponent<Player>();
            if (owner == null)
            {
                return false;
            }

            return ownerId == 0L || owner.GetPlayerID() == ownerId;
        }

        private static bool ClassPrefab(Character creature)
        {
            string name = creature.gameObject.name;
            int cut = name.IndexOf('(');
            if (cut > 0)
            {
                name = name.Substring(0, cut);
            }

            return name == "Wolf"
                || name == "Wraith"
                || name == "Blob"
                || name == "BlobFrost"
                || name == "Surtling"
                || name == "StoneGolem"
                || name == "Skeleton"
                || name == TinyPrefab
                || name == "Draugr"
                || name == "Draugr_Elite"
                || name == "Ghost";
        }

        private static void SpawnPacked(string packed)
        {
            string[] parts = packed.Split('|');
            if (parts.Length < 7 || ZNetScene.instance == null)
            {
                return;
            }

            long ownerId;
            float hp;
            float bonus;
            int slot;
            if (!long.TryParse(parts[0], out ownerId) || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out hp) || !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out bonus) || !int.TryParse(parts[5], out slot))
            {
                return;
            }

            Remember(ownerId, parts);

            Player owner = FindPlayer(ownerId);
            if (owner == null)
            {
                return;
            }

            string prefabName = parts[1];
            if (prefabName == "Blob" && parts[4] == "frost")
            {
                prefabName = "BlobFrost";
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (prefab == null)
            {
                EffectVisuals.Say(owner, "That summon is missing.");
                return;
            }

            if (parts.Length > 8 && parts[8] == BeastCompanions.Look)
            {
                if (System.Array.IndexOf(Menagerie.MemberSlots, slot) >= 0)
                {
                    SpawnMenagerie(owner);
                    return;
                }

                SpawnBeast(owner, prefab, prefabName, slot);
                return;
            }

            bool beastlordWarder = slot == 0 && prefabName == "Wolf" && ClassSave.GetClassId(owner) == "beastlord" && (parts.Length <= 8 || parts[8] != "nature");
            if (beastlordWarder)
            {
                // Summoning again ends a live alpha wolf first, so the new pack is inside the weakened window.
                PackFusion.End(ownerId);
            }

            Clear(ownerId, slot);
            if (beastlordWarder)
            {
                ClearPack(ownerId);
                for (int i = 3; i <= 6; i++)
                {
                    packLost.Remove((ownerId * 10) + i);
                }
            }

            Vector3 pos = owner.transform.position + (owner.transform.forward * 2f);
            Quaternion facing = owner.transform.rotation;
            if (beastlordWarder || parts.Length >= 14)
            {
                // The pet was just seen running in and stopping on the ground; stand the real animal there, facing the same way.
                PackSpot(owner, 0, out pos, out facing);
            }
            else
            {
                pos += Vector3.up;
            }

            string look = parts.Length > 8 ? parts[8] : string.Empty;
            GameObject go = Object.Instantiate(prefab, pos, facing);
            if (look == BigBones.Look)
            {
                BigBones.SetUp(go, owner);
                return;
            }

            if (look == TinyLook)
            {
                SetUpTinyBones(go, owner);
                TinyBonesSword(go);
                TinyReach.Attach(go);
                EffectVisuals.Flash(pos, parts[4], 3f);
                return;
            }

            int level = Progress.GetLevel(owner);
            bool scales = parts.Length < 8 || parts[7] != "0";
            float hpScale = HealthScale(level);
            float baseHp = hp;
            float baseBonus = bonus;
            float skillScale = SkillScale(owner);
            float shownHp = Mathf.Max(20f, hp);
            if (scales)
            {
                shownHp = Mathf.Max(20f, hp * hpScale * skillScale);
            }
            else if (hpScale > 0.05f)
            {
                baseHp = hp / (hpScale * skillScale);
                float damageScale = DamageScale(level);
                if (damageScale > 0.05f)
                {
                    baseBonus = bonus / damageScale;
                }
            }

            Character character = go.GetComponent<Character>();
            if (character != null && NecroFormula.Owns(owner))
            {
                baseHp = character.GetMaxHealth();
                baseBonus = 0f;
                skillScale = NecroFormula.HealthScale(owner);
                shownHp = Mathf.Max(1f, baseHp * skillScale);
            }

            if (look == "nature")
            {
                // Base is the normal animal's own health. Bonus damage stays off so the hit is the animal's own damage.
                baseHp = character != null && character.m_health > 0f ? character.m_health : hp;
                baseBonus = 0f;
                skillScale = NatureSpiritScale(owner);
                shownHp = Mathf.Max(1f, baseHp * skillScale);
            }

            if (beastlordWarder)
            {
                shownHp *= CharismaFactor(owner);
            }

            if (character != null)
            {
                character.m_faction = Character.Faction.Players;
                character.SetTamed(true);
                character.SetMaxHealth(shownHp);
                character.SetHealth(character.GetMaxHealth());
                character.m_name = ElementalName(look);
            }

            MonsterAI ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.SetFollowTarget(owner.gameObject);
                ai.MakeTame();
            }

            PetMark mark = go.AddComponent<PetMark>();
            mark.OwnerId = ownerId;
            mark.Bonus = baseBonus;
            mark.BaseBonus = baseBonus;
            mark.BaseHealth = baseHp;
            mark.AppliedLevel = level < 1 ? 1 : level;
            mark.AppliedSkill = skillScale;
            mark.Element = parts[4];
            mark.Bleed = parts[6] == "1";
            mark.Slot = slot;
            mark.PrefabName = prefabName;
            mark.Look = look;
            mark.Elite = Statuses.Has(owner, "vc_elite");
            Remember(mark);
            Stamp(go, ownerId);
            if (beastlordWarder)
            {
                MarkBeastSummon(go);
                MarkCharisma(go);
                mark.AppliedCha = CharismaFactor(owner);
                NameWolf(go, ownerId);
            }
            else if (look == "nature" || (slot == 0 && string.IsNullOrEmpty(look) && ClassSave.GetClassId(owner) == "ranger"))
            {
                NameNatureCompanion(go, ownerId);
            }

            if (look == BonesLook)
            {
                Name(go, "Bones", BonesKey);
                BonesGear(go);
            }
            ApplyElementalSize(go, mark, level < 1 ? 1 : level);
            StampPetLook(owner, look);
            if (look == "nature")
            {
                NatureLife life = go.AddComponent<NatureLife>();
                life.Seconds = 30f;
            }

            if (beastlordWarder)
            {
                EnsurePack(owner);
            }

            EffectVisuals.Flash(pos, parts[4], 5f);
        }

        private static readonly string[] AsksvinNames =
        {
            "Cinder", "Scorch", "Slag", "Basalt", "Surt", "Sizzle", "Fafnir", "Nidhogg", "Scale", "Magma", "Soot", "Ignis"
        };

        // The share of the pet damage scale a Beastlord's pack wolf keeps.
        internal const float PackBite = 0.25f;

        private const string LoxName = "Shaggy";

        private static readonly string[] LeopardNames =
        {
            "Nival", "Rime", "Sleet", "Skadi", "Yuki", "Mist", "Glacier", "Frostpaw"
        };

        private static readonly string[] BearNames =
        {
            "Bamse", "Brumm", "Ursa", "Bruin", "Mosi", "Arkt"
        };

        private static readonly string[] CrocodileNames =
        {
            "Sobek", "Snapjaw", "Mugger", "Old Scute", "Nile", "Ammit"
        };

        // One Lox, snow leopard, or crocodile that a recast replaces. Asksvin add up to the level's limit, then a recast replaces the most hurt one.
        private static void SpawnBeast(Player owner, GameObject prefab, string prefabName, int asked)
        {
            long id = owner.GetPlayerID();
            int level = Progress.GetLevel(owner);
            bool leopard = asked == Menagerie.LeopardSlot;
            bool croc = asked == BeastCompanions.CrocodileSlot;
            bool lox = !leopard && prefabName == BeastCompanions.LoxPrefab;
            int slot = croc ? BeastCompanions.CrocodileSlot : leopard ? Menagerie.LeopardSlot : BeastCompanions.LoxSlot;
            if (!lox && !leopard && !croc)
            {
                int hurt = BeastCompanions.AsksvinSlots[0];
                float lowest = float.MaxValue;
                slot = -1;
                for (int i = 0; i < BeastCompanions.MaxAsksvin(level); i++)
                {
                    int next = BeastCompanions.AsksvinSlots[i];
                    Character live = Pet(owner, next);
                    if (live == null || live.IsDead())
                    {
                        slot = next;
                        break;
                    }

                    if (live.GetHealth() < lowest)
                    {
                        lowest = live.GetHealth();
                        hurt = next;
                    }
                }

                if (slot < 0)
                {
                    slot = hurt;
                }
            }

            Clear(id, slot);
            HashSet<string> taken = new HashSet<string>();
            for (int i = 0; i < BeastCompanions.AsksvinSlots.Length; i++)
            {
                Character other = Pet(owner, BeastCompanions.AsksvinSlots[i]);
                if (other != null && !other.IsDead())
                {
                    taken.Add(other.m_name);
                }
            }

            string[] pool = croc ? CrocodileNames : leopard ? LeopardNames : lox ? new[] { LoxName } : AsksvinNames;
            List<string> free = new List<string>();
            for (int i = 0; i < pool.Length; i++)
            {
                if (!taken.Contains(pool[i]))
                {
                    free.Add(pool[i]);
                }
            }

            string name = free[UnityEngine.Random.Range(0, free.Count)];
            SummonSpot called = CalledFrom(owner);
            Vector3 pos = called.Position + (called.Forward * (lox ? 4f : croc ? 3.5f : 3f)) + Vector3.up;
            SpawnCompanion(owner, prefab, prefabName, slot, name, pos, croc ? "Crocodile" : leopard ? "Leopard" : prefabName,
                croc ? BeastForm.Crocodile : leopard ? BeastForm.Leopard : null);
        }

        // Primal Menagerie: one of every beast at once, each in its own slot.
        private static void SpawnMenagerie(Player owner)
        {
            string[] prefabs = { "Wolf", "Bjorn", "Wolf", BeastCompanions.LoxPrefab, BeastCompanions.AsksvinPrefab };
            string[][] names = { WolfNames, BearNames, LeopardNames, new[] { "Bristle", "Tuft", "Moss" }, AsksvinNames };
            GameObject[] found = new GameObject[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
            {
                found[i] = ZNetScene.instance.GetPrefab(prefabs[i]);
                if (found[i] == null)
                {
                    EffectVisuals.Say(owner, "That summon is missing.");
                    return;
                }
            }

            long id = owner.GetPlayerID();
            for (int i = 0; i < Menagerie.AllSlots.Length; i++)
            {
                Clear(id, Menagerie.AllSlots[i]);
            }

            for (int i = 0; i < prefabs.Length; i++)
            {
                int slot = Menagerie.MemberSlots[i];
                SummonSpot called = CalledFrom(owner);
                Vector3 offset = Quaternion.Euler(0f, (i - 2) * 55f, 0f) * (called.Forward * 4.5f);
                string name = names[i][UnityEngine.Random.Range(0, names[i].Length)];
                SpawnCompanion(owner, found[i], prefabs[i], slot, name, called.Position + offset + Vector3.up,
                    "menagerie", slot == Menagerie.SpottedSlot ? BeastForm.Leopard : null);
            }
        }

        /// <summary>
        /// Replaces the five menagerie beasts with one giant that keeps their combined health and damage.
        /// </summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        /// <returns>True when the giant arrived. False unless all five were alive.</returns>
        internal static bool FuseMenagerie(long ownerId)
        {
            Player owner = FindPlayer(ownerId);
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Bjorn") : null;
            if (owner == null || prefab == null)
            {
                return false;
            }

            Vector3 center = Vector3.zero;
            for (int i = 0; i < Menagerie.MemberSlots.Length; i++)
            {
                Character member = Pet(owner, Menagerie.MemberSlots[i]);
                if (member == null || member.IsDead())
                {
                    return false;
                }

                center += member.transform.position;
            }

            center /= Menagerie.MemberSlots.Length;
            for (int i = 0; i < Menagerie.MemberSlots.Length; i++)
            {
                EffectVisuals.Flash(Pet(owner, Menagerie.MemberSlots[i]).transform.position, "blood", 3f);
                Clear(ownerId, Menagerie.MemberSlots[i]);
            }

            Clear(ownerId, Menagerie.FusedSlot);
            SpawnCompanion(owner, prefab, "Bjorn", Menagerie.FusedSlot, "Primal Behemoth", center + Vector3.up, "menagerie", BeastForm.Chimera);
            EffectVisuals.Flash(center, "blood", 8f);
            return true;
        }

        /// <summary>
        /// This Beastlord's living summons in the given slots. Works on every client.
        /// </summary>
        /// <param name="ownerId">The Beastlord's player id.</param>
        /// <param name="slots">The pet slots to match.</param>
        /// <returns>The creatures.</returns>
        internal static List<Character> Stamped(long ownerId, int[] slots)
        {
            List<Character> found = new List<Character>();
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character creature = all[i];
                if (creature == null || creature is Player || creature.IsDead())
                {
                    continue;
                }

                ZNetView view = creature.GetComponent<ZNetView>();
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                if (zdo != null && zdo.GetLong(OwnerKey, 0L) == ownerId && System.Array.IndexOf(slots, zdo.GetInt(SlotKey, -1)) >= 0)
                {
                    found.Add(creature);
                }
            }

            return found;
        }

        // Set while a finished cast is asking for its summons, so they stand where their runners went.
        internal static SummonSpot CastSpot;

        // The spot each caster's latest request came with. It is only good while those summons are being placed.
        private static readonly Dictionary<long, KeyValuePair<float, SummonSpot>> calledFrom = new Dictionary<long, KeyValuePair<float, SummonSpot>>();

        private static void Remember(long ownerId, string[] parts)
        {
            calledFrom.Remove(ownerId);
            if (parts.Length < 10)
            {
                return;
            }

            string[] n = parts[9].Split(';');
            float x, y, z, fx, fz;
            if (n.Length == 5 && float.TryParse(n[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x) && float.TryParse(n[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y) && float.TryParse(n[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z) && float.TryParse(n[3], NumberStyles.Float, CultureInfo.InvariantCulture, out fx) && float.TryParse(n[4], NumberStyles.Float, CultureInfo.InvariantCulture, out fz))
            {
                calledFrom[ownerId] = new KeyValuePair<float, SummonSpot>(Time.time + 3f, SummonSpot.At(new Vector3(x, y, z), new Vector3(fx, 0f, fz)));
            }
        }

        private static SummonSpot CalledFrom(Player owner)
        {
            KeyValuePair<float, SummonSpot> found;
            return calledFrom.TryGetValue(owner.GetPlayerID(), out found) && Time.time < found.Key ? found.Value : SummonSpot.Of(owner);
        }

        // Where each pack wolf stops and stands: in an arc ahead of the Beastlord, on the ground, facing them.
        // The running pictures and the real wolves both use it, so the hand-off does not move.
        internal static void PackSpot(Player owner, int index, out Vector3 pos, out Quaternion facing)
        {
            PackSpot(CalledFrom(owner), index, out pos, out facing);
        }

        internal static void PackSpot(SummonSpot called, int index, out Vector3 pos, out Quaternion facing)
        {
            float[] turns = { 0f, -45f, 45f, -90f, 90f };
            Vector3 way = Quaternion.Euler(0f, turns[Mathf.Clamp(index, 0, turns.Length - 1)], 0f) * called.Forward;
            way.y = 0f;
            way.Normalize();
            pos = called.Position + (way * (index == 0 ? 2.2f : 2.4f));
            pos.y = GroundUnder(pos + Vector3.up, called.Position.y);
            facing = way.sqrMagnitude > 0.01f ? Quaternion.LookRotation(-way) : Quaternion.LookRotation(called.Forward);
        }

        // Every creature here that carries this player's summon stamp. Read from the network record, so it works on any client.
        internal static HashSet<Character> StampedNow(long ownerId)
        {
            HashSet<Character> found = new HashSet<Character>();
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                if (StampedBy(all[i], ownerId))
                {
                    found.Add(all[i]);
                }
            }

            return found;
        }

        // True once a summon that was not here before stands at this spot.
        internal static bool Joined(long ownerId, Vector3 spot, HashSet<Character> before)
        {
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character creature = all[i];
                if (!StampedBy(creature, ownerId) || before.Contains(creature))
                {
                    continue;
                }

                Vector3 gap = creature.transform.position - spot;
                gap.y = 0f;
                if (gap.sqrMagnitude < 6.25f)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool StampedBy(Character creature, long ownerId)
        {
            if (creature == null || creature is Player)
            {
                return false;
            }

            ZNetView view = creature.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo != null && zdo.GetLong(OwnerKey, 0L) == ownerId;
        }

        // Ground height under a point, or the fallback when nothing solid is below it.
        private static float GroundUnder(Vector3 at, float fallback)
        {
            RaycastHit hit;
            int mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");
            Vector3 top = new Vector3(at.x, fallback + 20f, at.z);
            return Physics.Raycast(top, Vector3.down, out hit, 60f, mask) ? hit.point.y : fallback;
        }

        private static void SpawnCompanion(Player owner, GameObject prefab, string prefabName, int slot, string name, Vector3 pos, string kind, string form)
        {
            long id = owner.GetPlayerID();
            int level = Progress.GetLevel(owner);
            SummonSpot from = CalledFrom(owner);
            Quaternion facing = owner.transform.rotation;
            if (form != BeastForm.Chimera)
            {
                // These beasts were just seen running in and stopping on the ground, turned toward their Beastlord.
                // Stand the real animal on the same ground, facing the same way, so the hand-off does not snap.
                pos.y = GroundUnder(pos, from.Position.y);
                Vector3 toward = from.Position - pos;
                toward.y = 0f;
                if (toward.sqrMagnitude > 0.01f)
                {
                    facing = Quaternion.LookRotation(toward);
                }
            }

            GameObject go = Object.Instantiate(prefab, pos, facing);
            float health = BeastCompanions.Health(slot, level) * CharismaFactor(owner);
            Character character = go.GetComponent<Character>();
            if (character != null)
            {
                character.m_faction = Character.Faction.Players;
                character.SetTamed(true);
                character.SetMaxHealth(health);
                character.SetHealth(health);
                character.m_name = name;
            }

            MonsterAI ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.SetFollowTarget(owner.gameObject);
                ai.MakeTame();
            }

            PetMark mark = go.AddComponent<PetMark>();
            mark.OwnerId = id;
            mark.BaseHealth = health;
            mark.AppliedLevel = level;
            mark.AppliedCha = CharismaFactor(owner);
            mark.Slot = slot;
            mark.PrefabName = prefabName;
            mark.Look = BeastCompanions.Look;
            Remember(mark);
            Stamp(go, id);
            Name(go, name, NamedKey);
            // A summoned beast never breeds.
            Procreation breeding = go.GetComponent<Procreation>();
            if (breeding != null)
            {
                Object.Destroy(breeding);
            }

            ZNetView view = go.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.GetZDO() != null)
            {
                view.GetZDO().Set(BeastCompanions.Key, kind);
            }

            if (form == BeastForm.Chimera && view != null && view.IsValid() && view.GetZDO() != null)
            {
                // Its attacks carry this number themselves, so they land the same on whichever machine runs the creature.
                view.GetZDO().Set(BeastForm.DamageKey, BeastCompanions.HitDamage(slot, level));
            }

            if (form != null)
            {
                BeastForm.Set(go, form);
            }

            EffectVisuals.Flash(pos, "blood", 5f);
        }

        private static void SetUpTinyBones(GameObject go, Player owner)
        {
            long ownerId = owner.GetPlayerID();
            PetMark mark = go.AddComponent<PetMark>();
            mark.OwnerId = ownerId;
            mark.Slot = TinySlot;
            mark.Element = "pierce";
            mark.PrefabName = TinyPrefab;
            mark.Look = TinyLook;
            mark.BaseScale = go.transform.localScale;

            Character character = go.GetComponent<Character>();
            if (character != null)
            {
                // The fresh skeleton's own maximum, so it matches a wild one before the formula.
                mark.BaseHealth = character.GetMaxHealth();
                mark.AppliedLevel = Progress.GetLevel(owner);
                mark.AppliedSkill = NecroFormula.HealthScale(owner);
                float health = Mathf.Max(1f, mark.BaseHealth * mark.AppliedSkill);
                character.m_faction = Character.Faction.Players;
                character.SetTamed(true);
                character.SetMaxHealth(health);
                character.SetHealth(health);
                character.m_name = TinyName;
            }

            MonsterAI ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.SetFollowTarget(owner.gameObject);
                ai.MakeTame();
            }

            Remember(mark);
            Stamp(go, ownerId);
            go.transform.localScale = mark.BaseScale * TinySize;
            ZNetView view = go.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo != null)
            {
                zdo.Set(SizeKey, TinySize);
                zdo.Set(TinyDamageKey, NecroFormula.DamageScale(owner));
                zdo.Set(ZDOVars.s_tamedName, TinyName);
                zdo.Set(ZDOVars.s_overrideHoverName, TinyName);
            }
        }

        private static string ElementalName(string look)
        {
            bool greater = Greater(look);
            switch (Body(look))
            {
                case BonesLook:
                    return "Bones";
                case "air":
                    return greater ? "Greater Air Elemental" : "Air Elemental";
                case "water":
                    return greater ? "Greater Water Elemental" : "Water Elemental";
                case "fire":
                    return greater ? "Greater Fire Elemental" : "Fire Elemental";
                case "earth":
                    return greater ? "Greater Earth Elemental" : "Earth Elemental";
                default:
                    return "Companion";
            }
        }

        /// <summary>
        /// Damage type for an elemental body. Air is lightning, water is frost, fire is fire, and earth is blunt.
        /// </summary>
        /// <param name="look">The body: air, water, fire, earth, the greater forms gair, gwater, gfire, and gearth, or empty.</param>
        /// <returns>The one damage type that body deals, or empty when this is not an elemental.</returns>
        public static string ElementalType(string look)
        {
            if (Body(look) == "air")
            {
                return "lightning";
            }

            if (Body(look) == "water")
            {
                return "frost";
            }

            if (Body(look) == "fire")
            {
                return "fire";
            }

            if (Body(look) == "earth")
            {
                return "blunt";
            }

            return string.Empty;
        }

        /// <summary>
        /// Protection granted while this elemental is summoned. Earth covers blunt, slash, and pierce.
        /// Water is frost, air is lightning, and fire is fire.
        /// </summary>
        /// <param name="look">The body: air, water, fire, earth, the greater forms, or empty.</param>
        /// <returns>physical, frost, lightning, fire, or empty when this is not an elemental.</returns>
        public static string ElementalGuard(string look)
        {
            string type = ElementalType(look);
            if (type == "blunt")
            {
                return "physical";
            }

            if (type == "frost" || type == "lightning" || type == "fire")
            {
                return type;
            }

            return string.Empty;
        }

        /// <summary>
        /// Damage cut while this elemental is out. A basic elemental is a tenth when learned and a quarter
        /// when its greater form opens, then stays at a quarter. A greater elemental is a quarter when
        /// learned and half at level 80.
        /// </summary>
        /// <param name="look">The body: air, water, fire, earth, the greater forms, or empty.</param>
        /// <param name="level">The elemental's level.</param>
        /// <returns>The fraction of that damage to remove, or 0 when this is not an elemental.</returns>
        public static float ElementalResist(string look, int level)
        {
            if (string.IsNullOrEmpty(ElementalGuard(look)))
            {
                return 0f;
            }

            int learned = LearnedLevel(look);
            if (Greater(look))
            {
                return Grow(level, learned, 80, 0.25f, 0.50f);
            }

            int capLevel = LearnedLevel("g" + Body(look));
            if (capLevel <= learned)
            {
                capLevel = 80;
            }

            return Grow(level, learned, capLevel, 0.10f, 0.25f);
        }

        /// <summary>
        /// Visual scale for an elemental. Half size at level 10. A basic form reaches normal size at level 80.
        /// A greater form reaches half again as big at level 80.
        /// </summary>
        /// <param name="look">The body: air, water, fire, earth, the greater forms, or empty.</param>
        /// <param name="level">The elemental's level.</param>
        /// <returns>0.5 at level 10, up to 1 for a basic form and 1.5 for a greater form, or 1 when this is not an elemental.</returns>
        public static float ElementalSize(string look, int level)
        {
            if (string.IsNullOrEmpty(ElementalGuard(look)))
            {
                return 1f;
            }

            if (level < 10)
            {
                level = 10;
            }

            if (level > 80)
            {
                level = 80;
            }

            float span = (level - 10) / 70f;
            float cap = Greater(look) ? 1.5f : 1f;
            return Mathf.Lerp(0.5f, cap, span);
        }

        /// <summary>
        /// Size multiplier for Nature's Companion: normal size at its unlock level 38 or below, growing evenly to 25% larger at level 80.
        /// </summary>
        /// <param name="level">The druid's class level.</param>
        /// <returns>A multiplier from 1 to 1.25.</returns>
        public static float NatureCompanionSize(int level)
        {
            const int unlock = 38;
            if (level <= unlock)
            {
                return 1f;
            }

            if (level >= 80)
            {
                return 1.25f;
            }

            return Mathf.Lerp(1f, 1.25f, (level - unlock) / (80f - unlock));
        }

        /// <summary>
        /// Applies the saved elemental size on a client. The server writes that size onto the creature.
        /// </summary>
        public static void ApplyRemoteSizes()
        {
            Character[] creatures = Object.FindObjectsOfType<Character>();
            for (int i = 0; i < creatures.Length; i++)
            {
                Character creature = creatures[i];
                if (creature == null || creature is Player)
                {
                    continue;
                }

                ZNetView view = creature.GetComponent<ZNetView>();
                if (view == null || !view.IsValid())
                {
                    continue;
                }

                ZDO zdo = view.GetZDO();
                if (zdo == null)
                {
                    continue;
                }

                float grown = zdo.GetFloat(SizeKey, 0f);
                // Zero means the server has not written a size. Half size is a real value.
                if (grown < 0.25f)
                {
                    continue;
                }

                int id = creature.GetInstanceID();
                Vector3 baseScale;
                if (!remoteBaseScale.TryGetValue(id, out baseScale))
                {
                    baseScale = creature.transform.localScale;
                    remoteBaseScale[id] = baseScale;
                }

                creature.transform.localScale = baseScale * grown;
            }
        }

        private static void ApplyElementalSize(GameObject go, PetMark mark, int level)
        {
            if (go == null || mark == null)
            {
                return;
            }

            bool nature = mark.Look == "nature";
            if (!nature && string.IsNullOrEmpty(ElementalGuard(mark.Look)))
            {
                return;
            }

            if (mark.BaseScale.sqrMagnitude < 0.01f)
            {
                mark.BaseScale = go.transform.localScale;
            }

            float grown = nature ? NatureCompanionSize(level) : ElementalSize(mark.Look, level);
            go.transform.localScale = mark.BaseScale * grown;
            ZNetView view = go.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            if (zdo != null)
            {
                zdo.Set(SizeKey, grown);
            }
        }

        private static float Grow(int level, int startLevel, int endLevel, float start, float end)
        {
            if (startLevel < 1)
            {
                startLevel = 1;
            }

            if (endLevel <= startLevel)
            {
                return end;
            }

            if (level < startLevel)
            {
                level = startLevel;
            }

            if (level > endLevel)
            {
                level = endLevel;
            }

            float span = (level - startLevel) / (float)(endLevel - startLevel);
            return Mathf.Lerp(start, end, span);
        }

        private static int LearnedLevel(string button)
        {
            int found;
            if (learnedLevel.TryGetValue(button, out found))
            {
                return found;
            }

            List<SkillDef> skills = SkillCatalog.ForClass("magician");
            for (int i = 0; i < skills.Count; i++)
            {
                SkillDef skill = skills[i];
                if (skill.Op == "pet" && skill.Button == button)
                {
                    learnedLevel[button] = skill.Level;
                    return skill.Level;
                }
            }

            learnedLevel[button] = 0;
            return 0;
        }

        private static readonly Dictionary<string, int> learnedLevel = new Dictionary<string, int>();

        private static bool Greater(string look)
        {
            return look == "gair" || look == "gwater" || look == "gfire" || look == "gearth";
        }

        private static string Body(string look)
        {
            if (Greater(look))
            {
                return look.Substring(1);
            }

            return look ?? string.Empty;
        }

        /// <summary>
        /// Hit multiplier for a class pet. About a fifth at level 1 and about 2.4 at level 80.
        /// </summary>
        /// <param name="level">The caster's level.</param>
        /// <returns>A multiplier for the pet's whole hit, including its bonus damage.</returns>
        internal const string ChaKey = "vc_cha";

        /// <summary>
        /// Charisma bonus on a Beastlord companion's health and attack damage: +(Charisma / 100) x 20 percent, up to +20 percent.
        /// </summary>
        /// <param name="owner">The Beastlord.</param>
        /// <returns>The multiplier, 1 when the owner is missing.</returns>
        public static float CharismaFactor(Player owner)
        {
            if (owner == null)
            {
                return 1f;
            }

            return 1f + (0.20f * (Progress.AttributePoints(owner, "cha") / 100f));
        }

        /// <summary>
        /// True for any Beastlord companion: Man's Best Friend, the pack wolves, the Pack Fusion alpha, and every beast slot.
        /// </summary>
        /// <param name="mark">The pet mark.</param>
        /// <returns>True for a Beastlord companion.</returns>
        public static bool IsBeastlordCompanion(PetMark mark)
        {
            return mark != null && (BeastCompanions.IsBeast(mark) || IsPackWolf(mark));
        }

        // Wolves summoned before 0.3.155 carry the old +0.3 percent per Charisma point in their stored health and bonus.
        // Take that out once, so only the new Charisma bonus applies.
        internal static void UnifyWolfCharisma(PetMark mark, Player owner)
        {
            if (mark == null || owner == null || !IsPackWolf(mark))
            {
                return;
            }

            ZNetView view = mark.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo == null || zdo.GetBool(ChaKey, false))
            {
                return;
            }

            float old = 1f + (Progress.AttributePoints(owner, "cha") * 0.003f);
            if (old > 0.05f)
            {
                mark.BaseHealth /= old;
                mark.BaseBonus /= old;
                mark.Bonus /= old;
            }

            if (zdo.IsOwner())
            {
                zdo.Set(ChaKey, true);
            }

            mark.AppliedLevel = 0;
        }

        private static void MarkCharisma(GameObject go)
        {
            ZNetView view = go != null ? go.GetComponent<ZNetView>() : null;
            if (view != null && view.IsValid() && view.GetZDO() != null)
            {
                view.GetZDO().Set(ChaKey, true);
            }
        }


        /// <summary>
        /// Nature Spirit health and damage as a multiple of the normal animal.
        /// The multiplier is 1 at Druid level 0 and Nature skill 0, and 10 at Druid level 80 and Nature skill 100.
        /// </summary>
        /// <param name="owner">The Druid who summoned Nature Spirit. Null is treated as level 0 and Nature skill 0.</param>
        /// <returns>A multiplier from 1 to 10.</returns>
        public static float NatureSpiritScale(Player owner)
        {
            int level = owner == null ? 0 : Progress.GetLevel(owner);
            if (level < 0)
            {
                level = 0;
            }

            if (level > 80)
            {
                level = 80;
            }

            float nature = owner == null ? 0f : NatureSkill.Level(owner);
            return (1f + (4f * (level / 80f))) * (1f + (nature / 100f));
        }

        public static float DamageScale(int level)
        {
            if (level < 1)
            {
                level = 1;
            }

            if (level > 80)
            {
                level = 80;
            }

            return 0.22f + ((level - 1) * (2.18f / 79f));
        }

        /// <summary>
        /// Health multiplier for a class pet. About half at level 1 and about 2.8 at level 80.
        /// </summary>
        /// <param name="level">The caster's level.</param>
        /// <returns>A multiplier for the pet's base health.</returns>
        public static float HealthScale(int level)
        {
            if (level < 1)
            {
                level = 1;
            }

            if (level > 80)
            {
                level = 80;
            }

            return 0.50f + ((level - 1) * (2.30f / 79f));
        }

        // Magician elementals follow the owner's Elemental Magic. Other class pets do not.
        private static float SkillScale(Player owner)
        {
            return owner != null && ClassSave.GetClassId(owner) == "magician" ? ElementalSkill.Factor(owner) : NatureSkill.Factor(owner);
        }

        private static void ApplyLevel(PetMark mark, Player owner, Character character)
        {
            int level = Progress.GetLevel(owner);
            if (level < 1)
            {
                level = 1;
            }

            if (NecroFormula.Owns(owner))
            {
                ApplyNecro(mark, owner, character, level);
                return;
            }

            if (mark.BaseHealth <= 0f)
            {
                float existing = character.GetMaxHealth();
                float scale = mark.Look == "nature" ? NatureSpiritScale(owner) : HealthScale(level) * SkillScale(owner);
                mark.BaseHealth = scale > 0.05f ? existing / scale : existing;
                if (mark.BaseBonus <= 0f)
                {
                    mark.BaseBonus = mark.Bonus;
                }

                mark.AppliedLevel = 0;
            }

            float skillScale = mark.Look == "nature" ? NatureSpiritScale(owner) : SkillScale(owner);
            UnifyWolfCharisma(mark, owner);
            bool companion = IsBeastlordCompanion(mark);
            float cha = companion ? CharismaFactor(owner) : 1f;
            bool weak = mark.Fused <= 0f && IsPackWolf(mark) && PackFusion.Weakened(mark.OwnerId);
            if (mark.AppliedLevel == level && mark.AppliedWeak == weak && Mathf.Abs(mark.AppliedSkill - skillScale) < 0.001f
                && Mathf.Abs(mark.AppliedCha - cha) < 0.0005f)
            {
                return;
            }

            float target = BeastCompanions.IsBeast(mark)
                ? BeastCompanions.Health(mark.Slot, level) * cha
                : mark.Look == "nature"
                    ? Mathf.Max(1f, mark.BaseHealth * skillScale)
                    : Mathf.Max(20f, mark.BaseHealth * HealthScale(level) * skillScale) * (weak ? PackFusion.WeakHealth : 1f) * cha;
            mark.AppliedCha = cha;
            float fraction = 1f;
            float max = character.GetMaxHealth();
            if (max > 1f)
            {
                fraction = Mathf.Clamp01(character.GetHealth() / max);
            }

            character.SetMaxHealth(target);
            character.SetHealth(Mathf.Max(1f, target * fraction));
            mark.AppliedLevel = level;
            mark.AppliedSkill = skillScale;
            mark.AppliedWeak = weak;
        }

        // Level and Blood Magic keep moving a living summon's health and Tiny Bones' damage.
        private static void ApplyNecro(PetMark mark, Player owner, Character character, int level)
        {
            float scale = NecroFormula.HealthScale(owner);
            if (mark.BaseHealth <= 0f || (mark.AppliedLevel == level && Mathf.Abs(mark.AppliedSkill - scale) < 0.001f))
            {
                return;
            }

            float max = character.GetMaxHealth();
            float fraction = max > 1f ? Mathf.Clamp01(character.GetHealth() / max) : 1f;
            float target = Mathf.Max(1f, mark.BaseHealth * scale);
            character.SetMaxHealth(target);
            character.SetHealth(Mathf.Max(1f, target * fraction));
            mark.AppliedLevel = level;
            mark.AppliedSkill = scale;
            if (mark.Slot == TinySlot)
            {
                ZNetView view = character.GetComponent<ZNetView>();
                if (view != null && view.IsValid() && view.GetZDO() != null)
                {
                    view.GetZDO().Set(TinyDamageKey, NecroFormula.DamageScale(owner));
                }
            }
        }

        private static void Pull(Player player, int slot)
        {
            if (player == null)
            {
                return;
            }

            PetMark mark = Get(player, slot);
            if (mark == null)
            {
                return;
            }

            Character character = mark.GetComponent<Character>();
            if (character == null || character.IsDead())
            {
                Forget(player.GetPlayerID(), slot);
                OnCompanionDied(player);
                return;
            }

            ApplyLevel(mark, player, character);
            int sizeLevel = Progress.GetLevel(player);
            ApplyElementalSize(character.gameObject, mark, sizeLevel < 1 ? 1 : sizeLevel);
            float distance = Vector3.Distance(character.transform.position, player.transform.position);
            if (distance > 35f)
            {
                character.transform.position = player.transform.position + (player.transform.forward * (slot == Menagerie.FusedSlot ? 6f : 2f)) + Vector3.up;
            }

            MonsterAI ai = character.GetComponent<MonsterAI>();
            if (ai != null && ai.GetFollowTarget() != player.gameObject)
            {
                ai.SetFollowTarget(player.gameObject);
            }
        }

        private static PetMark Get(Player player, int slot)
        {
            if (player == null)
            {
                return null;
            }

            long id = player.GetPlayerID();
            Dictionary<long, PetMark> map = MapFor(slot);
            PetMark mark;
            if (map.TryGetValue(id, out mark))
            {
                return mark;
            }

            PetMark[] all = Object.FindObjectsOfType<PetMark>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].OwnerId == id && all[i].Slot == slot)
                {
                    map[id] = all[i];
                    return all[i];
                }
            }

            map[id] = null;
            return null;
        }

        private static void Clear(long ownerId, int slot)
        {
            PetMark mark = null;
            Dictionary<long, PetMark> map = MapFor(slot);
            map.TryGetValue(ownerId, out mark);
            map.Remove(ownerId);
            if (mark != null)
            {
                DestroyPet(mark.gameObject);
            }

            if (slot == 0)
            {
                StampPetLook(FindPlayer(ownerId), string.Empty);
            }
        }

        private static void StampLivingLook(Player player)
        {
            PetMark mark = Get(player, 0);
            string look = string.Empty;
            if (mark != null)
            {
                Character character = mark.GetComponent<Character>();
                if (character != null && !character.IsDead())
                {
                    look = mark.Look ?? string.Empty;
                }
            }

            StampPetLook(player, look);
        }

        private static void StampPetLook(Player player, string look)
        {
            if (player == null || ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            ZNetView view = GameRefs.View(player);
            if (view == null || !view.IsValid())
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            if (zdo == null)
            {
                return;
            }

            string next = look ?? string.Empty;
            if (zdo.GetString(PetLookKey, string.Empty) == next)
            {
                return;
            }

            zdo.Set(PetLookKey, next);
        }

        private static void Forget(long ownerId, int slot)
        {
            MapFor(slot).Remove(ownerId);
        }

        private static void DestroyPet(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            ZNetView view = go.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && ZNet.instance != null && ZNet.instance.IsServer())
            {
                ZDO zdo = view.GetZDO();
                if (zdo != null && !zdo.IsOwner() && ZDOMan.instance != null)
                {
                    ZDOMan.instance.DestroyZDO(zdo);
                }
            }

            if (ZNetScene.instance != null)
            {
                ZNetScene.instance.Destroy(go);
                return;
            }

            Object.Destroy(go);
        }

        private static Player FindPlayer(long id)
        {
            if (GameRefs.Players == null)
            {
                return null;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player != null && player.GetPlayerID() == id)
                {
                    return player;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Logout destroys the player. Death does not, so pets stay through a death.
    /// </summary>
    [HarmonyPatch(typeof(Player), "OnDestroy")]
    public static class LogoutPetPatch
    {
        public static void Postfix(Player __instance)
        {
            if (__instance == null || ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            try
            {
                PetService.Dismiss(__instance);
            }
            catch (System.Exception)
            {
            }
        }
    }

    /// <summary>
    /// Quit saves the world after this runs, so pets are gone from that save.
    /// </summary>
    [HarmonyPatch(typeof(Game), nameof(Game.Logout))]
    public static class LogoutSavePetPatch
    {
        /// <summary>
        /// Drops class pets before logout writes the world.
        /// </summary>
        public static void Prefix()
        {
            PetService.DismissBeforeSave();
        }
    }

    /// <summary>
    /// Closing the game saves the world after this runs.
    /// </summary>
    [HarmonyPatch(typeof(Game), nameof(Game.Shutdown))]
    public static class ShutdownSavePetPatch
    {
        /// <summary>
        /// Drops class pets before shutdown writes the world.
        /// </summary>
        public static void Prefix()
        {
            PetService.DismissBeforeSave();
        }
    }

    /// <summary>
    /// Removes a Nature Spirit animal after it has fought for its allotted time.
    /// </summary>
    public sealed class NatureLife : MonoBehaviour
    {
        /// <summary>Seconds the animal stays before it despawns.</summary>
        public float Seconds = 30f;
        private float age;

        private void Update()
        {
            age += Time.deltaTime;
            if (age < Seconds)
            {
                return;
            }

            if (ZNetScene.instance != null)
            {
                ZNetScene.instance.Destroy(gameObject);
                return;
            }

            Destroy(gameObject);
        }
    }
}
