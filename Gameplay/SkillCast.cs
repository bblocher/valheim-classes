using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Casts one class skill. Passives apply themselves through <see cref="SkillMath"/>.
    /// </summary>
    public static partial class SkillCast
    {
        internal static void CollectDownedTimers(Player player, Dictionary<string, float> timers)
        {
            long id = player.GetPlayerID();
            string prefix = id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":";
            foreach (KeyValuePair<string, float> pair in readyAt)
            {
                if (pair.Key.StartsWith(prefix, System.StringComparison.Ordinal))
                {
                    timers["skill:" + pair.Key.Substring(prefix.Length)] = pair.Value;
                }
            }

            float song;
            if (singReady.TryGetValue(id, out song))
            {
                timers["@song"] = song;
            }
        }

        internal static void WriteDownedTimer(Player player, string key, float value)
        {
            long id = player.GetPlayerID();
            if (key == "@song")
            {
                singReady[id] = value;
            }
            else if (key.StartsWith("skill:", System.StringComparison.Ordinal))
            {
                readyAt[id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + key.Substring(6)] = value;
            }
        }

        internal static float SongWaitTotal(Player player)
        {
            float total;
            return singWait.TryGetValue(player.GetPlayerID(), out total) ? total : 0f;
        }

        internal static void RestoreSongWait(Player player, float total)
        {
            singWait[player.GetPlayerID()] = total;
        }

        private static readonly Dictionary<long, int> petCycle = new Dictionary<long, int>();
        private static readonly Dictionary<long, int> shapeCycle = new Dictionary<long, int>();
        private static readonly Dictionary<long, string> boltElement = new Dictionary<long, string>();
        private static readonly Dictionary<long, GameObject> lights = new Dictionary<long, GameObject>();
        private static readonly Dictionary<long, float> lightUntil = new Dictionary<long, float>();
        private static readonly Dictionary<string, float> readyAt = new Dictionary<string, float>();
        private static readonly Dictionary<long, string> activeForms = new Dictionary<long, string>();
        private static readonly Dictionary<long, float> formMissing = new Dictionary<long, float>();
        private const float FormMissingGrace = 0.5f;
        private static readonly Dictionary<int, Character> lookCache = new Dictionary<int, Character>();
        private static readonly Dictionary<int, Aim> foeCache = new Dictionary<int, Aim>();
        private static readonly Dictionary<int, HeldAim> barAim = new Dictionary<int, HeldAim>();
        private static readonly Dictionary<long, List<Nock>> nocks = new Dictionary<long, List<Nock>>();
        private static bool deliveringDelay;

        private struct PendingCast
        {
            public SkillDef Skill;
            public bool KeepArg;
            public float Started;
            public float End;
            public Vector3 Origin;
            public Vector3 Facing;
            public string TriadElement;
            public string SummonPrefab;
            public Player Caster;
            public ItemDrop.ItemData Blank;
            public object Grove;
            public RevivalAid.Target Fallen;
            public ScribeProgress Scribe;
        }

        private static string deliveringSummonPrefab;

        private static readonly Dictionary<long, PendingCast> casts = new Dictionary<long, PendingCast>();
        private static readonly Dictionary<long, GameObject> summonBed = new Dictionary<long, GameObject>();
        private static readonly List<long> castFinished = new List<long>();
        private static readonly List<long> castDropped = new List<long>();
        private static bool delivering;
        private static string deliveringTriadElement;
        private static readonly Dictionary<int, Nock> flyingNocks = new Dictionary<int, Nock>();
        private static Nock baking;
        private static bool hasBaking;
        private static int lookFrame = -1;
        private static int foeFrame = -1;
        private static bool accepted;
        private static bool waive;
        private const string SongKey = "ValheimClasses.Song";
        private const int SongCap = 3;
        private static readonly Dictionary<long, List<Tune>> tunes = new Dictionary<long, List<Tune>>();
        private static readonly Dictionary<long, float> singReady = new Dictionary<long, float>();
        private static readonly Dictionary<long, float> singWait = new Dictionary<long, float>();
        private const string NextKey = "ValheimClasses.Next";
        private const string NextSkillKey = "ValheimClasses.NextSkill";
        private const float TouchReach = 4.2f;
        private const float ShortReach = 7.5f;
        private const float BowReach = 42f;
        private const float SpellReach = 28f;
        private const float AidReach = 16f;
        private const float FeignForgetSeconds = 12f;
        private const float FeignDropRadius = 40f;
        private const float StunHit = 18f;

        // Flying Kick unlocks at level 49, so it hits harder than Kick's StunHit and just under Tiger Claw's 28 at level 52.
        private const float FlyingKickHit = 26f;

        public static void UseButton(Player player, string button)
        {
            if (player == null || string.IsNullOrEmpty(button))
            {
                return;
            }

            List<SkillDef> choices = Choices(player, button);
            if (choices.Count == 0)
            {
                return;
            }

            if (choices.Count > 0 && choices[0].Op == "pet")
            {
                int index;
                petCycle.TryGetValue(player.GetPlayerID(), out index);
                index = (index + 1) % choices.Count;
                petCycle[player.GetPlayerID()] = index;
                Use(player, choices[index], true);
                return;
            }

            if (choices.Count > 1 && choices[0].Op == "shape")
            {
                UseShape(player, choices);
                return;
            }

            Use(player, SkillMath.Best(player, button), false);
        }

        private static void UseShape(Player player, List<SkillDef> choices)
        {
            choices.Sort(delegate (SkillDef left, SkillDef right) { return left.Level.CompareTo(right.Level); });
            long id = player.GetPlayerID();
            int index;
            shapeCycle.TryGetValue(id, out index);
            if (index < 0 || index >= choices.Count)
            {
                index = 0;
            }

            ClassStatus current = Statuses.Find(player, "vc_shape");
            accepted = false;
            if (current != null)
            {
                SkillDef active = null;
                int activeIndex = -1;
                for (int i = 0; i < choices.Count; i++)
                {
                    if (FormOf(choices[i].Arg) == current.DotElement)
                    {
                        active = choices[i];
                        activeIndex = i;
                        break;
                    }
                }

                if (active != null)
                {
                    Use(player, active, true);
                    if (accepted)
                    {
                        shapeCycle[id] = (activeIndex + 1) % choices.Count;
                    }

                    return;
                }
            }

            Use(player, choices[index], true);
            if (accepted)
            {
                shapeCycle[id] = index;
            }
        }

        /// <summary>
        /// Casts the row the player selected. Upgrades of that same row are included.
        /// </summary>
        public static void Use(Player player, SkillDef skill, bool keepArg)
        {
            if (player == null || skill == null || !SkillMath.Unlocked(player, skill))
            {
                return;
            }

            // Using any other skill breaks meditation.
            if (!delivering && skill.Op != "meditate")
            {
                Meditation.End();
            }

            // A downed player cannot cast any skill.
            if (!delivering && DownedBody.Active(player))
            {
                return;
            }

            // A feigning player casts nothing, as a ragdoll or in the Death Peace rest pose. After the 1.5 second grace,
            // using Feign Death or Death Peace again only stands them up early, for free, and casts nothing.
            if (!delivering && FeignBody.Active(player))
            {
                if (skill.Op == "feign" && !FeignBody.InCancelGrace(player))
                {
                    try
                    {
                        Statuses.Clear(player, "vc_feign");
                    }
                    catch (System.Exception ex)
                    {
                        UnityEngine.Debug.LogWarning("Valheim Classes could not clear the Feign Death status: " + ex.Message);
                    }

                    FeignBody.Finish(player);
                }

                return;
            }

            if (!keepArg)
            {
                skill = SkillMath.Best(player, skill.Button) ?? skill;
            }
            else if (skill.Op != "pet" && skill.Op != "shape" && skill.Op != "song")
            {
                skill = SkillMath.Effective(player, skill);
            }

            if (BlockedByForm(player, skill))
            {
                SkillAudit.Fail(player, skill, "in form");
                if (!delivering)
                {
                    EffectVisuals.Say(player, "You cannot do that in this form.");
                }

                return;
            }

            // These casts run their own fixed channel and finish in FinishRevivalCast.
            if (RevivalCast(skill) && !CanBeginRevivalCast(player, skill))
            {
                SkillAudit.Fail(player, skill, "cannot start");
                return;
            }

            // Meditate is a toggle, not a spell: no cast, cost, or cooldown.
            if (skill.Op == "meditate")
            {
                if (!delivering)
                {
                    Meditation.Toggle(player, skill);
                }

                return;
            }

            if (!delivering && DismissSameElemental(player, skill))
            {
                return;
            }

            if (!delivering && DismissNatureSpirit(player, skill))
            {
                return;
            }

            if (!delivering && DismissSameBeast(player, skill))
            {
                return;
            }

            // Casting Grim Possesion while it is already up cancels it immediately, with no eitr, cast time, or ready check.
            if (skill.Op == "grim" && GrimPossession.Cancel(player))
            {
                return;
            }

            // Pressing Somer-Assault again cancels the roll, stands the berserker back up, and starts the cooldown.
            if (!delivering && SomerAssault.Is(skill) && SomerAssault.Cancel(player))
            {
                return;
            }

            // Casting a held Cyclone or Tranquility again ends it, with no eitr, cast time, or ready check.
            if (!delivering && WildSpells.Cancel(player, skill))
            {
                return;
            }

            // Pressing Tree Form again stands the Druid back up for free. Using anything else ends it first.
            if (!delivering)
            {
                bool wasTree = TreeForm.End(player);
                if (wasTree && skill.Op == "treeform")
                {
                    EffectVisuals.Say(player, "You return to yourself.");
                    return;
                }
            }

            if (!delivering && CancelConcentration(player, skill))
            {
                return;
            }

            // Casting Spire Portal again closes the portal, or stops the long cast, for free.
            if (!delivering && SpirePortal.Is(skill) && !SpirePortal.Chosen && StopSpirePortal(player))
            {
                return;
            }

            if (skill.Op == "stats")
            {
                SkillAudit.Fail(player, skill, "passive");
                EffectVisuals.Say(player, skill.Name + " is always on.");
                return;
            }

            // The summon starts Primal Menagerie's cooldown, but the fusing cast is allowed through it.
            if (!Ready(player, skill) && !(skill.Op == "menagerie" && Menagerie.AllAlive(player)))
            {
                SkillAudit.Fail(player, skill, "not ready");
                EffectVisuals.Say(player, skill.Name + " is not ready.");
                return;
            }

            if ((ArrowSkill(skill) || (skill.ClassId == "ranger" && skill.Button == "arrowrain")) && !HoldingBow(player))
            {
                SkillAudit.Fail(player, skill, "need a bow");
                EffectVisuals.Say(player, "You need a bow in hand.");
                return;
            }

            if (skill.ClassId == "rogue" && skill.Button == "poison" && !HoldingSlashOrPierce(player))
            {
                SkillAudit.Fail(player, skill, "need a slash or pierce weapon");
                EffectVisuals.Say(player, "You need a slash or pierce weapon equipped.");
                return;
            }

            if (skill.ClassId == "paladin" && skill.Button == "bash" && !HoldingShield(player))
            {
                SkillAudit.Fail(player, skill, "need a shield");
                EffectVisuals.Say(player, "You need a shield.");
                return;
            }

            if (skill.ClassId == "paladin" && skill.Button == "bash" && !player.IsBlocking())
            {
                SkillAudit.Fail(player, skill, "not blocking");
                EffectVisuals.Say(player, "Shield Bash can only be used while blocking.");
                return;
            }

            if ((DivineSmite(skill) || PaladinCleave.Is(skill)) && PaladinCleave.RequiredWeapon(player) == null)
            {
                SkillAudit.Fail(player, skill, "need a melee weapon");
                EffectVisuals.Say(player, "You need a melee weapon in hand.");
                return;
            }

            if (skill.Button == "cloak" && InFight(player))
            {
                SkillAudit.Fail(player, skill, "in combat");
                EffectVisuals.Say(player, "You can only do that before a fight.");
                return;
            }

            if ((skill.Op == "explode" || skill.Op == "manifest") && PetService.Pet(player, 0) == null)
            {
                SkillAudit.Fail(player, skill, "no companion");
                EffectVisuals.Say(player, "You have no companion.");
                return;
            }

            // Dropping the form you are already in is free, so it never needs the eitr to enter it.
            if (!LeavingForm(player, skill) && !Afford(player, skill))
            {
                SkillAudit.Fail(player, skill, UsesEitr(skill) ? "not enough eitr" : "not enough stamina");
                return;
            }

            // The cap, the target, and the health price are checked before the cast starts.
            if (skill.Op == "possess" && !delivering)
            {
                Character foe;
                PendingCast busy;
                if (casts.TryGetValue(player.GetPlayerID(), out busy) && busy.Skill != null && busy.Skill.Button == skill.Button && busy.End > Time.time)
                {
                    return;
                }

                if (!Acquire(player, skill, out foe) || !Possession.Start(player, foe))
                {
                    SkillAudit.Fail(player, skill, "cannot possess");
                    return;
                }
            }

            // Spire Portal picks its spire on the map before the cast starts. Nothing is spent until the portal opens.
            if (!delivering && SpirePortal.Is(skill))
            {
                if (player.InInterior())
                {
                    EffectVisuals.Say(player, "You cannot open a portal indoors.");
                    return;
                }

                if (!SpirePortal.Chosen)
                {
                    SpireMap.BeginPick(player, skill);
                    return;
                }
            }

            // Grounding Recall needs a stone first, so nothing is spent without one.
            Vector3 grounded;
            bool stoneGone;
            if (skill.Op == "groundrecall" && !Grounding.TryGet(player, out grounded, out stoneGone))
            {
                SkillAudit.Fail(player, skill, stoneGone ? "grounding stone destroyed" : "not grounded");
                EffectVisuals.Say(player, stoneGone ? "Your Grounding Stone was destroyed." : "You are not grounded to a Grounding Stone.");
                return;
            }

            accepted = false;
            waive = false;
            if (!delivering)
            {
                if (RevivalCast(skill) || IsSpell(skill) || FormEntry(player, skill) || WarderSummon(skill) || NatureCallSummon(skill) || FieldDress(skill) || BindWoundsSkill.Is(skill))
                {
                    if (BeginCast(player, skill, keepArg))
                    {
                        return;
                    }
                }
                else
                {
                    CancelCast(player, null);
                }
            }

            SkillAudit.Open();
            Player previousDivinityCast = DivinitySkill.BeginClericCast(player, skill);
            try
            {
            switch (skill.Op)
            {
                case "light":
                    ToggleLight(player, skill);
                    break;
                case "taunt":
                    Taunt(player, skill.A, player);
                    Statuses.FromSkill(player, "vc_challenge", "armor", SkillMath.Lasting(player, skill), 1f, skill, true);
                    Accept();
                    break;
                case "intercept":
                    Intercept(player, skill);
                    break;
                case "clehammer":
                    BlessedHammer.Cast(player, skill);
                    Accept();
                    break;
                case "clesense":
                    SenseUndead.Cast(player, skill);
                    Accept();
                    break;
                case "cleturnundead":
                    TurnUndead.Cast(player, skill);
                    Accept();
                    break;
                case "clewrathhammer":
                    ClericSummons.CastHammer(player, skill);
                    Accept();
                    break;
                case "cleknight":
                    ClericSummons.CastKnight(player, skill);
                    Accept();
                    break;
                case "burst":
                    if (DivineSmite(skill))
                    {
                        Smite(player, skill);
                        break;
                    }

                    Burst(player, BurstCenter(player, skill), skill);
                    break;
                case "heal":
                    if (BindWoundsSkill.Is(skill))
                    {
                        BindWoundsSkill.Apply(player, skill);
                        Accept();
                        break;
                    }

                    Heal(player, skill, false);
                    break;
                case "healpet":
                    Heal(player, skill, true);
                    break;
                case "healsplit":
                    SplitHeal(player, skill);
                    break;
                case "hot":
                    Hot(player, skill);
                    break;
                case "bolt":
                    if (ArrowSkill(skill))
                    {
                        ArmArrow(player, skill);
                        break;
                    }

                    if (SacredFlame.Is(skill))
                    {
                        CastSacredFlame(player, skill);
                        break;
                    }

                    Bolt(player, skill);
                    break;
                case "lifetap":
                    LifeTap(player, skill);
                    break;
                case "slow":
                    if (ArrowSkill(skill))
                    {
                        ArmArrow(player, skill);
                        break;
                    }

                    Slow(player, skill);
                    break;
                case "stun":
                    if (ArrowSkill(skill))
                    {
                        ArmArrow(player, skill);
                        break;
                    }

                    Stun(player, skill);
                    break;
                case "monkstrike":
                    MonkAttacks.CastStrike(player, skill);
                    break;
                case "monkfear":
                    MonkAttacks.CastFear(player, skill);
                    break;
                case "buff":
                    if (PaladinCleave.Is(skill))
                    {
                        PaladinCleave.Cast(player, skill);
                        break;
                    }

                    if (HolyWeapon.Is(skill))
                    {
                        HolyWeapon.Cast(player, skill);
                        Accept();
                        break;
                    }

                    Buff(player, skill);
                    break;
                case "cleanse":
                    Cleanse(player, skill);
                    break;
                case "shield":
                    Shield(player, skill);
                    break;
                case "root":
                    if (ArrowSkill(skill))
                    {
                        ArmArrow(player, skill);
                        break;
                    }

                    if (GroveZones.Is(skill))
                    {
                        Grove(player, skill);
                        break;
                    }

                    if (GroveZones.IsSingle(skill))
                    {
                        Grip(player, skill);
                        break;
                    }

                    Root(player, skill);
                    break;
                case "mark":
                    Mark(player, skill);
                    break;
                case WildSpells.Solar:
                case WildSpells.Cyclone:
                case WildSpells.Tranquility:
                case WildSpells.Quake:
                case WildSpells.Stampede:
                    Wild(player, skill);
                    break;
                case "crows":
                    Crows(player, skill);
                    break;
                case "pet":
                    Summon(player, skill, 0);
                    break;
                case "tiny":
                    SummonTinyBones(player, skill);
                    break;
                case "spireportal":
                    if (SpirePortal.Open(player))
                    {
                        Accept();
                    }

                    break;
                case "grim":
                    GrimPossession.Begin(player, skill);
                    Accept();
                    break;
                case "field":
                    FieldZones.Cast(player, skill, FieldCenter(player));
                    Accept();
                    break;
                case "storm":
                    AreaStorm.Cast(player, skill, FieldCenter(player));
                    Accept();
                    break;
                case "beam":
                    Beam(player, skill);
                    break;
                case "drain":
                    if (DrainingEssence.Begin(player, skill, Look(player, Reach(player, skill))))
                    {
                        Accept();
                    }

                    break;
                case "tether":
                    if (BloodTether.Begin(player, skill, Look(player, Reach(player, skill))))
                    {
                        Accept();
                    }

                    break;
                case "command":
                    Command(player, skill);
                    break;
                case "pet2":
                    SummonSecond(player, skill);
                    break;
                case "shaggy":
                    SummonBeast(player, skill, BeastCompanions.LoxPrefab, BeastCompanions.LoxSlot);
                    break;
                case "crocodile":
                    SummonBeast(player, skill, BeastCompanions.CrocodilePrefab, BeastCompanions.CrocodileSlot);
                    break;
                case "leopard":
                    SummonBeast(player, skill, "Wolf", Menagerie.LeopardSlot);
                    break;
                case "menagerie":
                    if (!Menagerie.AllAlive(player))
                    {
                        SummonBeast(player, skill, "Wolf", Menagerie.WolfSlot);
                    }
                    else if (Menagerie.Request(player))
                    {
                        EffectVisuals.Say(player, skill.Name + ".");
                        Accept();
                    }

                    break;
                case "explode":
                    Explode(player, skill);
                    break;
                case "manifest":
                    Manifest(player, skill);
                    break;
                case "cocoon":
                    Cocoon(player, skill);
                    break;
                case "fusion":
                    if (PackFusion.Request(player))
                    {
                        EffectVisuals.Say(player, skill.Name + ".");
                        Accept();
                    }

                    break;
                case "elite":
                    if (!PetService.AnyLiving(player))
                    {
                        EffectVisuals.Say(player, "You have no companion.");
                        break;
                    }

                    string eliteArg = skill.Arg ?? string.Empty;
                    bool doubleDots = eliteArg.IndexOf("dots") >= 0;
                    bool orb = eliteArg.IndexOf("eitr") >= 0 && !doubleDots && eliteArg.IndexOf("sta") < 0;
                    Statuses.Clear(player, "vc_orb");
                    Statuses.FromSkill(player, "vc_elite", "pet", 99999f, 1f, skill, false, delegate (ClassStatus status)
                    {
                        status.DoubleDots = doubleDots;
                        status.CostMul = orb ? 0.5f : 1f;
                    });
                    PetService.MakeElite(player);
                    if (orb)
                    {
                        MagicianCastVfx.BurstOrbOfMastery(player.transform.position + (Vector3.up * 1.15f));
                    }

                    EffectVisuals.Say(player, skill.Name + ".");
                    Accept();
                    break;
                case "feign":
                    Feign(player, skill);
                    break;
                case "shape":
                    Shape(player, skill);
                    break;
                case "sleep":
                    Sleep(player, skill);
                    break;
                case "blink":
                    Blink(player, skill);
                    break;
                case "treeform":
                    Tree(player, skill);
                    break;
                case "arcaneshield":
                    Ward(player, skill);
                    break;
                case "groundrecall":
                    GroundingRecall(player);
                    break;
                case "recall":
                    Recall(player);
                    break;
                case "triad":
                    Triad(player, skill);
                    break;
                case "cannibalize":
                    if (player.GetHealth() <= skill.A + 1f)
                    {
                        EffectVisuals.Say(player, "Not enough health.");
                        break;
                    }

                    player.UseHealth(skill.A);
                    player.AddEitr(skill.B);
                    EffectVisuals.Flash(player.transform.position, "spirit", 3f);
                    Accept();
                    break;
                case "totem":
                    Totem(player, skill);
                    break;
                case "dot":
                    if (ArrowSkill(skill))
                    {
                        ArmArrow(player, skill);
                        break;
                    }

                    if (GroveZones.Is(skill))
                    {
                        Grove(player, skill);
                        break;
                    }

                    if (GroveZones.IsSingle(skill))
                    {
                        Grip(player, skill);
                        break;
                    }

                    Dot(player, skill);
                    break;
                case "possess":
                    Character chosen = Possession.Chosen(player);
                    if (chosen != null && Vector3.Distance(player.transform.position, chosen.transform.position) > Reach(player, skill) + 2.25f)
                    {
                        EffectVisuals.Say(player, "Target too far.");
                        break;
                    }

                    if (Possession.Place(player, chosen, skill))
                    {
                        NecromancerSounds.Broadcast(NecromancerSounds.KindPossessionCast, player.GetEyePoint(), 0.78f, 30f);
                        if (chosen != null)
                        {
                            NecromancerSounds.Broadcast(NecromancerSounds.KindPossessionHit, chosen.GetCenterPoint(), 0.84f, 32f);
                        }

                        Accept();
                    }

                    break;
                case "bond":
                    Bond(player, skill);
                    break;
                case "cremate":
                    Character offering = Cremation.Target(player);
                    if (offering == null)
                    {
                        EffectVisuals.Say(player, "Look at one of your tames or minions.");
                        break;
                    }

                    NecroVfx.Gesture(player, "staff_fireball0");
                    if (Cremation.Cast(player, offering))
                    {
                        Accept();
                    }

                    break;
                case "painlink":
                    if (PainDistribution.Begin(player, skill, Look(player, Reach(player, skill))))
                    {
                        Accept();
                    }

                    break;
                case "decoy":
                    Decoy(player, skill);
                    break;
                case "charm":
                    Charm(player, skill);
                    break;
                case "howl":
                    Howl(player, skill);
                    break;
                case "song":
                    Song(player, skill);
                    break;
                case "aria":
                    Statuses.FromSkill(player, "vc_aria", "song", skill.A, 2f, skill, true);
                    EffectVisuals.Say(player, "Aria.");
                    Accept();
                    break;
                case "arrowrain":
                    if (RangerShots.PrimeVolley(player, skill))
                    {
                        Accept();
                    }

                    break;
                case "trueshot":
                    ArmArrow(player, skill);
                    break;
                case "backstab":
                    BackstabStrike(player, skill);
                    break;
                case "assassinate":
                    string primed = skill.Arg.IndexOf("arc") >= 0 ? "arc" : "kill";
                    SaveSync.Write(player, NextKey, primed);
                    SaveSync.Write(player, NextSkillKey, skill.Id);
                    SkillAudit.Detail("primed " + primed);
                    EffectVisuals.Say(player, "The next strike from behind is ready.");
                    Accept();
                    break;
                case "pickpocket":
                    PickPocket(player, skill);
                    break;
                case "leap":
                    Leap(player, skill);
                    break;
                case "crashleap":
                    if (CrashingLeap.Begin(player, skill))
                    {
                        Accept();
                    }

                    break;
                case "somerassault":
                    if (SomerAssault.Begin(player, skill))
                    {
                        Accept();
                    }

                    break;
                case "stealth":
                    Stealth(player, skill);
                    break;
                case "track":
                    Track(player, skill);
                    break;
                case "raise":
                    accepted = Rescue.BeginRaise(player, skill);
                    break;
                case RebirthOp:
                case RuneOfRevival.Op:
                case ScrollOfRevival.Op:
                case RecallItems.RuneOp:
                case RecallItems.ScrollOp:
                    // Only a finished channel delivers these.
                    break;
                default:
                    if (ClassHooks.Has(skill))
                    {
                        if (ClassHooks.TryCast(player, skill))
                        {
                            Accept();
                        }

                        break;
                    }

                    EffectVisuals.Say(player, skill.Name + ".");
                    Accept();
                    break;
            }

            }
            finally
            {
                DivinitySkill.EndClericCast(previousDivinityCast);
            }

            Finish(player, skill);
        }

        /// <summary>
        /// The song this bard started most recently, or null when nothing is still playing.
        /// </summary>
        /// <param name="player">The bard.</param>
        /// <returns>The newest song still inside its duration.</returns>
        public static SkillDef ActiveSong(Player player)
        {
            Tune tune = NewestTune(player);
            return tune == null ? null : SongById(player, tune.SkillId);
        }

        /// <summary>
        /// Book text for the songs still playing. Empty when the bard is silent.
        /// </summary>
        /// <param name="player">The bard.</param>
        /// <returns>A short sentence listing the active songs.</returns>
        public static string SongLine(Player player)
        {
            List<Tune> list;
            if (player == null || !tunes.TryGetValue(player.GetPlayerID(), out list) || list.Count == 0)
            {
                return string.Empty;
            }

            PruneTunes(player, list);
            string names = string.Empty;
            int shown = 0;
            bool[] used = new bool[list.Count];
            for (int pick = 0; pick < list.Count; pick++)
            {
                int best = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    if (used[i])
                    {
                        continue;
                    }

                    if (best < 0 || list[i].SungAt < list[best].SungAt)
                    {
                        best = i;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                used[best] = true;
                SkillDef song = SongById(player, list[best].SkillId);
                if (song == null)
                {
                    continue;
                }

                if (names.Length > 0)
                {
                    names += ", ";
                }

                names += song.Name;
                shown++;
            }

            if (shown == 0)
            {
                return string.Empty;
            }

            return (shown == 1 ? " Song: " : " Songs: ") + names + ".";
        }

        /// <summary>
        /// True when one of this bard's songs carries the given effect word.
        /// </summary>
        /// <param name="player">The bard.</param>
        /// <param name="needle">An effect word such as mist or slow.</param>
        /// <returns>True when a living song's argument contains that word.</returns>
        public static bool AnySong(Player player, string needle)
        {
            if (player == null || string.IsNullOrEmpty(needle))
            {
                return false;
            }

            List<Tune> list;
            if (!tunes.TryGetValue(player.GetPlayerID(), out list))
            {
                return false;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].EndsAt <= Time.time)
                {
                    continue;
                }

                SkillDef song = SongById(player, list[i].SkillId);
                if (song != null && song.Arg != null && song.Arg.IndexOf(needle) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The strongest current value among this bard's songs that carry the effect word.
        /// </summary>
        /// <param name="player">The bard.</param>
        /// <param name="needle">An effect word such as speed or resist.</param>
        /// <returns>The best song value, or 0 when none match.</returns>
        public static float BestSongValue(Player player, string needle)
        {
            if (player == null || string.IsNullOrEmpty(needle))
            {
                return 0f;
            }

            List<Tune> list;
            if (!tunes.TryGetValue(player.GetPlayerID(), out list))
            {
                return 0f;
            }

            float best = 0f;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].EndsAt <= Time.time)
                {
                    continue;
                }

                SkillDef song = SongById(player, list[i].SkillId);
                if (song == null || song.Arg == null || song.Arg.IndexOf(needle) < 0)
                {
                    continue;
                }

                best = Mathf.Max(best, SkillMath.SongValue(player, song));
            }

            return best;
        }

        /// <summary>
        /// Refreshes every song this bard still has up. The server calls this about once a second.
        /// </summary>
        /// <param name="player">The bard.</param>
        public static void PulseSongs(Player player)
        {
            if (player == null)
            {
                return;
            }

            List<Tune> list;
            if (!tunes.TryGetValue(player.GetPlayerID(), out list))
            {
                return;
            }

            PruneTunes(player, list);
            if (player.IsDead() || DownedBody.Active(player))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    EndTune(player, list[i]);
                }

                list.Clear();
            }

            PublishSongs(player, list);
        }

        public static void TickLights()
        {
            TickNatureSpirit();
            TickOldPaladinLights();
            List<long> expired = null;
            foreach (KeyValuePair<long, GameObject> pair in lights)
            {
                if (pair.Value == null)
                {
                    continue;
                }

                float until;
                if (lightUntil.TryGetValue(pair.Key, out until) && Time.time >= until)
                {
                    Object.Destroy(pair.Value);
                    if (expired == null)
                    {
                        expired = new List<long>();
                    }

                    expired.Add(pair.Key);
                    continue;
                }

                if (pair.Value.name != "vc-grim-skull" && pair.Value.name != "vc-fireflies" && pair.Value.name != "vc-fire-orbs" && pair.Value.name != "vc-wizard-orbs" && pair.Value.name != "vc-glimmer")
                {
                    pair.Value.transform.Rotate(Vector3.up, 90f * Time.deltaTime, Space.World);
                }
                if (pair.Value.name == "vc-grim-skull")
                {
                    Vector3 at = pair.Value.transform.localPosition;
                    at.y = 1.6f + (Mathf.Sin(Time.time * 2.2f) * 0.12f);
                    pair.Value.transform.localPosition = at;
                    // The candle hangs on the player, so a local turn is measured from the way the player faces.
                    float look = Mathf.Sin(Time.time * (Mathf.PI * 2f / SkullLookSeconds)) * SkullLookDegrees;
                    pair.Value.transform.localRotation = Quaternion.Euler(0f, look, 0f);
                }
            }

            if (expired == null)
            {
                return;
            }

            for (int i = 0; i < expired.Count; i++)
            {
                long id = expired[i];
                lights.Remove(id);
                lightUntil.Remove(id);
                Player owner = PlayerById(id);
                if (owner != null)
                {
                    Statuses.Clear(owner, "vc_light");
                }
            }
        }

        /// <summary>
        /// Finishes spell casts whose time has run out, and drops a cast when the caster moves or dies.
        /// </summary>
        public static void TickCasts()
        {
            if (casts.Count == 0)
            {
                return;
            }

            castFinished.Clear();
            castDropped.Clear();
            foreach (KeyValuePair<long, PendingCast> pair in casts)
            {
                Player player = PlayerById(pair.Key);
                if (player == null || player.IsDead() || pair.Value.Skill == null
                    || (BindWoundsSkill.Is(pair.Value.Skill) && DownedBody.Active(player)))
                {
                    castDropped.Add(pair.Key);
                    continue;
                }

                if (RevivalCast(pair.Value.Skill) && !RevivalCastHolds(player, pair.Value))
                {
                    castDropped.Add(pair.Key);
                    continue;
                }

                bool grace = Time.time - pair.Value.Started < 0.2f;
                Vector3 flat = player.transform.position - pair.Value.Origin;
                flat.y = 0f;
                // Calling the pack or a nature companion survives walking and jogging; only running breaks it.
                bool moved = (WarderSummon(pair.Value.Skill) || NatureCallSummon(pair.Value.Skill))
                    ? player.IsRunning()
                    : player.GetVelocity().magnitude > 0.55f || flat.sqrMagnitude > 0.25f;
                if (UnbrokenCast(pair.Value.Skill))
                {
                    moved = false;
                }

                if (!grace && moved)
                {
                    castDropped.Add(pair.Key);
                    continue;
                }

                if (pair.Value.Scribe != null)
                {
                    TrainInscribe(player, pair.Value);
                }

                if (Time.time >= pair.Value.End)
                {
                    castFinished.Add(pair.Key);
                    continue;
                }

                GameObject bed;
                if (summonBed.TryGetValue(pair.Key, out bed) && bed != null)
                {
                    bed.transform.position = player.transform.position;
                }
            }

            for (int i = 0; i < castDropped.Count; i++)
            {
                long id = castDropped[i];
                PendingCast dropped;
                casts.TryGetValue(id, out dropped);
                Player player = PlayerById(id);
                casts.Remove(id);
                StopSummonBed(id);
                if (player != null)
                {
                    Statuses.Clear(player, "vc_cast");
                    if (!player.IsDead())
                    {
                        EffectVisuals.Say(player, "Your cast was interrupted.");
                    }

                    SkillAudit.Fail(player, dropped.Skill, "interrupted");
                }
            }

            for (int i = 0; i < castFinished.Count; i++)
            {
                CompleteCast(castFinished[i]);
            }
        }

        /// <summary>
        /// Stops a spell that is still being cast. A hit calls this.
        /// </summary>
        /// <param name="player">The caster who was hit.</param>
        public static void Interrupt(Player player)
        {
            PendingCast pending;
            if (player != null && casts.TryGetValue(player.GetPlayerID(), out pending) && UnbrokenCast(pending.Skill))
            {
                return;
            }

            CancelCast(player, "Your cast was interrupted.");
        }

        /// <summary>
        /// Drops this player's class buffs, song, light, shape, primed shot, and cast. Pets are dismissed separately.
        /// </summary>
        /// <param name="player">The player who changed class.</param>
        public static void DropClassEffects(Player player)
        {
            DruidFormSave.CancelPending(player);
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            MonkFlyingKick.Cancel(player);
            Meditation.End();
            CancelCast(player, null);
            GameObject light;
            if (lights.TryGetValue(id, out light) && light != null)
            {
                UnityEngine.Object.Destroy(light);
            }

            lights.Remove(id);
            lightUntil.Remove(id);
            nocks.Remove(id);
            shapeCycle.Remove(id);
            bool stealth = Statuses.Has(player, "vc_stealth");
            StopSongs(player);
            SaveSync.Write(player, NextKey, string.Empty);
            SaveSync.Write(player, NextSkillKey, string.Empty);

            EndTrackedForm(player);
            ShapeBody.Clear(player);
            TreeForm.End(player);
            Statuses.ClearClass(player);
            if (stealth)
            {
                GameRefs.SetCrouch(player, false);
            }
        }

        private static bool BeginCast(Player player, SkillDef skill, bool keepArg)
        {
            float time = CastSeconds(player, skill);
            if (time <= 0f)
            {
                return false;
            }

            long id = player.GetPlayerID();
            PendingCast existing;
            if (casts.TryGetValue(id, out existing) && existing.Skill != null && existing.Skill.Button == skill.Button && existing.End > Time.time)
            {
                return true;
            }

            if (casts.ContainsKey(id))
            {
                casts.Remove(id);
                StopSummonBed(id);
                Statuses.Clear(player, "vc_cast");
            }

            bool walkCall = WarderSummon(skill) || NatureCallSummon(skill);
            if (!UnbrokenCast(skill) && (walkCall ? player.IsRunning() : player.GetVelocity().magnitude > 0.55f))
            {
                SkillAudit.Fail(player, skill, "stand still");
                EffectVisuals.Say(player, walkCall ? "Stop running." : "Stand still.");
                return true;
            }

            PendingCast cast = new PendingCast();
            cast.Skill = skill;
            cast.KeepArg = keepArg;
            cast.Started = Time.time;
            cast.End = Time.time + time;
            cast.Origin = player.transform.position;
            cast.Facing = player.transform.forward;
            if (skill.ClassId == "wizard" && skill.Op == "triad" && skill.Button != "fourfold")
            {
                cast.TriadElement = RollTriadElement(player);
            }

            if (NatureCallSummon(skill))
            {
                cast.SummonPrefab = PickNatureAnimal();
            }

            if (RevivalCast(skill) && !ArmRevivalCast(player, ref cast))
            {
                SkillAudit.Fail(player, skill, "cannot start");
                return true;
            }

            casts[id] = cast;
            if (BindWoundsSkill.Is(skill))
            {
                MonkMendSound.Play(player);
            }
            SkillAudit.Channel(player, skill, time);
            ArmSummonSound(player, id, skill);
            // After the line above, which clears the last cast and would send the runners away.
            if (WarderSummon(skill))
            {
                PackArrival.Start(id, PetService.PackSize(Progress.GetLevel(player)), time, cast.Origin, cast.Facing);
                EffectVisuals.Say(player, "A Full Moon Shines");
            }
            else if (NatureCallSummon(skill))
            {
                PackArrival.StartCompanion(id, cast.SummonPrefab, time, cast.Origin, cast.Facing);
            }

            return true;
        }

        // ---- Rebirth, Inscribe Rune, and Inscribe Scroll ----

        private const string RebirthOp = "rebirth";

        private static bool RevivalCast(SkillDef skill)
        {
            return skill != null && (skill.Op == RebirthOp || skill.Op == RuneOfRevival.Op || skill.Op == ScrollOfRevival.Op || RecallItems.IsRecallCraft(skill));
        }

        private static bool ScribeCast(SkillDef skill)
        {
            return skill != null && (skill.Op == RuneOfRevival.Op || skill.Op == ScrollOfRevival.Op || RecallItems.IsRecallCraft(skill));
        }

        /// <summary>
        /// Which inscription the local player is running right now.
        /// </summary>
        /// <returns>1 while Inscribe Rune of Revive runs, 2 while Inscribe Scroll of Revive runs, or 0 otherwise.</returns>
        internal static int LocalScribeKind()
        {
            Player local = Player.m_localPlayer;
            PendingCast cast;
            if (local == null || !casts.TryGetValue(local.GetPlayerID(), out cast) || cast.Skill == null)
            {
                return InscribeSounds.KindNone;
            }

            if (cast.Skill.Op == RuneOfRevival.Op || cast.Skill.Op == RecallItems.RuneOp)
            {
                return InscribeSounds.KindRune;
            }

            return (cast.Skill.Op == ScrollOfRevival.Op || cast.Skill.Op == RecallItems.ScrollOp) ? InscribeSounds.KindScroll : InscribeSounds.KindNone;
        }

        // Inscribe Rune survives walking, running, and hits.
        private static bool UnbrokenCast(SkillDef skill)
        {
            return skill != null && (skill.Op == RuneOfRevival.Op || skill.Op == RecallItems.RuneOp);
        }

        private static bool CanBeginRevivalCast(Player player, SkillDef skill)
        {
            PendingCast busy;
            if (casts.TryGetValue(player.GetPlayerID(), out busy) && busy.Skill != null && busy.Skill.Op == skill.Op)
            {
                if (skill.Op == RuneOfRevival.Op)
                {
                    EffectVisuals.Say(player, "You are already etching a rune.");
                }
                else if (skill.Op == ScrollOfRevival.Op)
                {
                    EffectVisuals.Say(player, "You are already writing a scroll.");
                }

                return false;
            }

            if (skill.Op == RuneOfRevival.Op)
            {
                return RuneOfRevival.CanInscribe(player);
            }

            if (skill.Op == ScrollOfRevival.Op)
            {
                return ScrollOfRevival.CanInscribe(player);
            }

            if (RecallItems.IsRecallCraft(skill))
            {
                return RecallItems.CanInscribe(player, skill);
            }

            if (WildSpells.TranquilityAt(player) == null)
            {
                EffectVisuals.Say(player, "Stand inside Tranquility.");
                return false;
            }

            return true;
        }

        // Runs once the cast is certain to start. Rebirth pays and starts its cooldown here, as Resurrection does.
        private static bool ArmRevivalCast(Player player, ref PendingCast cast)
        {
            cast.Caster = player;
            if (ScribeCast(cast.Skill))
            {
                cast.Scribe = new ScribeProgress();
            }

            if (cast.Skill.Op == RuneOfRevival.Op)
            {
                cast.Blank = RuneOfRevival.HeldEmpty(player);
                return cast.Blank != null;
            }

            // Inscribe Scroll of Revive only starts with a Blank Scroll equipped in the hand. Remember that scroll,
            // so the writing stops if it is unequipped, swapped, or lost, even when another blank is still carried.
            if (cast.Skill.Op == ScrollOfRevival.Op)
            {
                cast.Blank = ScrollOfRevival.HeldBlank(player);
                if (cast.Blank == null)
                {
                    ScrollOfRevival.CanInscribe(player);
                    return false;
                }

                return true;
            }

            if (RecallItems.IsRecallCraft(cast.Skill))
            {
                cast.Blank = RecallItems.HeldBlank(player, cast.Skill);
                if (cast.Blank == null)
                {
                    RecallItems.CanInscribe(player, cast.Skill);
                    return false;
                }

                return true;
            }

            if (cast.Skill.Op == RebirthOp)
            {
                cast.Grove = WildSpells.TranquilityAt(player);
                cast.Fallen = RevivalAid.FindTarget(player);
                if (cast.Grove == null || cast.Fallen == null)
                {
                    return false;
                }

                Spend(player, cast.Skill);
                Arm(player, cast.Skill);
            }

            return true;
        }

        // Whole seconds of this inscription already paid out as Inscribe experience.
        private sealed class ScribeProgress
        {
            public int Paid;
        }

        // One grant per whole second spent inscribing, including seconds of an inscription that is later interrupted.
        private static void TrainInscribe(Player player, PendingCast cast)
        {
            int spent = Time.time >= cast.End
                ? Mathf.RoundToInt(cast.End - cast.Started)
                : Mathf.FloorToInt(Time.time - cast.Started);
            while (cast.Scribe.Paid < spent)
            {
                cast.Scribe.Paid++;
                InscribeSkill.GrantSecond(player);
            }
        }

        private static bool RevivalCastHolds(Player player, PendingCast cast)
        {
            if (cast.Caster == null || cast.Caster != player || DownedBody.IsDowned(player))
            {
                return false;
            }

            if (cast.Skill.Op == RuneOfRevival.Op)
            {
                return cast.Blank != null && RuneOfRevival.HeldEmpty(player) == cast.Blank;
            }

            if (cast.Skill.Op == ScrollOfRevival.Op)
            {
                return cast.Blank != null && ScrollOfRevival.HeldBlank(player) == cast.Blank;
            }

            if (RecallItems.IsRecallCraft(cast.Skill))
            {
                return cast.Blank != null && RecallItems.HeldBlank(player, cast.Skill) == cast.Blank;
            }

            return WildSpells.TranquilityUp(cast.Grove);
        }

        private static void FinishRevivalCast(Player player, PendingCast cast)
        {
            if (!RevivalCastHolds(player, cast) || !SkillMath.Unlocked(player, cast.Skill))
            {
                return;
            }

            SkillAudit.Open();
            accepted = false;
            waive = false;
            if (cast.Skill.Op == RuneOfRevival.Op)
            {
                accepted = RuneOfRevival.Finish(player, cast.Blank);
            }
            else if (cast.Skill.Op == ScrollOfRevival.Op)
            {
                accepted = ScrollOfRevival.Finish(player, cast.Blank);
            }
            else if (RecallItems.IsRecallCraft(cast.Skill))
            {
                accepted = RecallItems.Finish(player, cast.Skill, cast.Blank);
            }
            else if (RevivalAid.Revive(player, cast.Fallen, cast.Skill.A))
            {
                // Already paid for and on cooldown since the channel began.
                accepted = true;
                waive = true;
            }

            Finish(player, cast.Skill);
        }

        // A magician elemental holds one seamless loop for the whole channel. Greater forms use the same loop.
        private static void ArmSummonSound(Player player, long id, SkillDef skill)
        {
            StopSummonBed(id);
            if (!ElementalSummon(skill))
            {
                return;
            }

            GameObject bed = StartElementalBed(player.transform.position, ElementalKind(skill));
            if (bed != null)
            {
                summonBed[id] = bed;
            }
        }

        // Every way a cast ends comes through here.
        private static void StopSummonBed(long id)
        {
            PackArrival.Stop(id);
            GameObject bed;
            if (summonBed.TryGetValue(id, out bed) && bed != null)
            {
                UnityEngine.Object.Destroy(bed);
            }

            summonBed.Remove(id);
        }

        // Earth uses the lava bed, water the ocean bed, air the wind bed, and fire a fire loop. One-shot clips are not repeated.
        private static GameObject StartElementalBed(Vector3 point, string kind)
        {
            AudioClip clip = null;
            if (kind == "earth")
            {
                clip = LavaLoopClip();
            }
            else if (kind == "water" && AudioMan.instance != null)
            {
                clip = AudioMan.instance.m_oceanAudio;
            }
            else if (kind == "air" && AudioMan.instance != null)
            {
                clip = AudioMan.instance.m_windAudio;
            }
            else if (kind == "fire")
            {
                clip = FireLoopClip();
            }

            if (clip == null)
            {
                return null;
            }

            GameObject go = new GameObject("vc-element-bed");
            go.transform.position = point;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.dopplerLevel = 0f;
            src.spatialBlend = 1f;
            src.minDistance = 2f;
            src.maxDistance = 18f;
            src.rolloffMode = AudioRolloffMode.Linear;
            State.ClassAudio.Apply(src, 0.8f, true);
            State.ClassAudio.RouteSfxMixer(src);
            src.Play();
            return go;
        }

        private static AudioClip LavaLoopClip()
        {
            if (AudioMan.instance != null)
            {
                AudioClip lava = DesignedLoop(AudioMan.instance.m_lavaLoopPrefab);
                if (lava != null)
                {
                    return lava;
                }
            }

            return LoopClip("sfx_magma_loop");
        }

        private static AudioClip LoopClip(string name)
        {
            if (ZNetScene.instance == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            return DesignedLoop(ZNetScene.instance.GetPrefab(name));
        }

        // A prefab counts only when an AudioSource on it is already set to loop. That is a clip made to join without a seam.
        private static AudioClip DesignedLoop(GameObject prefab)
        {
            if (prefab == null)
            {
                return null;
            }

            AudioSource[] sources = prefab.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource src = sources[i];
                if (src == null || !src.loop)
                {
                    continue;
                }

                if (src.clip != null)
                {
                    return src.clip;
                }

                ZSFX sfx = src.GetComponent<ZSFX>();
                if (sfx != null && sfx.m_audioClips != null && sfx.m_audioClips.Length > 0 && sfx.m_audioClips[0] != null)
                {
                    return sfx.m_audioClips[0];
                }
            }

            return null;
        }

        // Named fire loops are not always loaded. A campfire's flame is, and it is already a seamless loop.
        private static AudioClip FireLoopClip()
        {
            string[] names = { "sfx_fire_loop", "sfx_EternalPyre_Fire_Loop", "sfx_trollfire_fire_loop", "fire_pit", "bonfire" };
            for (int i = 0; i < names.Length; i++)
            {
                AudioClip named = LoopClip(names[i]);
                if (named != null)
                {
                    return named;
                }

                AudioClip flame = FlameLoop(names[i]);
                if (flame != null)
                {
                    return flame;
                }
            }

            if (ZNetScene.instance == null || ZNetScene.instance.m_prefabs == null)
            {
                return null;
            }

            List<GameObject> prefabs = ZNetScene.instance.m_prefabs;
            for (int i = 0; i < prefabs.Count; i++)
            {
                GameObject prefab = prefabs[i];
                if (prefab == null)
                {
                    continue;
                }

                string name = prefab.name;
                if (name.IndexOf("fire", System.StringComparison.OrdinalIgnoreCase) < 0 || name.IndexOf("loop", System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                AudioClip found = DesignedLoop(prefab);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static AudioClip FlameLoop(string name)
        {
            if (ZNetScene.instance == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(name);
            if (prefab == null)
            {
                return null;
            }

            Fireplace pit = prefab.GetComponentInChildren<Fireplace>(true);
            if (pit == null || pit.m_firePrefab == null)
            {
                return null;
            }

            return DesignedLoop(pit.m_firePrefab);
        }


        private static readonly Dictionary<long, SkillDef> natureHeld = new Dictionary<long, SkillDef>();
        private static readonly Dictionary<long, float> natureSince = new Dictionary<long, float>();
        private static readonly HashSet<long> natureSeen = new HashSet<long>();

        private static bool NatureSpiritSkill(SkillDef skill)
        {
            return skill != null && skill.ClassId == "druid" && skill.Button == "spirit";
        }

        private static bool NatureSpiritHeld(Player player, SkillDef skill)
        {
            return player != null && NatureSpiritSkill(skill) && natureHeld.ContainsKey(player.GetPlayerID());
        }

        private static void HoldNatureSpirit(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            natureHeld[id] = skill;
            natureSince[id] = Time.time;
            natureSeen.Remove(id);
        }

        private static bool DismissNatureSpirit(Player player, SkillDef skill)
        {
            if (!NatureSpiritSkill(skill) || player == null)
            {
                return false;
            }

            long id = player.GetPlayerID();
            if (!natureHeld.ContainsKey(id) && !PetService.NatureSpiritAlive(player))
            {
                return false;
            }

            if (!PetService.NatureSpiritAlive(player) && natureHeld.ContainsKey(id) && !natureSeen.Contains(id))
            {
                // The summon is still arriving. Do not treat this click as a dismiss yet.
                return false;
            }

            PetService.DismissLook(player, "nature");
            SkillDef held;
            if (!natureHeld.TryGetValue(id, out held) || held == null)
            {
                held = skill;
            }

            natureHeld.Remove(id);
            natureSince.Remove(id);
            natureSeen.Remove(id);
            Arm(player, held);
            EffectVisuals.Say(player, "Nature Spirit is dismissed.");
            return true;
        }

        private static void TickNatureSpirit()
        {
            if (natureHeld.Count == 0)
            {
                return;
            }

            List<long> done = null;
            foreach (KeyValuePair<long, SkillDef> pair in natureHeld)
            {
                Player owner = PlayerById(pair.Key);
                bool alive = owner != null && PetService.NatureSpiritAlive(owner);
                if (alive)
                {
                    natureSeen.Add(pair.Key);
                    continue;
                }

                float since;
                natureSince.TryGetValue(pair.Key, out since);
                bool seen = natureSeen.Contains(pair.Key);
                if (!seen && Time.time - since < 4f)
                {
                    continue;
                }

                if (done == null)
                {
                    done = new List<long>();
                }

                done.Add(pair.Key);
            }

            if (done == null)
            {
                return;
            }

            for (int i = 0; i < done.Count; i++)
            {
                long id = done[i];
                SkillDef skill;
                natureHeld.TryGetValue(id, out skill);
                natureHeld.Remove(id);
                natureSince.Remove(id);
                natureSeen.Remove(id);
                Player owner = PlayerById(id);
                if (owner != null && skill != null)
                {
                    Arm(owner, skill);
                }
            }
        }

        // Pressing a Beastlord summon again while the animal is out sends it away and starts the cooldown.
        private static bool DismissSameBeast(Player player, SkillDef skill)
        {
            if (player == null || skill == null || skill.ClassId != "beastlord")
            {
                return false;
            }

            int[] slots;
            int full = 1;
            if (skill.Op == "pet" && skill.Button == "warder")
            {
                slots = PetService.WarderSlots();
                // Only the Warder itself counts; leftover pack wolves do not block a fresh summon.
                if (PetService.LivingIn(player, new int[] { 0 }) == 0)
                {
                    return false;
                }
            }
            else if (skill.Op == "shaggy")
            {
                slots = new int[] { BeastCompanions.LoxSlot };
            }
            else if (skill.Op == "crocodile")
            {
                slots = new int[] { BeastCompanions.CrocodileSlot };
            }
            else if (skill.Op == "leopard")
            {
                slots = new int[] { Menagerie.LeopardSlot };
            }
            else if (skill.Op == "menagerie")
            {
                // With all five alive the cast fuses them; with none left it summons again.
                slots = Menagerie.AllSlots;
                int members = PetService.LivingIn(player, Menagerie.MemberSlots);
                bool giant = PetService.LivingIn(player, new int[] { Menagerie.FusedSlot }) > 0;
                if (!giant && (members == 0 || members >= Menagerie.MemberSlots.Length))
                {
                    return false;
                }

                full = 1;
            }
            else
            {
                return false;
            }

            if (skill.Op != "pet" && PetService.LivingIn(player, slots) < full)
            {
                return false;
            }

            PetService.DismissSlots(player, slots);
            Arm(player, skill);
            EffectVisuals.Say(player, "Dismissed.");
            return true;
        }

        private static bool DismissSameElemental(Player player, SkillDef skill)
        {
            if (!ElementalSummon(skill))
            {
                return false;
            }

            string look = LookOf(skill);
            if (look.Length == 0 || !PetService.SameLook(player, look))
            {
                return false;
            }

            PetService.DismissLook(player, look);
            EffectVisuals.Say(player, "Your elemental is dismissed.");
            return true;
        }

        private static bool ElementalSummon(SkillDef skill)
        {
            return skill != null && skill.ClassId == "magician" && skill.Op == "pet";
        }

        private static string ElementalKind(SkillDef skill)
        {
            string arg = skill.Arg ?? string.Empty;
            if (arg.IndexOf("StoneGolem") >= 0)
            {
                return "earth";
            }

            if (arg.IndexOf("BlobFrost") >= 0)
            {
                return "water";
            }

            if (arg.IndexOf("Wraith") >= 0)
            {
                return "air";
            }

            if (arg.IndexOf("Surtling") >= 0)
            {
                return "fire";
            }

            return string.Empty;
        }

        private static string ElementalArrive(SkillDef skill)
        {
            switch (ElementalKind(skill))
            {
                case "earth":
                    return "sfx_stonegolem_wakeup";
                case "water":
                    return "sfx_blob_alerted";
                case "air":
                    return "sfx_wraith_alerted";
                case "fire":
                    return "sfx_imp_alerted";
                default:
                    return "sfx_spawn";
            }
        }

        // True when this press only ended something: the map pick, the running cast, or the open portal.
        private static bool StopSpirePortal(Player player)
        {
            if (SpireMap.Picking)
            {
                SpireMap.StopPicking(true);
                return true;
            }

            PendingCast pending;
            if (casts.TryGetValue(player.GetPlayerID(), out pending) && SpirePortal.Is(pending.Skill))
            {
                CancelCast(player, "Spire Portal cancelled.");
                return true;
            }

            return SpirePortal.Close(player);
        }

        private static void CancelCast(Player player, string message)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            PendingCast pending;
            if (!casts.TryGetValue(id, out pending))
            {
                return;
            }

            casts.Remove(id);
            StopSummonBed(id);
            Statuses.Clear(player, "vc_cast");
            SkillAudit.Fail(player, pending.Skill, string.IsNullOrEmpty(message) ? "cancelled" : message);
            if (!string.IsNullOrEmpty(message))
            {
                EffectVisuals.Say(player, message);
            }
        }

        private static void CompleteCast(long id)
        {
            PendingCast cast;
            if (!casts.TryGetValue(id, out cast))
            {
                return;
            }

            casts.Remove(id);
            Player player = PlayerById(id);
            if (player != null)
            {
                Statuses.Clear(player, "vc_cast");
            }

            bool pack = WarderSummon(cast.Skill) || NatureCallSummon(cast.Skill);
            if (player == null || player.IsDead() || cast.Skill == null)
            {
                StopSummonBed(id);
                return;
            }

            // The runners stay on their spots while the real animals are spawned.
            if (!pack)
            {
                StopSummonBed(id);
            }

            if (RevivalCast(cast.Skill))
            {
                FinishRevivalCast(player, cast);
                return;
            }

            delivering = true;
            deliveringTriadElement = cast.TriadElement;
            deliveringSummonPrefab = cast.SummonPrefab;
            try
            {
                accepted = false;
                // The real animal stands where the runner was sent, not where the caster has walked since.
                PetService.CastSpot = pack ? SummonSpot.At(cast.Origin, cast.Facing) : null;
                Use(player, cast.Skill, cast.KeepArg);
                if (pack && accepted)
                {
                    PackArrival.Arrive(id);
                }
            }
            finally
            {
                delivering = false;
                deliveringTriadElement = null;
                deliveringSummonPrefab = null;
                PetService.CastSpot = null;
                if (pack)
                {
                    StopSummonBed(id);
                }
            }
        }

        private static float oldPaladinLightWait;

        // Sacred Light is retired. Other classes still use the same light toggle.
        private static void TickOldPaladinLights()
        {
            oldPaladinLightWait -= Time.deltaTime;
            if (oldPaladinLightWait > 0f)
            {
                return;
            }

            oldPaladinLightWait = 1f;
            Player local = Player.m_localPlayer;
            if (local != null)
            {
                ClearOldPaladinLight(local);
            }

            List<Player> players = GameRefs.Players;
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    Player player = players[i];
                    if (player != null && player != local)
                    {
                        ClearOldPaladinLight(player);
                    }
                }
            }
        }

        private static void ClearOldPaladinLight(Player player)
        {
            if (player == null || ClassSave.GetClassId(player) != "paladin")
            {
                return;
            }

            long id = player.GetPlayerID();
            GameObject tracked;
            if (lights.TryGetValue(id, out tracked)
                && (tracked == null || tracked.transform.IsChildOf(player.transform)))
            {
                if (tracked != null)
                {
                    tracked.SetActive(false);
                    UnityEngine.Object.Destroy(tracked);
                }

                lights.Remove(id);
                lightUntil.Remove(id);
            }

            for (int i = player.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = player.transform.GetChild(i);
                if (child.name == "vc-light")
                {
                    child.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            }

            Statuses.ForgetPending(player, "vc_light");
            if (Statuses.Has(player, "vc_light"))
            {
                Statuses.Clear(player, "vc_light");
            }
        }

        private static void ToggleLight(Player player, SkillDef skill)
        {
            if (skill != null && skill.ClassId == "paladin")
            {
                ClearOldPaladinLight(player);
                return;
            }

            long id = player.GetPlayerID();
            GameObject existing;
            if (lights.TryGetValue(id, out existing) && existing != null)
            {
                Object.Destroy(existing);
                lights.Remove(id);
                lightUntil.Remove(id);
                Statuses.Clear(player, "vc_light");
                Accept();
                return;
            }

            int level = Progress.GetLevel(player);
            if (level < 1)
            {
                level = 1;
            }

            float seconds = 900f;
            bool skull = skill.ClassId == "necromancer";
            bool fireflies = skill.ClassId == "druid";
            bool fireOrbs = skill.ClassId == "magician";
            bool wizardOrbs = skill.ClassId == "wizard";
            bool glimmer = skill.ClassId == "enchanter";
            bool centered = fireflies || fireOrbs || wizardOrbs || glimmer;
            GameObject go = new GameObject(skull ? "vc-grim-skull" : fireflies ? "vc-fireflies" : fireOrbs ? "vc-fire-orbs" : wizardOrbs ? "vc-wizard-orbs" : glimmer ? "vc-glimmer" : "vc-light");
            go.transform.SetParent(player.transform, false);
            go.transform.localPosition = centered ? new Vector3(0f, 1.3f, 0f) : new Vector3(0.8f, 1.6f, 0f);
            if (skull)
            {
                BuildFloatingSkull(go);
            }

            if (fireflies)
            {
                BuildFireflies(go);
            }

            if (fireOrbs)
            {
                BuildFireOrbs(go);
            }

            if (wizardOrbs)
            {
                BuildWizardOrbs(go);
                EffectVisuals.Flash(player.transform.position + (Vector3.up * 1.3f), "blue", 2.5f);
            }

            if (glimmer)
            {
                EnchanterVfx.BuildGlimmerOrbs(go);
                EffectVisuals.Flash(player.transform.position + (Vector3.up * 1.3f), "violet", 2.2f);
            }
            Light light = go.AddComponent<Light>();
            float span = Mathf.Clamp01((level - 1) / 79f);
            light.color = EffectVisuals.ColorOf(skill.Arg);
            light.range = Mathf.Lerp(skill.A, skill.A * 2.4f, span) * NatureSkill.Factor(player);
            light.intensity = Mathf.Lerp(0.65f, 1.5f, span);
            lights[id] = go;
            lightUntil[id] = Time.time + seconds;
            Statuses.FromSkill(player, "vc_light", skill.Arg, seconds, 1f, skill, true);
            EffectVisuals.Say(player, skill.Name + " for " + Mathf.RoundToInt(seconds / 60f) + " min.");
            Accept();
        }



        private static Material fireflyGlow;

        /// <summary>
        /// Adds a few glowing fireflies that circle the druid on the Firefly light.
        /// </summary>
        /// <param name="root">The light object the fireflies are built on.</param>
        private static void BuildFireflies(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            if (fireflyGlow == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null)
                {
                    shader = Shader.Find("Custom/Piece");
                }

                if (shader != null)
                {
                    fireflyGlow = new Material(shader);
                    fireflyGlow.name = "vc-firefly-glow";
                    Color glow = new Color(0.85f, 1f, 0.35f, 1f);
                    fireflyGlow.color = glow;
                    if (fireflyGlow.HasProperty("_EmissionColor"))
                    {
                        fireflyGlow.EnableKeyword("_EMISSION");
                        fireflyGlow.SetColor("_EmissionColor", glow * 2.5f);
                    }
                }
            }

            const int count = 5;
            for (int i = 0; i < count; i++)
            {
                GameObject fly = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                fly.name = "vc-firefly";
                Collider body = fly.GetComponent<Collider>();
                if (body != null)
                {
                    Object.Destroy(body);
                }

                fly.transform.SetParent(root.transform, false);
                float size = 0.07f + (0.015f * (i % 3));
                fly.transform.localScale = new Vector3(size, size, size);
                Renderer renderer = fly.GetComponent<Renderer>();
                if (renderer != null && fireflyGlow != null)
                {
                    renderer.sharedMaterial = fireflyGlow;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                FireflyOrbit orbit = fly.AddComponent<FireflyOrbit>();
                orbit.Radius = 0.75f + (0.14f * i);
                orbit.Height = -0.25f + (0.16f * i);
                orbit.Speed = (i % 2 == 0 ? 1f : -1f) * (70f + (17f * i));
                orbit.Phase = i * (360f / count);
                orbit.Bob = 0.08f + (0.03f * (i % 3));
                orbit.BobSpeed = 1.6f + (0.35f * i);
            }
        }

        /// <summary>
        /// Moves one firefly around its light in a circle, with a small bob and blink.
        /// </summary>
        private sealed class FireflyOrbit : MonoBehaviour
        {
            public float Radius = 0.9f;
            public float Height;
            public float Speed = 80f;
            public float Phase;
            public float Bob = 0.1f;
            public float BobSpeed = 2f;
            private Vector3 baseScale;
            private float age;

            private void Start()
            {
                baseScale = transform.localScale;
                Place();
            }

            private void Update()
            {
                age += Time.deltaTime;
                Place();
            }

            private void Place()
            {
                float angle = (Phase + (Speed * age)) * Mathf.Deg2Rad;
                float y = Height + (Mathf.Sin(age * BobSpeed + Phase) * Bob);
                transform.localPosition = new Vector3(Mathf.Cos(angle) * Radius, y, Mathf.Sin(angle) * Radius);
                float blink = 0.65f + (0.35f * Mathf.Abs(Mathf.Sin(age * (BobSpeed * 0.8f) + Phase)));
                transform.localScale = baseScale * blink;
            }
        }


        private static Material fireOrbGlow;

        /// <summary>
        /// Adds a few small glowing fire orbs that circle the magician on the Mote light.
        /// </summary>
        /// <param name="root">The light object the fire orbs are built on.</param>
        private static void BuildFireOrbs(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            if (fireOrbGlow == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null)
                {
                    shader = Shader.Find("Custom/Piece");
                }

                if (shader != null)
                {
                    fireOrbGlow = new Material(shader);
                    fireOrbGlow.name = "vc-fire-orb-glow";
                    Color glow = new Color(1f, 0.45f, 0.12f, 1f);
                    fireOrbGlow.color = glow;
                    if (fireOrbGlow.HasProperty("_EmissionColor"))
                    {
                        fireOrbGlow.EnableKeyword("_EMISSION");
                        fireOrbGlow.SetColor("_EmissionColor", glow * 2.5f);
                    }
                }
            }

            const int count = 4;
            for (int i = 0; i < count; i++)
            {
                GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                orb.name = "vc-fire-orb";
                Collider body = orb.GetComponent<Collider>();
                if (body != null)
                {
                    Object.Destroy(body);
                }

                orb.transform.SetParent(root.transform, false);
                float size = 0.09f + (0.02f * (i % 2));
                orb.transform.localScale = new Vector3(size, size, size);
                Renderer renderer = orb.GetComponent<Renderer>();
                if (renderer != null && fireOrbGlow != null)
                {
                    renderer.sharedMaterial = fireOrbGlow;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                FireflyOrbit orbit = orb.AddComponent<FireflyOrbit>();
                orbit.Radius = 0.7f + (0.16f * i);
                orbit.Height = -0.2f + (0.15f * i);
                orbit.Speed = (i % 2 == 0 ? 1f : -1f) * (60f + (15f * i));
                orbit.Phase = i * (360f / count);
                orbit.Bob = 0.07f + (0.025f * (i % 3));
                orbit.BobSpeed = 2.2f + (0.4f * i);
            }
        }

        private static readonly Material[] wizardOrbGlow = new Material[4];
        private static Material wizardOrbParticle;

        /// <summary>
        /// Adds four orbiting elemental orbs, one each for earth, frost, lightning, and fire, on the wizard Spark light.
        /// </summary>
        /// <param name="root">The light object the elemental orbs are built on.</param>
        private static void BuildWizardOrbs(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            Color[] cores =
            {
                new Color(0.85f, 0.58f, 0.22f, 1f),
                new Color(0.75f, 0.95f, 1f, 1f),
                new Color(0.8f, 0.9f, 1f, 1f),
                new Color(1f, 0.35f, 0.1f, 1f)
            };
            string[] names = { "vc-wizard-earth", "vc-wizard-frost", "vc-wizard-lightning", "vc-wizard-fire" };
            const int count = 4;
            for (int i = 0; i < count; i++)
            {
                GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                orb.name = names[i];
                Collider body = orb.GetComponent<Collider>();
                if (body != null)
                {
                    Object.Destroy(body);
                }

                orb.transform.SetParent(root.transform, false);
                orb.transform.localScale = new Vector3(0.11f, 0.11f, 0.11f);
                Renderer renderer = orb.GetComponent<Renderer>();
                Material glow = WizardOrbMaterial(i, cores[i]);
                if (renderer != null && glow != null)
                {
                    renderer.sharedMaterial = glow;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                FireflyOrbit orbit = orb.AddComponent<FireflyOrbit>();
                orbit.Radius = 0.85f;
                orbit.Height = 0f;
                orbit.Speed = 55f;
                orbit.Phase = i * (360f / count);
                orbit.Bob = 0.06f;
                orbit.BobSpeed = 1.8f + (0.2f * i);

                switch (i)
                {
                    case 0:
                        AddOrbDust(orb, new Color(0.62f, 0.45f, 0.25f, 0.8f), new Color(0.45f, 0.32f, 0.18f, 0.5f), 0.025f, 0.05f, 0.9f, 1.4f, 0.02f, 0.08f, 7f, 0.05f, false);
                        AddTumblingRocks(orb);
                        break;
                    case 1:
                        AddOrbDust(orb, new Color(0.8f, 0.95f, 1f, 0.45f), new Color(0.65f, 0.85f, 1f, 0.25f), 0.05f, 0.09f, 1.2f, 1.8f, 0.005f, 0.03f, 5f, -0.02f, false);
                        AddOrbDust(orb, new Color(0.95f, 1f, 1f, 1f), new Color(0.8f, 0.95f, 1f, 0.9f), 0.012f, 0.025f, 0.25f, 0.5f, 0.02f, 0.06f, 6f, 0.15f, false);
                        break;
                    case 2:
                        AddOrbDust(orb, new Color(0.75f, 0.9f, 1f, 1f), new Color(0.9f, 0.97f, 1f, 1f), 0.015f, 0.03f, 0.08f, 0.16f, 0.6f, 1.2f, 0f, 0f, true);
                        orb.AddComponent<WizardSparkArcs>();
                        break;
                    default:
                        AddOrbDust(orb, new Color(1f, 0.55f, 0.12f, 0.9f), new Color(1f, 0.25f, 0.05f, 0.7f), 0.03f, 0.06f, 0.45f, 0.8f, 0.25f, 0.45f, 10f, -0.25f, false);
                        AddOrbDust(orb, new Color(1f, 0.8f, 0.3f, 1f), new Color(1f, 0.45f, 0.1f, 0.9f), 0.012f, 0.022f, 0.6f, 1f, 0.15f, 0.3f, 6f, -0.1f, false);
                        break;
                }
            }
        }

        /// <summary>
        /// Gets the shared glowing core material for one wizard elemental orb.
        /// </summary>
        /// <param name="index">The orb index: 0 earth, 1 frost, 2 lightning, 3 fire.</param>
        /// <param name="glow">The core color.</param>
        /// <returns>The shared material, or null when no shader is found.</returns>
        private static Material WizardOrbMaterial(int index, Color glow)
        {
            if (wizardOrbGlow[index] != null)
            {
                return wizardOrbGlow[index];
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Custom/Piece");
            }

            if (shader == null)
            {
                return null;
            }

            Material material = new Material(shader);
            material.name = "vc-wizard-orb-glow";
            material.color = glow;
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", glow * 2.5f);
            }

            wizardOrbGlow[index] = material;
            return material;
        }

        /// <summary>
        /// Gets the shared particle material used by the wizard elemental orbs.
        /// </summary>
        /// <returns>The shared material, or null when no shader is found.</returns>
        private static Material WizardParticleMaterial()
        {
            if (wizardOrbParticle != null)
            {
                return wizardOrbParticle;
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Particles/Standard Unlit");
            }

            if (shader == null)
            {
                return null;
            }

            wizardOrbParticle = new Material(shader);
            wizardOrbParticle.name = "vc-wizard-orb-particle";
            wizardOrbParticle.color = Color.white;
            return wizardOrbParticle;
        }

        /// <summary>
        /// Adds a small looping particle effect that follows one wizard elemental orb.
        /// </summary>
        /// <param name="orb">The orb the particles are attached to.</param>
        /// <param name="start">The color particles start with.</param>
        /// <param name="end">The second color particles may start with.</param>
        /// <param name="minSize">The smallest particle size.</param>
        /// <param name="maxSize">The largest particle size.</param>
        /// <param name="minLife">The shortest particle lifetime in seconds.</param>
        /// <param name="maxLife">The longest particle lifetime in seconds.</param>
        /// <param name="minSpeed">The slowest particle start speed.</param>
        /// <param name="maxSpeed">The fastest particle start speed.</param>
        /// <param name="rate">How many particles are emitted each second.</param>
        /// <param name="gravity">The gravity pull; negative values make particles rise.</param>
        /// <param name="burst">True to emit short bursts of sparks instead of a steady stream.</param>
        private static void AddOrbDust(GameObject orb, Color start, Color end, float minSize, float maxSize, float minLife, float maxLife, float minSpeed, float maxSpeed, float rate, float gravity, bool burst)
        {
            if (orb == null)
            {
                return;
            }

            GameObject go = new GameObject("vc-wizard-orb-fx");
            go.transform.SetParent(orb.transform, false);
            go.transform.localPosition = Vector3.zero;
            ParticleSystem system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startColor = new ParticleSystem.MinMaxGradient(start, end);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            main.scalingMode = ParticleSystemScalingMode.Local;

            ParticleSystem.EmissionModule emission = system.emission;
            if (burst)
            {
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 2, 4, 0, 0.07f) });
            }
            else
            {
                emission.rateOverTime = rate;
            }

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.07f;

            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                Material material = WizardParticleMaterial();
                if (material != null)
                {
                    renderer.sharedMaterial = material;
                }

                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            system.Play();
        }

        /// <summary>
        /// Adds a few tiny rocks that tumble around the wizard earth orb.
        /// </summary>
        /// <param name="orb">The earth orb the rocks circle.</param>
        private static void AddTumblingRocks(GameObject orb)
        {
            Material rock = WizardOrbMaterial(0, new Color(0.85f, 0.58f, 0.22f, 1f));
            for (int i = 0; i < 3; i++)
            {
                GameObject bit = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bit.name = "vc-wizard-rock";
                Collider body = bit.GetComponent<Collider>();
                if (body != null)
                {
                    Object.Destroy(body);
                }

                bit.transform.SetParent(orb.transform, false);
                bit.transform.localScale = new Vector3(0.28f, 0.22f, 0.25f);
                Renderer renderer = bit.GetComponent<Renderer>();
                if (renderer != null && rock != null)
                {
                    renderer.sharedMaterial = rock;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                WizardRockTumble tumble = bit.AddComponent<WizardRockTumble>();
                tumble.Phase = i * 120f;
                tumble.Radius = 0.95f + (0.15f * (i % 2));
            }
        }

        /// <summary>
        /// Tumbles one small rock around the wizard earth orb.
        /// </summary>
        private sealed class WizardRockTumble : MonoBehaviour
        {
            public float Phase;
            public float Radius = 1f;
            private float age;

            private void Update()
            {
                age += Time.deltaTime;
                float angle = (Phase + (age * 140f)) * Mathf.Deg2Rad;
                transform.localPosition = new Vector3(Mathf.Cos(angle) * Radius, Mathf.Sin(age * 2.3f + Phase) * 0.35f, Mathf.Sin(angle) * Radius);
                transform.localRotation = Quaternion.Euler(age * 160f + Phase, age * 110f, age * 70f);
            }
        }

        /// <summary>
        /// Draws tiny jittering electric arcs around the wizard lightning orb.
        /// </summary>
        private sealed class WizardSparkArcs : MonoBehaviour
        {
            private const int ArcCount = 3;
            private const int ArcPoints = 5;
            private readonly LineRenderer[] arcs = new LineRenderer[ArcCount];
            private float nextJitter;

            private void Start()
            {
                Material material = WizardParticleMaterial();
                for (int i = 0; i < ArcCount; i++)
                {
                    GameObject go = new GameObject("vc-wizard-arc");
                    go.transform.SetParent(transform, false);
                    LineRenderer line = go.AddComponent<LineRenderer>();
                    line.useWorldSpace = false;
                    line.positionCount = ArcPoints;
                    line.widthMultiplier = 0.012f;
                    line.startColor = new Color(0.85f, 0.95f, 1f, 1f);
                    line.endColor = new Color(0.55f, 0.75f, 1f, 0.6f);
                    line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    line.receiveShadows = false;
                    if (material != null)
                    {
                        line.sharedMaterial = material;
                    }

                    arcs[i] = line;
                }

                Jitter();
            }

            private void Update()
            {
                if (Time.time < nextJitter)
                {
                    return;
                }

                Jitter();
            }

            private void Jitter()
            {
                nextJitter = Time.time + Random.Range(0.04f, 0.09f);
                for (int i = 0; i < ArcCount; i++)
                {
                    LineRenderer line = arcs[i];
                    if (line == null)
                    {
                        continue;
                    }

                    bool show = Random.value > 0.25f;
                    line.enabled = show;
                    if (!show)
                    {
                        continue;
                    }

                    Vector3 from = Random.onUnitSphere * 0.5f;
                    Vector3 to = Random.onUnitSphere * Random.Range(1.1f, 1.7f);
                    for (int p = 0; p < ArcPoints; p++)
                    {
                        float t = p / (float)(ArcPoints - 1);
                        Vector3 at = Vector3.Lerp(from, to, t);
                        if (p > 0 && p < ArcPoints - 1)
                        {
                            at += Random.insideUnitSphere * 0.3f;
                        }

                        line.SetPosition(p, at);
                    }
                }
            }
        }

        private static Material skullBone;
        private static Material skullSocket;
        private static Material skullFlame;

        // The skeleton trophy skull: 0.55, then 30% larger, then 15% larger again.
        private const float SkullScale = 0.715f * 1.15f;
        private const float SkullLookDegrees = 22f;
        private const float SkullLookSeconds = 6f;

        /// <summary>
        /// Builds a floating skull with green flames in its eyes on the necromancer light.
        /// </summary>
        /// <param name="root">The light object the skull is built on.</param>
        private static void BuildFloatingSkull(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            GameObject skull = AttachSkeletonSkull(root);
            if (skull == null)
            {
                EnsureSkullMaterials();
                AddSkullPart(root, PrimitiveType.Sphere, new Vector3(0f, 0.04f, 0f), new Vector3(0.28f, 0.26f, 0.24f), skullBone);
                AddSkullPart(root, PrimitiveType.Sphere, new Vector3(0f, -0.1f, 0.04f), new Vector3(0.18f, 0.12f, 0.16f), skullBone);
                AddSkullPart(root, PrimitiveType.Sphere, new Vector3(-0.06f, 0.05f, 0.1f), new Vector3(0.07f, 0.08f, 0.04f), skullSocket);
                AddSkullPart(root, PrimitiveType.Sphere, new Vector3(0.06f, 0.05f, 0.1f), new Vector3(0.07f, 0.08f, 0.04f), skullSocket);
            }

            AttachEyeFlames(root, skull);
        }

        /// <summary>
        /// Puts the skeleton skull trophy model on the Grave Candle light.
        /// </summary>
        /// <param name="root">The light object the skull is built on.</param>
        /// <returns>True when the skeleton skull model was attached.</returns>
        private static GameObject AttachSkeletonSkull(GameObject root)
        {
            if (root == null || ZNetScene.instance == null)
            {
                return null;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab("TrophySkeleton");
            if (prefab == null)
            {
                return null;
            }

            // The trophy is a networked item. Waking it that way saves a real skull into the world that
            // is still lying there after the player leaves, so it is built as a local picture only.
            bool networking = ZNetView.m_forceDisableInit;
            ZNetView.m_forceDisableInit = true;
            GameObject skull;
            try
            {
                skull = Object.Instantiate(prefab, root.transform);
            }
            finally
            {
                ZNetView.m_forceDisableInit = networking;
            }

            skull.name = "vc-skeleton-skull";
            skull.transform.localPosition = Vector3.zero;
            skull.transform.localRotation = Quaternion.identity;
            skull.transform.localScale = Vector3.one * SkullScale;
            StripSkullGameplay(skull);
            if (skull.GetComponentInChildren<Renderer>(true) == null)
            {
                Object.Destroy(skull);
                return null;
            }

            FaceSkullForward(skull);
            return skull;
        }

        /// <summary>
        /// Turns the skeleton trophy skull so its face looks straight ahead along the player's forward, upright.
        /// The trophy mesh lies face up, so the eye sockets (their own material) show which way the face points
        /// and which way the crown is. When the mesh cannot be read, the trophy is tipped forward by 90 degrees.
        /// </summary>
        /// <param name="skull">The instantiated skeleton trophy.</param>
        internal static void FaceSkullForward(GameObject skull)
        {
            Vector3 face;
            Vector3 crown;
            if (!SkullAxes(skull.transform, out face, out crown))
            {
                // The trophy lies face up. Tipping it back by 90 degrees stands it facing forward;
                // the earlier +90 degree tip stood it facing forward but upside down.
                skull.transform.localRotation = Quaternion.Euler(0f, 0f, 180f) * Quaternion.Euler(90f, 0f, 0f);
                return;
            }

            // LookRotation turns +Z into the face direction and +Y toward the crown, so its inverse undoes that.
            // The crown guess can land on the jaw side, which leaves the skull facing forward but upside down,
            // so roll half a turn around the face to put the crown up.
            skull.transform.localRotation = Quaternion.Euler(0f, 0f, 180f) * Quaternion.Inverse(Quaternion.LookRotation(face, crown));
        }

        private static bool SkullAxes(Transform skull, out Vector3 face, out Vector3 crown)
        {
            face = Vector3.forward;
            crown = Vector3.up;
            List<Vector3> all = new List<Vector3>();
            List<Vector3> eyes = new List<Vector3>();
            List<Vector3> eyeNormals = new List<Vector3>();
            try
            {
                foreach (Renderer renderer in skull.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh = RendererMesh(renderer);
                    if (mesh == null || !mesh.isReadable)
                    {
                        continue;
                    }

                    Vector3[] vertices = mesh.vertices;
                    Vector3[] normals = mesh.normals;
                    Material[] materials = renderer.sharedMaterials;
                    Matrix4x4 toSkull = skull.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        all.Add(toSkull.MultiplyPoint3x4(vertices[i]));
                    }

                    for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                    {
                        Material material = materials[sub];
                        if (material == null || material.name.ToLowerInvariant().IndexOf("eye", System.StringComparison.Ordinal) < 0)
                        {
                            continue;
                        }

                        foreach (int index in mesh.GetTriangles(sub))
                        {
                            eyes.Add(toSkull.MultiplyPoint3x4(vertices[index]));
                            if (normals != null && normals.Length == vertices.Length)
                            {
                                eyeNormals.Add(toSkull.MultiplyVector(normals[index]).normalized);
                            }
                        }
                    }
                }
            }
            catch (System.Exception)
            {
                return false;
            }

            if (all.Count == 0 || eyes.Count == 0)
            {
                return false;
            }

            Vector3 center = Center(all);
            Vector3 eyeCenter = Center(eyes);
            Vector3 outward = eyeCenter - center;
            Vector3 normal = Vector3.zero;
            for (int i = 0; i < eyeNormals.Count; i++)
            {
                normal += eyeNormals[i];
            }

            // Eye surfaces look out of the face. Fall back to the offset from the skull center.
            face = normal.sqrMagnitude > 0.01f * Mathf.Max(1, eyeNormals.Count) ? normal.normalized : outward.normalized;
            if (face.sqrMagnitude < 0.5f)
            {
                return false;
            }

            if (outward.sqrMagnitude > 0.000001f && Vector3.Dot(face, outward) < 0f)
            {
                face = -face;
            }

            // Left-right runs between the two eye sockets: the widest spread of eye points across the face.
            Vector3 side = Vector3.zero;
            float widest = 0f;
            for (int i = 0; i < eyes.Count; i++)
            {
                for (int j = i + 1; j < eyes.Count; j++)
                {
                    Vector3 d = Vector3.ProjectOnPlane(eyes[j] - eyes[i], face);
                    if (d.sqrMagnitude > widest)
                    {
                        widest = d.sqrMagnitude;
                        side = d;
                    }
                }
            }

            if (widest < 0.0000001f)
            {
                return false;
            }

            side.Normalize();
            Vector3 up = Vector3.Cross(face, side).normalized;
            if (up.sqrMagnitude < 0.5f)
            {
                return false;
            }

            // The cranium reaches farther above the eyes than the jaw hangs below them.
            float above = 0f;
            float below = 0f;
            for (int i = 0; i < all.Count; i++)
            {
                float h = Vector3.Dot(all[i] - eyeCenter, up);
                above = Mathf.Max(above, h);
                below = Mathf.Max(below, -h);
            }

            crown = above >= below ? up : -up;
            return true;
        }

        private static Mesh RendererMesh(Renderer renderer)
        {
            SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
            if (skinned != null)
            {
                return skinned.sharedMesh;
            }

            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            return filter == null ? null : filter.sharedMesh;
        }

        private static Vector3 Center(List<Vector3> points)
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < points.Count; i++)
            {
                sum += points[i];
            }

            return points.Count == 0 ? Vector3.zero : sum / points.Count;
        }

        private static void StripSkullGameplay(GameObject skull)
        {
            if (skull == null)
            {
                return;
            }

            foreach (Collider collider in skull.GetComponentsInChildren<Collider>(true))
            {
                Object.Destroy(collider);
            }

            foreach (Rigidbody body in skull.GetComponentsInChildren<Rigidbody>(true))
            {
                Object.Destroy(body);
            }

            foreach (ZSyncTransform sync in skull.GetComponentsInChildren<ZSyncTransform>(true))
            {
                Object.Destroy(sync);
            }

            foreach (ZNetView view in skull.GetComponentsInChildren<ZNetView>(true))
            {
                Object.Destroy(view);
            }

            foreach (ItemDrop drop in skull.GetComponentsInChildren<ItemDrop>(true))
            {
                Object.Destroy(drop);
            }
        }

        /// <summary>
        /// Adds green fire particle effects in the Grave Candle skull's two eye sockets, parented to the skull so they follow it.
        /// The eye fires carry no lights of their own.
        /// </summary>
        /// <param name="root">The light object the skull is built on.</param>
        /// <param name="skull">The skeleton trophy skull, or null when the built fallback skull is used.</param>
        private static void AttachEyeFlames(GameObject root, GameObject skull)
        {
            Transform parent = skull == null ? root.transform : skull.transform;
            Vector3 left = new Vector3(-0.045f, 0.03f, 0.08f);
            Vector3 right = new Vector3(0.045f, 0.03f, 0.08f);
            if (skull != null && !EyeSockets(skull.transform, out left, out right))
            {
                // The trophy lies face up, so its sockets open toward its own +Y.
                left = new Vector3(-0.045f, 0.08f, -0.03f);
                right = new Vector3(0.045f, 0.08f, -0.03f);
            }

            ParticleSystem source = FlameSource();
            PlaceEyeFlame(parent, source, left);
            PlaceEyeFlame(parent, source, right);
        }

        /// <summary>
        /// Finds the middle of each eye socket of the skeleton trophy, in the skull's own space, set slightly into the socket.
        /// </summary>
        /// <param name="skull">The skeleton trophy transform.</param>
        /// <param name="left">Receives the left socket point.</param>
        /// <param name="right">Receives the right socket point.</param>
        /// <returns>True when both sockets were found.</returns>
        private static bool EyeSockets(Transform skull, out Vector3 left, out Vector3 right)
        {
            left = Vector3.zero;
            right = Vector3.zero;
            List<Vector3> eyes = new List<Vector3>();
            try
            {
                foreach (Renderer renderer in skull.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh = RendererMesh(renderer);
                    if (mesh == null || !mesh.isReadable)
                    {
                        continue;
                    }

                    Vector3[] vertices = mesh.vertices;
                    Material[] materials = renderer.sharedMaterials;
                    Matrix4x4 toSkull = skull.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                    for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                    {
                        Material material = materials[sub];
                        if (material == null || material.name.ToLowerInvariant().IndexOf("eye", System.StringComparison.Ordinal) < 0)
                        {
                            continue;
                        }

                        foreach (int index in mesh.GetTriangles(sub))
                        {
                            eyes.Add(toSkull.MultiplyPoint3x4(vertices[index]));
                        }
                    }
                }
            }
            catch (System.Exception)
            {
                return false;
            }

            if (eyes.Count < 2)
            {
                return false;
            }

            // Left-right is the widest spread of the eye points, whatever way the trophy mesh is authored.
            Vector3 side = Vector3.right;
            float widest = 0f;
            for (int i = 0; i < eyes.Count; i++)
            {
                for (int j = i + 1; j < eyes.Count; j++)
                {
                    Vector3 d = eyes[j] - eyes[i];
                    if (d.sqrMagnitude > widest)
                    {
                        widest = d.sqrMagnitude;
                        side = d;
                    }
                }
            }

            if (widest < 0.0000001f)
            {
                return false;
            }

            side.Normalize();
            Vector3 middle = Center(eyes);
            Vector3 a = Vector3.zero;
            Vector3 b = Vector3.zero;
            int na = 0;
            int nb = 0;
            for (int i = 0; i < eyes.Count; i++)
            {
                if (Vector3.Dot(eyes[i] - middle, side) < 0f)
                {
                    a += eyes[i];
                    na++;
                }
                else
                {
                    b += eyes[i];
                    nb++;
                }
            }

            if (na == 0 || nb == 0)
            {
                return false;
            }

            left = a / na;
            right = b / nb;
            return true;
        }

        // Finds the flame particle system of Valheim's green torch first, then of a normal torch or fire.
        private static ParticleSystem FlameSource()
        {
            if (ZNetScene.instance == null)
            {
                return null;
            }

            string[] names = { "piece_groundtorch_green", "piece_groundtorch", "piece_groundtorch_wood", "Torch", "piece_walltorch", "fire_pit", "bonfire", "hearth" };
            ParticleSystem fallback = null;
            for (int i = 0; i < names.Length; i++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(names[i]);
                if (prefab == null)
                {
                    continue;
                }

                foreach (ParticleSystem system in prefab.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ParticleSystemRenderer renderer = system != null ? system.GetComponent<ParticleSystemRenderer>() : null;
                    if (renderer == null || renderer.sharedMaterial == null)
                    {
                        continue;
                    }

                    string label = (system.gameObject.name + " " + renderer.sharedMaterial.name).ToLowerInvariant();
                    if (label.Contains("smoke") || label.Contains("ember") || label.Contains("spark") || label.Contains("glow"))
                    {
                        continue;
                    }

                    if (label.Contains("flame") || label.Contains("fire"))
                    {
                        return system;
                    }

                    if (fallback == null)
                    {
                        fallback = system;
                    }
                }

                if (fallback != null)
                {
                    return fallback;
                }
            }

            return fallback;
        }

        /// <summary>
        /// Puts a green fire in one eye socket: a copy of a Valheim torch flame with no lights, scripts, children, or
        /// sub-emitters, scaled to the socket, tinted green, and simulated in world space so its wisps rise.
        /// Without a torch flame, a small solid green flame particle is used instead.
        /// </summary>
        /// <param name="parent">The skull or light transform the eye fire is parented to.</param>
        /// <param name="source">The torch flame particle system to copy, or null for the fallback.</param>
        /// <param name="local">The socket point in the parent's space.</param>
        private static void PlaceEyeFlame(Transform parent, ParticleSystem source, Vector3 local)
        {
            GameObject flame = null;
            if (source != null)
            {
                try
                {
                    flame = CloneEyeFlame(source);
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not copy a torch flame for the Grave Candle eyes: " + ex.Message);
                    flame = null;
                }
            }

            if (flame == null)
            {
                flame = FallbackEyeFlame();
            }

            flame.transform.SetParent(parent, false);
            flame.transform.localPosition = local;
            // Stand the fire upright in the skull, whatever way the torch flame was authored.
            flame.transform.rotation = Quaternion.identity;
            float parentScale = Mathf.Abs(parent.lossyScale.x);
            flame.transform.localScale = Vector3.one * (EyeFlameWorldScale / (parentScale > 0.0001f ? parentScale : 1f));
            StripEyeLights(flame);

            ParticleSystem system = flame.GetComponent<ParticleSystem>();
            if (system != null)
            {
                system.Clear(true);
                system.Play(true);
            }
        }

        // World size of one eye fire relative to the torch flame it was copied from.
        private const float EyeFlameWorldScale = 0.07f;

        private static GameObject CloneEyeFlame(ParticleSystem source)
        {
            GameObject hold = new GameObject("vc-skull-eye-hold");
            hold.SetActive(false);
            GameObject copy = null;
            try
            {
                copy = Object.Instantiate(source.gameObject, hold.transform);
                copy.name = "vc-skull-eye-flame";
                for (int i = copy.transform.childCount - 1; i >= 0; i--)
                {
                    Object.DestroyImmediate(copy.transform.GetChild(i).gameObject);
                }

                foreach (Component part in copy.GetComponents<Component>())
                {
                    if (part == null || part is Transform || part is ParticleSystem || part is ParticleSystemRenderer)
                    {
                        continue;
                    }

                    Object.DestroyImmediate(part);
                }

                ParticleSystem system = copy.GetComponent<ParticleSystem>();
                if (system == null)
                {
                    Object.Destroy(copy);
                    return null;
                }

                ParticleSystem.SubEmittersModule subs = system.subEmitters;
                while (subs.subEmittersCount > 0)
                {
                    subs.RemoveSubEmitter(0);
                }

                subs.enabled = false;
                ParticleSystem.LightsModule lights = system.lights;
                lights.enabled = false;
                lights.light = null;
                ParticleSystem.TrailModule trails = system.trails;
                trails.enabled = false;
                ParticleSystem.CollisionModule collision = system.collision;
                collision.enabled = false;

                ParticleSystem.EmissionModule emission = system.emission;
                if (!emission.enabled || (emission.rateOverTime.constantMax <= 0f && emission.burstCount == 0))
                {
                    emission.enabled = true;
                    emission.rateOverTime = 14f;
                }

                Color green = new Color(0.15f, 1f, 0.3f, 1f);
                ParticleSystem.MainModule main = system.main;
                main.loop = true;
                main.playOnAwake = true;
                main.stopAction = ParticleSystemStopAction.None;
                main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                // World space so the green wisps rise and flicker free of the skull as it turns.
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = TintGreen(main.startColor, green);
                main.maxParticles = Mathf.Clamp(main.maxParticles, 4, 24);

                ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
                if (color.enabled)
                {
                    color.color = TintGreen(color.color, green);
                }

                ParticleSystemRenderer renderer = copy.GetComponent<ParticleSystemRenderer>();
                if (renderer != null)
                {
                    renderer.enabled = true;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }

                copy.transform.SetParent(null, false);
                copy.SetActive(true);
                return copy;
            }
            finally
            {
                Object.Destroy(hold);
            }
        }

        // Recolors a particle gradient green while keeping its alpha, so an orange torch flame burns green.
        private static ParticleSystem.MinMaxGradient TintGreen(ParticleSystem.MinMaxGradient from, Color green)
        {
            switch (from.mode)
            {
                case ParticleSystemGradientMode.Color:
                    return new ParticleSystem.MinMaxGradient(WithGreen(from.color, green));
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(WithGreen(from.colorMin, green), WithGreen(from.colorMax, green));
                case ParticleSystemGradientMode.Gradient:
                case ParticleSystemGradientMode.RandomColor:
                    return new ParticleSystem.MinMaxGradient(GreenGradient(from.gradient, green));
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(GreenGradient(from.gradientMin, green), GreenGradient(from.gradientMax, green));
                default:
                    return new ParticleSystem.MinMaxGradient(green);
            }
        }

        private static Color WithGreen(Color original, Color green)
        {
            return new Color(green.r, green.g, green.b, original.a);
        }

        private static Gradient GreenGradient(Gradient from, Color green)
        {
            Gradient gradient = new Gradient();
            if (from == null)
            {
                gradient.SetKeys(new[] { new GradientColorKey(green, 0f), new GradientColorKey(green, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                return gradient;
            }

            GradientColorKey[] colors = from.colorKeys;
            for (int i = 0; i < colors.Length; i++)
            {
                colors[i].color = green;
            }

            gradient.SetKeys(colors, from.alphaKeys);
            return gradient;
        }

        // A small green flame particle used when no torch flame prefab is loaded. It has no light.
        private static GameObject FallbackEyeFlame()
        {
            GameObject flame = new GameObject("vc-skull-eye-flame");
            ParticleSystem system = flame.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Color green = new Color(0.15f, 1f, 0.3f, 1f);
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startColor = green;
            main.startLifetime = 0.45f;
            main.startSpeed = 0.6f;
            main.startSize = 0.5f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = 16;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = 16f;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 10f;
            shape.radius = 0.1f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(green, 0f), new GradientColorKey(new Color(0.05f, 0.7f, 0.15f, 1f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            ParticleSystem.LightsModule lights = system.lights;
            lights.enabled = false;

            ParticleSystemRenderer renderer = flame.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                EnsureSkullMaterials();
                renderer.sharedMaterial = skullFlame;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return flame;
        }

        // Removes every Light on the eye fire and its children, so the eyes never light the area themselves.
        private static void StripEyeLights(GameObject flame)
        {
            foreach (Light light in flame.GetComponentsInChildren<Light>(true))
            {
                if (light != null)
                {
                    Object.DestroyImmediate(light);
                }
            }
        }

        private static void AddSkullPart(GameObject root, PrimitiveType type, Vector3 local, Vector3 scale, Material mat)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            Collider body = part.GetComponent<Collider>();
            if (body != null)
            {
                Object.Destroy(body);
            }

            part.transform.SetParent(root.transform, false);
            part.transform.localPosition = local;
            part.transform.localScale = scale;
            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null && mat != null)
            {
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private static void EnsureSkullMaterials()
        {
            if (skullBone != null)
            {
                return;
            }

            Shader shader = Shader.Find("Custom/Piece");
            if (shader == null)
            {
                shader = Shader.Find("Custom/Creature");
            }

            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            if (shader == null)
            {
                return;
            }

            skullBone = new Material(shader);
            skullBone.name = "vc-skull-bone";
            skullBone.color = new Color(0.86f, 0.84f, 0.74f, 1f);
            skullSocket = new Material(shader);
            skullSocket.name = "vc-skull-socket";
            skullSocket.color = new Color(0.05f, 0.06f, 0.04f, 1f);
            skullFlame = new Material(shader);
            skullFlame.name = "vc-skull-flame";
            Color flame = new Color(0.25f, 1f, 0.28f, 1f);
            skullFlame.color = flame;
            if (skullFlame.HasProperty("_EmissionColor"))
            {
                skullFlame.EnableKeyword("_EMISSION");
                skullFlame.SetColor("_EmissionColor", flame * 2.2f);
            }
        }

        private static Player PlayerById(long id)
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

        private static void Heal(Player player, SkillDef skill, bool petOnly)
        {
            if (!petOnly && LesserRestoration.Is(skill))
            {
                ClearOldPaladinLight(player);
                Character recipient = LesserRestoration.Target(player, Reach(player, skill));
                float healing = LesserRestoration.Healing(player, recipient);
                if (healing > 0f)
                {
                    LesserRestoration.Apply(recipient, healing);
                    // A high-health creature such as a lox trains Divinity no faster than healing yourself would.
                    float trained = recipient is Player ? healing : Mathf.Min(healing, LesserRestoration.Healing(player));
                    DivinitySkill.NoteFormulaHeal(player, trained);
                }

                LesserRestoration.Show(recipient);
                Accept();
                return;
            }

            float amount = LayOnHands.Is(skill) ? LayOnHands.Healing(player) : HealAmount(player, skill.A);
            Character target = Look(player, Reach(player, skill));
            Player ally = target as Player;
            if (!petOnly && ally != null && ally != player)
            {
                ally.Heal(amount, true);
                if (LayOnHands.Is(skill))
                {
                    DivinitySkill.NoteFormulaHeal(player, amount);
                }
                else
                {
                    DivinitySkill.NoteHeal(player, amount);
                }
                EffectVisuals.Flash(ally.transform.position, "heal", 3f);
                if (skill.Arg.IndexOf("pulse") >= 0)
                {
                    PulseHeal(ally.transform.position, amount * 0.175f, ally);
                }
            }
            else if (!petOnly && skill.Arg.IndexOf("self") < 0)
            {
                player.Heal(amount, true);
                if (LayOnHands.Is(skill))
                {
                    DivinitySkill.NoteFormulaHeal(player, amount);
                }
                else
                {
                    DivinitySkill.NoteHeal(player, amount);
                }
                EffectVisuals.Flash(player.transform.position, "heal", 3f);
            }

            Character pet = PetService.Pet(player, 0);
            if (petOnly && pet == null)
            {
                EffectVisuals.Say(player, "No companion.");
                return;
            }

            if (petOnly && pet != null)
            {
                pet.Heal(amount, true);
                EffectVisuals.Flash(pet.transform.position, "heal", 3f);
                if (skill.Arg.IndexOf("self") >= 0)
                {
                    player.Heal(amount * 0.35f, true);
                }
            }

            if (skill.Arg.IndexOf("poison") >= 0)
            {
                CleanseOne(ally != null ? ally : player, true, false);
            }

            if (skill.Arg.IndexOf("frost") >= 0)
            {
                CleanseOne(ally != null ? ally : player, false, true);
            }

            if (LayOnHands.Is(skill))
            {
                LayOnHands.Cast(player);
            }

            Accept();
        }

        private static void SplitHeal(Player player, SkillDef skill)
        {
            float amount = MendHeal(player);
            player.Heal(amount * 0.5f, true);
            List<Character> pack = PetService.PackWolves(player);
            if (pack.Count == 0)
            {
                Character pet = PetService.Pet(player, 0);
                if (pet != null)
                {
                    pack.Add(pet);
                }
            }

            for (int i = 0; i < pack.Count; i++)
            {
                pack[i].Heal(amount * 0.5f, true);
                EffectVisuals.Flash(pack[i].transform.position, "heal", 3f);
            }

            EffectVisuals.Flash(player.transform.position, "heal", 3f);
            Accept();
        }

        private static void Hot(Player player, SkillDef skill)
        {
            Character target = Look(player, Reach(player, skill));
            bool friendlyTarget = target != null && (target is Player || (FieldDress(skill) && IsFriendly(player, target)));
            Character who = friendlyTarget ? target : player;
            float total = HealAmount(player, skill.A);
            ApplyHot(who, skill, total);
            DivinitySkill.NoteHeal(player, total);

            if (skill.Arg.IndexOf("two") >= 0)
            {
                Player second = NearestPlayer(player, who as Player, 10f);
                if (second != null)
                {
                    ApplyHot(second, skill, total);
                }
            }

            if (skill.Arg.IndexOf("poison") >= 0)
            {
                CleanseOne(who, true, false);
            }

            // Bless keeps its light on the halo above the head, so it skips the cast flash.
            if (!(skill.ClassId == "paladin" && skill.Button == "symbol"))
            {
                EffectVisuals.Flash(who.transform.position, "heal", 3f);
            }

            Accept();
        }

        private static void ApplyHot(Character who, SkillDef skill, float total)
        {
            float perSecond = total / Mathf.Max(1f, skill.B);
            Statuses.FromSkill(who, "vc_hot", "heal", skill.B, skill.A, skill, true, delegate (ClassStatus status)
            {
                status.FlushBlessNumber();
                status.HotPerSecond = perSecond;
                status.Halo = skill.ClassId == "paladin" && skill.Button == "symbol";
            });
        }

        private static void Bolt(Player player, SkillDef skill)
        {
            string element = ElementOf(player, skill);
            if (skill.ClassId == "druid" && skill.Button == "ember")
            {
                int pick = UnityEngine.Random.Range(0, 3);
                element = pick == 0 ? "fire" : pick == 1 ? "frost" : "lightning";
            }

            float damage = HitAmount(player, skill, skill.A);
            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                MissAttack(player, skill);
                return;
            }

            if (skill.Arg.IndexOf("undead") >= 0 && IsUndead(target))
            {
                damage *= 1.45f;
            }

            if (skill.Button == "kill")
            {
                if (target.GetHealthPercentage() >= 0.35f)
                {
                    EffectVisuals.Say(player, "That foe is not below 35% health.");
                    return;
                }

                ClassStatus mark = Statuses.Find(target, "vc_mark");
                if (mark == null)
                {
                    EffectVisuals.Say(player, "That foe is not marked.");
                    return;
                }

                if (mark.Token == "blunt" || mark.Token == "slash")
                {
                    damage *= 1f + mark.Power;
                }

                damage *= 1f + SkillMath.Stat(player, "markDamage");
            }

            if (SmiteVfx.Is(skill))
            {
                SmiteVfx.Show(player, target);
            }
            else
            {
                ShowBolt(player, target, skill, element);
            }

            if (BeastlordClaw(skill))
            {
                ClawTrail.Show(player, target);
            }

            // Smite draws its own holy bolt and impact flash, so the spirit shot is skipped.
            EffectVisuals.Hit(target, player, element, damage, !SmiteVfx.Is(skill));
            Accept();
            if (skill.Arg.IndexOf("stun") >= 0)
            {
                float stun = skill.B > 0f ? skill.B : 1.2f;
                EffectVisuals.AfterShot(target, delegate
                {
                    if (target != null && !target.IsDead())
                    {
                        Stagger(player, target, stun, skill);
                    }
                });
            }

            if (skill.Arg.IndexOf("splash") >= 0 || skill.Arg.IndexOf("fan") >= 0)
            {
                float splashRadius = skill.Arg.IndexOf("fan") >= 0 ? 6f : 3.5f;
                EffectVisuals.AfterShot(target, delegate
                {
                    EachEnemy(target.transform.position, splashRadius, player, delegate (Character foe)
                    {
                        if (foe != target)
                        {
                            EffectVisuals.Hit(foe, player, element, damage * 0.45f, false);
                        }
                    });
                });
            }

            if (skill.Arg.IndexOf("jump") >= 0)
            {
                Character second = null;
                EachEnemy(target.transform.position, 8f, player, delegate (Character foe)
                {
                    if (foe != target && second == null)
                    {
                        second = foe;
                    }
                });
                if (second != null)
                {
                    EffectVisuals.Hit(second, player, element, damage * 0.7f, true);
                }
            }
        }

        /// <summary>
        /// Sacred Flame: erupts a golden holy flame on the hostile foe under the crosshair within spell reach.
        /// The burst is split between immediate holy fire and holy spirit damage, then the foe burns for 5 seconds.
        /// Undead take half again as much of both the burst and the burn.
        /// Damage grows with level, the spell bonus, and intelligence, like other Paladin and Cleric spells.
        /// A miss spends no eitr and starts no cooldown.
        /// </summary>
        /// <param name="player">The paladin casting Sacred Flame.</param>
        /// <param name="skill">The Sacred Flame skill.</param>
        private static void CastSacredFlame(Player player, SkillDef skill)
        {
            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                MissAttack(player, skill);
                return;
            }

            // Sacred Flame damage is 120 x Divinity/100 x Paladin level/80 + 5, replacing the spell scaling.
            float burst = SacredFlame.Damage(player);
            if (IsUndead(target))
            {
                burst *= SacredFlame.UndeadMultiplier;
            }

            SacredFlame.Show(target);
            EffectVisuals.Hit(target, player, "fire", burst * 0.6f, false, Skills.SkillType.None, true);
            EffectVisuals.Hit(target, player, "spirit", burst * 0.4f, false, Skills.SkillType.None, true);
            if (!target.IsDead())
            {
                float burn = Mathf.Max(burst * SacredFlame.BurnShare, 1.5f);
                ApplyBurn(target, player, burn, false, true);
                // The burn scales with Divinity too. Like the burst, its damage before resists trains Divinity once.
                if (target != player)
                {
                    DivinitySkill.NoteFormulaDamage(player, burn);
                }
            }

            Accept();
        }

        private static void LifeTap(Player player, SkillDef skill)
        {
            if (VampiricTouch.Is(skill))
            {
                Character touched = TouchTarget(player, VampiricTouch.Reach);
                if (touched == null)
                {
                    VampiricTouch.CastMiss(player);
                    Accept();
                    return;
                }

                VampiricTouch.Cast(player, touched);
                Accept();
                return;
            }

            string element = ElementOf(player, skill);
            float damage = HitAmount(player, skill, skill.A);
            bool necroTap = skill.ClassId == "necromancer" && skill.Button == "tap";
            if (necroTap)
            {
                damage = LifeTapDamage(player);
            }

            if (skill.Arg.IndexOf("splash") >= 0 && skill.Arg.IndexOf("taunt") >= 0)
            {
                EachEnemy(player.transform.position, skill.B > 0f ? skill.B : 4.5f, player, delegate (Character foe)
                {
                    EffectVisuals.Hit(foe, player, element, damage, false);
                    PointAt(foe.GetComponent<MonsterAI>(), player);
                });
                DarkArts.BeginOwn();
                try
                {
                    player.Heal(damage * 0.35f * HealPower(player), true);
                }
                finally
                {
                    DarkArts.EndOwn();
                }
                PulseHeal(player.transform.position, damage * 0.15f, player);
                EffectVisuals.Flash(player.transform.position, "heal", 4f);
                Accept();
                return;
            }

            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                if (necroTap)
                {
                    NecroVfx.Gesture(player, "staff_fireball0");
                    NecromancerSounds.Broadcast(NecromancerSounds.KindLifetapCast, player.GetEyePoint(), 0.78f, 30f);
                }
                MissAttack(player, skill);
                return;
            }

            // What lands on this foe: after its resistance, and no more than the health it has left.
            float dealt = Mathf.Min(damage * EffectVisuals.ElementFactor(target, element), target.GetHealth());
            EffectVisuals.DimNextShot = necroTap;
            EffectVisuals.Hit(target, player, element, damage, true);
            EffectVisuals.DimNextShot = false;
            if (necroTap)
            {
                EffectVisuals.Flash(player.transform.position, "heal", 1.1f, 0.7f);
            }
            else
            {
                EffectVisuals.Flash(player.transform.position, "heal", 2.5f);
            }
            if (necroTap)
            {
                NecroVfx.Gesture(player, "staff_fireball0");
                NecromancerSounds.Broadcast(NecromancerSounds.KindLifetapCast, player.GetEyePoint(), 0.78f, 30f);
            }

            Accept();
            float leech = SkillMath.Stat(player, "leechAlly");
            EffectVisuals.AfterShot(target, delegate
            {
                if (player == null || player.IsDead())
                {
                    return;
                }

                if (necroTap)
                {
                    BloodSiphon.Launch(target, player);
                    NecromancerSounds.Broadcast(NecromancerSounds.KindLifetapHit, target.GetCenterPoint(), 0.82f, 32f);
                }

                float healed = necroTap ? dealt * LifetapHealShare : damage * HarmHealShare * HealPower(player);
                DarkArts.BeginOwn();
                try
                {
                    player.Heal(healed, true);
                }
                finally
                {
                    DarkArts.EndOwn();
                }
                if (necroTap)
                {
                    player.RaiseSkill(Skills.SkillType.BloodMagic, 1f);
                }
                if (leech > 0f)
                {
                    Player ally = NearestPlayer(player, player, 12f);
                    if (ally != null)
                    {
                        ally.Heal(damage * leech * 0.2f, true);
                    }
                }
            });
        }

        /// <summary>
        /// Fan of Knives stays around the rogue when the looked-at foe is close.
        /// When that foe is farther away, the knives land on the foe instead.
        /// </summary>
        /// <param name="player">The rogue throwing the knives.</param>
        /// <param name="skill">The Fan of Knives skill.</param>
        /// <returns>Where the knife burst lands.</returns>
        private static Vector3 FanCenter(Player player, SkillDef skill)
        {
            float radius = skill.B > 0f ? skill.B : 4.5f;
            if (radius > 5.5f)
            {
                radius = 5.5f;
            }

            Aim aimed = FoeAim(player, SpellReach);
            if (aimed.Target != null)
            {
                float body = Vector3.Distance(player.transform.position, aimed.Target.transform.position);
                if (body > radius)
                {
                    if (!aimed.TooFar)
                    {
                        return aimed.Target.transform.position;
                    }

                    return player.transform.position + (player.GetLookDir() * SpellReach);
                }
            }

            return player.transform.position;
        }

        private static Vector3 BurstCenter(Player player, SkillDef skill)
        {
            if (WordOfSpiritField.Is(skill))
            {
                return player.transform.position;
            }

            if (skill.ClassId == "rogue" && skill.Button == "fan")
            {
                return FanCenter(player, skill);
            }

            if (!UsesEitr(skill))
            {
                return player.transform.position;
            }

            Aim aimed = FoeAim(player, SpellReach);
            if (aimed.Target != null && !aimed.TooFar)
            {
                return aimed.Target.transform.position;
            }

            return player.transform.position + (player.GetLookDir() * 12f);
        }

        /// <summary>
        /// The ground point the Druid is looking at, the same point a ground spell such as Cyclone lands on.
        /// </summary>
        /// <param name="player">The Druid.</param>
        /// <returns>The aimed point, snapped to the ground.</returns>
        internal static Vector3 LookGround(Player player)
        {
            return FieldCenter(player);
        }

        // The foe under the crosshair, else the ground looked at, else a spot ahead.
        private static Vector3 FieldCenter(Player player)
        {
            Aim aimed = FoeAim(player, SpellReach);
            Vector3 point = player.transform.position + (Vector3.ProjectOnPlane(player.GetLookDir(), Vector3.up).normalized * 14f);
            if (aimed.Target != null && !aimed.TooFar)
            {
                point = aimed.Target.transform.position;
            }
            else
            {
                int ground = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
                RaycastHit seen;
                if (Physics.Raycast(player.GetEyePoint(), player.GetLookDir(), out seen, SpellReach, ground, QueryTriggerInteraction.Ignore))
                {
                    point = seen.point;
                }
            }

            RaycastHit floor;
            int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
            if (Physics.Raycast(point + (Vector3.up * 2f), Vector3.down, out floor, 30f, mask, QueryTriggerInteraction.Ignore))
            {
                point.y = floor.point.y;
            }

            return point;
        }

        private static float StaminaFactor(Player player)
        {
            ClassStatus buff = Statuses.Find(player, "vc_buff");
            if (buff == null || buff.StaminaMul <= 0f || buff.StaminaMul >= 1f)
            {
                return 1f;
            }

            return buff.StaminaMul;
        }

        private static void Burst(Player player, Vector3 center, SkillDef skill)
        {
            if (!deliveringDelay && skill.Arg != null && skill.Arg.IndexOf("delay") >= 0)
            {
                GameObject mark = new GameObject("vc-delay");
                mark.transform.position = center;
                DelayedBlast blast = mark.AddComponent<DelayedBlast>();
                blast.OwnerId = player.GetPlayerID();
                blast.SkillId = skill.Id;
                blast.Center = center;
                EffectVisuals.Flash(center, "fire", 3f);
                Accept();
                return;
            }

            string element = ElementOf(player, skill);
            float damage = HitAmount(player, skill, skill.A);
            float radius = skill.B > 0f ? skill.B : 4.5f;
            if (!UsesEitr(skill) && radius > 5.5f)
            {
                radius = 5.5f;
            }

            if (WordOfSpiritField.Is(skill))
            {
                WordOfSpiritField.Cast(player, skill, damage * WordOfSpiritField.PulseDamageShare, radius);
                Accept();
                return;
            }

            EachEnemy(center, radius, player, delegate (Character foe)
            {
                float dealt = damage;
                if ((skill.Button == "smite" || skill.Arg.IndexOf("undead") >= 0) && IsUndead(foe))
                {
                    dealt *= 1.45f;
                }

                EffectVisuals.Hit(foe, player, element, dealt, false);
                if (skill.Arg.IndexOf("slow") >= 0)
                {
                    ApplySlow(foe, 0.6f, 4f, 0f, skill);
                }
            });
            EffectVisuals.Flash(center, element, radius + 2f);
            Accept();
        }

        private static void Slow(Player player, SkillDef skill)
        {
            if (skill.Button == "smoke")
            {
                float fail = 0.5f * (1f - SneakFraction(player));
                if (UnityEngine.Random.value < fail)
                {
                    SkillAudit.Detail("smoke failed " + fail.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                    EffectVisuals.Say(player, "Smoke failed.");
                    Accept();
                    return;
                }
            }

            float factor = skill.A;
            float seconds = skill.B;
            float cut = skill.Arg.IndexOf("cut") >= 0 ? 0.15f : 0f;
            if (cut <= 0f && skill.Arg.IndexOf("attack") >= 0)
            {
                cut = 0.1f;
            }

            if (skill.Arg.IndexOf("area") >= 0 || skill.Arg.IndexOf("aggro") >= 0 || skill.Arg.IndexOf("stun") >= 0)
            {
                bool fear = skill.Arg.IndexOf("aggro") >= 0;
                float radius = fear ? 12f : (UsesEitr(skill) ? 8f : 6f);
                long id = player.GetPlayerID();
                EachEnemy(player.transform.position, radius, player, delegate (Character foe)
                {
                    ApplySlow(foe, factor, seconds, cut, skill, fear ? id : 0L);
                    if (fear)
                    {
                        Release(foe, id);
                    }

                    if (skill.Arg.IndexOf("stun") >= 0 && !Boss(foe))
                    {
                        foe.Stagger(Push(player, foe));
                    }

                    if (skill.Arg.IndexOf("frost") >= 0)
                    {
                        EffectVisuals.Hit(foe, player, "frost", 8f, false);
                    }
                });
                if (skill.Arg.IndexOf("ally") >= 0)
                {
                    EachPlayer(player.transform.position, 12f, delegate (Player ally)
                    {
                        Statuses.FromSkill(ally, "vc_buff", "damage", 8f, 0.12f, skill, true);
                    });
                }

                if (skill.Arg.IndexOf("stealth") >= 0)
                {
                    Stealth(player, skill);
                }

                if (skill.Button == "smoke")
                {
                    EffectVisuals.Puff(player.transform.position, seconds, radius);
                }

                EffectVisuals.Flash(player.transform.position, "slow", radius);
                Accept();
                return;
            }

            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                MissAttack(player, skill);
                return;
            }

            ApplySlow(target, factor, seconds, cut, skill);

            EffectVisuals.Flash(target.transform.position, "slow", 3f);
            Accept();
        }

        /// <summary>
        /// Marks the struck foe and the other foes in front of the player.
        /// </summary>
        /// <param name="player">The player whose swing spent the arc.</param>
        /// <param name="victim">The foe that was hit. Always marked.</param>
        /// <param name="skill">The skill that armed the arc.</param>
        public static void MarkArc(Player player, Character victim, SkillDef skill)
        {
            if (player == null)
            {
                return;
            }

            Vector3 origin = player.transform.position;
            Vector3 look = player.GetLookDir();
            look.y = 0f;
            if (look.sqrMagnitude < 0.001f)
            {
                look = player.transform.forward;
                look.y = 0f;
            }

            if (look.sqrMagnitude < 0.001f)
            {
                look = Vector3.forward;
            }

            look.Normalize();
            const float radius = 8f;
            EachEnemy(origin, radius, player, delegate (Character foe)
            {
                if (foe != victim)
                {
                    Vector3 to = foe.transform.position - origin;
                    to.y = 0f;
                    if (to.sqrMagnitude > 0.04f && Vector3.Angle(look, to) > 75f)
                    {
                        return;
                    }
                }

                Statuses.FromSkill(foe, "vc_mark", "blunt", 12f, 0.25f, skill, true);
            });
            if (victim != null && !victim.IsDead() && !IsFriendly(player, victim))
            {
                Statuses.FromSkill(victim, "vc_mark", "blunt", 12f, 0.25f, skill, true);
            }
        }

        internal static void ApplySlow(Character target, float factor, float seconds, float cut, SkillDef skill, long forgetId = 0)
        {
            float speed = Boss(target) ? Mathf.Lerp(factor, 1f, 0.45f) : factor;
            Statuses.FromSkill(target, "vc_slow", "slow", seconds, 1f - factor, skill, true, delegate (ClassStatus status)
            {
                status.SpeedMul = speed;
                status.DamageCut = cut;
                if (forgetId != 0)
                {
                    status.ForgetId = forgetId;
                }
            });
        }

        // Prefer the enemy under the crosshair, as Divine Light does. Otherwise take the enemy most squarely in front.
        private static Character FlyingKickTarget(Player player, SkillDef skill, out bool tooFar)
        {
            tooFar = false;
            float range = MonkFlyingKick.Range(skill);
            Aim aim = FoeAim(player, range);
            if (aim.Target != null)
            {
                if (MonkFlyingKick.InReach(player, aim.Target, skill) && FlyingKickFacing(player, aim.Target))
                {
                    return aim.Target;
                }

                // The aimed enemy is the target. If it is out of reach, refuse instead of flying untargeted.
                tooFar = true;
                return null;
            }

            Vector3 forward = player.GetLookDir();
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = player.transform.forward;
                forward.y = 0f;
            }

            forward.Normalize();
            Character best = null;
            float bestScore = float.MinValue;
            foreach (Character foe in Character.GetAllCharacters())
            {
                if (!FlyingKickValid(player, foe, range) || !MonkFlyingKick.InReach(player, foe, skill) || WallBetween(player, foe))
                {
                    continue;
                }

                Vector3 way = foe.transform.position - player.transform.position;
                float distance = way.magnitude;
                way.y = 0f;
                float facing = way.sqrMagnitude > 0.04f ? Vector3.Dot(forward, way.normalized) : 1f;
                if (facing < 0.5f)
                {
                    continue;
                }

                float score = facing - distance * 0.03f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = foe;
                }
            }

            return best;
        }

        private static bool FlyingKickValid(Player player, Character foe, float range)
        {
            if (foe == null || foe == player || foe.IsDead() || IsFriendly(player, foe))
            {
                return false;
            }

            Vector3 way = foe.transform.position - player.transform.position;
            Vector3 forward = player.GetLookDir();
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = player.transform.forward;
                forward.y = 0f;
            }

            way.y = 0f;
            return way.sqrMagnitude <= 0.04f || Vector3.Dot(forward.normalized, way.normalized) > 0f;
        }

        private static bool FlyingKickFacing(Player player, Character foe)
        {
            if (foe == null || foe == player || foe.IsDead() || IsFriendly(player, foe))
            {
                return false;
            }

            Vector3 way = foe.transform.position - player.transform.position;
            Vector3 forward = player.GetLookDir();
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = player.transform.forward;
                forward.y = 0f;
            }

            way.y = 0f;
            return way.sqrMagnitude <= 0.04f || Vector3.Dot(forward.normalized, way.normalized) > 0f;
        }

        internal static float FinishFlyingKick(Player player, Character foe, SkillDef skill)
        {
            if (player == null || foe == null || foe.IsDead() || IsFriendly(player, foe) || skill == null)
            {
                return 0f;
            }

            Stagger(player, foe, skill.A, skill);
            float damage = PhysicalAmount(player, StunDamage(skill)) * MonkFists.Strike(player, skill);
            EffectVisuals.Hit(foe, player, "blunt", damage, false);
            return damage;
        }

        private static void Stun(Player player, SkillDef skill)
        {
            if (MonkFlyingKick.Is(skill))
            {
                bool tooFar;
                Character foe = FlyingKickTarget(player, skill, out tooFar);
                if (tooFar)
                {
                    EffectVisuals.Say(player, "Target too far.");
                    MonkFlyingKick.LogRefusal("target too far");
                    return;
                }

                if (MonkFlyingKick.Begin(player, foe, skill))
                {
                    Accept();
                }

                return;
            }

            bool moved = false;
            if (skill.Arg.IndexOf("dash") >= 0)
            {
                player.transform.position += player.GetLookDir() * Mathf.Min(skill.B, 6f);
                moved = true;
            }

            if (skill.Arg.IndexOf("arc") >= 0)
            {
                float radius = skill.B > 1f ? skill.B : 3.5f;
                if (radius > 4.5f)
                {
                    radius = 4.5f;
                }

                EachEnemy(player.transform.position, radius, player, delegate (Character foe)
                {
                    Stagger(player, foe, skill.A, skill);
                    StrikeStun(player, foe, skill);
                });
                Accept();
            }
            else
            {
                Aim aim = FoeAim(player, Reach(player, skill));
                Character target = aim.TooFar ? null : aim.Target;
                if (target == null)
                {
                    if (moved)
                    {
                        Accept();
                    }
                    else
                    {
                        MissAttack(player, skill);
                    }

                    return;
                }

                if (skill.Arg.IndexOf("spirit") >= 0)
                {
                    EffectVisuals.ShowShot(player.transform.position + (Vector3.up * 1.2f), target.transform.position + Vector3.up, "spirit", false);
                }

                Stagger(player, target, skill.A, skill);
                StrikeStun(player, target, skill);
                if (skill.ClassId == "paladin" && skill.Button == "bash" && target != player && !IsFriendly(player, target))
                {
                    ShieldBashKnockback.Send(player, target);
                    ShieldClang.Play(target.GetCenterPoint(), State.ClassAudio.IsLocalPlayer(player));
                }

                Accept();
            }

            if (skill.Arg.IndexOf("slow") >= 0)
            {
                EachEnemy(player.transform.position, 4f, player, delegate (Character foe)
                {
                    ApplySlow(foe, 0.7f, 4f, 0f, skill);
                });
            }

            EffectVisuals.Flash(player.transform.position, "blunt", 4f);
        }

        private static void Stagger(Player player, Character foe, float seconds, SkillDef skill)
        {
            if (foe == null)
            {
                return;
            }

            float fists = MonkFists.Stun(player, skill);
            if (Boss(foe))
            {
                ApplySlow(foe, 0.7f, (seconds + 2f) * fists, 0f, skill);
                return;
            }

            foe.Stagger(Push(player, foe));
            ApplySlow(foe, 0f, Mathf.Max(0.4f, seconds) * fists, 0f, skill);
        }

        private static void StrikeStun(Player player, Character foe, SkillDef skill)
        {
            if (player == null || foe == null || !MeleeStun(skill))
            {
                return;
            }

            float damage = PhysicalAmount(player, StunDamage(skill)) * MonkFists.Strike(player, skill);
            if (skill.ClassId == "paladin" && skill.Button == "bash")
            {
                damage = HolyWeapon.MeleeAbilityDamage(player, foe, damage);
            }

            EffectVisuals.Hit(foe, player, "blunt", damage, false);
        }

        /// <summary>
        /// Base damage of a melee stun skill before level, armor, and Fists scaling. Flying Kick has its own, higher base.
        /// </summary>
        /// <param name="skill">The stun skill being measured. Null uses the shared stun damage.</param>
        /// <returns>The base damage.</returns>
        private static float StunDamage(SkillDef skill)
        {
            return skill != null && skill.ClassId == "monk" && skill.Button == "flykick" ? FlyingKickHit : StunHit;
        }

        private static bool MeleeStun(SkillDef skill)
        {
            if (skill == null || skill.Op != "stun")
            {
                return false;
            }

            string arg = skill.Arg ?? string.Empty;
            return arg.IndexOf("song") < 0 && arg.IndexOf("shot") < 0 && arg.IndexOf("spirit") < 0;
        }

        private static Vector3 Push(Player player, Character foe)
        {
            Vector3 push = player != null ? player.transform.forward : Vector3.forward;
            if (push.sqrMagnitude < 0.01f)
            {
                push = foe != null ? -foe.transform.forward : Vector3.forward;
            }

            return push.normalized;
        }

        private static void Buff(Player player, SkillDef skill)
        {
            if (RecklessAttack.Is(skill))
            {
                RecklessAttack.Begin(player, skill);
                Accept();
                return;
            }

            string arg = skill.Arg ?? string.Empty;
            if (arg.IndexOf("empower") >= 0)
            {
                float healthCost = Mathf.Max(8f, player.GetMaxHealth() * 0.1f);
                if (player.GetHealth() <= healthCost + 1f)
                {
                    EffectVisuals.Say(player, "Not enough health.");
                    return;
                }

                player.UseHealth(healthCost);
            }

            float lasting = SkillMath.Lasting(player, skill);
            if (MonkFists.IsCelestial(skill) || MonkFists.IsFlurry(skill))
            {
                // The newest fast-fist buff replaces the other one. The two never stack.
                // Keep Flurry separate from Stone Stance, Inner Focus, and Evade.
                ClassStatus shared = Statuses.Find(player, "vc_buff");
                if (shared != null && shared.Token == "haste")
                {
                    Statuses.Clear(player, "vc_buff");
                }
                Statuses.ForgetPending(player, MonkFists.CelestialStatus);
                Statuses.ForgetPending(player, MonkFists.FlurryStatus);
                Statuses.Clear(player, MonkFists.CelestialStatus);
                Statuses.Clear(player, MonkFists.FlurryStatus);

                string fastStatus = MonkFists.IsCelestial(skill) ? MonkFists.CelestialStatus : MonkFists.FlurryStatus;
                float fastPower = skill.A * SkillMath.GrowthMild(player) * MonkFists.Speed(player, skill);
                Statuses.FromSkill(player, fastStatus, "haste", lasting, skill.A, skill, true, delegate (ClassStatus status)
                {
                    ConfigureBuff(status, player, skill, arg);
                });
                MonkFists.LogStart(player, skill.Name, fastPower);
                EffectVisuals.Flash(player.transform.position, BuffToken(arg), 3f);
                EffectVisuals.Say(player, skill.Name + ".");
                Accept();
                return;
            }

            Statuses.FromSkill(player, "vc_buff", "buff", lasting, skill.A, skill, true, delegate (ClassStatus status)
            {
                ConfigureBuff(status, player, skill, arg);
            });
            if (arg.IndexOf("ally") >= 0 || arg.IndexOf("two") >= 0 || arg.IndexOf("resist") >= 0)
            {
                string shared = BuffToken(arg);
                float sharedPower = skill.A * SkillMath.GrowthMild(player) * 0.7f;
                EachPlayer(player.transform.position, 12f, delegate (Player ally)
                {
                    if (ally != player)
                    {
                        Statuses.FromSkill(ally, "vc_buff", shared, lasting, sharedPower, skill, true, delegate (ClassStatus status)
                        {
                            ConfigureBuff(status, player, skill, arg);
                        });
                    }
                });
            }

            if (skill.ClassId == "paladin" && skill.Button == "strength")
            {
                ChannelDivinityUndead.HealMissing(player);
                HolyPaladinEffects.ChannelDivinity(player);
            }
            else
            {
                EffectVisuals.Flash(player.transform.position, BuffToken(arg), 3f);
            }

            EffectVisuals.Say(player, skill.Name + ".");
            Accept();
        }

        private static void ConfigureBuff(ClassStatus status, Player player, SkillDef skill, string arg)
        {
            if (arg.IndexOf("attackSpeed") >= 0)
            {
                status.Token = "haste";
                status.Power = skill.A * SkillMath.GrowthMild(player) * MonkFists.Speed(player, skill);
            }

            if (arg.IndexOf("armor") >= 0)
            {
                status.ArmorAdd = skill.A * SkillMath.Power(player) * SkillMath.Growth(player);
            }

            if (arg.IndexOf("stagger") >= 0 || arg.IndexOf("rage") >= 0 || arg.IndexOf("cleave") >= 0)
            {
                status.StaggerMul = 0f;
            }

            if (arg.IndexOf("cleave") >= 0 || arg.IndexOf("splash") >= 0)
            {
                status.Cleave = 3.2f;
            }

            if (arg.IndexOf("splash") >= 0 && arg.IndexOf("pierce") >= 0)
            {
                status.ArmorPierce = 0.35f;
            }

            if (arg.IndexOf("stamina") >= 0)
            {
                status.StaminaMul = Mathf.Clamp(1f - skill.A, 0.55f, 1f);
            }

            if (arg.IndexOf("reckless") >= 0)
            {
                status.ArmorAdd = -12f * SkillMath.Growth(player);
            }

            if (arg.IndexOf("block") >= 0)
            {
                status.BlockAdd = skill.A;
            }

            if (arg.IndexOf("rune") >= 0)
            {
                status.Token = "damage";
                status.Power = 0f;
                status.RuneHits = EnchanterKit.RuneChargesFor(player);
                status.RuneDamage = skill.A * SkillMath.Power(player) * EnchanterKit.PowerScale(player);
                if (skill.ClassId == "enchanter")
                {
                    EnchantmentSkill.Train(player, 0.8f);
                }
            }

            if (arg.IndexOf("rage") >= 0)
            {
                status.DotElement = "slash";
                status.DotDps = player.GetMaxHealth() * 0.012f;
            }

            if (arg.IndexOf("speed") >= 0 && arg.IndexOf("attackSpeed") < 0)
            {
                status.SpeedMul = 1f + (skill.A * SkillMath.GrowthMild(player));
            }

            if (arg.IndexOf("thorns") >= 0)
            {
                status.Thorns = ThornsShare(player);
            }

            if (arg.IndexOf("reckless") >= 0 || arg.IndexOf("rage") >= 0 || arg.IndexOf("cleave") >= 0 || arg.IndexOf("damage") >= 0 || arg.IndexOf("empower") >= 0)
            {
                status.Power = skill.A * SkillMath.GrowthMild(player);
                status.Token = "damage";
            }

            if (skill.ClassId == "paladin" && skill.Button == "strength")
            {
                // Channel Divinity: armor +50% x f and damage +25% x f, replacing the old spirit share and block bonus.
                float f = ChannelDivinityUndead.Factor(player);
                status.Token = "spirit";
                status.SpiritShare = 0f;
                status.BlockAdd = 0f;
                status.ArmorPercent = 0.5f * f;
                status.DamagePercent = 0.25f * f;
            }

            if (arg.IndexOf("resist") >= 0)
            {
                status.Token = "shield";
                status.ResistAdd = Mathf.Clamp(skill.A * SkillMath.GrowthMild(player), 0f, 0.6f);
            }

            if (arg.IndexOf("poisonHit") >= 0)
            {
                status.Token = "poison";
                status.Power = skill.A * SkillMath.Power(player) * SkillMath.Growth(player);
            }
        }

        private static string BuffToken(string arg)
        {
            string token = "buff";
            if (arg.IndexOf("attackSpeed") >= 0)
            {
                token = "haste";
            }

            if (arg.IndexOf("rune") >= 0)
            {
                token = "damage";
            }

            if (arg.IndexOf("reckless") >= 0 || arg.IndexOf("rage") >= 0 || arg.IndexOf("cleave") >= 0 || arg.IndexOf("damage") >= 0 || arg.IndexOf("empower") >= 0)
            {
                token = "damage";
            }

            if (arg.IndexOf("resist") >= 0)
            {
                token = "shield";
            }

            return token;
        }

        private static void Tree(Player player, SkillDef skill)
        {
            if (!TreeForm.Begin(player, skill))
            {
                return;
            }

            long id = player.GetPlayerID();
            EachEnemy(player.transform.position, FeignDropRadius, player, delegate (Character foe)
            {
                Release(foe, id);
            });
            // Taking Tree Form ends every concentration spell the Druid is holding.
            Concentration.EndAll(player);
            Accept();
        }

        private static void Ward(Player player, SkillDef skill)
        {
            ArcaneShield.Raise(player, skill);
            ZSyncAnimation anim = player.GetZAnim();
            if (anim != null)
            {
                anim.SetTrigger("staff_fireball0");
            }

            Accept();
        }

        private static void Shield(Player player, SkillDef skill)
        {
            Character target = Look(player, Reach(player, skill));
            Character who = target is Player ? target : player;
            bool holyBarrier = skill.ClassId == "cleric" && skill.Button == "barrier";
            float barrierDiv = holyBarrier ? DivinitySkill.ClericFactor(player) : 1f;
            float absorb = HealAmount(player, skill.A) * SkillMath.FaithAbsorbScale(player, skill) * barrierDiv;
            float seconds = SkillMath.Lasting(player, skill) * barrierDiv;
            Statuses.FromSkill(who, "vc_shield", "shield", seconds, skill.A, skill, true, delegate (ClassStatus status)
            {
                status.Absorb = absorb;
                status.FaithGlow = skill.ClassId == "paladin" && skill.Button == "guard";
                status.BarrierGlow = holyBarrier;
            });

            EffectVisuals.Flash(who.transform.position, "shield", 3f);
            Accept();
        }

        private static void Cleanse(Player player, SkillDef skill)
        {
            bool group = skill.Arg.IndexOf("group") >= 0;
            EachPlayer(player.transform.position, group ? 12f : 3f, delegate (Player ally)
            {
                if (!group && ally != player)
                {
                    return;
                }

                if (skill.ClassId == "paladin")
                {
                    CleanseDebuffs(ally);
                }
                else
                {
                    CleanseOne(ally, skill.Arg.IndexOf("poison") >= 0, skill.Arg.IndexOf("frost") >= 0);
                }

                if (skill.Arg.IndexOf("regen") >= 0)
                {
                    Statuses.FromSkill(ally, "vc_hot", "heal", 8f, 1f, skill, true);
                }

                // Poison Ward is the shaman's poison resist. Cure only clears the poison.
                if (skill.ClassId != "shaman")
                {
                    Statuses.FromSkill(ally, "vc_ward", "shield", skill.B, skill.A, skill, true, delegate (ClassStatus resist)
                    {
                        resist.Token = "poison";
                        resist.PoisonCut = skill.A;
                    });
                }
            });
            if (skill.ClassId == "paladin")
            {
                HolyPaladinEffects.Cleanse(player, group ? 12f : 6f);
            }
            else
            {
                EffectVisuals.Flash(player.transform.position, "heal", 4f);
            }

            Accept();
        }

        /// <summary>
        /// Removes every damage-over-time and harmful status debuff from one character, except freezing, smoke, cold, and tarred.
        /// Beneficial effects stay: Rested, Resting, Shelter, CampFire, Corpse Run, food, meads, equipment effects, forsaken powers, and class buffs.
        /// Self-inflicted berserker drawbacks (Reckless, Kerasian Rage) and Downed stay too.
        /// </summary>
        /// <param name="who">The character whose debuffs are removed.</param>
        private static void CleanseDebuffs(Character who)
        {
            if (who == null || who.GetSEMan() == null)
            {
                return;
            }

            SEMan seman = who.GetSEMan();
            List<StatusEffect> current = seman.GetStatusEffects();
            if (current == null)
            {
                return;
            }

            List<int> drop = new List<int>();
            for (int i = 0; i < current.Count; i++)
            {
                StatusEffect effect = current[i];
                if (effect != null && IsDebuff(effect))
                {
                    drop.Add(effect.NameHash());
                }
            }

            for (int i = 0; i < drop.Count; i++)
            {
                seman.RemoveStatusEffect(drop[i], true);
            }
        }

        private static readonly string[] VanillaDebuffs = new string[]
        {
            "Poison", "Burning", "Spirit", "Frost", "Lightning", "Wet"
        };

        private static readonly string[] KeptDebuffs = new string[]
        {
            "Smoked", "Freezing", "Cold", "Tared"
        };

        private static readonly string[] ClassDebuffs = new string[]
        {
            "vc_dot", "vc_bleed", "vc_slow", "vc_sleep", "vc_mark"
        };

        private static bool IsDebuff(StatusEffect effect)
        {
            ClassStatus row = effect as ClassStatus;
            if (row != null)
            {
                for (int i = 0; i < ClassDebuffs.Length; i++)
                {
                    if (row.name == ClassDebuffs[i])
                    {
                        return true;
                    }
                }

                return false;
            }

            int hash = effect.NameHash();

            // Freezing, smoke, cold, and tarred stay.
            for (int i = 0; i < KeptDebuffs.Length; i++)
            {
                if (hash == KeptDebuffs[i].GetStableHashCode())
                {
                    return false;
                }
            }

            for (int i = 0; i < VanillaDebuffs.Length; i++)
            {
                if (hash == VanillaDebuffs[i].GetStableHashCode())
                {
                    return true;
                }
            }

            if (effect is SE_Poison || effect is SE_Burning || effect is SE_Frost || effect is SE_Harpooned || effect is SE_Puke)
            {
                return true;
            }

            // Other effects a creature's hit can leave, such as a tar or root debuff, when they drain health or slow.
            SE_Stats stats = effect as SE_Stats;
            if (stats != null)
            {
                if (stats.m_tickInterval > 0f && stats.m_healthPerTick < 0f)
                {
                    return true;
                }

                if (stats.m_speedModifier < 0f)
                {
                    return true;
                }
            }

            return false;
        }

        private static void CleanseOne(Character who, bool poison, bool frost)
        {
            if (who == null || who.GetSEMan() == null)
            {
                return;
            }

            if (poison)
            {
                who.GetSEMan().RemoveStatusEffect("Poison".GetStableHashCode(), false);
            }

            if (frost)
            {
                who.GetSEMan().RemoveStatusEffect("Frost".GetStableHashCode(), false);
            }

        }

        /// <summary>
        /// Divine Light, the paladin's replacement for Root. The foe is blinded for the skill's seconds:
        /// it loses sight of the paladin and its hits deal less. Undead also take slight damage.
        /// </summary>
        /// <param name="player">The paladin casting Divine Light.</param>
        /// <param name="skill">The Divine Light row.</param>
        private static void DivineLight(Player player, SkillDef skill)
        {
            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                MissAttack(player, skill);
                return;
            }

            long id = player.GetPlayerID();
            float seconds = skill.B + 2f;
            float damage = HitAmount(player, skill, 8f);
            Vector3 center = target.transform.position;
            HashSet<Character> seen = new HashSet<Character>();
            seen.Add(target);
            List<Character> nearby = new List<Character>();
            foreach (Character foe in Character.GetAllCharacters())
            {
                if (foe == null || !seen.Add(foe) || IsFriendly(player, foe) || !DivineLightBeam.CanSpread(player, foe))
                {
                    continue;
                }

                if (Vector3.Distance(center, foe.transform.position) <= DivineLightBeam.SpreadRadius)
                {
                    nearby.Add(foe);
                }
            }

            DivineLightStatus(target, id, seconds, skill);
            DivineLightBeam.Cast(player, target, seconds);
            DivineLightBeam.Spread(player, nearby, seconds);
            foreach (Character foe in nearby)
            {
                if (DivineLightBeam.CanSpread(player, foe))
                {
                    DivineLightStatus(foe, id, seconds, skill);
                }
            }

            if (IsUndead(target))
            {
                EffectVisuals.Hit(target, player, "spirit", damage, false);
            }

            foreach (Character foe in nearby)
            {
                if (DivineLightBeam.CanSpread(player, foe) && IsUndead(foe))
                {
                    EffectVisuals.Hit(foe, player, "spirit", damage, false);
                }
            }

            EffectVisuals.Say(player, skill.Name + ".");
            Accept();
        }

        private static void DivineLightStatus(Character target, long id, float seconds, SkillDef skill)
        {
            Statuses.FromSkill(target, "vc_forget", "slow", seconds, 1f, skill, true, delegate (ClassStatus status)
            {
                status.ForgetId = id;
                status.SpeedMul = 1f;
                status.DamageCut = 0.25f;
            });
        }

        // Creeping Vines and Entangle grow where the Druid is looking, and need no foe under the crosshair.
        private static void Grove(Player player, SkillDef skill)
        {
            bool roots = skill.Op == "root";
            float dot = roots ? 0f : HitAmount(player, skill, skill.A);
            GroveZones.Cast(player, skill, FieldCenter(player), dot, GroveZones.Seconds(player, skill));
            Accept();
        }

        // Snare and Root put the Creeping Vines or Entangle hold on the one foe under the crosshair.
        private static void Grip(Player player, SkillDef skill)
        {
            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                MissAttack(player, skill);
                return;
            }

            float dot = skill.Op == "root" ? 0f : HitAmount(player, skill, skill.A);
            GroveZones.Grip(player, skill, target, dot, GroveZones.Seconds(player, skill));
            Accept();
        }

        // The high level Druid spells land where the Druid looks, so none of them needs a foe under the crosshair.
        private static void Wild(Player player, SkillDef skill)
        {
            float nature = NatureSkill.Factor(player);
            Vector3 forward = Vector3.ProjectOnPlane(player.GetLookDir(), Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f)
            {
                forward = player.transform.forward;
            }

            Vector3 center = skill.Op == WildSpells.Stampede ? player.transform.position : FieldCenter(player);
            bool heal = skill.Op == WildSpells.Tranquility;
            float amount = heal ? HealAmount(player, skill.A) : HitAmount(player, skill, skill.A);
            WildSpells.Send(player, skill, center, forward, skill.B * nature, amount, heal ? TranquilStamina * nature : 0f, nature);
            WildGesture(player, skill);
            Accept();
        }

        // The animation is read from the weapon that normally plays it, so it matches the game.
        private static void WildGesture(Player player, SkillDef skill)
        {
            ZSyncAnimation anim = player.GetZAnim();
            if (anim == null)
            {
                return;
            }

            player.transform.rotation = player.GetLookYaw();
            if (skill.Op == WildSpells.Stampede)
            {
                anim.SetTrigger("emote_roar");
                return;
            }

            string item = null;
            if (skill.Op == WildSpells.Cyclone)
            {
                item = "StaffSkeleton";
            }
            else if (skill.Op == WildSpells.Tranquility)
            {
                item = "StaffShield";
            }
            else if (skill.Op == WildSpells.Quake)
            {
                item = "SledgeStagbreaker";
            }

            GameObject prefab = item != null && ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(item) : null;
            ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
            Attack attack = drop != null ? drop.m_itemData.m_shared.m_attack : null;
            anim.SetTrigger(attack != null && !string.IsNullOrEmpty(attack.m_attackAnimation) ? SwingTrigger(attack) : "staff_fireball0");
        }

        private const float TranquilStamina = 2f;

        /// <summary>
        /// Poisons or roots one foe caught by Creeping Vines, Entangle, Snare, or Root.
        /// </summary>
        /// <param name="foe">The foe, on the client that owns it.</param>
        /// <param name="skill">The spell.</param>
        /// <param name="casterId">The Druid who cast it.</param>
        /// <param name="dot">Poison dealt each tick by vines.</param>
        /// <param name="seconds">How long the patch has left.</param>
        internal static void GroveAfflict(Character foe, SkillDef skill, long casterId, float dot, float seconds)
        {
            if (skill.Op == "root")
            {
                ApplySlow(foe, Boss(foe) ? 0.55f : skill.A, seconds, 0f, skill);
                return;
            }

            bool chill = skill.Arg.IndexOf("slow") >= 0;
            Statuses.FromSkill(foe, "vc_dot", "poison", seconds, skill.A, skill, true, delegate (ClassStatus status)
            {
                status.DotElement = "poison";
                status.DotDps = dot;
                status.CasterId = casterId;
                status.Infected = false;
                Infect.Clear(foe);
                if (chill)
                {
                    status.SpeedMul = 0.8f;
                }
            });
        }

        private static void Root(Player player, SkillDef skill)
        {
            if (skill.ClassId == "paladin" && skill.Button == "root")
            {
                DivineLight(player, skill);
                return;
            }

            if (skill.Button == "trap")
            {
                GameObject trap = new GameObject("vc-trap");
                trap.transform.position = TrapPoint(player);
                RootTrap planted = trap.AddComponent<RootTrap>();
                planted.OwnerId = player.GetPlayerID();
                planted.SkillId = skill.Id;
                planted.Seconds = Mathf.Max(8f, skill.C);
                planted.RootFor = skill.B + 2f;
                ShowTrap(trap);
                Light light = trap.AddComponent<Light>();
                light.color = new Color(1f, 0.72f, 0.42f);
                light.range = 1.8f;
                light.intensity = 0.4f;
                light.shadows = LightShadows.None;
                EffectVisuals.Say(player, skill.Name + ".");
                Accept();
                return;
            }

            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                MissAttack(player, skill);
                return;
            }

            if (UsesEitr(skill) && !ArrowSkill(skill))
            {
                EffectVisuals.ShowShot(player.transform.position + (Vector3.up * 1.2f), target.transform.position + Vector3.up, "staff_greenroots_projectile", false);
            }

            ApplySlow(target, Boss(target) ? 0.55f : skill.A, skill.B + 2f, 0f, skill);
            if (skill.Arg.IndexOf("slash") >= 0)
            {
                EffectVisuals.Hit(target, player, "slash", HitAmount(player, skill, 20f), true);
            }

            if (skill.Arg.IndexOf("two") >= 0)
            {
                Character extra = null;
                EachEnemy(target.transform.position, 6f, player, delegate (Character foe)
                {
                    if (foe != target && extra == null)
                    {
                        extra = foe;
                    }
                });
                if (extra != null)
                {
                    ApplySlow(extra, skill.A, skill.B + 2f, 0f, skill);
                }
            }

            EffectVisuals.Flash(target.transform.position, "green", 3f);
            Accept();
        }

        private static void Mark(Player player, SkillDef skill)
        {
            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                if (Curse.IsCurse(skill))
                {
                    float curseCost = Curse.HealthCost(player, 0);
                    if (player.GetHealth() <= curseCost)
                    {
                        EffectVisuals.Say(player, "Not enough health.");
                        return;
                    }

                    player.SetHealth(player.GetHealth() - curseCost);
                    NecromancerSounds.Broadcast(NecromancerSounds.KindCurseCast, player.GetEyePoint(), 0.76f, 28f);
                }
                MissAttack(player, skill);
                return;
            }

            if (Curse.IsCurse(skill))
            {
                if (Curse.Cast(player, skill, target))
                {
                    NecromancerSounds.Broadcast(NecromancerSounds.KindCurseCast, player.GetEyePoint(), 0.76f, 28f);
                    NecromancerSounds.Broadcast(NecromancerSounds.KindCurseHit, target.GetCenterPoint(), 0.82f, 32f);
                    Accept();
                }

                return;
            }

            string mark = skill.Arg.IndexOf("bow") >= 0 ? "bow" : skill.Arg.IndexOf("spell") >= 0 ? "spell" : skill.Arg.IndexOf("dot") >= 0 ? "dot" : "blunt";
            Statuses.FromSkill(target, "vc_mark", mark, SkillMath.Lasting(player, skill), skill.A * SkillMath.Power(player) * SkillMath.GrowthMild(player), skill, true);

            if (skill.ClassId == "wizard")
            {
                EffectVisuals.ShowShot(player.transform.position + (Vector3.up * 1.25f), target.transform.position + Vector3.up, "spirit", false);
                WizardSounds.Play(WizardSounds.HexRelease(), player.GetEyePoint(), 0.8f, 35f, State.ClassAudio.IsLocalPlayer(player));
            }

            EffectVisuals.Flash(target.transform.position, "gold", 3f);
            Accept();
        }

        private static void Summon(Player player, SkillDef skill, int slot)
        {
            string prefab = PrefabOf(skill.Arg);
            string element = ElementOf(player, skill);
            bool bleed = skill.Arg.IndexOf("bleed") >= 0;
            string look = LookOf(skill);
            float baseHealth = skill.A;
            if (skill.ClassId == "necromancer" && skill.Name == "Bones")
            {
                // Bones starts from the swamp skeleton's own health and sword, then grows like any summon.
                look = PetService.BonesLook;
                GameObject model = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
                Character body = model != null ? model.GetComponent<Character>() : null;
                if (body != null)
                {
                    baseHealth = body.m_health;
                }
            }

            bool natureSpirit = NatureSpiritSkill(skill);
            bool rangerCompanion = RangerCompanionSkill(skill);
            if (natureSpirit)
            {
                prefab = !string.IsNullOrEmpty(deliveringSummonPrefab) ? deliveringSummonPrefab : PickNatureAnimal();
                bleed = false;
                look = "nature";
                GameObject model = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
                Character body = model != null ? model.GetComponent<Character>() : null;
                if (body != null && body.m_health > 0f)
                {
                    baseHealth = body.m_health;
                }
            }
            else if (rangerCompanion)
            {
                prefab = !string.IsNullOrEmpty(deliveringSummonPrefab) ? deliveringSummonPrefab : PickNatureAnimal();
            }
            // Beastlord companions take the Charisma bonus when they spawn, so the old pet Charisma is left out here.
            float hp = natureSpirit ? baseHealth : WarderSummon(skill) ? baseHealth * SkillMath.Power(player) : PetAmount(player, baseHealth);
            float bonus = natureSpirit ? 0f : WarderSummon(skill) ? skill.B * SkillMath.Power(player) : PetAmount(player, skill.B);
            if (!natureSpirit && Statuses.Has(player, "vc_elite"))
            {
                hp *= 1.45f;
            }

            PetService.Request(player, prefab, hp, bonus, element, slot, bleed, true, look);
            SkillAudit.Detail("pet " + prefab + " hp " + hp.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " bonus " + bonus.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " " + element);
            // The Beastlord's wolf summon announces itself with its own line.
            // The Beastlord's wolf summon said its own line when the cast began.
            if (!WarderSummon(skill))
            {
                EffectVisuals.Say(player, skill.Name + ".");
            }

            Accept();
        }

        /// <summary>
        /// Summons Tiny Bones beside any other pet. Its health and damage follow the Necromancer formula.
        /// </summary>
        /// <param name="player">The necromancer casting.</param>
        /// <param name="skill">The Tiny Bones skill.</param>
        private static void SummonTinyBones(Player player, SkillDef skill)
        {
            // The host needs this caster's Blood Magic before it builds the skeleton.
            NecroFormula.Publish(player);
            PetService.Request(player, PetService.TinyPrefab, 0f, 0f, "pierce", PetService.TinySlot, false, false, PetService.TinyLook);
            SkillAudit.Detail("pet tiny bones health x" + NecroFormula.HealthScale(player).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " damage x" + NecroFormula.DamageScale(player).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            EffectVisuals.Say(player, "Kneel Before Him");
            Accept();
        }

        // The server picks the slot, the name, and the level numbers.
        private static void SummonBeast(Player player, SkillDef skill, string prefab, int slot)
        {
            string[] runners = skill.Op == "menagerie"
                ? new[] { BeastArrival.Wolf, BeastArrival.Bear, BeastArrival.Leopard, BeastArrival.Lox, BeastArrival.Asksvin }
                : new[] { skill.Op == "crocodile" ? BeastArrival.Crocodile : skill.Op == "leopard" ? BeastArrival.Leopard : skill.Op == "shaggy" ? BeastArrival.Lox : BeastArrival.Asksvin };
            // The animal is seen running in, and joins where it stops.
            BeastArrival.Call(player, runners, delegate
            {
                PetService.Request(player, prefab, 0f, 0f, "blunt", slot, false, false, BeastCompanions.Look);
            });
            SkillAudit.Detail("pet " + prefab);
            EffectVisuals.Say(player, skill.Name + ".");
            Accept();
        }

        // Grave Army's button now summons Big Bones: 100 eitr and a share of current health, one at a time.
        private static void SummonSecond(Player player, SkillDef skill)
        {
            if (skill.ClassId == "necromancer")
            {
                float share = BigBones.HealthShare(Progress.GetLevel(player));
                float hpCost = player.GetHealth() * share;
                if (player.GetHealth() - hpCost < 1f)
                {
                    EffectVisuals.Say(player, "Not enough health.");
                    return;
                }

                NecroFormula.Publish(player);
                BigBones.Publish(player);
                player.SetHealth(player.GetHealth() - hpCost);
                PetService.Request(player, PetService.TinyPrefab, 0f, 0f, "slash", BigBones.Slot, false, false, BigBones.Look);
                SkillAudit.Detail("pet big bones");
                // Big Bones announces himself with his own line.
                EffectVisuals.Say(player, "The King Has Arrived");
                Accept();
                return;
            }

            PetMark[] marks = Object.FindObjectsOfType<PetMark>();
            string first = string.Empty;
            for (int i = 0; i < marks.Length; i++)
            {
                if (marks[i] != null && marks[i].OwnerId == player.GetPlayerID() && marks[i].Slot == 0)
                {
                    first = marks[i].PrefabName;
                    break;
                }
            }

            SkillDef other = null;
            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef row = all[i];
                if (row.Op == "pet" && SkillMath.Unlocked(player, row) && PrefabOf(row.Arg) != first)
                {
                    if (other == null || row.Level > other.Level)
                    {
                        other = row;
                    }
                }
            }

            if (other == null)
            {
                // Bones is the only undead with its own row now, so the second one can be another Bones.
                for (int i = 0; i < all.Count; i++)
                {
                    SkillDef row = all[i];
                    if (row.ClassId == "necromancer" && row.Op == "pet" && SkillMath.Unlocked(player, row))
                    {
                        other = row;
                    }
                }
            }

            if (other == null)
            {
                EffectVisuals.Say(player, "You need two different undead.");
                return;
            }

            Summon(player, other, 1);
        }

        private class GolemCall
        {
            public long OwnerId;
            public int PetId;
            public float Next;
            public float Until;
            public float Damage;
        }

        private const float GolemTauntBase = 16f;
        private const float GolemTauntCha = 0.01f;
        private const float GolemTauntSeconds = 10f;
        private static readonly List<GolemCall> golemCalls = new List<GolemCall>();

        private static void BeginGolemTaunt(Player player, Character pet, float damage)
        {
            long owner = player.GetPlayerID();
            for (int i = golemCalls.Count - 1; i >= 0; i--)
            {
                if (golemCalls[i].OwnerId == owner)
                {
                    golemCalls.RemoveAt(i);
                }
            }

            float now = Time.time;
            GolemCall call = new GolemCall();
            call.OwnerId = owner;
            call.PetId = pet.GetInstanceID();
            call.Next = now + 2f;
            call.Until = now + GolemTauntSeconds;
            call.Damage = damage;
            golemCalls.Add(call);
            Taunt(player, GolemTauntBase, pet, GolemTauntCha);
        }

        /// <summary>
        /// Repeats an earth elemental's taunt for ten seconds, then slams that area.
        /// </summary>
        public static void TickGolemTaunts()
        {
            if (golemCalls.Count == 0)
            {
                return;
            }

            float now = Time.time;
            for (int i = golemCalls.Count - 1; i >= 0; i--)
            {
                GolemCall call = golemCalls[i];
                Player player = PlayerById(call.OwnerId);
                Character pet = player != null ? PetService.Pet(player, 0) : null;
                if (player == null || player.IsDead() || pet == null || pet.IsDead() || pet.GetInstanceID() != call.PetId)
                {
                    golemCalls.RemoveAt(i);
                    continue;
                }

                if (now >= call.Until)
                {
                    GolemBash(player, pet, call.Damage);
                    golemCalls.RemoveAt(i);
                    continue;
                }

                if (now < call.Next)
                {
                    continue;
                }

                Taunt(player, GolemTauntBase, pet, GolemTauntCha);
                call.Next = now + 2f;
            }
        }

        private static void GolemBash(Player player, Character pet, float damage)
        {
            Vector3 at = pet.transform.position;
            float reach = GolemTauntBase * (1f + (Progress.AttributePoints(player, "cha") * GolemTauntCha));
            EachEnemy(at, reach, player, delegate (Character foe)
            {
                EffectVisuals.Hit(foe, player, "blunt", damage, true);
            });
            EffectVisuals.Impact(at, "blunt", State.ClassAudio.IsLocalPlayer(player));
            PlayNamed(player, at + Vector3.up, ManifestSound("blunt"));
        }

        private class PetOrder
        {
            public long OwnerId;
            public Character Pet;
            public Character Target;
            public float Next;
        }

        private static readonly List<PetOrder> petOrders = new List<PetOrder>();

        // Strike: every summon of the Beastlord goes for the target.
        private static void CommandPack(Player player, SkillDef skill)
        {
            List<Character> summons = PetService.Summons(player);
            if (summons.Count == 0)
            {
                EffectVisuals.Say(player, "You have no companion.");
                return;
            }

            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                // With no enemy to send them at, the companions keep their current orders.
                Accept();
                return;
            }

            long owner = player.GetPlayerID();
            for (int i = petOrders.Count - 1; i >= 0; i--)
            {
                if (petOrders[i].OwnerId == owner)
                {
                    petOrders.RemoveAt(i);
                }
            }

            for (int i = 0; i < summons.Count; i++)
            {
                MonsterAI ai = summons[i].GetComponent<MonsterAI>();
                if (ai == null)
                {
                    continue;
                }

                // The animal only takes orders where it is simulated.
                summons[i].GetComponent<ZNetView>().ClaimOwnership();
                petOrders.Add(new PetOrder { OwnerId = owner, Pet = summons[i], Target = target, Next = Time.time + 2f });
                SendPet(ai, target);
            }

            EffectVisuals.Flash(target.transform.position + Vector3.up, "gold", 3f);
            EffectVisuals.Say(player, "Attack.");
            Accept();
        }

        private static void Command(Player player, SkillDef skill)
        {
            if (skill.ClassId == "beastlord")
            {
                CommandPack(player, skill);
                return;
            }

            Character pet = PetService.Pet(player, 0);
            if (pet == null || pet.IsDead())
            {
                EffectVisuals.Say(player, "You have no companion.");
                return;
            }

            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                if (pet.GetComponent<MonsterAI>() == null)
                {
                    EffectVisuals.Say(player, "You have no companion.");
                    return;
                }

                // With no enemy to send them at, the companions keep their current orders.
                Accept();
                return;
            }

            MonsterAI ai = pet.GetComponent<MonsterAI>();
            if (ai == null)
            {
                EffectVisuals.Say(player, "You have no companion.");
                return;
            }

            long owner = player.GetPlayerID();
            for (int i = petOrders.Count - 1; i >= 0; i--)
            {
                if (petOrders[i].OwnerId == owner)
                {
                    petOrders.RemoveAt(i);
                }
            }

            PetOrder order = new PetOrder();
            order.OwnerId = owner;
            order.Pet = pet;
            order.Target = target;
            order.Next = Time.time + 2f;
            petOrders.Add(order);
            SendPet(ai, target);
            EffectVisuals.Flash(target.transform.position + Vector3.up, "gold", 3f);
            EffectVisuals.Say(player, "Attack.");
            Accept();
        }

        /// <summary>
        /// Keeps a commanded elemental chasing the foe it was sent after.
        /// </summary>
        public static void TickPetOrders()
        {
            if (petOrders.Count == 0)
            {
                return;
            }

            float now = Time.time;
            for (int i = petOrders.Count - 1; i >= 0; i--)
            {
                PetOrder order = petOrders[i];
                Player player = PlayerById(order.OwnerId);
                Character pet = order.Pet;
                if (player == null || player.IsDead() || pet == null || pet.IsDead())
                {
                    petOrders.RemoveAt(i);
                    continue;
                }

                MonsterAI ai = pet.GetComponent<MonsterAI>();
                if (order.Target == null || order.Target.IsDead())
                {
                    DropFocus(ai);
                    petOrders.RemoveAt(i);
                    continue;
                }

                if (now < order.Next)
                {
                    continue;
                }

                SendPet(ai, order.Target);
                order.Next = now + 2f;
            }
        }

        private static void SendPet(MonsterAI ai, Character target)
        {
            if (ai == null || target == null)
            {
                return;
            }

            ai.SetAggravated(true, BaseAI.AggravatedReason.Damage);
            PointAt(ai, target);
        }

        private static void Manifest(Player player, SkillDef skill)
        {
            Character pet = PetService.Pet(player, 0);
            if (pet == null)
            {
                EffectVisuals.Say(player, "You have no companion.");
                return;
            }

            string element = "blunt";
            PetMark mark = pet.GetComponent<PetMark>();
            if (mark != null)
            {
                string typed = PetService.ElementalType(mark.Look);
                if (!string.IsNullOrEmpty(typed))
                {
                    element = typed;
                }
                else if (!string.IsNullOrEmpty(mark.Element))
                {
                    element = mark.Element;
                }
            }

            float radius = skill.B > 1f ? skill.B : 6f;
            if (radius > 8f)
            {
                radius = 8f;
            }

            Vector3 at = pet.transform.position;
            string shot = element == "blunt" ? "MaceIron" : element;
            EffectVisuals.ShowShot(player.transform.position + (Vector3.up * 1.2f), at + (Vector3.up * 1.2f), shot, element == "blunt");
            PlayNamed(player, at + Vector3.up, ManifestSound(element));

            float amount = SpellAmount(player, skill.A) * ElementalSkill.For(player, skill);
            if (element == "blunt")
            {
                EffectVisuals.Ring(at, shot, true, radius);
                EffectVisuals.Impact(at, element, State.ClassAudio.IsLocalPlayer(player));
                BeginGolemTaunt(player, pet, amount);
                EffectVisuals.HoldLight(pet.transform, at, element, 1.5f, radius + 2f);
                Accept();
                return;
            }

            if (element == "fire")
            {
                FireBarrage(player, pet, amount);
                Accept();
                return;
            }

            bool slammed = false;
            float lightSeconds = element == "lightning" ? 1.5f : 6f;
            EffectVisuals.Ring(at, shot, false, radius, delegate
            {
                if (slammed)
                {
                    return;
                }

                slammed = true;
                EffectVisuals.Impact(at, element, State.ClassAudio.IsLocalPlayer(player));
                EachEnemy(at, radius, player, delegate (Character foe)
                {
                    if (element == "lightning")
                    {
                        EffectVisuals.Hit(foe, player, "lightning", amount, false);
                        Stagger(player, foe, 1.2f, skill);
                    }
                    else if (element == "fire")
                    {
                        EffectVisuals.Hit(foe, player, "fire", amount, false);
                        ApplyBurn(foe, player, amount * 5f);
                    }
                    else
                    {
                        EffectVisuals.Hit(foe, player, "frost", amount, false);
                        ApplySlow(foe, 0.55f, 6f, 0f, skill);
                    }
                });
                EffectVisuals.HoldLight(null, at, element, lightSeconds, radius + 2f);
            });
            Accept();
        }

        /// <summary>
        /// A fire elemental's Elemental Projection. It keeps its distance, so instead of bursting around itself
        /// it throws a barrage of fireballs at the nearest enemies within spell reach, up to 5, split across them in turn.
        /// Each enemy the barrage reaches takes the projection hit and burn once.
        /// </summary>
        /// <param name="player">The magician.</param>
        /// <param name="pet">The fire elemental throwing the fireballs.</param>
        /// <param name="amount">Projection damage for one enemy.</param>
        private static void FireBarrage(Player player, Character pet, float amount)
        {
            Vector3 at = pet.transform.position;
            List<Character> foes = new List<Character>();
            EachEnemy(at, SpellReach, player, delegate (Character foe)
            {
                foes.Add(foe);
            });

            if (foes.Count == 0)
            {
                return;
            }

            foes.Sort(delegate (Character left, Character right)
            {
                return Vector3.Distance(at, left.transform.position).CompareTo(Vector3.Distance(at, right.transform.position));
            });

            const int maxTargets = 5;
            if (foes.Count > maxTargets)
            {
                foes.RemoveRange(maxTargets, foes.Count - maxTargets);
            }

            const int barrage = 6;
            int shots = Mathf.Max(barrage, foes.Count);
            HashSet<Character> struck = new HashSet<Character>();
            Vector3 from = at + (Vector3.up * 1.2f);
            for (int i = 0; i < shots; i++)
            {
                Character foe = foes[i % foes.Count];
                EffectVisuals.ShowShot(from, foe.transform.position + Vector3.up, "fire", false, delegate
                {
                    if (foe == null || foe.IsDead() || !struck.Add(foe))
                    {
                        return;
                    }

                    EffectVisuals.Hit(foe, player, "fire", amount, false);
                    ApplyBurn(foe, player, amount * 5f);
                });
            }

            EffectVisuals.HoldLight(pet.transform, at, "fire", 5f, 8f);
        }

        // The game's burn lasts 5 seconds and spends this total across those ticks.
        private static void ApplyBurn(Character target, Character attacker, float amount, bool concentration = false, bool sacredFlame = false)
        {
            if (target == null || amount <= 0f)
            {
                return;
            }

            HitData hit = new HitData();
            HitData.DamageTypes types = hit.m_damage;
            types.m_fire = amount;
            hit.m_damage = types;
            hit.m_point = target.transform.position + Vector3.up;
            hit.m_dir = Vector3.forward;
            hit.m_toolTier = 99;
            hit.m_statusEffectHash = concentration ? EffectVisuals.ConcentrationHitHash : 4242;
            if (sacredFlame)
            {
                // Marks the burn as Paladin Sacred Flame's so its flames are tinted gold.
                hit.m_statusEffectHash = SacredBurn.HitMark;
            }

            if (concentration)
            {
                hit.m_skill = Skills.SkillType.ElementalMagic;
            }
            if (attacker != null)
            {
                hit.SetAttacker(attacker);
            }

            target.Damage(hit);
        }

        private static string ManifestSound(string element)
        {
            if (element == "lightning")
            {
                return "sfx_staff_lightning_fire";
            }

            if (element == "frost")
            {
                return "sfx_icestaff_start";
            }

            if (element == "fire")
            {
                return "sfx_firestaff_launch";
            }

            if (ZNetScene.instance != null && ZNetScene.instance.GetPrefab("sfx_golem_attack") != null)
            {
                return "sfx_golem_attack";
            }

            return "sfx_club_swing";
        }

        private static void PlayNamed(Player player, Vector3 point, string name)
        {
            if (ZNetScene.instance == null || string.IsNullOrEmpty(name))
            {
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(name);
            if (prefab == null)
            {
                return;
            }

            EffectList list = new EffectList();
            EffectList.EffectData data = new EffectList.EffectData();
            data.m_prefab = prefab;
            data.m_enabled = true;
            list.m_effectPrefabs = new EffectList.EffectData[] { data };
            State.ClassAudio.ScaleCreated(list.Create(point, Quaternion.identity, null, 1f, -1, ZDOID.None), 1f, State.ClassAudio.IsLocalPlayer(player));
        }

        private static void Explode(Player player, SkillDef skill)
        {
            Character pet = PetService.Pet(player, 0);
            Vector3 pos = pet != null ? pet.transform.position : player.transform.position + player.transform.forward;
            string element = "fire";
            PetMark mark = pet != null ? pet.GetComponent<PetMark>() : null;
            if (mark != null)
            {
                string typed = PetService.ElementalType(mark.Look);
                if (!string.IsNullOrEmpty(typed))
                {
                    element = typed;
                }
                else if (!string.IsNullOrEmpty(mark.Element))
                {
                    element = mark.Element;
                }
            }

            if (pet == null || ZNetScene.instance == null)
            {
                EffectVisuals.Say(player, "You have no companion.");
                return;
            }

            EachEnemy(pos, skill.B, player, delegate (Character foe)
            {
                EffectVisuals.Hit(foe, player, element, SpellAmount(player, skill.A) * ElementalSkill.For(player, skill), false);
            });
            EffectVisuals.Flash(pos, element, skill.B + 2f);
            ZNetScene.instance.Destroy(pet.gameObject);
            Accept();
        }

        private static void Cocoon(Player player, SkillDef skill)
        {
            Character pet = PetService.Pet(player, 0);
            if (pet == null || pet.IsDead())
            {
                EffectVisuals.Say(player, "You have no companion.");
                return;
            }

            float share = skill.A > 0.01f && skill.A < 1f ? skill.A : 0.5f;
            Statuses.FromSkill(player, "vc_bond", "shield", SkillMath.Lasting(player, skill), share, skill, true, delegate (ClassStatus status)
            {
                status.Share = share;
            });

            EffectVisuals.Flash(player.transform.position, "shield", 4f);
            Accept();
        }

        private static void Feign(Player player, SkillDef skill)
        {
            // Feign Death and Death Peace have no timer: the status stays until a key is pressed, a hit lands, or the player dies or leaves.
            long id = player.GetPlayerID();
            EachEnemy(player.transform.position, FeignDropRadius, player, delegate (Character foe)
            {
                Release(foe, id);
                Statuses.FromSkill(foe, "vc_forget", "slow", FeignForgetSeconds, 1f, skill, false, delegate (ClassStatus status)
                {
                    status.ForgetId = id;
                });
            });
            // Remember the speed before the stop, so the Feign Death ragdoll keeps moving instead of braking.
            Vector3 feignMomentum = player.GetVelocity();
            player.StopMovement();
            player.SetVelocity(Vector3.zero);
            if (!player.StartEmote("rest", false))
            {
                GameRefs.SetCrouch(player, true);
            }

            Statuses.FromSkill(player, "vc_feign", "slow", 0f, 1f, skill, false, delegate (ClassStatus status)
            {
                status.SpeedMul = 0f;
                status.NoiseMul = 0f;
            });

            // Feign Death falls limp. Death Peace keeps the rest pose.
            if (skill.Button == "feign")
            {
                FeignBody.Begin(player, 0f, feignMomentum);
            }

            EffectVisuals.Say(player, skill.Name + ".");
            Accept();
        }

        private static void Release(Character foe, long playerId)
        {
            if (foe == null)
            {
                return;
            }

            MonsterAI monster = foe.GetComponent<MonsterAI>();
            bool ours = monster == null;
            if (monster != null)
            {
                Character current = monster.GetTargetCreature();
                Player aimed = current as Player;
                ours = aimed != null && aimed.GetPlayerID() == playerId;
            }

            if (!ours)
            {
                return;
            }

            DropFocus(foe.GetComponent<BaseAI>());
        }

        /// <summary>
        /// True when this creature should not see or hear that character.
        /// Terror, Death Peace, and stealth set this. A later hit from that player ends it.
        /// </summary>
        /// <param name="viewer">The creature looking or listening.</param>
        /// <param name="target">The character they might notice.</param>
        /// <returns>True when the skill still hides the target from this creature.</returns>
        public static bool Lost(Character viewer, Character target)
        {
            if (viewer != null && target != null && viewer != target)
            {
                DivineLightCalm calm = viewer.GetComponent<DivineLightCalm>();
                if (calm != null && Time.time < calm.Until)
                {
                    return true;
                }
            }

            Player player = target as Player;
            if (player == null)
            {
                return false;
            }

            if (BardKit.Lost(viewer, target))
            {
                return true;
            }

            // Stealth, Feign Death, and Tree Form hide the player from anything that looks, even a viewer that is not a creature, such as a turret.
            if (TreeForm.Active(player))
            {
                return true;
            }

            if (Statuses.Has(player, "vc_stealth"))
            {
                return true;
            }

            // A downed or feigning player is hidden from every creature, at any distance.
            if (DownedBody.IsDowned(player) || Statuses.Has(player, "vc_feign"))
            {
                return true;
            }

            long id = player.GetPlayerID();
            if (viewer == null)
            {
                return false;
            }

            ClassStatus forget = Statuses.Find(viewer, "vc_forget");
            if (forget != null && forget.ForgetId == id)
            {
                return true;
            }

            ClassStatus slow = Statuses.Find(viewer, "vc_slow");
            return slow != null && slow.ForgetId == id;
        }

        /// <summary>
        /// A hit from the player ends the hide on that foe, and standing up to swing ends the lie.
        /// </summary>
        /// <param name="attacker">The player who landed the hit.</param>
        /// <param name="victim">The character who was hit.</param>
        public static void Notice(Player attacker, Character victim)
        {
            if (attacker == null || victim == null)
            {
                return;
            }

            long id = attacker.GetPlayerID();
            ClassStatus forget = Statuses.Find(victim, "vc_forget");
            // A Divine Light blind carries DamageCut and lasts its full time, even if the paladin hits the foe.
            if (forget != null && forget.ForgetId == id && forget.DamageCut <= 0f)
            {
                Statuses.Clear(victim, "vc_forget");
            }

            ClassStatus slow = Statuses.Find(victim, "vc_slow");
            if (slow != null && slow.ForgetId == id)
            {
                slow.ForgetId = 0;
            }

            // A limp body cannot swing, so its lingering damage does not end the lie.
            if (Statuses.Has(attacker, "vc_feign") && !FeignBody.Lying(attacker))
            {
                Statuses.Clear(attacker, "vc_feign");
            }
        }

        /// <summary>
        /// Drops this creature's target when that target is a player it has lost.
        /// </summary>
        /// <param name="ai">The creature that just updated.</param>
        public static void Calm(BaseAI ai)
        {
            if (ai == null)
            {
                return;
            }

            Character self = ai.GetComponent<Character>();
            MonsterAI monster = ai as MonsterAI;
            if (monster != null)
            {
                if (Lost(self, monster.GetTargetCreature()))
                {
                    DropFocus(monster);
                }

                return;
            }

            AnimalAI animal = ai as AnimalAI;
            if (animal != null)
            {
                // Only the creature this animal is fleeing from matters, so another player feigning far away does not calm it.
                Character prey = AnimalTarget(animal);
                if (prey != null && Lost(self, prey))
                {
                    DropFocus(animal);
                    SetAnimalTarget(animal, null);
                }

                return;
            }

            if (GameRefs.Players == null)
            {
                return;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (Lost(self, player))
                {
                    DropFocus(ai);
                    return;
                }
            }
        }

        private static FieldInfo animalTargetField;
        private static bool animalTargetBound;

        private static void BindAnimalTarget()
        {
            if (animalTargetBound)
            {
                return;
            }

            animalTargetBound = true;
            animalTargetField = AccessTools.Field(typeof(AnimalAI), "m_target");
        }

        // The creature an animal is fleeing from, or null. The field is private, so it is read by reflection.
        private static Character AnimalTarget(AnimalAI animal)
        {
            BindAnimalTarget();
            if (animalTargetField == null)
            {
                return null;
            }

            try
            {
                return animalTargetField.GetValue(animal) as Character;
            }
            catch (System.Exception)
            {
                return null;
            }
        }

        // Clears an animal's private flee target by reflection.
        private static void SetAnimalTarget(AnimalAI animal, Character target)
        {
            BindAnimalTarget();
            if (animalTargetField == null)
            {
                return;
            }

            try
            {
                animalTargetField.SetValue(animal, target);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not clear an animal's target: " + ex.Message);
            }
        }

        private static FieldInfo targetField;
        private static FieldInfo staticField;
        private static FieldInfo alertField;
        private static bool fieldsBound;
        private static bool dropWarned;

        /// <summary>
        /// Clears this creature's target and alert.
        /// The game's own setters are private, and calling them throws inside creature FixedUpdate, which skips the player's movement for that frame.
        /// </summary>
        /// <param name="ai">The creature that should lose interest. Null is ignored.</param>
        public static void DropFocus(BaseAI ai)
        {
            if (ai == null)
            {
                return;
            }

            BindFocusFields();
            try
            {
                if (alertField != null)
                {
                    alertField.SetValue(ai, false);
                }

                MonsterAI monster = ai as MonsterAI;
                if (monster == null)
                {
                    return;
                }

                if (targetField != null)
                {
                    targetField.SetValue(monster, null);
                }

                if (staticField != null)
                {
                    staticField.SetValue(monster, null);
                }
            }
            catch (System.Exception ex)
            {
                if (!dropWarned)
                {
                    dropWarned = true;
                    Debug.LogWarning("Valheim Classes could not drop a target: " + ex.Message);
                }
            }
        }

        /// <summary>
        /// Points a monster at a creature.
        /// Uses the target field because <c>MonsterAI.SetTarget</c> is private in the live game.
        /// </summary>
        /// <param name="monster">The monster whose target changes. Null is ignored.</param>
        /// <param name="target">The creature it should chase.</param>
        public static void PointAt(MonsterAI monster, Character target)
        {
            if (monster == null || target == null)
            {
                return;
            }

            BindFocusFields();
            try
            {
                if (targetField != null)
                {
                    targetField.SetValue(monster, target);
                }

                if (alertField != null)
                {
                    alertField.SetValue(monster, true);
                }
            }
            catch (System.Exception ex)
            {
                if (!dropWarned)
                {
                    dropWarned = true;
                    Debug.LogWarning("Valheim Classes could not aim a monster: " + ex.Message);
                }
            }
        }

        private static void BindFocusFields()
        {
            if (fieldsBound)
            {
                return;
            }

            fieldsBound = true;
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            targetField = typeof(MonsterAI).GetField("m_targetCreature", flags);
            staticField = typeof(MonsterAI).GetField("m_targetStatic", flags);
            alertField = typeof(BaseAI).GetField("m_alerted", flags);
        }

        /// <summary>
        /// Base claw damage a form adds to each swing, before armor power and level growth.
        /// Bear claws hit hardest, the lox is a pack mule and hits softest, and the avatar keeps its own bonus.
        /// </summary>
        /// <param name="form">The form name, such as wolf, bear, lox, or drake.</param>
        /// <returns>The base bonus damage for that form.</returns>
        private static float FormClawDamage(string form)
        {
            if (form == "bear")
            {
                return 12f;
            }

            if (form == "lox")
            {
                return 4f;
            }

            return form == "drake" ? 0f : 8f;
        }

        /// <summary>
        /// Lox Form's extra carry weight: 600 when it is learned and 1200 at level 80.
        /// </summary>
        /// <param name="level">The druid's level.</param>
        /// <returns>The added carry weight.</returns>
        private static float LoxCarry(int level)
        {
            return Mathf.Lerp(600f, 1200f, Mathf.Clamp01((level - 30) / 50f));
        }

        /// <summary>
        /// The share of incoming physical damage Thorns returns: 10% when it is learned and 25% at level 80, raised by Nature.
        /// </summary>
        /// <param name="player">The caster.</param>
        /// <returns>A share from 0.10 to 0.375.</returns>
        private static float ThornsShare(Player player)
        {
            float byLevel = Mathf.Lerp(0.1f, 0.25f, Mathf.Clamp01((Progress.GetLevel(player) - 20) / 60f));
            return byLevel * NatureSkill.Factor(player);
        }

        private static void Crows(Player player, SkillDef skill)
        {
            int count = Mathf.RoundToInt(CrowSwarm.Count(Progress.GetLevel(player), skill.Level) * NatureSkill.Factor(player));
            if (CrowSwarm.Summon(player, count, PhysicalAmount(player, skill.A)))
            {
                EffectVisuals.Say(player, skill.Name + ".");
                Accept();
            }
        }

        /// <summary>
        /// A short stun on one foe. Bosses are only slowed.
        /// </summary>
        /// <param name="player">The player causing the stun.</param>
        /// <param name="foe">The foe to stun.</param>
        /// <param name="seconds">How long the stun lasts.</param>
        internal static void QuickStun(Player player, Character foe, float seconds)
        {
            Stagger(player, foe, seconds, null);
        }

        /// <summary>
        /// Ends the player's current animal form the same way pressing its button again does, and starts that form's cooldown.
        /// </summary>
        /// <param name="player">The player leaving the form.</param>
        /// <param name="form">The form being left.</param>
        internal static void EndShape(Player player, string form)
        {
            if (player == null)
            {
                return;
            }

            float healthBefore = player.GetHealth();
            float maxBefore = player.GetMaxHealth();
            Statuses.Clear(player, "vc_shape");
            ShapeBody.Clear(player);
            FitHealth(player, healthBefore, maxBefore);
            StartFormCooldown(player, form);
        }

        private static void ApplyShapeStatus(Player player, SkillDef skill, string form)
        {
            float nature = NatureSkill.Factor(player);
            float grown = SkillMath.Growth(player) * nature;
            float mild = SkillMath.GrowthMild(player) * nature;
            float armor = 20f * SkillMath.Power(player) * grown;
            float bearHealth = 40f * grown;
            float loxHealth = 100f * grown;
            float loxCarry = LoxCarry(Progress.GetLevel(player)) * nature;
            float poison = Mathf.Min(0.6f, 0.3f * SkillMath.Power(player) * mild);
            Statuses.FromSkill(player, "vc_shape", "pet", 99999f, 1f, skill, false, delegate (ClassStatus status)
            {
                status.DotElement = form;
                if (form == "wolf" || form == "avatar")
                {
                    status.SpeedMul = 1.3f;
                }

                if (form == "drake")
                {
                    status.SpeedMul = 2f;
                }

                if (form == "bear" || form == "avatar")
                {
                    status.ArmorAdd = armor;
                    status.HealthAdd += bearHealth;
                    status.PoisonCut = poison;
                }

                if (form == "bear")
                {
                    status.AttackSpeedAdd = -0.15f;
                }

                if (form == "lox")
                {
                    status.AttackSpeedAdd = -0.25f;
                    status.HitMul = -0.35f;
                }

                if (form == "lox" || form == "avatar")
                {
                    status.HealthAdd += loxHealth;
                    status.CarryAdd = loxCarry;
                }

                if (form == "avatar")
                {
                    status.BonusHit = skill.A * SkillMath.Power(player) * grown;
                }
                else
                {
                    status.BonusHit = FormClawDamage(form) * SkillMath.Power(player) * grown;
                }
            });
        }

        // Re-enter a saved form directly: no cost, cooldown, repeat area heal, or concentration change.
        internal static bool RestoreSavedForm(Player player, string form, string skillId)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return false;
            }

            string op = form == "tree" ? "treeform" : "shape";
            SkillDef chosen = null;
            foreach (SkillDef candidate in SkillCatalog.All)
            {
                if (candidate.ClassId != "druid" || candidate.Op != op)
                {
                    continue;
                }

                if (form != "tree" && FormOf(candidate.Arg) != form)
                {
                    continue;
                }

                if (chosen == null || candidate.Id == skillId)
                {
                    chosen = candidate;
                }

                if (candidate.Id == skillId)
                {
                    break;
                }
            }

            if (chosen == null)
            {
                return false;
            }

            if (form == "tree")
            {
                if (!TreeForm.RestoreSaved(player, chosen))
                {
                    return false;
                }
            }
            else
            {
                ShapeBody.Apply(player, form);
                if (ShapeBody.On(player) == null)
                {
                    return false;
                }

                player.HideHandItems(true, true);
                ApplyShapeStatus(player, chosen, form);
                RememberForm(player, form);
            }

            DruidFormSave.ActiveSkillId = chosen.Id;
            return true;
        }

        private static void Shape(Player player, SkillDef skill)
        {
            string form = FormOf(skill.Arg);
            ClassStatus current = Statuses.Find(player, "vc_shape");
            float healthBefore = player.GetHealth();
            float maxBefore = player.GetMaxHealth();
            if (current != null && current.DotElement == form)
            {
                EndShape(player, form);
                EffectVisuals.Say(player, "You return to yourself.");
                waive = true;
                Accept();
                return;
            }

            // Aquatic Form can only be taken in water.
            if (form == Anglerfish.Form && !Anglerfish.InWater(player))
            {
                SkillAudit.Fail(player, skill, "not in water");
                EffectVisuals.Say(player, "Must be in water");
                return;
            }

            if (current != null && !string.IsNullOrEmpty(current.DotElement) && current.DotElement != form)
            {
                StartFormCooldown(player, current.DotElement);
            }

            player.HideHandItems(true, true);
            ShapeBody.Apply(player, form);
            ApplyShapeStatus(player, skill, form);
            FitHealth(player, healthBefore, maxBefore);
            CancelCast(player, null);

            if (form == "avatar")
            {
                float perSecond = HealAmount(player, skill.A) / 10f;
                EachPlayer(player.transform.position, 12f, delegate (Player ally)
                {
                    Statuses.FromSkill(ally, "vc_hot", "heal", 10f, perSecond, skill, true, delegate (ClassStatus hot)
                    {
                        hot.HotPerSecond = perSecond;
                    });
                });
            }

            EffectVisuals.Say(player, skill.Name + ".");
            EffectVisuals.Flash(player.transform.position, "green", 4f);
            RememberForm(player, form);
            DruidFormSave.Note(player, skill);
            // Shifting into any animal form, or from one form into another, ends every concentration spell the Druid is holding.
            Concentration.EndAll(player);
            Accept();
        }

        /// <summary>
        /// Moves current health by the same amount max health just changed, and clamps it to the new max.
        /// </summary>
        /// <param name="player">The player who just entered or left a form.</param>
        /// <param name="healthBefore">Current health before the form status changed.</param>
        /// <param name="maxBefore">Max health before the form status changed.</param>
        private static void FitHealth(Player player, float healthBefore, float maxBefore)
        {
            if (player == null)
            {
                return;
            }

            float maxNow = player.GetMaxHealth();
            float health = healthBefore + (maxNow - maxBefore);
            if (DownedBody.BlocksRecovery(player) && health > healthBefore)
            {
                health = healthBefore;
            }

            if (health > maxNow)
            {
                health = maxNow;
            }

            if (health < 1f)
            {
                health = 1f;
            }

            if (Mathf.Abs(health - player.GetHealth()) > 0.5f)
            {
                player.SetHealth(health);
            }
        }

        private static void Sleep(Player player, SkillDef skill)
        {
            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                MissAttack(player, skill);
                return;
            }

            if (Boss(target))
            {
                ApplySlow(target, 0.75f, 2f, 0f, skill);
            }
            else
            {
                Statuses.FromSkill(target, "vc_sleep", "slow", skill.A, 1f, skill, true, delegate (ClassStatus status)
                {
                    status.SpeedMul = 0f;
                });
            }

            EffectVisuals.Flash(target.transform.position, "violet", 3f);
            Accept();
        }

        private static void Blink(Player player, SkillDef skill)
        {
            Vector3 from = player.transform.position;
            float range = BlinkStep.Range(player, skill.A);
            Vector3 to;
            if (!BlinkStep.FindLanding(player, range, out to) || !BlinkStep.Go(player, to))
            {
                EffectVisuals.Say(player, "You cannot blink there.");
                return;
            }

            SkillAudit.Detail("blink " + Vector3.Distance(from, to).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "m of " + range.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "m");
            if (skill.Arg.IndexOf("frost") >= 0)
            {
                EachEnemy(from, 4f, player, delegate (Character foe)
                {
                    EffectVisuals.Hit(foe, player, "frost", SpellAmount(player, skill.B), false);
                });
                EffectVisuals.Flash(from, "frost", 4f);
            }
            else if (skill.ClassId == "wizard")
            {
                EffectVisuals.Flash(from, "blue", 3f);
            }

            EffectVisuals.Flash(to, "blue", 3f);
            if (skill.ClassId == "wizard")
            {
                WizardSounds.Play(WizardSounds.BlinkRelease(), to, 0.85f, 35f, State.ClassAudio.IsLocalPlayer(player));
            }

            Accept();
        }

        private static void Beam(Player player, SkillDef skill)
        {
            float reach = Reach(player, skill);
            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                if (!FeignBody.Lying(player))
                {
                    MissAttack(player, skill);
                }

                return;
            }

            if (ElementalBeam.Begin(player, skill, target, ElementOf(player, skill), reach + 6f))
            {
                Accept();
            }
        }

        /// <summary>
        /// Damages every foe under one falling object of a concentration storm and trains Elemental Magic per foe hit.
        /// </summary>
        /// <param name="player">The casting wizard.</param>
        /// <param name="skill">The storm's catalog row.</param>
        /// <param name="point">Where the object landed.</param>
        /// <param name="splash">Reach of the impact in meters.</param>
        /// <param name="element">Damage element name.</param>
        public static void StormHit(Player player, SkillDef skill, Vector3 point, float splash, string element)
        {
            if (player == null || skill == null)
            {
                return;
            }

            float damage = HitAmount(player, skill, skill.A);
            List<Character> struck = new List<Character>();
            EachEnemy(point, splash, player, delegate (Character foe)
            {
                EffectVisuals.Hit(foe, player, element, damage, false, Skills.SkillType.ElementalMagic);
                if (!GameRefs.IsTrainingDummy(foe))
                {
                    player.RaiseSkill(Skills.SkillType.ElementalMagic, 0.25f);
                }

                struck.Add(foe);
                if (element == "fire" && !foe.IsDead())
                {
                    // Meteor Storm impacts set hit foes burning with the game's own 5 second burn.
                    ApplyBurn(foe, player, Mathf.Max(damage * MeteorBurnShare, 1.5f), true);
                }
            });

            if (element == "lightning" && struck.Count > 0)
            {
                ChainStormLightning(player, point, damage, struck);
            }
        }

        /// <summary>Share of a Meteor Storm impact's damage dealt again as burn damage over the burn's 5 seconds.</summary>
        private const float MeteorBurnShare = 0.5f;

        private const int StormChainJumps = 3;
        private const float StormChainReach = 7f;
        private static readonly float[] StormChainShares = { 0.7f, 0.5f, 0.35f };

        // Lightning Storm: from the struck foe nearest the strike, the bolt jumps to the nearest hostile creature
        // within reach that this bolt has not hit yet, up to 3 jumps, dealing a shrinking share of the strike.
        private static void ChainStormLightning(Player player, Vector3 point, float damage, List<Character> struck)
        {
            HashSet<Character> hit = new HashSet<Character>(struck);
            Character from = null;
            float best = float.MaxValue;
            for (int i = 0; i < struck.Count; i++)
            {
                float d = Vector3.Distance(point, struck[i].transform.position);
                if (d < best)
                {
                    best = d;
                    from = struck[i];
                }
            }

            List<Vector3> arcs = new List<Vector3>();
            for (int jump = 0; jump < StormChainJumps && from != null; jump++)
            {
                Character next = null;
                float nearest = StormChainReach;
                Vector3 origin = from.GetCenterPoint();
                EachEnemy(origin, StormChainReach, player, delegate (Character foe)
                {
                    if (hit.Contains(foe))
                    {
                        return;
                    }

                    float d = Vector3.Distance(origin, foe.GetCenterPoint());
                    if (d <= nearest)
                    {
                        nearest = d;
                        next = foe;
                    }
                });

                if (next == null)
                {
                    break;
                }

                hit.Add(next);
                arcs.Add(origin);
                arcs.Add(next.GetCenterPoint());
                EffectVisuals.Hit(next, player, "lightning", damage * StormChainShares[jump], false, Skills.SkillType.ElementalMagic);
                from = next;
            }

            if (arcs.Count > 0)
            {
                AreaStorm.ShowArcs(arcs);
            }
        }

        /// <summary>
        /// The damage one second of a concentration beam deals right now, matching its tooltip.
        /// </summary>
        /// <param name="player">The wizard holding the beam.</param>
        /// <param name="skill">The beam's catalog row.</param>
        /// <returns>The damage after level and Elemental Magic.</returns>
        public static float BeamDamage(Player player, SkillDef skill)
        {
            return HitAmount(player, skill, skill.A);
        }

        private static void GroundingRecall(Player player)
        {
            Vector3 spot;
            bool stoneGone;
            if (!Grounding.TryGet(player, out spot, out stoneGone))
            {
                // The stone went while the cast was under way, so nothing is spent.
                SkillAudit.Fail(player, null, stoneGone ? "grounding stone destroyed" : "not grounded");
                EffectVisuals.Say(player, stoneGone ? "Your Grounding Stone was destroyed." : "You are not grounded to a Grounding Stone.");
            }
            else if (ArcaneTravel.Go(player, spot, player.transform.rotation))
            {
                SkillAudit.Detail("recall to grounding stone");
                Accept();
            }
        }

        private static void Recall(Player player)
        {
            if (Game.instance == null)
            {
                return;
            }

            PlayerProfile profile = Game.instance.GetPlayerProfile();
            if (profile == null || !profile.HaveCustomSpawnPoint())
            {
                EffectVisuals.Say(player, "You have no spawn bed.");
                return;
            }

            Vector3 departure = player.transform.position;
            Vector3 destination = profile.GetCustomSpawnPoint();
            EffectVisuals.Flash(departure + Vector3.up, "blue", 4.5f);
            player.TeleportTo(destination, player.transform.rotation, true);
            EffectVisuals.Flash(destination + Vector3.up, "blue", 4.5f);
            WizardSounds.Play(WizardSounds.EvacuateRelease(), destination + Vector3.up, 0.9f, 35f, State.ClassAudio.IsLocalPlayer(player));
            SkillAudit.Detail("recall to spawn");
            Accept();
        }

        private static readonly Dictionary<long, string> lastTriadElement = new Dictionary<long, string>();

        private static string RollTriadElement(Player player)
        {
            string[] pool = { "frost", "fire", "lightning" };
            string last;
            lastTriadElement.TryGetValue(player.GetPlayerID(), out last);
            string chosen;
            do
            {
                chosen = pool[UnityEngine.Random.Range(0, pool.Length)];
            }
            while (last != null && chosen == last);

            lastTriadElement[player.GetPlayerID()] = chosen;
            return chosen;
        }

        private static void Triad(Player player, SkillDef skill)
        {
            Aim aim = FoeAim(player, Reach(player, skill));
            Vector3 pos = aim.Target != null && !aim.TooFar ? aim.Target.transform.position : player.transform.position + (player.GetLookDir() * 8f);
            // Fourfold Cataclysm is its own button; Elemental Triad rolls one of its three elements each cast.
            bool fourfold = skill.Button == "fourfold";
            float damage = SpellAmount(player, skill.A) * ElementalSkill.For(player, skill);
            string rolled = !string.IsNullOrEmpty(deliveringTriadElement) ? deliveringTriadElement : RollTriadElement(player);
            string[] elements = fourfold
                ? new[] { "frost", "fire", "lightning", "blunt" }
                : new[] { rolled };
            Vector3 from = player.transform.position + (Vector3.up * 1.35f) + (player.transform.forward * 1.0f);
            bool landed = false;
            System.Action land = delegate
            {
                if (landed)
                {
                    return;
                }

                landed = true;
                for (int n = 0; n < elements.Length; n++)
                {
                    string landedElement = elements[n];
                    EachEnemy(pos, skill.B, player, delegate (Character foe)
                    {
                        EffectVisuals.Hit(foe, player, landedElement, damage, false);
                    });
                    if (landedElement == "blunt")
                    {
                        EffectVisuals.Impact(pos, "blunt", State.ClassAudio.IsLocalPlayer(player));
                    }

                    EffectVisuals.Flash(pos, landedElement, skill.B);
                }
            };
            if (fourfold)
            {
                WizardCastVfx.LaunchFourfold(from, pos + Vector3.up, skill.B, land);
            }
            else
            {
                WizardCastVfx.LaunchTriad(from, pos + Vector3.up, elements[0], skill.B, land);
            }

            Accept();
        }

        private static void Totem(Player player, SkillDef skill)
        {
            GameObject go = new GameObject("vc-totem");
            go.transform.position = player.transform.position + player.transform.forward;
            TotemPulse pulse = go.AddComponent<TotemPulse>();
            pulse.OwnerId = player.GetPlayerID();
            pulse.SkillId = skill.Id;
            float lasting = SkillMath.Lasting(player, skill);
            pulse.Seconds = lasting;
            pulse.Radius = skill.A;
            Light light = go.AddComponent<Light>();
            light.color = EffectVisuals.ColorOf("green");
            light.range = skill.A;
            Object.Destroy(go, lasting);
            Accept();
        }

        private static void Dot(Player player, SkillDef skill)
        {
            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                if (skill.ClassId == "druid" && skill.Button == "spike")
                {
                    Vector3 dest = MissPoint(player, skill);
                    Vector3 origin = player.transform.position + (Vector3.up * 1.2f);
                    for (int i = 0; i < 6; i++)
                    {
                        float ang = i * 60f * Mathf.Deg2Rad;
                        Vector3 from = origin + new Vector3(Mathf.Cos(ang) * 0.7f, 0.15f * (i % 3), Mathf.Sin(ang) * 0.7f);
                        EffectVisuals.ShowShot(from, dest, "poison", false);
                    }

                    PlayNamed(player, player.GetEyePoint(), "sfx_blob_alerted");
                    Accept();
                    return;
                }

                if (Infect.IsInfect(skill))
                {
                    NecroVfx.Gesture(player, "throw_bomb");
                    NecromancerSounds.Broadcast(NecromancerSounds.KindInfectCast, player.GetEyePoint(), 0.78f, 30f);
                }
                MissAttack(player, skill);
                return;
            }

            string element = ElementOf(player, skill);
            bool swarm = skill.ClassId == "druid" && skill.Button == "spike";
            if (swarm)
            {
                ShowSwarm(player, target);
                PlayNamed(player, target.transform.position + Vector3.up, "sfx_Poison_Start");
                PlayNamed(player, target.transform.position + Vector3.up, "sfx_blob_alerted");
            }
            else if (Infect.IsInfect(skill))
            {
                NecroVfx.Gesture(player, "throw_bomb");
                OozeShot.Launch(player, target);
                NecromancerSounds.Broadcast(NecromancerSounds.KindInfectCast, player.GetEyePoint(), 0.78f, 30f);
            }
            else if (!ArrowSkill(skill) && (element == "fire" || element == "frost" || element == "lightning" || element == "poison" || element == "spirit"))
            {
                EffectVisuals.ShowShot(player.transform.position + (Vector3.up * 1.2f), target.transform.position + Vector3.up, element, false);
            }

            float dot = HitAmount(player, skill, skill.A);
            bool chill = skill.Arg.IndexOf("slow") >= 0;
            string row = swarm ? "vc_swarm" : "vc_dot";
            bool infect = Infect.IsInfect(skill);
            int stacks = 0;
            if (infect)
            {
                Infect.Claim(target);
                stacks = Infect.NextStacks(target);
                dot *= Infect.Multiplier(stacks);
            }

            Statuses.FromSkill(target, row, element, skill.B, skill.A, skill, true, delegate (ClassStatus status)
            {
                status.DotElement = element;
                status.DotDps = dot;
                status.CasterId = player.GetPlayerID();
                status.Infected = infect;
                if (infect)
                {
                    Infect.Mark(target, player, skill.B, stacks);
                }
                else
                {
                    Infect.Clear(target);
                }
                if (chill)
                {
                    status.SpeedMul = 0.8f;
                }
            });

            if (!infect)
            {
                // Infect flashes when its ooze lands.
                EffectVisuals.Flash(target.transform.position, element, 3f);
            }

            Accept();
        }

        /// <summary>
        /// Sends a small swarm of poison shots from several angles at one foe.
        /// </summary>
        /// <param name="player">The druid casting Stinging Swarm.</param>
        /// <param name="target">The foe the swarm flies to.</param>
        private static void ShowSwarm(Player player, Character target)
        {
            if (player == null || target == null)
            {
                return;
            }

            Vector3 dest = target.transform.position + Vector3.up;
            Vector3 origin = player.transform.position + (Vector3.up * 1.2f);
            for (int i = 0; i < 6; i++)
            {
                float ang = i * 60f * Mathf.Deg2Rad;
                Vector3 from = origin + new Vector3(Mathf.Cos(ang) * 0.7f, 0.15f * (i % 3), Mathf.Sin(ang) * 0.7f);
                Vector3 to = dest + new Vector3(Mathf.Cos(ang) * 0.35f, 0.1f * (i % 2), Mathf.Sin(ang) * 0.35f);
                EffectVisuals.ShowShot(from, to, "poison", false);
            }
        }

        private static void Bond(Player player, SkillDef skill)
        {
            Player ally = Look(player, Reach(player, skill)) as Player;
            if (ally == null || ally == player)
            {
                EffectVisuals.Say(player, "Look at an ally.");
                return;
            }

            string source = SaveSync.Read(player, "ValheimClasses.BondSource");
            string allyId = ally.GetPlayerID().ToString();
            if (skill.Arg.IndexOf("self") >= 0 || string.IsNullOrEmpty(source))
            {
                SaveSync.Write(player, "ValheimClasses.BondSource", allyId);
                SaveSync.Write(player, "ValheimClasses.BondDest", player.GetPlayerID().ToString());
            }
            else if (source == allyId)
            {
                SaveSync.Write(player, "ValheimClasses.BondDest", player.GetPlayerID().ToString());
            }
            else
            {
                SaveSync.Write(player, "ValheimClasses.BondDest", allyId);
            }

            SaveSync.Write(player, "ValheimClasses.BondShare", skill.A.ToString(System.Globalization.CultureInfo.InvariantCulture));
            EffectVisuals.Say(player, skill.Name + ".");
            EffectVisuals.Flash(ally.transform.position, "violet", 3f);
            Accept();
        }

        private static void Decoy(Player player, SkillDef skill)
        {
            if (skill != null && skill.ClassId == "enchanter")
            {
                MirrorImage.Cast(player, skill);
                Accept();
                return;
            }

            PetService.Request(player, "Skeleton", 40f + skill.A, 4f, "blunt", 1, false, true);
            Character pet = PetService.Pet(player, 1);
            if (pet != null)
            {
                Taunt(player, 10f, pet);
                DecoyLife life = pet.gameObject.AddComponent<DecoyLife>();
                life.Seconds = Mathf.Max(4f, skill.B);
            }

            EffectVisuals.Say(player, skill.Name + ".");
            Accept();
        }

        private static void Charm(Player player, SkillDef skill)
        {
            Character target;
            if (!Acquire(player, skill, out target, true))
            {
                MissAttack(player, skill);
                return;
            }

            ApplySlow(target, Boss(target) ? 0.6f : 0f, 6f + skill.B, 0f, skill);
            if (!Boss(target))
            {
                string prefab = target.gameObject.name.Replace("(Clone)", string.Empty).Trim();
                PetService.Request(player, prefab, target.GetMaxHealth() * 0.5f, 8f, "slash", 1, false, true);
            }
            EffectVisuals.Flash(target.transform.position, "violet", 4f);
            Accept();
        }

        private static void Howl(Player player, SkillDef skill)
        {
            Character pet = PetService.Pet(player, 0);
            Character source = pet != null ? pet : player;
            Taunt(player, skill.A, source);
            EffectVisuals.Flash(source.transform.position, "orange", 5f);
            List<Character> howlPack = PetService.PackWolves(player);
            for (int i = 0; i < howlPack.Count; i++)
            {
                if (howlPack[i] != source)
                {
                    Taunt(player, skill.A, howlPack[i]);
                    EffectVisuals.Flash(howlPack[i].transform.position, "orange", 5f);
                }
            }

            // The Primal Behemoth takes the howl too, so foes turn onto it.
            Character behemoth = PetService.Pet(player, Menagerie.FusedSlot);
            if (behemoth != null && !behemoth.IsDead() && behemoth != source && BeastForm.IsChimera(behemoth.gameObject))
            {
                Taunt(player, skill.A, behemoth);
                EffectVisuals.Flash(behemoth.transform.position, "orange", 5f);
            }

            Accept();
        }

        private static void Song(Player player, SkillDef skill)
        {
            long id = player.GetPlayerID();
            float ready;
            if (singReady.TryGetValue(id, out ready) && Time.time < ready)
            {
                EffectVisuals.Say(player, "The next song is not ready.");
                return;
            }

            List<Tune> list = SongsOf(player);
            PruneTunes(player, list);
            float now = Time.time;
            float duration = SkillMath.SongSeconds(player, skill);
            Tune existing = null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].SkillId == skill.Id)
                {
                    existing = list[i];
                    break;
                }
            }

            if (existing != null)
            {
                existing.SungAt = now;
                existing.EndsAt = now + duration;
            }
            else
            {
                int held = 0;
                int oldest = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    held++;
                    if (oldest < 0 || list[i].SungAt < list[oldest].SungAt)
                    {
                        oldest = i;
                    }
                }

                if (oldest >= 0 && held >= BardKit.Cap(player, SongCap))
                {
                    EndTune(player, list[oldest]);
                    list.RemoveAt(oldest);
                }

                list.Add(new Tune
                {
                    SkillId = skill.Id,
                    Button = skill.Button,
                    SungAt = now,
                    EndsAt = now + duration
                });
                SkillMath.NoteSong(player, skill.Id, true);
            }

            float wait = SkillMath.SongWait(player, skill);
            singReady[id] = now + wait;
            singWait[id] = wait;
            Tune sung = existing;
            if (sung == null)
            {
                sung = list[list.Count - 1];
            }

            sung.Serial = ++songSerial;
            PublishSongs(player, list);
            BardKit.Refresh();
            EffectVisuals.Say(player, skill.Name + ".");
            Accept();
        }

        private sealed class Tune
        {
            public string SkillId;
            public string Button;
            public float SungAt;
            public float EndsAt;
            public int Serial;
        }

        private static int songSerial = UnityEngine.Random.Range(1, 1000000);

        private static List<Tune> SongsOf(Player player)
        {
            long id = player.GetPlayerID();
            List<Tune> list;
            if (!tunes.TryGetValue(id, out list))
            {
                list = new List<Tune>(SongCap);
                tunes[id] = list;
            }

            return list;
        }

        private static void PruneTunes(Player player, List<Tune> list)
        {
            float now = Time.time;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].EndsAt > now)
                {
                    continue;
                }

                EndTune(player, list[i]);
                list.RemoveAt(i);
            }
        }

        private static void EndTune(Player bard, Tune tune)
        {
            if (tune == null)
            {
                return;
            }

            SkillMath.NoteSong(bard, tune.SkillId, false);
            ClearSongIcon(tune.Button);
        }

        private static void StopSongs(Player player)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            List<Tune> list;
            if (tunes.TryGetValue(id, out list))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    EndTune(player, list[i]);
                }

                list.Clear();
            }

            singReady.Remove(id);
            singWait.Remove(id);
            SkillMath.ClearSongRamps(player);
            PublishSongs(player, null);
            SaveSync.Write(player, SongKey, string.Empty);
            if (GameRefs.Players == null)
            {
                return;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Statuses.Clear(GameRefs.Players[i], "vc_song");
            }
        }

        private static void ClearSongIcon(string button)
        {
            if (string.IsNullOrEmpty(button) || GameRefs.Players == null)
            {
                return;
            }

            string name = "vc_song_" + button;
            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Statuses.Clear(GameRefs.Players[i], name);
            }
        }

        private static Tune NewestTune(Player player)
        {
            List<Tune> list;
            if (player == null || !tunes.TryGetValue(player.GetPlayerID(), out list) || list.Count == 0)
            {
                return null;
            }

            PruneTunes(player, list);
            Tune best = null;
            for (int i = 0; i < list.Count; i++)
            {
                if (best == null || list[i].SungAt >= best.SungAt)
                {
                    best = list[i];
                }
            }

            return best;
        }

        private static SkillDef SongById(Player player, string skillId)
        {
            if (player == null || string.IsNullOrEmpty(skillId))
            {
                return null;
            }

            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Id == skillId && SkillMath.Unlocked(player, all[i]))
                {
                    return SkillMath.Effective(player, all[i]);
                }
            }

            return null;
        }

        private static float SongLockFraction(Player player)
        {
            long id = player.GetPlayerID();
            float until;
            float wait;
            if (!singReady.TryGetValue(id, out until) || !singWait.TryGetValue(id, out wait) || wait <= 0.05f)
            {
                return 0f;
            }

            float left = until - Time.time;
            if (left <= 0f)
            {
                return 0f;
            }

            return Mathf.Clamp01(left / wait);
        }

        // A newly spawned body starts with no songs.
        internal static void ForgetSongs(Player player)
        {
            long id = player.GetPlayerID();
            tunes.Remove(id);
            if (!DownedBody.Active(player))
            {
                singReady.Remove(id);
                singWait.Remove(id);
            }
            else
            {
                DownedCooldowns.Sync();
            }
            SkillMath.ClearSongRamps(player);
        }

        private static void PublishSongs(Player player, List<Tune> list)
        {
            if (player != Player.m_localPlayer)
            {
                return;
            }

            BardKit.BeginPublish();
            for (int i = 0; list != null && i < list.Count; i++)
            {
                SkillDef song = SongById(player, list[i].SkillId);
                if (BardKit.Is(song))
                {
                    BardKit.AddPublished(player, song, SkillMath.SongValue(player, song), list[i].EndsAt - Time.time, list[i].Serial);
                }
            }

            BardKit.EndPublish(player);
        }

        private static void Leap(Player player, SkillDef skill)
        {
            Vector3 land = player.transform.position + (player.GetLookDir() * skill.A);
            player.TeleportTo(land, player.transform.rotation, false);
            EachEnemy(land, 3.5f, player, delegate (Character foe)
            {
                EffectVisuals.Hit(foe, player, "slash", PhysicalAmount(player, skill.B), false);
            });
            Accept();
            if (skill.Arg.IndexOf("burst") >= 0)
            {
                EffectVisuals.Flash(land, "slash", 5f);
            }
        }

        /// <summary>Status id of the Ranger's active Track. Sense shows map creatures only while it is on.</summary>
        internal const string TrackStatus = "vc_track";

        /// <summary>How long one Track lasts, in seconds.</summary>
        private const float TrackSeconds = 10f;

        private static void Track(Player player, SkillDef skill)
        {
            float seconds = skill.B > 0f ? skill.B : TrackSeconds;
            Statuses.FromSkill(player, TrackStatus, "slow", seconds, 1f, skill, true);
            Accept();
        }

        private static void Stealth(Player player, SkillDef skill)
        {
            if (skill.Arg.IndexOf("still") >= 0 && player.GetVelocity().magnitude > 0.3f)
            {
                EffectVisuals.Say(player, "Be still.");
                return;
            }

            float seconds = Mathf.Max(4f, skill.B);
            Statuses.FromSkill(player, "vc_stealth", "slow", seconds, 1f, skill, true, delegate (ClassStatus status)
            {
                status.NoiseMul = 0f;
                if (skill.A > 0f)
                {
                    if (skill.Button == "cloak")
                    {
                        // Cloak speed follows the Sneak skill, from no bonus at 0 up to the catalog bonus at 100.
                        // Keep it just above 1 so Cloak still does not force a crouch.
                        status.SpeedMul = 1f + Mathf.Max(skill.A * SneakFraction(player), 0.001f);
                    }
                    else
                    {
                        status.SpeedMul = 1f + skill.A;
                    }
                }
            });
            long id = player.GetPlayerID();
            EachEnemy(player.transform.position, 28f, player, delegate (Character foe)
            {
                Release(foe, id);
            });
            EffectVisuals.Say(player, "You slip from sight.");
            Accept();
        }

        private static void Intercept(Player player, SkillDef skill)
        {
            // A visible dash replaces the old teleport, which blacked out the screen.
            Player ally = NearestPlayer(player, player, skill.A);
            InterceptDash.Begin(player, ally, skill.A, skill);
            Accept();
        }

        /// <summary>
        /// Turns nearby foes onto one creature.
        /// </summary>
        /// <param name="caster">The player whose charisma widens the call.</param>
        /// <param name="radius">How far the call reaches before charisma.</param>
        /// <param name="source">The creature the foes should attack.</param>
        public static void Taunt(Player caster, float radius, Character source)
        {
            Taunt(caster, radius, source, 0.002f);
        }

        /// <summary>
        /// Turns nearby foes onto one creature.
        /// </summary>
        /// <param name="caster">The player whose charisma widens the call.</param>
        /// <param name="radius">How far the call reaches before charisma.</param>
        /// <param name="source">The creature the foes should attack.</param>
        /// <param name="chaPerPoint">How much of the radius each charisma point adds, as a fraction of the base.</param>
        public static void Taunt(Player caster, float radius, Character source, float chaPerPoint)
        {
            if (source == null)
            {
                return;
            }

            float reach = radius * (1f + (Progress.AttributePoints(caster, "cha") * chaPerPoint));
            EachEnemy(source.transform.position, reach, caster, delegate (Character foe)
            {
                MonsterAI ai = foe.GetComponent<MonsterAI>();
                if (ai != null)
                {
                    ai.SetAggravated(true, BaseAI.AggravatedReason.Damage);
                    PointAt(ai, source);
                }
            });
            EffectVisuals.Flash(source.transform.position, "orange", reach);
        }


        /// <summary>
        /// True when the looked-at foe is in melee reach and the rogue is behind that foe.
        /// A failed check says why and does not accept the cast.
        /// </summary>
        /// <param name="player">The rogue casting Backstab.</param>
        /// <param name="target">The foe behind the crosshair when the check passes. Null when it fails.</param>
        /// <returns>True when Backstab may strike.</returns>
        private static bool BehindTarget(Player player, out Character target)
        {
            target = null;
            Aim aim = FoeAim(player, MeleeWeaponReach(player));
            if (aim.Target == null || aim.TooFar)
            {
                return false;
            }

            Vector3 toAttacker = (player.transform.position - aim.Target.transform.position).normalized;
            if (Vector3.Dot(aim.Target.transform.forward, toAttacker) >= -0.25f)
            {
                EffectVisuals.Say(player, "You must be behind the target.");
                return false;
            }

            target = aim.Target;
            return true;
        }

        /// <summary>
        /// Strikes the foe behind the rogue now, using the equipped weapon's damage plus the Backstab bonus.
        /// A refused cast spends no stamina and starts no cooldown. The swing animation plays when the cast is accepted.
        /// </summary>
        /// <param name="player">The rogue casting Backstab.</param>
        /// <param name="skill">The Backstab skill. Its catalog value is the behind bonus.</param>
        private static void BackstabStrike(Player player, SkillDef skill)
        {
            Character target;
            if (!BehindTarget(player, out target) || target == null)
            {
                Aim aim = FoeAim(player, MeleeWeaponReach(player));
                if (aim.Target == null || aim.TooFar)
                {
                    // With no foe in reach the stab still plays and hits nothing.
                    Accept();
                }

                return;
            }

            if (SaveSync.Read(player, NextKey) == "backstab")
            {
                SaveSync.Write(player, NextKey, string.Empty);
                SaveSync.Write(player, NextSkillKey, string.Empty);
            }

            ItemDrop.ItemData weapon = player.GetCurrentWeapon();
            if (weapon == null || IsBowWeapon(weapon))
            {
                ItemDrop fists = player.m_unarmedWeapon;
                weapon = fists != null ? fists.m_itemData : null;
            }

            HitData hit = new HitData();
            if (weapon != null && weapon.m_shared != null)
            {
                hit.m_damage = weapon.GetDamage();
                hit.m_toolTier = (short)weapon.m_shared.m_toolTier;
                hit.m_pushForce = weapon.m_shared.m_attackForce;
                hit.m_backstabBonus = weapon.m_shared.m_backstabBonus;
                hit.m_blockable = weapon.m_shared.m_blockable;
                hit.m_dodgeable = weapon.m_shared.m_dodgeable;
                hit.m_skill = weapon.m_shared.m_skillType;
                hit.m_skillLevel = player.GetSkills() != null ? player.GetSkills().GetSkillLevel(weapon.m_shared.m_skillType) : 0f;
                hit.m_itemLevel = (short)weapon.m_quality;
                hit.m_itemWorldLevel = (byte)weapon.m_worldLevel;
                Attack attack = weapon.m_shared.m_attack;
                if (attack != null && attack.m_damageMultiplier != 1f)
                {
                    hit.m_damage.Modify(attack.m_damageMultiplier);
                }

                float factor = player.GetRandomSkillFactor(weapon.m_shared.m_skillType);
                if (factor != 1f)
                {
                    hit.m_damage.Modify(factor);
                }

                player.GetSEMan().ModifyAttack(weapon.m_shared.m_skillType, ref hit);
            }

            float back = skill != null && skill.A > 0f ? skill.A : 0.5f;
            hit.ApplyModifier(1f + back);
            hit.m_point = target.transform.position + Vector3.up;
            Vector3 dir = target.transform.position - player.transform.position;
            hit.m_dir = dir.sqrMagnitude < 0.01f ? player.transform.forward : dir.normalized;
            hit.SetAttacker(player);
            hit.m_hitType = HitData.HitType.PlayerHit;
            target.Damage(hit);
            SkillAudit.Detail("backstab strike");
            Accept();
        }

        private static void Accept()
        {
            accepted = true;
        }

        private static void Finish(Player player, SkillDef skill)
        {
            bool ok = accepted;
            float stamina = 0f;
            float eitr = 0f;
            if (ok && !waive && player != null)
            {
                float staminaBefore = player.GetStamina();
                float eitrBefore = player.GetEitr();
                Spend(player, skill);
                if (skill.Op != "shape" && skill.Op != "grim" && skill.Op != "drain" && skill.Op != SomerAssault.Op && !NatureSpiritSkill(skill))
                {
                    Arm(player, skill);
                }

                if (NatureSpiritSkill(skill))
                {
                    HoldNatureSpirit(player, skill);
                }
                PlayCast(player, skill);
                MonkFlyingKick.OnCast(player, skill);
                PlaySwing(player, skill);
                stamina = staminaBefore - player.GetStamina();
                eitr = eitrBefore - player.GetEitr();
            }

            // Revives train Divinity when their channel completes.
            if (ok && skill.Op != "raise" && DivinitySkill.IsClericDivinitySpell(player, skill))
            {
                DivinitySkill.NoteClericCast(player);
            }

            float cooldown = ok ? CooldownOf(player, skill) : 0f;
            accepted = false;
            waive = false;
            SkillAudit.Close(player, skill, ok, stamina, eitr, cooldown);
        }

        /// <summary>
        /// The spell this player is still channeling, for the cast bar.
        /// </summary>
        /// <param name="player">The player whose channel is shown. Null is nobody.</param>
        /// <param name="name">The skill name printed on the bar.</param>
        /// <param name="fraction">How far the cast has come, from 0 at the start to 1 at the end.</param>
        /// <param name="left">Seconds still left on the channel.</param>
        /// <returns>False when that player is not channeling a spell.</returns>
        public static bool Casting(Player player, out string name, out float fraction, out float left)
        {
            name = string.Empty;
            fraction = 0f;
            left = 0f;
            if (player == null)
            {
                return false;
            }

            PendingCast cast;
            if (!casts.TryGetValue(player.GetPlayerID(), out cast) || cast.Skill == null)
            {
                return false;
            }

            float span = cast.End - cast.Started;
            left = Mathf.Max(0f, cast.End - Time.time);
            fraction = span <= 0.05f ? 1f : Mathf.Clamp01(1f - (left / span));
            name = cast.Skill.Name;
            return true;
        }

        /// <summary>
        /// True while this player is casting a magician elemental summon or a wizard Spire Portal on this client.
        /// Both use the same summoning pose.
        /// </summary>
        /// <param name="player">The caster. Only the client running the cast has the pending cast.</param>
        /// <param name="fraction">How far the summon cast has come, from 0 at the start to 1 at the end.</param>
        /// <returns>True while that player is still casting one of them.</returns>
        public static bool SummoningElemental(Player player, out float fraction)
        {
            fraction = 0f;
            if (player == null)
            {
                return false;
            }

            PendingCast cast;
            if (!casts.TryGetValue(player.GetPlayerID(), out cast) || !(ElementalSummon(cast.Skill) || SpirePortal.Is(cast.Skill) || cast.Skill.Op == "groundrecall"))
            {
                return false;
            }

            float span = cast.End - cast.Started;
            float left = Mathf.Max(0f, cast.End - Time.time);
            fraction = span <= 0.05f ? 1f : Mathf.Clamp01(1f - (left / span));
            return true;
        }

        /// <summary>
        /// True when the cast bar should display walking paw prints (Beastlord casts, Ranger Companion, and Druid Nature Spirit).
        /// </summary>
        /// <param name="player">The player whose cast bar is being drawn.</param>
        /// <returns>True when the paw-print cast indicator should be shown.</returns>
        public static bool CastingPaws(Player player)
        {
            if (player == null)
            {
                return false;
            }

            if (ClassSave.GetClassId(player) == "beastlord")
            {
                return true;
            }

            PendingCast cast;
            return casts.TryGetValue(player.GetPlayerID(), out cast) && NatureCallSummon(cast.Skill);
        }

        /// <summary>
        /// True while this player is casting a wizard Spire Portal on this client.
        /// </summary>
        /// <param name="player">The caster. Only the client running the cast has the pending cast.</param>
        /// <returns>True while that player is still casting Spire Portal.</returns>
        public static bool CastingSpirePortal(Player player)
        {
            if (player == null)
            {
                return false;
            }

            PendingCast cast;
            return casts.TryGetValue(player.GetPlayerID(), out cast) && SpirePortal.Is(cast.Skill);
        }

        /// <summary>
        /// True while this player is casting Spire Portal or Grounding Recall on this client.
        /// </summary>
        /// <param name="player">The caster. Only the client running the cast has the pending cast.</param>
        /// <returns>True while that player's hands should spark blue.</returns>
        public static bool CastingArcaneTravel(Player player)
        {
            PendingCast cast;
            return player != null && casts.TryGetValue(player.GetPlayerID(), out cast) && (SpirePortal.Is(cast.Skill) || cast.Skill.Op == "groundrecall");
        }

        /// <summary>
        /// Active Wizard cast kind and normalized progress (0 to 1) for casting VFX and SFX.
        /// Excludes Spire Portal and Grounding Recall, which use <see cref="SpireCastVfx"/>.
        /// </summary>
        /// <param name="player">The local caster.</param>
        /// <param name="kind">Receives the Wizard cast kind constant, or 0 when none.</param>
        /// <param name="progress">Receives normalized cast progress from 0 to 1.</param>
        /// <returns>True when the player is currently casting a Wizard spell handled by <see cref="WizardCastVfx"/>.</returns>
        internal static bool CastingWizard(Player player, out int kind, out float progress)
        {
            kind = WizardCastVfx.KindNone;
            progress = 0f;
            PendingCast cast;
            if (player == null || !casts.TryGetValue(player.GetPlayerID(), out cast) || cast.Skill == null || cast.Skill.ClassId != "wizard")
            {
                return false;
            }

            if (SpirePortal.Is(cast.Skill) || cast.Skill.Op == "groundrecall" || UnbrokenCast(cast.Skill))
            {
                return false;
            }

            progress = Mathf.Clamp01((Time.time - cast.Started) / Mathf.Max(0.05f, cast.End - cast.Started));
            if (cast.Skill.Op == "triad")
            {
                if (cast.Skill.Button == "fourfold")
                {
                    kind = WizardCastVfx.KindFourfold;
                    return true;
                }

                string elem = cast.TriadElement ?? "fire";
                kind = elem == "fire" ? WizardCastVfx.KindTriadFire
                    : elem == "frost" ? WizardCastVfx.KindTriadFrost
                    : WizardCastVfx.KindTriadLightning;
                return true;
            }

            string arg = cast.Skill.Arg ?? string.Empty;
            if (arg.IndexOf("fire") >= 0)
            {
                kind = WizardCastVfx.KindFire;
            }
            else if (arg.IndexOf("frost") >= 0 || arg.IndexOf("ice") >= 0)
            {
                kind = WizardCastVfx.KindFrost;
            }
            else if (arg.IndexOf("lightning") >= 0)
            {
                kind = WizardCastVfx.KindLightning;
            }
            else if (arg.IndexOf("blunt") >= 0)
            {
                kind = WizardCastVfx.KindEarth;
            }
            else
            {
                kind = WizardCastVfx.KindArcane;
            }

            return true;
        }

        /// <summary>
        /// Whether this player is casting Creeping Vines, Entangle, Snare, Root, or a level 66 to 76 Druid spell.
        /// </summary>
        /// <param name="player">The local caster.</param>
        /// <returns>True during the cast.</returns>
        internal static bool CastingGrove(Player player)
        {
            PendingCast cast;
            return player != null && casts.TryGetValue(player.GetPlayerID(), out cast) && (GroveZones.Grows(cast.Skill) || WildSpells.Is(cast.Skill));
        }

        /// <summary>
        /// Which high level Druid spell this player is casting.
        /// </summary>
        /// <param name="player">The local caster.</param>
        /// <returns>1 Solar Flare, 2 Cyclone, 3 Tranquility, 4 Earthquake, 5 Wild Stampede, or 0 for none of them.</returns>
        internal static int CastingWild(Player player)
        {
            PendingCast cast;
            if (player == null || !casts.TryGetValue(player.GetPlayerID(), out cast) || !WildSpells.Is(cast.Skill))
            {
                return 0;
            }

            switch (cast.Skill.Op)
            {
                case WildSpells.Solar:
                    return 1;
                case WildSpells.Cyclone:
                    return 2;
                case WildSpells.Tranquility:
                    return 3;
                case WildSpells.Quake:
                    return 4;
                default:
                    return 5;
            }
        }

        /// <summary>
        /// Active Druid cast kind and normalized progress (0 to 1) for the 11 cast-bar spells outside Grove/Wild spells.
        /// </summary>
        /// <param name="player">The local caster.</param>
        /// <param name="kind">Receives the Druid cast kind constant, or 0 when none.</param>
        /// <param name="progress">Receives normalized cast progress from 0 to 1.</param>
        /// <returns>True when the player is currently casting one of those 11 Druid spells.</returns>
        internal static bool CastingDruidExtra(Player player, out int kind, out float progress)
        {
            kind = DruidCastVfx.KindNone;
            progress = 0f;
            PendingCast cast;
            if (player == null || !casts.TryGetValue(player.GetPlayerID(), out cast) || cast.Skill == null || cast.Skill.ClassId != "druid")
            {
                return false;
            }

            if (GroveZones.Grows(cast.Skill) || WildSpells.Is(cast.Skill))
            {
                return false;
            }

            switch (cast.Skill.Button)
            {
                case "regrowth":
                    kind = DruidCastVfx.KindRegrowth;
                    break;
                case "ember":
                    kind = DruidCastVfx.KindNaturesWrath;
                    break;
                case "thorns":
                    kind = DruidCastVfx.KindThorns;
                    break;
                case "bark":
                    kind = DruidCastVfx.KindBarkskin;
                    break;
                case "storm":
                    kind = DruidCastVfx.KindMurderOfCrows;
                    break;
                case "wolf":
                    kind = DruidCastVfx.KindWolfForm;
                    break;
                case "lox":
                    kind = DruidCastVfx.KindLoxForm;
                    break;
                case "anglerfish":
                    kind = DruidCastVfx.KindAquaticForm;
                    break;
                case "bear":
                    kind = DruidCastVfx.KindBearForm;
                    break;
                case "drake":
                    kind = DruidCastVfx.KindDrakeForm;
                    break;
                case "avatar":
                    kind = DruidCastVfx.KindNaturesAvatar;
                    break;
                default:
                    return false;
            }

            progress = Mathf.Clamp01((Time.time - cast.Started) / Mathf.Max(0.05f, cast.End - cast.Started));
            return true;
        }

        /// <summary>
        /// Active Magician cast kind and normalized progress (0 to 1) for all 10 cast-bar Active spells.
        /// </summary>
        /// <param name="player">The local caster.</param>
        /// <param name="kind">Receives the Magician cast kind constant, or 0 when none.</param>
        /// <param name="progress">Receives normalized cast progress from 0 to 1.</param>
        /// <returns>True when the player is currently casting a Magician Active spell handled by <see cref="MagicianCastVfx"/>.</returns>
        internal static bool CastingMagician(Player player, out int kind, out float progress)
        {
            kind = MagicianCastVfx.KindNone;
            progress = 0f;
            PendingCast cast;
            if (player == null || !casts.TryGetValue(player.GetPlayerID(), out cast) || cast.Skill == null || cast.Skill.ClassId != "magician")
            {
                return false;
            }

            switch (cast.Skill.Button)
            {
                case "earthbolt":
                    kind = MagicianCastVfx.KindStoneStrike;
                    break;
                case "bolt":
                    kind = MagicianCastVfx.KindFrostBolt;
                    break;
                case "airbolt":
                    kind = MagicianCastVfx.KindAirBolt;
                    break;
                case "firebolt":
                    kind = MagicianCastVfx.KindFireBolt;
                    break;
                case "mend":
                    kind = MagicianCastVfx.KindMendCompanion;
                    break;
                case "manifest":
                    kind = MagicianProjectionKind(player);
                    break;
                case "burnout":
                    kind = MagicianCastVfx.KindSacrifice;
                    break;
                case "difficultterrain":
                    kind = MagicianCastVfx.KindDifficultTerrain;
                    break;
                case "cocoon":
                    kind = MagicianCastVfx.KindElementalBond;
                    break;
                case "orb":
                    kind = MagicianCastVfx.KindOrbOfMastery;
                    break;
                default:
                    return false;
            }

            progress = Mathf.Clamp01((Time.time - cast.Started) / Mathf.Max(0.05f, cast.End - cast.Started));
            return true;
        }

        private static int MagicianProjectionKind(Player player)
        {
            Character pet = PetService.Pet(player, 0);
            if (pet == null)
            {
                return MagicianCastVfx.KindProjMulti;
            }

            string element = null;
            PetMark mark = pet.GetComponent<PetMark>();
            if (mark != null)
            {
                string typed = PetService.ElementalType(mark.Look);
                if (!string.IsNullOrEmpty(typed))
                {
                    element = typed;
                }
                else if (!string.IsNullOrEmpty(mark.Element))
                {
                    element = mark.Element;
                }
            }

            switch (element)
            {
                case "blunt":
                    return MagicianCastVfx.KindProjEarth;
                case "frost":
                    return MagicianCastVfx.KindProjFrost;
                case "lightning":
                    return MagicianCastVfx.KindProjAir;
                case "fire":
                    return MagicianCastVfx.KindProjFire;
                default:
                    return MagicianCastVfx.KindProjMulti;
            }
        }

        /// <summary>
        /// How much of the cooldown is still left, from 1 just after use down to 0 when it is ready.
        /// </summary>
        /// <param name="player">The player who used the skill.</param>
        /// <param name="skill">The row shown on the bar.</param>
        /// <returns>0 when the skill can be used again.</returns>
        public static float CooldownFraction(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return 0f;
            }

            if (skill.Op == "song")
            {
                return SongLockFraction(player);
            }

            if (skill.Op == "grim" && GrimPossession.IsActive(player))
            {
                return 1f;
            }

            if (NatureSpiritHeld(player, skill))
            {
                return 1f;
            }

            float total = CooldownOf(player, skill);
            if (total <= 0f)
            {
                return 0f;
            }

            float until;
            if (!readyAt.TryGetValue(CooldownKey(player, skill), out until))
            {
                return 0f;
            }

            float left = until - Time.time;
            if (left <= 0f)
            {
                return 0f;
            }

            return Mathf.Clamp01(left / total);
        }

        /// <summary>
        /// True when an animal form is up and this skill is not the button that drops it.
        /// Wolf, bear, lox, and avatar each leave only their own button.
        /// </summary>
        /// <param name="player">The player who might be shaped.</param>
        /// <param name="skill">The skill they tried to use.</param>
        /// <returns>True when the form blocks this skill.</returns>
        public static bool BlockedByForm(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return false;
            }

            ClassStatus shape = Statuses.Find(player, "vc_shape");
            if (shape == null)
            {
                return false;
            }

            return skill.Button != shape.DotElement;
        }

        /// <summary>
        /// True when the skill can land from where the player is looking.
        /// Self buffs, songs, and auras stay true. A primed arrow does not need a looked-at target.
        /// </summary>
        /// <param name="player">The player aiming the skill.</param>
        /// <param name="skill">The row shown on the bar.</param>
        /// <returns>False when the skill needs a target and none is in reach.</returns>
        private static float cremateBarUntil;
        private static int cremateBarFrame = -1;
        private static bool cremateBarHas;

        public static bool HasTarget(Player player, SkillDef skill)
        {
            if (player != null && skill != null && skill.ClassId == "paladin" && skill.Button == "bash" && (!HoldingShield(player) || !player.IsBlocking()))
            {
                return false;
            }

            if (player == null || skill == null || !NeedsAim(skill))
            {
                return true;
            }

            // Offensive abilities can be used with no enemy in range.
            switch (skill.Op)
            {
                case "bolt":
                case "beam":
                case "mark":
                case "dot":
                case "sleep":
                case "charm":
                case "command":
                case "root":
                case "lifetap":
                case "slow":
                case "stun":
                    return true;
            }

            if (skill.Op == "healpet")
            {
                return PetService.Pet(player, 0) != null;
            }

            if (skill.Op == "cremate")
            {
                // Performance: the skill bar asks every frame; reuse the look result for a quarter second.
                if (cremateBarFrame != Time.frameCount && Time.time >= cremateBarUntil)
                {
                    cremateBarUntil = Time.time + 0.25f;
                    cremateBarHas = Cremation.Target(player) != null;
                }

                cremateBarFrame = Time.frameCount;
                return cremateBarHas;
            }

            if (skill.Op == "painlink")
            {
                return PainDistribution.Linkable(player, Look(player, Reach(player, skill)));
            }

            if (skill.Op == "bond")
            {
                return NearestPlayer(player, player, Reach(player, skill)) != null;
            }

            if (VampiricTouch.Is(skill))
            {
                return TouchTarget(player, VampiricTouch.Reach) != null;
            }

            Aim aim = BarAim(player, Reach(player, skill));
            return aim.Target != null && !aim.TooFar;
        }

        private static bool NeedsAim(SkillDef skill)
        {
            if (ArrowSkill(skill))
            {
                return false;
            }

            // Creeping Vines and Entangle grow where the Druid looks on the ground and need no foe under the crosshair.
            if (GroveZones.Is(skill))
            {
                return false;
            }

            string arg = skill.Arg ?? string.Empty;
            switch (skill.Op)
            {
                case "bolt":
                case "beam":
                case "mark":
                case "dot":
                case "sleep":
                case "charm":
                case "healpet":
                case "bond":
                case "painlink":
                case "command":
                    return true;
                case "root":
                    return skill.Button != "trap";
                case "lifetap":
                    return arg.IndexOf("splash") < 0;
                case "slow":
                    return arg.IndexOf("area") < 0 && arg.IndexOf("aggro") < 0 && arg.IndexOf("stun") < 0;
                case "stun":
                    return arg.IndexOf("arc") < 0 && arg.IndexOf("dash") < 0;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Hover lines for each number on the skill, at the player's current level.
        /// </summary>
        /// <param name="skill">The row under the pointer.</param>
        /// <returns>Empty when the skill has no number.</returns>
        public static string ValueLine(SkillDef skill)
        {
            if (skill == null)
            {
                return string.Empty;
            }

            List<string> lines = new List<string>();
            Player player = Player.m_localPlayer;
            if (skill.Op == "stats")
            {
                if (SentinelBulwark.Is(skill))
                {
                    AddStatLines(lines, player, skill);
                }
                else if (ConvertUndead.Is(skill))
                {
                    ConvertUndead.AddLines(lines, player);
                }
                else if (skill.Level > 1)
                {
                    AddStatLines(lines, player, skill);
                }
            }
            else
            {
                AddEffectLines(lines, player, skill);
            }

            if (DivinitySkill.IsClericDivinitySpell(player, skill) && skill.Op != "stun")
            {
                string label = skill.Op == "clefullheal" ? "Divinity splash healing bonus +" : "Divinity bonus +";
                lines.Add(label + FinePercent(DivinitySkill.ClericFactor(player) - 1f));
            }

            AddPaladinDamageLines(lines, player, skill);
            AddPaladinBuffLines(lines, player, skill);

            if (lines.Count == 0)
            {
                return string.Empty;
            }

            return string.Join("\n", lines.ToArray());
        }

        /// <summary>
        /// Short hover line for what the skill spends, how long a spell takes to cast, and how long it takes to use again.
        /// </summary>
        /// <param name="skill">The row under the pointer.</param>
        /// <returns>Empty when the skill is free, instant, and has no cooldown.</returns>
        public static string CostLine(SkillDef skill)
        {
            if (skill == null || skill.Op == "stats")
            {
                return string.Empty;
            }

            Player player = Player.m_localPlayer;
            string resource = ResourceLabel(skill);
            if (!NoResource(skill))
            {
                float nowCost = ResourceCost(player, skill);
                string kind = UsesEitr(skill) ? "eitr" : "stamina";
                resource = nowCost.ToString("0") + " " + kind;
            }

            if (skill.ClassId == "necromancer")
            {
                resource = NecroResource(player, skill, resource);
            }

            // The wolf summon's line shows only its cost and cast time.
            float cd = WarderSummon(skill) || NecroHidesCooldown(skill) || VampiricTouch.Is(skill) ? 0f : CooldownOf(player, skill);
            float castNow = CastSeconds(player, skill);
            string castLabel = castNow > 0f ? "Cast " + Seconds(castNow) + "s" : string.Empty;
            if (ScribeCast(skill))
            {
                // Whole minutes keep the old label. The Inscribe skill shortens the time in 2 second steps.
                int scribeSeconds = Mathf.RoundToInt(castNow);
                castLabel = scribeSeconds % 60 == 0 ? "Cast " + Number(castNow / 60f) + " minutes" : "Cast " + MinutesLabel(scribeSeconds);
            }
            if (resource.Length == 0 && cd <= 0f && castLabel.Length == 0)
            {
                return string.Empty;
            }

            string line = resource;
            if (castLabel.Length > 0)
            {
                line = line.Length == 0 ? castLabel : line + ", " + castLabel;
            }

            if (cd > 0f)
            {
                string cdLabel = (skill.Op == "groundrecall" || skill.Op == "recall" || cd >= 120f) ? MinutesLabel(cd) : cd.ToString("0") + "s";
                line = line.Length == 0 ? cdLabel : line + ", " + cdLabel;
            }

            return line;
        }

        private static string MinutesLabel(float seconds)
        {
            int total = Mathf.RoundToInt(seconds);
            int minutes = total / 60;
            int rest = total % 60;
            if (minutes <= 0)
            {
                return rest + "s";
            }

            return rest == 0 ? minutes + "m" : minutes + "m " + rest + "s";
        }

        private static string Seconds(float seconds)
        {
            if (seconds >= 10f || Mathf.Abs(seconds - Mathf.Round(seconds)) < 0.05f)
            {
                return Mathf.Round(seconds).ToString("0");
            }

            return seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }

        // Learned level sets the base. Each level after that shaves 0.03s, and the cast never drops under 0.35s.
        private static float CastSeconds(Player player, SkillDef skill)
        {
            // Both inscriptions take the catalog time less 2 seconds per Inscribe level. BeginCast fixes it when the cast starts.
            if (RecallItems.IsRecallCraft(skill))
            {
                return RecallItems.CraftSeconds(player);
            }

            if (ScribeCast(skill))
            {
                return InscribeSkill.Seconds(player, skill.B);
            }

            if (SpirePortal.Is(skill))
            {
                return SpirePortal.CastSeconds(player);
            }

            // Elemental Triad always takes 5s and Fourfold Cataclysm always takes 10s, with no level shave.
            if (skill != null && skill.ClassId == "wizard" && skill.Op == "triad")
            {
                return skill.Button == "fourfold" ? 10f : 5f;
            }

            // Grounding Recall takes 4s when learned at 15, down to 2s at level 80.
            if (skill != null && skill.Op == "groundrecall")
            {
                return Mathf.Lerp(4f, 2f, player != null ? Mathf.Clamp01((Progress.GetLevel(player) - 15f) / 65f) : 0f);
            }

            int level = player != null ? Progress.GetLevel(player) : skill.Level;
            return CastSeconds(level, skill);
        }

        private static float CastSeconds(int level, SkillDef skill)
        {
            // Bind Wounds always takes 5 seconds to apply, for Monk, Beastlord, and Ranger.
            if (BindWoundsSkill.Is(skill))
            {
                return 5f;
            }

            // Rebirth takes exactly the catalog time, with no level shave.
            if (RevivalCast(skill))
            {
                return skill.B;
            }

            // Divine Smite is an instant melee ability.
            if (DivineSmite(skill))
            {
                return 0f;
            }

            // Vampiric Touch lands at once, moving or not.
            if (VampiricTouch.Is(skill))
            {
                return 0f;
            }

            if (skill != null && skill.Op == "pet" && skill.ClassId == "magician")
            {
                return SummonSeconds(level, skill);
            }

            // The Beastlord Warder takes 10s at level 1, down to 5s at level 80.
            if (WarderSummon(skill))
            {
                return WarderSeconds(level);
            }

            // Ranger Companion and Druid Nature Spirit take 3s while the summoned animal runs in.
            if (NatureCallSummon(skill))
            {
                return 3f;
            }

            // Ranger Field Dress takes 5 seconds to bandage.
            if (FieldDress(skill))
            {
                return 5f;
            }

            // Stinging Swarm is meant to be quick to cast.
            if (skill != null && skill.ClassId == "druid" && skill.Button == "spike")
            {
                return 0f;
            }

            if (skill != null && skill.Op == "possess")
            {
                return 3f;
            }

            // Arcane Shield is a reaction to danger, and Tree Form a way to hide from it. Both are instant.
            if (skill != null && (skill.Op == "arcaneshield" || skill.Op == "treeform"))
            {
                return 0f;
            }

            // Meditate is instant for every class.
            if (skill != null && skill.Op == "meditate")
            {
                return 0f;
            }

            // Cremation takes the tame under the crosshair at once.
            if (skill != null && skill.Op == "cremate")
            {
                return 0f;
            }

            // Wizard Blink and Evacuate are instant.
            if (skill != null && (skill.Op == "blink" || skill.Op == "recall"))
            {
                return 0f;
            }

            if (skill != null && skill.Op == "wargong")
            {
                return 0f;
            }

            if (skill != null && skill.ClassId == "cleric" && skill.Button == "greaterheal")
            {
                return 2f;
            }

            if (skill != null && skill.Op == "clefullheal")
            {
                return 3.5f;
            }

            if (!IsSpell(skill) && !FormCast(skill))
            {
                return 0f;
            }

            if (level < 1)
            {
                level = 1;
            }

            // The magician and wizard elemental bolts share one cast time, counted from the level Stone Strike is learned.
            int learnedAt = skill.Level;
            if (skill.Op == "bolt" && (skill.ClassId == "magician" || (skill.ClassId == "wizard" && (skill.Button == "earthbolt" || skill.Button == "bolt" || skill.Button == "airbolt" || skill.Button == "firebolt"))))
            {
                learnedAt = 2;
                if (level < learnedAt)
                {
                    level = learnedAt;
                }
            }

            float baseTime = 0.8f + (learnedAt * 0.04f);
            float past = Mathf.Max(0f, level - learnedAt);
            float seconds = Mathf.Max(0.35f, baseTime - (past * 0.03f));
            if (LayOnHands.Is(skill))
            {
                return seconds * 8f;
            }
            if (LesserRestoration.Is(skill))
            {
                return seconds * 2f;
            }
            return seconds;
        }

        private static bool BeastlordClaw(SkillDef skill)
        {
            return skill != null && skill.ClassId == "beastlord" && skill.Button == "claw";
        }

        private static bool WarderSummon(SkillDef skill)
        {
            return skill != null && skill.ClassId == "beastlord" && skill.Button == "warder";
        }

        private static bool RangerCompanionSkill(SkillDef skill)
        {
            return skill != null && skill.ClassId == "ranger" && skill.Button == "animal";
        }

        private static bool NatureCallSummon(SkillDef skill)
        {
            return NatureSpiritSkill(skill) || RangerCompanionSkill(skill);
        }

        private static bool FieldDress(SkillDef skill)
        {
            return skill != null && skill.ClassId == "ranger" && skill.Button == "field";
        }

        private static string PickNatureAnimal()
        {
            string[] animals = { "Boar", "Wolf", "Neck" };
            return animals[UnityEngine.Random.Range(0, animals.Length)];
        }

        // The Beastlord Warder takes 10s at level 1 and 5s at level 80, straight between.
        private static float WarderSeconds(int level)
        {
            if (level < 1)
            {
                level = 1;
            }

            if (level > 80)
            {
                level = 80;
            }

            return Mathf.Lerp(10f, 5f, (level - 1) / 79f);
        }

        // Beastlord Mend heals 10 at level 1 and 50 at level 80, straight between, before the split.
        private static float MendHeal(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 1;
            if (level < 1)
            {
                level = 1;
            }

            if (level > 80)
            {
                level = 80;
            }

            return Mathf.Lerp(10f, 50f, (level - 1) / 79f);
        }

        // An elemental takes 15s at the level it is learned, and 5s at level 80.
        private static float SummonSeconds(int level, SkillDef skill)
        {
            int learned = skill.Level < 1 ? 1 : skill.Level;
            if (learned >= 80)
            {
                return 5f;
            }

            if (level < learned)
            {
                level = learned;
            }

            if (level > 80)
            {
                level = 80;
            }

            float span = (level - learned) / (float)(80 - learned);
            return Mathf.Lerp(15f, 5f, span);
        }

        private const float TinyBonesHealth = 20f;
        private const float LifetapHealShare = 0.75f;
        private const float HarmHealShare = 0.45f;

        private static bool IsTinyBones(SkillDef skill)
        {
            return skill != null && skill.ClassId == "necromancer" && skill.Op == "tiny";
        }

        // Permanent pets, held spells, and links show no seconds, so the cooldown is not mistaken for a duration.
        private static bool NecroHidesCooldown(SkillDef skill)
        {
            if (skill.ClassId != "necromancer")
            {
                return false;
            }

            switch (skill.Op)
            {
                case "tiny":
                case "pet":
                case "pet2":
                case "possess":
                case "painlink":
                case "drain":
                case "grim":
                    return true;
                default:
                    return false;
            }
        }

        // What the Necromancer pays, where it is more than the plain eitr or stamina number.
        private static string NecroResource(Player player, SkillDef skill, string resource)
        {
            if (skill.Op == "tether")
            {
                return "0 eitr";
            }

            if (player == null)
            {
                return resource;
            }

            if (skill.Op == "pet2")
            {
                float health = player.GetHealth() * BigBones.HealthShare(Progress.GetLevel(player));
                return health.ToString("0") + " health, " + resource;
            }

            if (Curse.IsCurse(skill))
            {
                return resource + ", " + Curse.HealthCost(player, 0).ToString("0") + " health";
            }

            return resource;
        }

        // Necromancer hover numbers. False leaves the row to the shared lines.
        private static bool AddNecroLines(List<string> lines, Player player, SkillDef skill)
        {
            if (player == null)
            {
                return false;
            }

            switch (skill.Op)
            {
                case "lifetap":
                    if (VampiricTouch.Is(skill))
                    {
                        lines.Add("Cooldown " + Seconds(VampiricTouch.Cooldown(player)) + "s");
                        lines.Add("Damage " + Number(VampiricTouch.Damage(player)));
                        lines.Add("Heals " + Percent(VampiricTouch.HealShare(player) * DarkArts.OwnHealFactor(player)) + " of damage");
                        return true;
                    }

                    bool tap = skill.Button == "tap";
                    lines.Add("Damage " + Number(NowHit(player, skill, skill.A)));
                    float share = tap ? LifetapHealShare : HarmHealShare * HealPower(player);
                    lines.Add("Heals " + Percent(share * DarkArts.OwnHealFactor(player)) + " of damage");
                    if (MeleeWeaponSkill(skill))
                    {
                        AddPair(lines, "Reach", MeleeWeaponReach(player), MeleeWeaponReach(player));
                    }

                    return true;
                case "tiny":
                case "pet":
                    GameObject creature = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(skill.Op == "tiny" ? PetService.TinyPrefab : PrefabOf(skill.Arg)) : null;
                    Character model = creature != null ? creature.GetComponent<Character>() : null;
                    if (model != null)
                    {
                        lines.Add("Health " + Number(Mathf.Max(1f, model.m_health * NecroFormula.HealthScale(player))));
                        lines.Add("Damage per swing " + Number(PetService.SkeletonSwordDamage() * NecroFormula.DamageScale(player)));
                    }

                    return true;
                case "pet2":
                    lines.Add("Health " + Number(BigBones.Health(player)));
                    lines.Add("Damage per swing " + Number(BigBones.Damage(player)));
                    return true;
                case "dot":
                    lines.Add("Damage per tick " + Number(HitAmount(player, skill, skill.A) * Infect.Multiplier(1)));
                    lines.Add("Seconds " + Number(skill.B));
                    lines.Add("Life on death " + Number(player.GetMaxHealth() * Infect.DeathHealShare * DarkArts.OwnHealFactor(player)));
                    return true;
                case "mark":
                    lines.Add("Max curses " + Curse.MaxStacks);
                    lines.Add("Seconds " + Number(Curse.Seconds));
                    lines.Add("Extra health per curse on target " + Number(Curse.HealthCost(player, 1) - Curse.HealthCost(player, 0)));
                    return true;
                case "possess":
                    lines.Add("Max held " + Possession.Limit(player));
                    lines.Add("Concentration " + Number(Possession.MeterAdd) + " each");
                    return true;
                case "cremate":
                    lines.Add("Radius " + (Cremation.Radius(player)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m");
                    lines.Add("Fire damage " + Percent(Cremation.Share(player)) + " of the tame's remaining health");
                    return true;
                case "painlink":
                    lines.Add("Damage reflection " + Percent(PainDistribution.Share(player)));
                    lines.Add("Concentration " + Number(PainDistribution.MeterAdd));
                    return true;
                case "tether":
                    float cost = BloodTether.CostShare(player);
                    lines.Add("Life taken per tick " + (cost * 100f).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "% (" + Number(player.GetMaxHealth() * cost) + " health)");
                    lines.Add("Healing per tick " + FinePercent(BloodTether.HealShare(player)) + " of target max health");
                    lines.Add("Concentration " + Number(BloodTether.MeterAdd));
                    return true;
                case "drain":
                    float drained = DrainingEssence.TickDamage(player);
                    lines.Add("Damage per tick " + Number(drained));
                    lines.Add("Healing per tick " + Number(drained * DarkArts.OwnHealFactor(player)));
                    lines.Add("Eitr per tick " + Number(DrainingEssence.TickEitr(player)));
                    lines.Add("Concentration " + Number(DrainingEssence.MeterAdd));
                    return true;
                case "grim":
                    lines.Add("Radius " + Number(GrimPossession.Range) + " m");
                    lines.Add("Concentration " + Number(GrimPossession.MeterAdd));
                    return true;
                default:
                    return false;
            }
        }

        private static void AddStatLines(List<string> lines, Player player, SkillDef skill)
        {
            if (SentinelBulwark.Is(skill))
            {
                lines.Add(SentinelBulwark.Line(player));
                return;
            }

            string arg = skill.Arg ?? string.Empty;
            string[] parts = arg.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                string key = parts[i].Substring(0, eq);
                float value;
                if (!float.TryParse(parts[i].Substring(eq + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value))
                {
                    continue;
                }

                if (BardKit.StatLine(lines, key, value) || SkipStat(key, value))
                {
                    continue;
                }

                if (key == "safeFall")
                {
                    lines.Add("Fall damage -" + (player == null ? 0 : Mathf.RoundToInt(SafeFallSkill.FlatReduction(player))).ToString(System.Globalization.CultureInfo.InvariantCulture));
                    continue;
                }

                if (key == "attackSpeed" && arg.IndexOf("hasteAura=") >= 0)
                {
                    continue;
                }

                if (key == "rogueBleed")
                {
                    lines.Add("Bleed damage (10% proc) " + Percent(SkillMath.Scale(player, key, value)));
                    continue;
                }

                if (key == "assassinate")
                {
                    lines.Add("Backstab instant-kill chance (non-boss) " + Percent(value));
                    continue;
                }

                if (key == "eitr")
                {
                    if (!CastsWithEitr(skill.ClassId))
                    {
                        AddPair(lines, "Eitr", value, value);
                        continue;
                    }

                    float spell = InnateClassEitr(skill.ClassId);
                    if (spell <= 0f)
                    {
                        continue;
                    }

                    AddPair(lines, "Eitr", spell, spell);
                    continue;
                }

                float scaled = SkillMath.Scale(player, key, value) * MonkFists.Passive(player, skill, key);
                if (player != null && skill.ClassId == "beastlord" && skill.Button == "pack" && key == "damageAura")
                {
                    int wolves = PetService.LivingWolves(player.GetPlayerID());
                    if (wolves > 1)
                    {
                        scaled *= 1f + ((Mathf.Min(wolves, 5) - 1) * 0.375f);
                    }
                }

                if (AddClassStatLine(lines, player, key, value, scaled))
                {
                    if (player != null && skill.ClassId == "cleric")
                    {
                        float divinity = DivinitySkill.ClericFactor(player);
                        if (key == "cleMend")
                        {
                            lines.Add("Divinity heal power +" + FinePercent(divinity - 1f));
                        }
                        else if (key == "undead")
                        {
                            lines.Add("Divinity spell damage +" + FinePercent(divinity - 1f));
                        }
                        else if (key == "cheatDeath")
                        {
                            lines.Add("Allies: heal " + FinePercent(0.11f * divinity) + " of your max health, then " + FinePercent(0.14f * divinity) + " over 8 s");
                        }
                    }

                    continue;
                }

                AddPair(lines, Words(key), value, scaled);
            }
        }

        private static bool AddClassStatLine(List<string> lines, Player player, string key, float baseValue, float scaled)
        {
            switch (key)
            {
                case "mnkFlow":
                    lines.Add("Jab and kick damage +" + Percent(scaled));
                    return true;
                case "mnkRise":
                    lines.Add("Fast fists after Feign Death +" + Number(scaled) + " s");
                    return true;
                case "mnkRiseHit":
                    lines.Add("First hit after Feign Death +" + Number(scaled));
                    return true;
                case "cleMend":
                    lines.Add("Heal power +" + Percent(scaled));
                    return true;
                case "cleWash":
                    lines.Add("Splash heal +" + Percent(scaled));
                    return true;
                case "cleWard":
                    lines.Add("Barrier heal per second +" + Number(scaled));
                    return true;
                case "encRune":
                    lines.Add("Rune charges +2");
                    return true;
                case "encSleep":
                    lines.Add("Mesmerize duration +" + Number(4f * EnchanterKit.UtilityScale(player)) + " s");
                    return true;
                case "encConc":
                    lines.Add("Mind Control concentration -" + Percent(player == null ? scaled * 0.65f : EnchanterKit.DominionReduction(Progress.GetLevel(player), EnchantmentSkill.Level(player), scaled)));
                    return true;
                case "rngDraw":
                    lines.Add("Standing Aimed Shot damage +" + Percent(RangerKit.StillDrawBonus(player)));
                    return true;
                case "skPact":
                    lines.Add("Ally heal share +" + Percent(scaled));
                    return true;
                case "skTapHeal":
                    lines.Add("Harm Touch life steal +" + Percent(scaled));
                    return true;
                case "skExecute":
                    lines.Add("Low-health Harm Touch damage +" + Percent(scaled));
                    return true;
                case "skLink":
                    lines.Add("Blood Link transfer +" + Percent(scaled));
                    return true;
                case "turtleKing":
                    lines.Add("Dual-wield shields; 100% stronger shield + 50% weaker shield stats, no parry");
                    return true;
                case "immovable":
                    lines.Add("Knockback taken while blocking -" + Percent(WarriorKit.ImmovableReduction(player)));
                    return true;
                case "impactReduction":
                    lines.Add("Attacker knockback on block -" + Percent(WarriorKit.ImpactReductionFraction(player)));
                    return true;
                case "trueTenacity":
                    lines.Add("Stagger limit +" + Percent(WarriorKit.TrueTenacityBonus(player)));
                    return true;
                case "hardenedValor":
                    lines.Add("Negate enemy hit & stagger chance " + (WarriorKit.HardenedValorChance(player) * 100f).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%");
                    return true;
                case "warshare":
                    lines.Add("While Shielding Gong is up: absorb ally hit " + Percent(Mathf.Min(0.4f, scaled)) + " (8 m)");
                    return true;
                case "warbash":
                    lines.Add("Bash damage +" + Percent(scaled));
                    return true;
                case "warally":
                    lines.Add("On block: heal nearby allies +" + Number(8f * (player == null ? 1f : SkillMath.GrowthMild(player))) + " (8 m, 4 s cd)");
                    return true;
                case "waranchor":
                    lines.Add("While blocking: incoming damage -" + Percent(Mathf.Min(0.3f, scaled)));
                    return true;
                case "warunyield":
                    lines.Add("While blocking, challenged, or holding line: stagger -80%, cleave 40% (3.2 m)");
                    return true;
                case "ambush":
                    lines.Add("Stealth opener damage +" + Percent(scaled));
                    return true;
                case "armor":
                    lines.Add("Armor +" + Number(scaled));
                    return true;
                case "armorAura":
                    lines.Add("Ally armor (20 m) +" + Number(scaled));
                    return true;
                case "attackCut":
                    lines.Add("Malaise foe damage cut -" + Percent(scaled));
                    return true;
                case "attackSpeed":
                    lines.Add("Attack speed +" + Percent(scaled));
                    return true;
                case "backstabMark":
                    lines.Add("Damage from behind vs marked +" + Percent(scaled));
                    return true;
                case "bleed":
                    lines.Add("Companion bleed +" + Number(scaled) + "/s");
                    return true;
                case "block":
                    lines.Add("Blocked damage reduction +" + Percent(Mathf.Min(0.5f, scaled)));
                    return true;
                case "blockArmor":
                    lines.Add("While blocking: ally armor (20 m) +" + Number(scaled));
                    return true;
                case "bow":
                    lines.Add("Bow damage +" + Percent(scaled));
                    return true;
                case "brace":
                    lines.Add("Stamina on block +" + Number(scaled));
                    return true;
                case "burden":
                    lines.Add("Slowed foes deal less damage -" + Percent(scaled));
                    return true;
                case "challengeArmor":
                    lines.Add("While Shielding Gong is up: armor +" + Number(scaled));
                    return true;
                case "cheatDeath":
                    // Readiness is not shown here; the active cooldown appears in the status column.
                    return true;
                case "damageAura":
                    lines.Add("Ally damage (with pet, 20 m) +" + Percent(scaled));
                    return true;
                case "dodge":
                    lines.Add("Dodge chance +" + Percent(scaled));
                    return true;
                case "eitrAura":
                    lines.Add("Ally eitr regen (20 m) +" + Percent(scaled));
                    return true;
                case "eitrRegen":
                    lines.Add("Eitr regen +" + Percent(scaled));
                    return true;
                case "execute":
                    lines.Add("Slash damage under 20% target health +" + Percent(scaled));
                    return true;
                case "fire":
                    lines.Add("Fire resist +" + Percent(scaled));
                    return true;
                case "focus":
                    lines.Add("Damage vs companion's target +" + Percent(scaled));
                    return true;
                case "food":
                    lines.Add("Food duration +" + Percent(scaled));
                    return true;
                case "formSpeed":
                    lines.Add("Shapeshift move speed +" + Percent(scaled));
                    return true;
                case "frost":
                    lines.Add("Frost resist +" + Percent(scaled));
                    return true;
                case "hasteAura":
                    lines.Add("Ally attack speed (20 m) +" + Percent(scaled));
                    return true;
                case "health":
                    lines.Add("Max health +" + Number(scaled));
                    return true;
                case "hitLeech":
                    lines.Add("Health on melee hit +" + Number(scaled));
                    return true;
                case "killHeal":
                    lines.Add("Health on kill +" + Number(scaled));
                    return true;
                case "killSta":
                    lines.Add("Stamina on kill +" + Number(scaled));
                    return true;
                case "lastStand":
                    lines.Add("Under " + Percent(SentinelLastStand.Threshold(player)) + " health: armor +" + FinePercent(SentinelLastStand.ArmorBonus(player)));
                    return true;
                case "lightning":
                    lines.Add("Lightning resist +" + Percent(scaled));
                    return true;
                case "lowRegen":
                    lines.Add("Under " + Percent(SentinelLastStand.Threshold(player)) + " health: health regen +" + Number(SentinelLastStand.Regen(player)) + "/s");
                    return true;
                case "markDamage":
                    lines.Add("Damage vs marked +" + Percent(scaled));
                    return true;
                case "penetrate":
                    lines.Add("Spell resist penetration " + Percent(scaled));
                    return true;
                case "petDeath":
                    lines.Add("Heal when companion dies +" + Number(scaled));
                    return true;
                case "petSave":
                    lines.Add("Under 30% health: companion taunts foes (10 m)");
                    return true;
                case "pierce":
                    lines.Add("Pierce resist +" + Percent(scaled));
                    return true;
                case "poison":
                    lines.Add("Poison resist +" + Percent(scaled));
                    return true;
                case "poisonAura":
                    lines.Add("Ally poison resist (20 m) +" + Percent(scaled));
                    return true;
                case "pulseHeal":
                    lines.Add("Totem heal bonus +" + Number(scaled));
                    return true;
                case "regen":
                    lines.Add("Health regen +" + Number(scaled) + "/s");
                    return true;
                case "sacrifice":
                    lines.Add("On fatal hit: sacrifices an active summon/tether to survive");
                    return true;
                case "shock":
                    lines.Add("On block: 60 blunt shock (4.5 m), ally heal 2% blocked (10 m)");
                    return true;
                case "skillKeep":
                    lines.Add("Death skill loss reduced -" + Percent(scaled));
                    return true;
                case "slowFrost":
                    lines.Add("Frost damage vs slowed foes +" + Number(scaled));
                    return true;
                case "sneak":
                    lines.Add("Stealth detection reduction -" + Percent(scaled));
                    return true;
                case "speed":
                    lines.Add("Move speed +" + Percent(scaled));
                    return true;
                case "spell":
                    lines.Add("Spell damage +" + Percent(scaled));
                    return true;
                case "staminaAuraPool":
                    lines.Add("Ally max stamina (20 m) +" + Number(scaled));
                    return true;
                case "staminaRegen":
                    lines.Add("Stamina regen +" + Percent(scaled));
                    return true;
                case "unarmed":
                    lines.Add("Unarmed damage +" + Percent(scaled));
                    return true;
                case "undead":
                    lines.Add("Damage vs undead +" + Percent(scaled));
                    return true;
                default:
                    return false;
            }
        }

        private static bool SkipStat(string key, float value)
        {
            if (key == "ping" || key == "need")
            {
                return true;
            }

            if (Mathf.Abs(value - 1f) > 0.001f && Mathf.Abs(value) > 0.001f)
            {
                return false;
            }

            return key == "reprise" || key == "mist" || key == "leechTwo" || key == "clarityDrain" || key == "lowAt";
        }

        private static void AddEffectLines(List<string> lines, Player player, SkillDef skill)
        {
            string op = skill.Op;
            string arg = skill.Arg ?? string.Empty;
            string form = FormOf(skill.Arg);
            if (skill.ClassId == "necromancer" && AddNecroLines(lines, player, skill))
            {
                return;
            }

            if (skill.ClassId == "enchanter" && EnchanterKit.AddTooltipLines(lines, player, skill))
            {
                return;
            }

            switch (op)
            {
                case "field":
                    lines.Add("Radius " + Number(FieldZones.Radius(player, skill)) + " m");
                    if (arg.IndexOf("ice") < 0)
                    {
                        lines.Add("Slow " + Percent(FieldZones.Slow(player, skill)));
                    }

                    lines.Add("Seconds " + Number(FieldZones.Duration(player, skill)));
                    break;
                case WildSpells.Solar:
                case WildSpells.Cyclone:
                case WildSpells.Tranquility:
                case WildSpells.Quake:
                case WildSpells.Stampede:
                    float wild = NatureSkill.Factor(player);
                    if (op == WildSpells.Tranquility)
                    {
                        AddPair(lines, "Heal", skill.A, NowHeal(player, skill.A));
                        AddPair(lines, "Stamina", TranquilStamina, TranquilStamina * wild);
                        AddPair(lines, "Eitr", WildSpells.TranquilEitr, WildSpells.TranquilEitr);
                    }
                    else
                    {
                        float share = op == WildSpells.Quake ? WildSpells.QuakeDamageShare : 1f;
                        AddPair(lines, op == WildSpells.Solar || op == WildSpells.Stampede ? "Damage" : "Damage per hit", skill.A * share, NowHit(player, skill, skill.A) * share);
                    }

                    AddPair(lines, op == WildSpells.Stampede ? "Distance" : "Radius", skill.B, skill.B * wild);
                    if (WildSpells.Sustained(op))
                    {
                        lines.Add("Concentration " + WildSpells.HoldFor(player).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
                    }
                    else if (op == WildSpells.Quake)
                    {
                        lines.Add("Seconds " + Number(WildSpells.Seconds(op, skill.B)));
                    }

                    break;
                case "beam":
                    AddPair(lines, "Damage per second", skill.A, NowHit(player, skill, skill.A));
                    lines.Add("Concentration " + Number(ElementalBeam.Cost(player, skill)));
                    break;
                case "storm":
                    AddPair(lines, "Damage per hit", skill.A, NowHit(player, skill, skill.A));
                    lines.Add("Radius " + Number(skill.B) + " m");
                    lines.Add("Concentration " + Number(AreaStorm.StartCost) + " and rising");
                    break;
                case "bolt":
                case "lifetap":
                case "dot":
                    AddPair(lines, "Damage", skill.A, NowHit(player, skill, skill.A));
                    if (GroveZones.Is(skill))
                    {
                        AddPair(lines, "Radius", GroveZones.Radius(null, skill), GroveZones.Radius(player, skill));
                        AddPair(lines, "Seconds", GroveZones.Seconds(null, skill), GroveZones.Seconds(player, skill));
                    }
                    else if (GroveZones.IsSingle(skill))
                    {
                        AddPair(lines, "Seconds", GroveZones.Seconds(null, skill), GroveZones.Seconds(player, skill));
                    }

                    if (MeleeWeaponSkill(skill))
                    {
                        AddPair(lines, "Reach", MeleeWeaponReach(player), MeleeWeaponReach(player));
                    }

                    break;
                case "burst":
                case "explode":
                    if (WordOfSpiritField.Is(skill))
                    {
                        float pulseBase = skill.A * WordOfSpiritField.PulseDamageShare;
                        AddPair(lines, "Damage per pulse (1 s)", pulseBase, NowHit(player, skill, skill.A) * WordOfSpiritField.PulseDamageShare);
                        lines.Add("Duration " + Number(WordOfSpiritField.Duration(player)) + " s (2-10 s by Divinity)");
                        lines.Add("Radius " + Number(skill.B) + " m");
                        break;
                    }

                    AddPair(lines, "Damage", skill.A, NowHit(player, skill, skill.A));
                    // Divine Smite hits only what the weapon touches, so it has no radius.
                    if (skill.B > 0f && !DivineSmite(skill))
                    {
                        lines.Add("Radius " + Number(skill.B) + " m");
                    }

                    break;
                case "triad":
                    bool fourfold = skill.Button == "fourfold";
                    if (!fourfold)
                    {
                        AddPair(lines, "Damage", skill.A, NowHit(player, skill, skill.A));
                        lines.Add("Random element: frost, fire, or lightning");
                        break;
                    }

                    float elemDamage = NowHit(player, skill, skill.A);
                    AddPair(lines, "Damage per element", skill.A, elemDamage);
                    AddPair(lines, "Total damage (4 elements)", skill.A * 4f, elemDamage * 4f);
                    break;
                case "heal":
                case "healpet":
                    if (BindWoundsSkill.Is(skill))
                    {
                        float share = BindWoundsSkill.Share(player);
                        lines.Add("Heal over 15 seconds " + (share * 100f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "% of max health");
                        break;
                    }

                    if (LesserRestoration.Is(skill))
                    {
                        float share = LesserRestoration.Share(player);
                        if (player != null)
                        {
                            lines.Add("Heal " + Number(LesserRestoration.Healing(player)));
                        }

                        lines.Add("Current health healed " + (share * 100f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%");
                        lines.Add("Range " + Number(AidReach) + " m");
                        break;
                    }

                    if (LayOnHands.Is(skill))
                    {
                        float now = player != null ? LayOnHands.Healing(player) : 10f;
                        lines.Add("Heal " + Number(now));
                        break;
                    }

                    AddPair(lines, "Heal", skill.A, NowHeal(player, skill.A));
                    break;
                case "healsplit":
                    AddPair(lines, "Heal", skill.A, MendHeal(player));
                    break;
                case "hot":
                    AddPair(lines, "Heal", skill.A, NowHeal(player, skill.A));
                    AddPair(lines, "Seconds", skill.B, skill.B);
                    break;
                case "arcaneshield":
                    AddPair(lines, "Absorb", skill.A, ArcaneShield.Absorb(player, skill));
                    AddPair(lines, "Seconds", skill.B, player == null ? skill.B : SkillMath.Lasting(player, skill));
                    break;
                case "shield":
                    float barrierDiv = skill.ClassId == "cleric" && skill.Button == "barrier" ? DivinitySkill.ClericFactor(player) : 1f;
                    AddPair(lines, "Ward", skill.A, NowHeal(player, skill.A) * SkillMath.FaithAbsorbScale(player, skill) * barrierDiv);
                    AddPair(lines, "Seconds", skill.B, (player == null ? skill.B : SkillMath.Lasting(player, skill)) * barrierDiv);
                    break;
                case "cleanse":
                    if (skill.A > 0f)
                    {
                        AddPair(lines, "Poison ward", skill.A, skill.A);
                    }

                    break;
                case "buff":
                    AddBuffLines(lines, player, skill, arg);
                    break;
                case "slow":
                    AddPair(lines, "Foe speed", skill.A, skill.A);
                    AddPair(lines, "Seconds", skill.B, skill.B);
                    if (arg.IndexOf("cut") >= 0 || arg.IndexOf("attack") >= 0)
                    {
                        float cut = arg.IndexOf("cut") >= 0 ? 0.15f : 0.1f;
                        AddPair(lines, "Damage cut", cut, cut);
                    }

                    break;
                case "command":
                    AddPair(lines, "Reach", Reach(player, skill), Reach(player, skill));
                    break;
                case "manifest":
                    AddPair(lines, "Damage", skill.A, NowHit(player, skill, skill.A));
                    AddPair(lines, "Reach", skill.B, skill.B);
                    float call = player == null ? GolemTauntBase : GolemTauntBase * (1f + (Progress.AttributePoints(player, "cha") * GolemTauntCha));
                    AddPair(lines, "Call", GolemTauntBase, call);
                    break;
                case "stun":
                    if (MeleeStun(skill))
                    {
                        float stunHit = StunDamage(skill);
                        AddPair(lines, "Damage", stunHit, player == null ? stunHit : PhysicalAmount(player, stunHit) * MonkFists.Strike(player, skill));
                    }

                    if (MeleeWeaponSkill(skill))
                    {
                        AddPair(lines, "Reach", MeleeWeaponReach(player), MeleeWeaponReach(player));
                    }

                    break;
                case "monkstrike":
                    if (arg.IndexOf("doubleattack", System.StringComparison.Ordinal) >= 0)
                    {
                        if (player == null)
                        {
                            lines.Add("Punches: 3-7");
                        }
                        else
                        {
                            int count = MonkFists.RapidCount(MonkFists.Unarmed(player));
                            float factor = MonkFists.RapidDamageFactor(count);
                            float punch = NowHit(player, skill, skill.A) * factor;
                            lines.Add("Punches: " + count);
                            AddPair(lines, "Damage per punch", skill.A * factor, punch);
                            AddPair(lines, "Total damage", skill.A * factor * count, punch * count);
                        }
                    }
                    else
                    {
                        AddPair(lines, "Damage", skill.A, NowHit(player, skill, skill.A));
                    }

                    if (arg.IndexOf("roundkick", System.StringComparison.Ordinal) >= 0 && skill.B > 0.5f)
                    {
                        lines.Add("Radius " + Number(skill.B) + " m");
                    }

                    if (arg.IndexOf("dragonpunch", System.StringComparison.Ordinal) >= 0 && skill.B > 0.5f)
                    {
                        lines.Add("Knockback " + Number(skill.B) + " m");
                    }

                    break;
                case "monkfear":
                    lines.Add("Radius 10 m");
                    lines.Add("Flee " + Number(skill.B) + " s");
                    lines.Add("Boss slow " + Percent(1f - skill.A));
                    break;
                case "sleep":
                    break;
                case "trueshot":
                    AddPair(lines, "Crit", 1f + skill.A, 1f + skill.A);
                    break;
                case "backstab":
                    AddPair(lines, "Damage", 1f + skill.A, 1f + skill.A);
                    AddPair(lines, "Chance", 1f, 1f);
                    break;
                case "assassinate":
                    AddPair(lines, "Chance", skill.A, skill.A);
                    break;
                case "pickpocket":
                    AddPair(lines, "Chance", skill.A, player == null ? skill.A : PickChance(player, skill));
                    break;
                case "root":
                    if (skill.ClassId == "paladin")
                    {
                        AddPair(lines, "Seconds", skill.B + 2f, skill.B + 2f);
                        AddPair(lines, "Undead damage", 8f, player == null ? 8f : HitAmount(player, skill, 8f));
                        break;
                    }

                    AddPair(lines, "Foe speed", skill.A, skill.A);
                    AddPair(lines, "Seconds", skill.B + 2f, GroveZones.Grows(skill) ? GroveZones.Seconds(player, skill) : skill.B + 2f);
                    if (GroveZones.Is(skill))
                    {
                        AddPair(lines, "Radius", GroveZones.Radius(null, skill), GroveZones.Radius(player, skill));
                    }

                    break;
                case "cleheal":
                case "clehot":
                    float clericHeal = ClericKit.HealPreview(player, skill.A);
                    AddPair(lines, "Heal", skill.A, clericHeal);
                    if (ClericKit.WashShare(player) > 0f)
                    {
                        AddPair(lines, "Splash heal", 0f, clericHeal * ClericKit.WashShare(player));
                    }

                    if (skill.Op == "clehot")
                    {
                        AddPair(lines, "Seconds", skill.B, player == null ? skill.B : SkillMath.Lasting(player, skill));
                    }

                    break;
                case "clefullheal":
                    lines.Add("Restores full health (100%)");
                    if (ClericKit.WashShare(player) > 0f)
                    {
                        lines.Add("Splash heal " + Percent(ClericKit.WashShare(player) * DivinitySkill.ClericFactor(player)) + " of target max health");
                    }

                    break;
                case "warriposte":
                    lines.Add("Absorb: " + Percent(RetaliateEffect.AbsorbFraction(player)) + " of incoming hits for up to 5 s while blocking (10%-80% by level)");
                    lines.Add("Release: all stored damage as blunt within " + Number(RetaliateEffect.Radius) + " m");
                    break;
                case "clehammer":
                    lines.Add("1h/2h blunt weapon damage +" + Percent(BlessedHammer.BonusShare(player)) + " (scales with Divinity)");
                    lines.Add("Seconds " + Number(skill.B > 0f ? skill.B : BlessedHammer.Duration));
                    break;
                case "clesense":
                    lines.Add("Radius " + Number(SenseUndead.Radius(player)) + " m (scales with Divinity)");
                    lines.Add("Seconds " + Number(SenseUndead.Duration(player)));
                    break;
                case "cleturnundead":
                    lines.Add("Flee " + Number(TurnUndead.Duration(player, skill)) + " s (undead only)");
                    lines.Add("Range " + Number(TurnUndead.Range(skill)) + " m");
                    lines.Add("Cooldown " + Number(TurnUndead.Cooldown(player)) + " s (30-10 s by Divinity)");
                    break;
                case "clewrathhammer":
                    lines.Add("Bonus spirit damage " + Number(ClericSummons.HammerDamage(player)) + " (scales with Divinity)");
                    lines.Add("Seconds " + Number(ClericSummons.HammerDuration(player)));
                    break;
                case "cleknight":
                    lines.Add("Bonus spirit damage " + Number(ClericSummons.KnightDamage(player)) + " (taunts 12 m)");
                    lines.Add("Seconds " + Number(ClericSummons.KnightDuration(player)) + " (10-60 s by Divinity)");
                    break;
                case "wargong":
                    lines.Add("Range: " + Number(WarriorKit.GongRange(player)) + " m (3-20 m by level)");
                    lines.Add("Ally armor: +" + Percent(WarriorKit.GongArmorRatio(player)) + " of your armor (12 s)");
                    lines.Add("Cooldown: " + Number(WarriorKit.GongCooldown(player)) + " s (60-15 s by level)");
                    if (skill.B > 0f)
                    {
                        AddPair(lines, "Taunt seconds", skill.B, player == null ? skill.B : SkillMath.Lasting(player, skill));
                    }

                    break;
                case "taunt":
                case "howl":
                    AddPair(lines, "Reach", skill.A, NowReach(player, skill.A));
                    if (skill.B > 0f)
                    {
                        AddPair(lines, "Seconds", skill.B, player == null ? skill.B : SkillMath.Lasting(player, skill));
                    }

                    break;
                case "pet":
                case "pet2":
                    if (WarderSummon(skill))
                    {
                        // The same numbers the summoned wolf gets: its health, and one bite.
                        float cha = player == null ? 1f : PetService.CharismaFactor(player);
                        float power = player == null ? 1f : SkillMath.Power(player);
                        int wolfLevel = player == null ? skill.Level : Progress.GetLevel(player);
                        AddPair(lines, "Health", skill.A, Mathf.Max(20f, skill.A * power * PetService.HealthScale(wolfLevel)) * cha);
                        float bite = (WolfBite() + (skill.B * power)) * PetService.DamageScale(wolfLevel) * PetService.PackBite * cha;
                        AddPair(lines, "Damage", skill.B, bite);

                        break;
                    }

                    if (skill.ClassId == "druid" && skill.Button == "spirit")
                    {
                        float spiritScale = player == null ? 1f : PetService.NatureSpiritScale(player);
                        AddPair(lines, "Health", 1f, spiritScale);
                        AddPair(lines, "Damage", 1f, spiritScale);
                        break;
                    }

                    AddPair(lines, "Health", skill.A, NowPetHealth(player, skill.A, ElementalSkill.For(player, skill) * NatureSkill.Factor(player)));
                    if (skill.B > 0f)
                    {
                        AddPair(lines, "Damage", skill.B, NowPetDamage(player, skill.B) * ElementalSkill.For(player, skill) * NatureSkill.Factor(player));
                    }

                    break;
                case "song":
                    if (BardKit.Is(skill))
                    {
                        BardKit.HoverLines(lines, player, skill);
                        break;
                    }

                    lines.Add("Seconds " + Number(player == null ? SkillMath.SongBaseSeconds : SkillMath.SongSeconds(player, skill)));
                    if (arg.IndexOf("mist") < 0)
                    {
                        float sung = player == null ? skill.A : SkillMath.SongValue(player, skill);
                        string songLabel = arg.IndexOf("slow") >= 0 && arg.IndexOf("speed") < 0 ? "Foe speed" : SongLabel(arg);
                        AddPair(lines, songLabel, skill.A, sung);
                        if (arg.IndexOf("fire") >= 0 && arg.IndexOf("pierce") >= 0)
                        {
                            AddPair(lines, "Pierce ward", skill.A, sung);
                        }
                    }

                    if (arg.IndexOf("stagger") >= 0)
                    {
                        float cut = player != null && Statuses.Has(player, "vc_aria") ? 0.5f : 0.25f;
                        AddPair(lines, "Stagger", cut, cut);
                    }

                    break;
                case "light":
                    AddPair(lines, "Range", skill.A, NowLight(player, skill.A));
                    lines.Add("Minutes 15");
                    break;
                case "shape":
                    AddShapeLines(lines, player, skill, form);
                    break;
                case "mark":
                    AddPair(lines, "Mark", skill.A, player == null ? skill.A : skill.A * SkillMath.Power(player) * SkillMath.GrowthMild(player));
                    AddPair(lines, "Seconds", skill.B, player == null ? skill.B : SkillMath.Lasting(player, skill));
                    break;
                case "leap":
                    AddPair(lines, "Distance", skill.A, skill.A);
                    if (skill.B > 0f)
                    {
                        AddPair(lines, "Damage", skill.B, player == null ? skill.B : PhysicalAmount(player, skill.B));
                    }

                    break;
                case "blink":
                    AddPair(lines, "Distance", skill.A, BlinkStep.Range(player, skill.A));
                    if (skill.B > 0f)
                    {
                        AddPair(lines, "Damage", skill.B, NowHit(player, skill, skill.B));
                    }

                    break;
                case RebirthOp:
                    lines.Add("Health " + Percent(skill.A));
                    lines.Add("Seconds " + Number(skill.B));
                    break;
                case RuneOfRevival.Op:
                case ScrollOfRevival.Op:
                    break;
                case "raise":
                    AddPair(lines, "Health", skill.A, skill.ClassId == "cleric" ? DivinitySkill.ClericReviveFraction(player, skill.A) : skill.A);
                    AddPair(lines, "Seconds", skill.B, skill.B);
                    lines.Add("Skill experience restored " + Mathf.RoundToInt(ReviveSkills.RestoreFor(skill) * 100f) + "%");
                    lines.Add("Range " + (skill.Button == "revive" ? "3.5" : "5") + " m");
                    break;
                case "aria":
                    AddPair(lines, "Seconds", skill.A, skill.A);
                    break;
                case "cannibalize":
                    AddPair(lines, "Health", skill.A, skill.A);
                    AddPair(lines, "Eitr", skill.B, skill.B);
                    break;
                case "totem":
                    AddPair(lines, "Reach", skill.A, skill.A);
                    AddPair(lines, "Seconds", skill.B, player == null ? skill.B : SkillMath.Lasting(player, skill));
                    break;
                case "decoy":
                    if (skill.ClassId == "enchanter")
                    {
                        lines.Add(player != null ? "Health " + MirrorImage.Health(player, skill).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "Health 10% of max health");
                        lines.Add("Seconds " + Mathf.RoundToInt(MirrorImage.Duration(player, skill)));
                        break;
                    }
                    AddPair(lines, "Health", 40f + skill.A, player == null ? 40f + skill.A : Mathf.Max(20f, (40f + skill.A) * PetService.HealthScale(Progress.GetLevel(player))));
                    AddPair(lines, "Seconds", Mathf.Max(4f, skill.B), Mathf.Max(4f, skill.B));
                    break;
                case "shaggy":
                    int loxLevel = player == null ? skill.Level : Progress.GetLevel(player);
                    AddPair(lines, "Health", BeastCompanions.Health(BeastCompanions.LoxSlot, skill.Level), BeastCompanions.Health(BeastCompanions.LoxSlot, loxLevel));
                    AddPair(lines, "Carry", BeastCompanions.Carry(skill.Level), BeastCompanions.Carry(loxLevel));
                    break;
                case "crocodile":
                    int crocodileLevel = player == null ? skill.Level : Progress.GetLevel(player);
                    AddPair(lines, "Health", BeastCompanions.Health(BeastCompanions.CrocodileSlot, skill.Level), BeastCompanions.Health(BeastCompanions.CrocodileSlot, crocodileLevel));
                    AddPair(lines, "Damage", BeastCompanions.HitDamage(BeastCompanions.CrocodileSlot, skill.Level), BeastCompanions.HitDamage(BeastCompanions.CrocodileSlot, crocodileLevel));
                    break;
                case "leopard":
                    int leopardLevel = player == null ? skill.Level : Progress.GetLevel(player);
                    AddPair(lines, "Health", BeastCompanions.Health(Menagerie.LeopardSlot, skill.Level), BeastCompanions.Health(Menagerie.LeopardSlot, leopardLevel));
                    AddPair(lines, "Damage", BeastCompanions.HitDamage(Menagerie.LeopardSlot, skill.Level), BeastCompanions.HitDamage(Menagerie.LeopardSlot, leopardLevel));
                    break;
                case "menagerie":
                    int menagerieLevel = player == null ? skill.Level : Progress.GetLevel(player);
                    AddPair(lines, "Health", BeastCompanions.Health(Menagerie.FusedSlot, skill.Level), BeastCompanions.Health(Menagerie.FusedSlot, menagerieLevel));
                    AddPair(lines, "Damage", BeastCompanions.HitDamage(Menagerie.FusedSlot, skill.Level), BeastCompanions.HitDamage(Menagerie.FusedSlot, menagerieLevel));
                    break;
                case "elite":
                    if (arg.IndexOf("dots") >= 0)
                    {
                        AddPair(lines, "Dots", 2f, 2f);
                    }
                    else if (skill.A > 0f && skill.A < 1f)
                    {
                        AddPair(lines, arg.IndexOf("sta") >= 0 ? "Damage cut" : "Eitr cost", skill.A, skill.A);
                    }

                    break;
                case "bond":
                    AddPair(lines, "Share", skill.A, skill.A);
                    break;
                case "painlink":
                    AddPair(lines, "Share", PainDistribution.Share(player), PainDistribution.Share(player));
                    lines.Add("Concentration 5");
                    break;
                case "feign":
                    // Feign Death and Death Peace last until a key is pressed, so they list no seconds.
                    break;
                case "stealth":
                    AddPair(lines, "Seconds", Mathf.Max(op == "stealth" ? 4f : 0f, skill.B), Mathf.Max(op == "stealth" ? 4f : 0f, skill.B));
                    if (op == "stealth" && skill.A > 0.001f)
                    {
                        AddPair(lines, "Speed", skill.A, skill.A);
                    }

                    break;
                case "intercept":
                    AddPair(lines, "Reach", skill.A, skill.A);
                    AddPair(lines, "Seconds", InterceptDash.GuardTime, InterceptDash.GuardTime);
                    lines.Add("Redirected damage: 100%, within " + Number(InterceptDash.GuardReach) + " m");
                    break;
                case "cocoon":
                    AddPair(lines, "Share", skill.A > 0.01f && skill.A < 1f ? skill.A : 0.5f, skill.A > 0.01f && skill.A < 1f ? skill.A : 0.5f);
                    AddPair(lines, "Seconds", 0f, player == null ? SkillMath.Lasting(null, skill) : SkillMath.Lasting(player, skill));
                    break;
                case "charm":
                    AddPair(lines, "Seconds", 6f + skill.B, 6f + skill.B);
                    break;
                default:
                    if (Mathf.Abs(skill.A) > 0.001f)
                    {
                        AddPair(lines, "Value", skill.A, skill.A);
                    }

                    break;
            }
        }

        private static void AddBuffLines(List<string> lines, Player player, SkillDef skill, string arg)
        {
            if (RecklessAttack.Is(skill))
            {
                // Each successful hit adds 10% * level/80 attack speed, so show that gain at this character's level.
                lines.Add("Attack speed per hit " + FinePercent(0.10f * RecklessAttack.Share(player)));
                AddPair(lines, "Seconds", skill.B, player == null ? skill.B : SkillMath.Lasting(player, skill));
                return;
            }

            float mild = player == null ? 1f : SkillMath.GrowthMild(player);
            float grown = player == null ? 1f : SkillMath.Power(player) * SkillMath.Growth(player);
            if (arg.IndexOf("armor") >= 0)
            {
                AddPair(lines, "Armor", skill.A, skill.A * grown);
            }

            if (arg.IndexOf("attackSpeed") >= 0)
            {
                AddPair(lines, "Attack speed", skill.A, skill.A * mild * MonkFists.Speed(player, skill));
            }

            if (arg.IndexOf("resist") >= 0)
            {
                AddPair(lines, "Resist", skill.A, Mathf.Min(0.6f, skill.A * mild));
            }

            if (arg.IndexOf("thorns") >= 0)
            {
                AddPair(lines, "Thorns", 0.1f, player == null ? 0.1f : ThornsShare(player));
            }

            if (arg.IndexOf("speed") >= 0 && arg.IndexOf("attackSpeed") < 0)
            {
                AddPair(lines, "Speed", skill.A, skill.A * mild);
            }

            if (arg.IndexOf("rune") >= 0)
            {
                AddPair(lines, "Rune", skill.A, skill.ClassId == "enchanter" ? skill.A * SkillMath.Power(player) * EnchanterKit.PowerScale(player) : skill.A * grown * EnchantmentSkill.Factor(player));
                lines.Add("Charges " + EnchanterKit.RuneChargesFor(player));
            }

            if (arg.IndexOf("poisonHit") >= 0)
            {
                AddPair(lines, "Poison", skill.A, skill.A * grown);
            }

            if (arg.IndexOf("block") >= 0)
            {
                AddPair(lines, "Block", skill.A, skill.A);
            }

            if (arg.IndexOf("stamina") >= 0)
            {
                AddPair(lines, "Stamina cost", 1f - skill.A, Mathf.Clamp(1f - skill.A, 0.55f, 1f));
            }

            if (arg.IndexOf("damage") >= 0 || arg.IndexOf("empower") >= 0 || arg.IndexOf("cleave") >= 0 || arg.IndexOf("rage") >= 0 || arg.IndexOf("reckless") >= 0)
            {
                AddPair(lines, "Damage", skill.A, skill.A * mild);
            }

            if (arg.IndexOf("reckless") >= 0)
            {
                float armor = player == null ? 1f : SkillMath.Growth(player);
                AddPair(lines, "Armor", -12f, -12f * armor);
            }

            if (lines.Count == 0 && Mathf.Abs(skill.A) > 0.001f)
            {
                AddPair(lines, "Value", skill.A, skill.A);
            }

            if (skill.B > 0.01f)
            {
                AddPair(lines, "Seconds", skill.B, player == null ? skill.B : SkillMath.Lasting(player, skill));
            }
        }

        private static void AddShapeLines(List<string> lines, Player player, SkillDef skill, string form)
        {
            float nature = NatureSkill.Factor(player);
            float grown = player == null ? 1f : SkillMath.Power(player) * SkillMath.Growth(player) * nature;
            float levelGrowth = player == null ? 1f : SkillMath.Growth(player) * nature;
            if (form == "wolf" || form == "avatar")
            {
                AddPair(lines, "Speed", 0.3f, 0.3f);
            }

            if (form == "drake")
            {
                AddPair(lines, "Speed", 1f, 1f);
            }

            if (form == "bear" || form == "avatar")
            {
                AddPair(lines, "Armor", 20f, 20f * grown);
            }

            if (form == "bear")
            {
                AddPair(lines, "Health", 40f, 40f * levelGrowth);
            }

            if (form == "bear" || form == "avatar")
            {
                float cut = player == null ? 0.3f : Mathf.Min(0.6f, 0.3f * SkillMath.Power(player) * SkillMath.GrowthMild(player) * nature);
                AddPair(lines, "Poison", 0.3f, cut);
            }

            if (form == "lox")
            {
                AddPair(lines, "Health", 100f, 100f * levelGrowth);
            }

            if (form == "avatar")
            {
                AddPair(lines, "Health", 140f, 140f * levelGrowth);
            }

            if (form == "lox" || form == "avatar")
            {
                AddPair(lines, "Carry", 600f, player == null ? 600f : LoxCarry(Progress.GetLevel(player)) * nature);
            }

            if (form == "drake")
            {
                AddPair(lines, "Damage", DrakeBreath.Damage(null), DrakeBreath.Damage(player));
            }

            if (form != "avatar" && form != "drake")
            {
                float claws = FormClawDamage(form);
                AddPair(lines, "Damage", claws, claws * grown);
            }

            if (form == "avatar")
            {
                AddPair(lines, "Heal", skill.A / 10f, NowHeal(player, skill.A) / 10f);
                float bonus = player == null ? skill.A : skill.A * grown;
                AddPair(lines, "Damage", skill.A, bonus);
            }
        }

        private static void AddPair(List<string> lines, string label, float baseValue, float now)
        {
            if ((label == "Seconds" || label == "Minutes") && Mathf.Abs(baseValue - now) < 0.05f)
            {
                return;
            }

            if (label == "Seconds" && now >= 60f)
            {
                lines.Add("Minutes " + Number(now / 60f));
                return;
            }

            bool percent = Mathf.Abs(baseValue) > 0.001f && Mathf.Abs(baseValue) < 1f;
            string shown = percent ? Percent(now) : Number(now);
            lines.Add(label + " " + shown);
        }

        private static string Number(float value)
        {
            float abs = Mathf.Abs(value);
            if (abs >= 10f)
            {
                return Mathf.Round(value).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            }

            return value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string Percent(float value)
        {
            return Mathf.Round(value * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";
        }

        // Percent with one decimal when it is not a whole number, so small per-hit gains are not rounded away.
        private static string FinePercent(float value)
        {
            float pct = value * 100f;
            if (Mathf.Abs(pct - Mathf.Round(pct)) < 0.05f)
            {
                return Mathf.Round(pct).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";
            }

            return pct.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%";
        }

        private static string Words(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return "Value";
            }

            System.Text.StringBuilder built = new System.Text.StringBuilder();
            built.Append(char.ToUpperInvariant(key[0]));
            for (int i = 1; i < key.Length; i++)
            {
                char letter = key[i];
                if (char.IsUpper(letter))
                {
                    built.Append(' ');
                    built.Append(char.ToLowerInvariant(letter));
                }
                else
                {
                    built.Append(letter);
                }
            }

            return built.ToString();
        }

        private static string SongLabel(string arg)
        {
            if (arg.IndexOf("speed") >= 0 || arg.IndexOf("slow") >= 0)
            {
                return "Speed";
            }

            if (arg.IndexOf("stamina") >= 0)
            {
                return "Stamina";
            }

            if (arg.IndexOf("regen") >= 0)
            {
                return "Regen";
            }

            if (arg.IndexOf("attack") >= 0)
            {
                return "Attack speed";
            }

            if (arg.IndexOf("armor") >= 0)
            {
                return "Armor";
            }

            if (arg.IndexOf("frost") >= 0)
            {
                return "Frost ward";
            }

            if (arg.IndexOf("poison") >= 0)
            {
                return "Poison ward";
            }

            if (arg.IndexOf("fire") >= 0)
            {
                return "Fire ward";
            }

            if (arg.IndexOf("resist") >= 0)
            {
                return "Resist";
            }

            return "Song";
        }

        private static float NowHit(Player player, SkillDef skill, float amount)
        {
            if (skill != null && skill.ClassId == "necromancer" && skill.Button == "tap")
            {
                return LifeTapDamage(player);
            }

            if (player == null)
            {
                return amount;
            }

            if (!UsesEitr(skill) && IsPhysicalElement(FirstElement(skill)))
            {
                return PhysicalDrain(player, skill, amount) * MonkFists.Strike(player, skill);
            }

            float shown = SpellAmount(player, amount) * ElementalSkill.For(player, skill) * DivinitySkill.ClericSpellFactor(player, skill) * EnchantmentSkill.Factor(player);
            if (skill != null && skill.ClassId == "enchanter")
            {
                shown = shown / SkillMath.Growth(player) / EnchantmentSkill.Factor(player) * EnchanterKit.PowerScale(player);
            }

            return shown;
        }

        private static float NowHeal(Player player, float amount)
        {
            return player == null ? amount : HealAmount(player, amount);
        }

        private static float NowReach(Player player, float radius)
        {
            if (player == null)
            {
                return radius;
            }

            return radius * (1f + (Progress.AttributePoints(player, "cha") * 0.002f));
        }

        private static float OldPetCharisma(Player player)
        {
            return player == null ? 1f : 1f + (Progress.AttributePoints(player, "cha") * 0.003f);
        }

        private static float NowPetHealth(Player player, float amount, float skillScale)
        {
            if (player == null)
            {
                return amount;
            }

            int level = Progress.GetLevel(player);
            return Mathf.Max(20f, PetAmount(player, amount) * PetService.HealthScale(level) * skillScale);
        }

        // The damage of one bite from Valheim's own wolf.
        private static float WolfBite()
        {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Wolf") : null;
            Humanoid wolf = prefab != null ? prefab.GetComponent<Humanoid>() : null;
            GameObject attack = wolf != null && wolf.m_defaultItems != null && wolf.m_defaultItems.Length > 0 ? wolf.m_defaultItems[0] : null;
            ItemDrop item = attack != null ? attack.GetComponent<ItemDrop>() : null;
            return item != null ? item.m_itemData.m_shared.m_damages.GetTotalDamage() : 70f;
        }

        private static float NowPetDamage(Player player, float amount)
        {
            if (player == null)
            {
                return amount;
            }

            return PetAmount(player, amount) * PetService.DamageScale(Progress.GetLevel(player));
        }

        private static float NowLight(Player player, float range)
        {
            int level = player == null ? 1 : Progress.GetLevel(player);
            if (level < 1)
            {
                level = 1;
            }

            float span = Mathf.Clamp01((level - 1) / 79f);
            return Mathf.Lerp(range, range * 2.4f, span) * NatureSkill.Factor(player);
        }

        private static string FirstElement(SkillDef skill)
        {
            string arg = skill.Arg ?? string.Empty;
            string[] parts = arg.Split(':');
            for (int i = 0; i < parts.Length; i++)
            {
                if (IsElement(parts[i]))
                {
                    return parts[i];
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// True when this press enters a form. Dropping the form you are already in stays instant.
        /// </summary>
        /// <param name="player">The player who pressed the form.</param>
        /// <param name="skill">The form skill.</param>
        /// <returns>True when the press should channel.</returns>
        private static bool FormEntry(Player player, SkillDef skill)
        {
            if (player == null || !FormCast(skill))
            {
                return false;
            }

            ClassStatus current = Statuses.Find(player, "vc_shape");
            if (current == null)
            {
                return true;
            }

            return current.DotElement != FormOf(skill.Arg);
        }

        private static bool FormCast(SkillDef skill)
        {
            return skill != null && skill.Op == "shape";
        }

        // True when this press drops the animal form the druid is already in, which spends nothing.
        private static bool LeavingForm(Player player, SkillDef skill)
        {
            if (player == null || !FormCast(skill))
            {
                return false;
            }

            ClassStatus current = Statuses.Find(player, "vc_shape");
            return current != null && current.DotElement == FormOf(skill.Arg);
        }

        private static bool IsSpell(SkillDef skill)
        {
            if (skill == null || ArrowSkill(skill))
            {
                return false;
            }

            string op = skill.Op;
            if (op == "song" || op == "light" || op == "aria" || op == "stats" || op == "raise" || op == "meditate")
            {
                return false;
            }

            return UsesEitr(skill);
        }

        /// <summary>
        /// Starts Grim Possesion's cooldown. It is held until concentration breaks.
        /// </summary>
        /// <param name="player">The necromancer whose concentration just broke.</param>
        /// <summary>
        /// Starts the Draining Essence cooldown, which waits until the siphon is cancelled or concentration breaks.
        /// </summary>
        /// <param name="player">The necromancer whose siphon ended. Null when that necromancer is gone.</param>
        /// <param name="skill">The Draining Essence skill that was cast.</param>
        public static void StartDrainCooldown(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            Arm(player, skill);
        }

        /// <summary>
        /// Starts the Somer-Assault cooldown once the roll ends by impact, cancel, or running out of stamina.
        /// </summary>
        /// <param name="player">The berserker whose roll ended.</param>
        /// <param name="skill">The Somer-Assault skill row.</param>
        public static void StartSomerAssaultCooldown(Player player, SkillDef skill)
        {
            if (player == null)
            {
                return;
            }

            if (skill == null)
            {
                skill = SkillMath.Best(player, SomerAssault.Op);
            }

            if (skill == null)
            {
                return;
            }

            Arm(player, skill);
        }

        /// <summary>
        /// The reach of Draining Essence, past which the siphon breaks.
        /// </summary>
        /// <param name="player">The necromancer.</param>
        /// <param name="skill">The Draining Essence skill.</param>
        /// <returns>The reach in meters.</returns>
        public static float DrainReach(Player player, SkillDef skill)
        {
            return player != null && skill != null ? Reach(player, skill) : 16f;
        }

        // Casting a concentration spell again while looking at the same target cancels it, with no cost or cooldown check.
        // Grim Possesion already cancels on a recast.
        private static bool CancelConcentration(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return false;
            }

            if (skill.Op == "drain")
            {
                Character siphoned = DrainingEssence.Target(player);
                if (siphoned != null && Look(player, Reach(player, skill) + 4f) == siphoned)
                {
                    return DrainingEssence.Cancel(player);
                }

                return false;
            }

            if (skill.Op == "tether")
            {
                return BloodTether.CancelOn(player, Look(player, Reach(player, skill)));
            }

            if (skill.Op == "painlink")
            {
                Character linked = PainDistribution.Linked(player);
                if (linked != null && Look(player, Reach(player, skill)) == linked)
                {
                    return PainDistribution.Cancel(player);
                }

                return false;
            }

            if (skill.Op == "possess")
            {
                Character looked = Look(player, Reach(player, skill) + 2.25f);
                if (looked != null && Possession.CancelOn(player, looked))
                {
                    return true;
                }

                return false;
            }

            if (skill.Op == "beam")
            {
                Character looked = Look(player, Reach(player, skill));
                return looked != null && ElementalBeam.CancelOn(player, skill, looked);
            }

            return false;
        }

        public static void StartGrimCooldown(Player player, ValheimClasses.Catalog.SkillDef skill)
        {
            if (player == null)
            {
                return;
            }

            if (skill == null)
            {
                skill = SkillMath.Best(player, "grim");
            }

            if (skill == null)
            {
                return;
            }

            Arm(player, skill);
        }

        private static bool Ready(Player player, SkillDef skill)
        {
            if (skill != null && skill.Op == "grim" && GrimPossession.IsActive(player))
            {
                return false;
            }

            if (NatureSpiritHeld(player, skill))
            {
                return false;
            }

            float cd = CooldownOf(player, skill);
            if (cd <= 0f)
            {
                return true;
            }

            float until;
            return !readyAt.TryGetValue(CooldownKey(player, skill), out until) || Time.time >= until;
        }

        private static void Arm(Player player, SkillDef skill)
        {
            float cd = CooldownOf(player, skill);
            if (cd <= 0f)
            {
                return;
            }

            readyAt[CooldownKey(player, skill)] = Time.time + cd;
        }

        private static void RememberForm(Player player, string form)
        {
            if (player == null || string.IsNullOrEmpty(form))
            {
                return;
            }

            long id = player.GetPlayerID();
            activeForms[id] = form;
            formMissing.Remove(id);
        }

        private static void StartFormCooldown(Player player, string form)
        {
            if (player == null || string.IsNullOrEmpty(form))
            {
                return;
            }

            long id = player.GetPlayerID();
            string tracked;
            if (activeForms.TryGetValue(id, out tracked) && tracked == form)
            {
                activeForms.Remove(id);
                formMissing.Remove(id);
            }

            ArmForm(player, id, form);
        }

        private static void EndTrackedForm(Player player)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            string form;
            if (!activeForms.TryGetValue(id, out form))
            {
                ClassStatus shape = Statuses.Find(player, "vc_shape");
                if (shape == null || string.IsNullOrEmpty(shape.DotElement))
                {
                    return;
                }

                form = shape.DotElement;
            }

            activeForms.Remove(id);
            formMissing.Remove(id);
            ArmForm(player, id, form);
        }

        private static void ArmForm(Player player, long id, string form)
        {
            SkillDef skill = FormSkill(form);
            float cd = skill != null ? CooldownOf(player, skill) : 8f;
            if (cd <= 0f)
            {
                return;
            }

            string button = skill != null ? skill.Button : form;
            readyAt[id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + button] = Time.time + cd;
        }

        private static SkillDef FormSkill(string form)
        {
            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId == "druid" && skill.Op == "shape" && (skill.Button == form || FormOf(skill.Arg) == form))
                {
                    return skill;
                }
            }

            return null;
        }

        /// <summary>
        /// Starts a druid form's cooldown when that form ends by death, logout, or the status dropping.
        /// A status picture swap can hide the form for one frame, so a missing form waits a short grace first.
        /// </summary>
        public static void TickForms()
        {
            if (activeForms.Count == 0)
            {
                return;
            }

            List<long> ids = new List<long>(activeForms.Keys);
            for (int i = 0; i < ids.Count; i++)
            {
                long id = ids[i];
                string form;
                if (!activeForms.TryGetValue(id, out form))
                {
                    continue;
                }

                Player player = PlayerById(id);
                if (player == null || player.IsDead())
                {
                    activeForms.Remove(id);
                    formMissing.Remove(id);
                    ArmForm(player, id, form);
                    continue;
                }

                ClassStatus shape = Statuses.Find(player, "vc_shape");
                if (shape != null && shape.DotElement == form)
                {
                    formMissing.Remove(id);
                    continue;
                }

                if (shape != null && !string.IsNullOrEmpty(shape.DotElement) && shape.DotElement != form)
                {
                    activeForms.Remove(id);
                    formMissing.Remove(id);
                    ArmForm(player, id, form);
                    continue;
                }

                float missing;
                formMissing.TryGetValue(id, out missing);
                missing += Time.deltaTime;
                if (missing < FormMissingGrace)
                {
                    formMissing[id] = missing;
                    continue;
                }

                activeForms.Remove(id);
                formMissing.Remove(id);
                ArmForm(player, id, form);
            }
        }

        /// <summary>
        /// Clears every running skill cooldown and song lock for one player, so every skill on the bar is ready again.
        /// Active forms, held spirits, and other ongoing effects are left as they are.
        /// </summary>
        /// <param name="player">The player whose skill cooldowns are cleared.</param>
        /// <returns>How many cooldown and song lock entries were cleared.</returns>
        public static int ResetCooldowns(Player player)
        {
            if (player == null)
            {
                return 0;
            }

            long id = player.GetPlayerID();
            string prefix = id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":";
            List<string> keys = new List<string>();
            foreach (string key in readyAt.Keys)
            {
                if (key.StartsWith(prefix, System.StringComparison.Ordinal))
                {
                    keys.Add(key);
                }
            }

            for (int i = 0; i < keys.Count; i++)
            {
                readyAt.Remove(keys[i]);
            }

            int cleared = keys.Count;
            if (singReady.Remove(id))
            {
                cleared++;
            }

            singWait.Remove(id);
            DrakeBreath.ResetCooldown();
            DownedCooldowns.Sync();
            return cleared;
        }

        private static string CooldownKey(Player player, SkillDef skill)
        {
            return player.GetPlayerID().ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + (skill.Op == "possess" ? skill.Op : skill.Button);
        }

        private static bool Afford(Player player, SkillDef skill)
        {
            if (IsTinyBones(skill) && player.GetHealth() <= TinyBonesHealth)
            {
                EffectVisuals.Say(player, "Not enough health.");
                return false;
            }

            if (NoResource(skill))
            {
                return true;
            }

            float cost = ResourceCost(player, skill);
            if (UsesEitr(skill))
            {
                // The bar shows Ceil(current). Vanilla HaveEitr is true only when current is strictly greater than the cost, so a full 25 cannot pay a spell that costs 25.
                if (Mathf.Ceil(player.GetEitr()) < cost)
                {
                    EffectVisuals.Say(player, "Not enough eitr.");
                    return false;
                }

                return true;
            }

            if (!player.HaveStamina(cost * StaminaFactor(player)))
            {
                EffectVisuals.Say(player, "Not enough stamina.");
                return false;
            }

            return true;
        }

        private static void Spend(Player player, SkillDef skill)
        {
            if (IsTinyBones(skill))
            {
                player.UseHealth(TinyBonesHealth);
                return;
            }

            if (NoResource(skill))
            {
                return;
            }

            float cost = ResourceCost(player, skill);
            if (UsesEitr(skill))
            {
                player.UseEitr(Mathf.Min(player.GetEitr(), cost));
                return;
            }

            player.UseStamina(cost);
        }

        private static bool NoResource(SkillDef skill)
        {
            string op = skill.Op;
            string arg = skill.Arg ?? string.Empty;
            if (op == "track" || ScribeCast(skill))
            {
                return true;
            }

            if (op == "song" || op == "light" || op == "aria" || op == "meditate" || op == "cannibalize" || op == "command" || op == "tether")
            {
                return true;
            }

            if (op == "stun" && arg.IndexOf("song") >= 0)
            {
                return true;
            }

            // Tiny Bones is paid for in health, not eitr.
            if (IsTinyBones(skill))
            {
                return true;
            }

            if (arg.IndexOf("empower") >= 0)
            {
                return true;
            }

            return false;
        }

        private static bool UsesEitr(SkillDef skill)
        {
            if (skill.Op == "stats")
            {
                return false;
            }

            string arg = skill.Arg ?? string.Empty;
            if (arg.IndexOf("eitr") >= 0)
            {
                return true;
            }

            if (arg.IndexOf("sta") >= 0 || NoResource(skill))
            {
                return false;
            }

            if (GroveZones.Is(skill))
            {
                return false;
            }

            switch (skill.Op)
            {
                case "bolt":
                case "heal":
                case "healpet":
                case "hot":
                case "lifetap":
                case "dot":
                case "triad":
                case "sleep":
                case "charm":
                case "cleanse":
                case "shield":
                case "blink":
                case "recall":
                case "groundrecall":
                case "raise":
                case "totem":
                case "cocoon":
                case "explode":
                case "elite":
                case "fusion":
                case "decoy":
                case "bond":
                    return true;
                default:
                    return false;
            }
        }

        private static string ResourceLabel(SkillDef skill)
        {
            if (NoResource(skill))
            {
                if (skill.Op == "cannibalize")
                {
                    return skill.A.ToString("0") + " health";
                }

                if (IsTinyBones(skill))
                {
                    return TinyBonesHealth.ToString("0") + " health";
                }

                if ((skill.Arg ?? string.Empty).IndexOf("empower") >= 0)
                {
                    return "10% health";
                }

                return string.Empty;
            }

            float cost = ResourceCost(null, skill);
            string kind = UsesEitr(skill) ? "eitr" : "stamina";
            return cost.ToString("0") + " " + kind;
        }

        /// <summary>
        /// Flat innate class eitr for Wizard, Magician, Enchanter, and Necromancer.
        /// </summary>
        public const float MajorInnateEitr = 15f;

        /// <summary>
        /// Flat innate class eitr for the other eitr-casting classes: Cleric, Druid, Shaman, and Paladin.
        /// </summary>
        public const float MinorInnateEitr = 10f;

        /// <summary>
        /// Innate class eitr added on top of food and wisdom.
        /// Wizard, Magician, Enchanter, and Necromancer get 15. Cleric, Druid, Shaman, and Paladin get 10.
        /// The amount does not depend on level or on which spells are learned. Class stats and eitr auras cannot change it.
        /// </summary>
        /// <param name="classId">The class to measure.</param>
        /// <returns>15 for the four major caster classes, 10 for another eitr-casting class, or 0 when the class has no eitr spell.</returns>
        public static float InnateClassEitr(string classId)
        {
            if (!CastsWithEitr(classId))
            {
                return 0f;
            }

            if (classId == "wizard" || classId == "magician" || classId == "enchanter" || classId == "necromancer")
            {
                return MajorInnateEitr;
            }

            return MinorInnateEitr;
        }

        /// <summary>
        /// True when this class has any eitr spell in the catalog, learned or not.
        /// Those classes get a flat innate class eitr. Other classes keep stat and aura eitr.
        /// </summary>
        /// <param name="classId">The class to scan.</param>
        /// <returns>True when at least one row spends eitr.</returns>
        public static bool CastsWithEitr(string classId)
        {
            if (string.IsNullOrEmpty(classId))
            {
                return false;
            }

            List<SkillDef> skills = SkillCatalog.ForClass(classId);
            for (int i = 0; i < skills.Count; i++)
            {
                SkillDef skill = skills[i];
                if (skill == null || NoResource(skill) || !UsesEitr(skill))
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private static float ResourceCost(Player player, SkillDef skill)
        {
            if (PaladinCleave.Is(skill))
            {
                return PaladinCleave.StaminaCost(player);
            }

            if (skill != null && skill.ClassId == "necromancer" && skill.Button == "tap")
            {
                return 7f;
            }

            if (skill != null && skill.ClassId == "beastlord" && skill.Button == "lord")
            {
                return 50f;
            }

            if (skill != null && skill.Op == "menagerie")
            {
                return 50f;
            }

            // Crashing Leap costs a flat 50 stamina, past the formula's cap.
            if (CrashingLeap.Is(skill))
            {
                return CrashingLeap.StaminaCost;
            }

            if (SomerAssault.Is(skill))
            {
                return SomerAssault.StaminaCost(player);
            }

            // Summoning the Beastlord's wolf.
            if (WarderSummon(skill))
            {
                return 20f;
            }

            string op = skill.Op;
            float power = skill.A;
            float cost = 14f;
            if (op == "stun")
            {
                cost = 12f + (power * 3f);
            }
            else if (op == "slow")
            {
                float depth = power < 1f ? 1f - power : 0.35f;
                cost = 10f + (depth * 16f);
                if ((skill.Arg ?? string.Empty).IndexOf("area") >= 0)
                {
                    cost += 4f;
                }
            }
            else if (op == "heal" || op == "hot" || op == "healsplit" || op == "healpet")
            {
                cost = 8f + (power * 0.12f);
            }
            else if (op == "cleanse")
            {
                cost = 14f;
            }
            else if (op == "buff" || op == "shield" || op == "cocoon")
            {
                cost = power >= 8f ? 12f + (power * 0.15f) : 14f;
            }
            else if (op == "bolt" || op == "lifetap" || op == "burst" || op == "dot" || op == "triad" || op == "explode")
            {
                float basis = op == "dot" ? power * 2f : power;
                cost = 10f + (basis * 0.22f);
                if (op == "triad")
                {
                    cost *= 1.45f;
                }
            }
            else if (op == "leap")
            {
                cost = 18f + (skill.B * 0.15f);
            }
            else if (op == "pet" || op == "pet2" || op == "shaggy" || op == "leopard" || op == "crocodile")
            {
                cost = 14f + (power * 0.04f);
            }
            else if (op == "raise" || op == "recall")
            {
                cost = 22f;
            }
            else if (op == "charm" || op == "sleep")
            {
                cost = 18f;
            }
            else if (op == "blink")
            {
                cost = 12f;
            }
            else if (op == "assassinate" || op == "trueshot")
            {
                cost = 18f;
            }
            else if (op == "pickpocket")
            {
                cost = 12f;
            }

            if (cost < 8f)
            {
                cost = 8f;
            }

            if (cost > 40f)
            {
                cost = 40f;
            }

            // Spells above level 10 name their own eitr price in the catalog, past the formula's cap.
            if (skill.Eitr > 0f && UsesEitr(skill))
            {
                cost = skill.Eitr;
            }

            // The number on the skill is the number charged. A raw fraction was rounding up on the tooltip and still failing the cast.
            cost = Mathf.Round(cost);
            if (player != null && skill.Op == "bolt" && UsesEitr(skill))
            {
                cost = Mathf.Round(cost * EitrCut(player));
            }

            return cost;
        }

        // One elite row carries the old orb discount. A leftover vc_orb from the previous build still counts.
        private static float EitrCut(Player player)
        {
            if (Statuses.Has(player, "vc_orb"))
            {
                return 0.5f;
            }

            ClassStatus elite = Statuses.Find(player, "vc_elite");
            if (elite != null && elite.CostMul > 0f && elite.CostMul < 1f)
            {
                return elite.CostMul;
            }

            return 1f;
        }

        private static float CooldownOf(Player player, SkillDef skill)
        {
            if (BindWoundsSkill.Is(skill))
            {
                return 60f;
            }

            if (skill != null && skill.ClassId == "paladin")
            {
                int level = player != null ? Progress.GetLevel(player) : skill.Level;
                float span = skill.Level < 80 ? Mathf.Clamp01((level - skill.Level) / (float)(80 - skill.Level)) : 1f;
                // Specific healing and Resurrection cooldowns are final and do not also get the general increase.
                if (LayOnHands.Is(skill))
                {
                    return skill.C * 8f * Mathf.Lerp(1f, 0.8f, span);
                }
                if (LesserRestoration.Is(skill))
                {
                    return skill.C * 4f * Mathf.Lerp(1f, 0.8f, span);
                }
                if (skill.Op == "raise" && skill.Button == "raise")
                {
                    return Mathf.Lerp(600f, 480f, span);
                }

                float cd = BaseCooldownOf(player, skill);
                return cd > 0f ? cd * 1.5f : cd;
            }

            return BaseCooldownOf(player, skill);
        }

        private static float BaseCooldownOf(Player player, SkillDef skill)
        {
            if (RecklessAttack.Is(skill))
            {
                return RecklessAttack.Cooldown(player);
            }

            if (HolyWeapon.Is(skill))
            {
                return HolyWeapon.Cooldown(player, skill);
            }

            if (ChannelDivinityUndead.Is(skill))
            {
                return ChannelDivinityUndead.Cooldown(player, skill);
            }

            if (VampiricTouch.Is(skill))
            {
                return VampiricTouch.Cooldown(player);
            }

            if (RetaliateEffect.Is(skill))
            {
                return RetaliateEffect.Cooldown(player);
            }

            if (skill.ClassId == "warrior" && skill.Op == "wargong")
            {
                return WarriorKit.GongCooldown(player);
            }

            if (TurnUndead.Is(skill))
            {
                return TurnUndead.Cooldown(player);
            }

            string op = skill.Op;
            string arg = skill.Arg ?? string.Empty;
            if (op == "song" || op == "light")
            {
                return 0f;
            }

            if (op == "aria")
            {
                return Mathf.Max(20f, skill.A * 2.5f);
            }

            // 30s when learned, 5s less at each of levels 40, 50, and 60.
            if (op == "possess")
            {
                return 35f - (5f * (player != null ? Possession.Limit(player) : 1));
            }

            if (op == "painlink")
            {
                return PainDistribution.Cooldown(player != null ? Progress.GetLevel(player) : skill.Level);
            }

            // Recall takes 30 minutes when learned at 15, falling evenly to 5 minutes at level 80.
            if (op == "groundrecall")
            {
                int recallLevel = player != null ? Progress.GetLevel(player) : skill.Level;
                return 1800f - ((Mathf.Clamp(recallLevel, 15, 80) - 15f) / 65f) * 1500f;
            }

            if (op == "cannibalize")
            {
                return 12f;
            }

            if (CrashingLeap.Is(skill))
            {
                return CrashingLeap.Cooldown(player);
            }

            if (SomerAssault.Is(skill))
            {
                return SomerAssault.Cooldown(player);
            }

            if (op == "meditate" || op == "enccharm" || op == "encmasscharm")
            {
                return 0f;
            }

            if (op == "stun" && arg.IndexOf("song") >= 0)
            {
                return 10f;
            }

            float cd = skill.Button == "cloak" ? CloakCooldown(player, skill) : skill.C;
            if ((op == "lifetap" || op == "bolt" || op == "burst") && skill.A >= 45f)
            {
                float floor = 12f + ((skill.A - 40f) * 0.28f);
                if (cd < floor)
                {
                    cd = floor;
                }
            }

            if (op == "stun" && cd < 8f)
            {
                cd = 8f;
            }

            return cd;
        }

        /// <summary>
        /// Cloak starts at sixty seconds when it is learned and falls to the catalog cooldown at level 80.
        /// </summary>
        /// <param name="player">The rogue. Null uses the starting cooldown.</param>
        /// <param name="skill">The cloak row. Its catalog cooldown is the level 80 value.</param>
        /// <returns>The cooldown in seconds.</returns>
        private static float CloakCooldown(Player player, SkillDef skill)
        {
            const float start = 60f;
            float end = skill.C;
            if (player == null)
            {
                return start;
            }

            int level = Progress.GetLevel(player);
            int learned = skill.Level;
            if (learned < 1)
            {
                learned = 1;
            }

            if (level <= learned || learned >= 80)
            {
                return start;
            }

            if (level >= 80)
            {
                return end;
            }

            float span = (level - learned) / (float)(80 - learned);
            return Mathf.Lerp(start, end, span);
        }

        /// <summary>
        /// Pick Pocket chance. A fifth at Pick Pocket skill 0, rising evenly to certain at skill 100.
        /// </summary>
        /// <param name="player">The rogue. Null uses the starting chance.</param>
        /// <param name="skill">The pick pocket row. Its catalog chance is the starting value.</param>
        /// <returns>The chance, from 0 to 1.</returns>
        private static float PickChance(Player player, SkillDef skill)
        {
            float start = skill != null && skill.A > 0f ? skill.A : 0.2f;
            const float end = 1f;
            if (player == null)
            {
                return start;
            }

            return Mathf.Lerp(start, end, PickPocketSkill.Level(player) / 100f);
        }

        /// <summary>
        /// The player's vanilla Sneak skill as a fraction from 0 to 1.
        /// </summary>
        /// <param name="player">The player whose Sneak skill is read. Null reads as 0.</param>
        /// <returns>Sneak skill divided by 100, clamped to 0 through 1.</returns>
        private static float SneakFraction(Player player)
        {
            if (player == null || player.GetSkills() == null)
            {
                return 0f;
            }

            return Mathf.Clamp01(player.GetSkills().GetSkillLevel(Skills.SkillType.Sneak) / 100f);
        }

        private static void ShowBolt(Player player, Character target, SkillDef skill, string element)
        {
            if (ArrowSkill(skill) || element == "fire" || element == "frost" || element == "lightning" || element == "poison" || element == "spirit" || element == "arcane")
            {
                return;
            }

            string prefab = null;
            bool spin = false;
            if (UsesEitr(skill) && element == "pierce")
            {
                prefab = "ancientbarkspear_projectile";
            }
            else if (UsesEitr(skill) && element == "blunt" && skill.Button == "earthbolt")
            {
                prefab = "Stone";
                spin = true;
            }
            else if (UsesEitr(skill) && element == "blunt")
            {
                prefab = "staff_clusterbombstaff_splinter_projectile";
            }

            if (prefab == null)
            {
                return;
            }

            EffectVisuals.ShowShot(player.transform.position + (Vector3.up * 1.2f), target.transform.position + Vector3.up, prefab, spin);
        }

        private static float Reach(Player player, SkillDef skill)
        {
            if (MonkFlyingKick.Is(skill))
            {
                return MonkFlyingKick.Range(skill);
            }

            string arg = skill.Arg ?? string.Empty;
            if (MeleeWeaponSkill(skill))
            {
                return MeleeWeaponReach(player);
            }

            if (arg.IndexOf("shot") >= 0 || arg.IndexOf("bow") >= 0)
            {
                return BowReach;
            }

            if (skill.Op == "command")
            {
                return skill.B > 1f ? skill.B : SpellReach;
            }

            if (!UsesEitr(skill))
            {
                if (skill.Op == "slow" || skill.Op == "mark" || skill.Op == "root")
                {
                    return ShortReach;
                }

                if (skill.Op == "heal" || skill.Op == "hot" || skill.Op == "shield" || skill.Op == "bond" || skill.Op == "tether")
                {
                    return ShortReach;
                }

                if (skill.Op == "stun" && arg.IndexOf("song") >= 0)
                {
                    return ShortReach;
                }

                return TouchReach;
            }

            if (skill.Op == "heal" || skill.Op == "hot" || skill.Op == "shield" || skill.Op == "bond" || skill.Op == "painlink")
            {
                return AidReach;
            }

            if (skill.Op == "stun")
            {
                return ShortReach;
            }

            return SpellReach;
        }

        // Necromancer Lifetap: 50 * level/80 * blood magic/100.
        private static float LifeTapDamage(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 1;
            if (level < 1)
            {
                level = 1;
            }

            float blood = 0f;
            if (player != null && player.GetSkills() != null)
            {
                blood = Mathf.Clamp(player.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic), 0f, 100f) / 100f;
            }

            return 50f * (level / 80f) * blood;
        }

        private static float HitAmount(Player player, SkillDef skill, float amount)
        {
            if (skill != null && skill.ClassId == "necromancer" && skill.Button == "tap")
            {
                return LifeTapDamage(player);
            }

            if (!UsesEitr(skill) && IsPhysicalElement(ElementOf(player, skill)))
            {
                return PhysicalDrain(player, skill, amount) * MonkFists.Strike(player, skill);
            }

            float hit = SpellAmount(player, amount) * ElementalSkill.For(player, skill) * DivinitySkill.ClericSpellFactor(player, skill);
            if (skill != null && skill.ClassId == "enchanter")
            {
                hit = hit / SkillMath.Growth(player) * EnchanterKit.PowerScale(player);
            }

            return hit;
        }

        /// <summary>
        /// Physical hits use strength. A drain or a dot also picks up the class spell bonus.
        /// </summary>
        /// <param name="player">The character dealing the hit.</param>
        /// <param name="skill">The skill being measured.</param>
        /// <param name="amount">The catalog number.</param>
        /// <returns>The hit after strength, and spell power when this row is a drain or a dot.</returns>
        private static float PhysicalDrain(Player player, SkillDef skill, float amount)
        {
            float physical = PhysicalAmount(player, amount);
            if (skill != null && (skill.Op == "lifetap" || skill.Op == "dot"))
            {
                physical *= 1f + SkillMath.Stat(player, "spell");
            }

            return physical;
        }

        private static float PhysicalAmount(Player player, float amount)
        {
            float knuckles = player != null ? BloodyKnuckles.Bonus(player) : 0f;
            float savage = player != null ? BloodSavage.Bonus(player) : 0f;
            return amount * SkillMath.Power(player) * SkillMath.Growth(player) * (1f + (Progress.AttributePoints(player, "str") * 0.003f)) * (1f + knuckles) * (1f + savage);
        }

        private static bool IsPhysicalElement(string element)
        {
            return element == "blunt" || element == "slash" || element == "pierce";
        }

        /// <summary>
        /// True for the undead faction and the named undead bosses that use another faction.
        /// </summary>
        /// <param name="character">The creature being hit.</param>
        /// <returns>True when undead bonuses should apply.</returns>
        public static bool IsUndead(Character character)
        {
            if (character == null)
            {
                return false;
            }

            if (character.GetFaction() == Character.Faction.Undead)
            {
                return true;
            }

            string name = character.gameObject.name.ToLowerInvariant();
            // Ashlands Charred creatures use the Demon faction, including the variants summoned by bosses.
            return name.StartsWith("charred_", System.StringComparison.Ordinal) || name.IndexOf("skeleton") >= 0 || name.IndexOf("draugr") >= 0 || name.IndexOf("wraith") >= 0 || name.IndexOf("ghost") >= 0 || name.IndexOf("bonemass") >= 0;
        }

        private static List<SkillDef> Choices(Player player, string button)
        {
            List<SkillDef> list = new List<SkillDef>();
            HashSet<string> seen = new HashSet<string>();
            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            string classId = ClassSave.GetClassId(player);
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                if (skill.ClassId != classId || skill.Button != button || !SkillMath.Unlocked(player, skill))
                {
                    continue;
                }

                string key = skill.Op + ":" + PrefabOf(skill.Arg) + ":" + FormOf(skill.Arg);
                if (seen.Contains(key))
                {
                    continue;
                }

                seen.Add(key);
                list.Add(SkillMath.Effective(player, skill));
            }

            return list;
        }

        private static float SpellAmount(Player player, float amount)
        {
            return amount * SkillMath.Power(player) * SkillMath.Growth(player) * (1f + SkillMath.Stat(player, "spell")) * MagicPoints(player) * NatureSkill.Factor(player);
        }

        /// <summary>
        /// Intelligence on a magic hit or a heal. One rate for both, so a point does not count twice.
        /// </summary>
        /// <param name="player">The caster. Null is no bonus.</param>
        /// <returns>1 at zero intelligence, then 0.3% more per point.</returns>
        private static float MagicPoints(Player player)
        {
            if (player == null)
            {
                return 1f;
            }

            return 1f + (Progress.AttributePoints(player, "int") * 0.003f);
        }

        private static float HealPower(Player player)
        {
            return 1f + SkillMath.Stat(player, "healPower");
        }

        private static float HealFactor(Player player)
        {
            return HealPower(player) * MagicPoints(player);
        }

        private static float HealAmount(Player player, float amount)
        {
            return amount * SkillMath.Power(player) * SkillMath.Growth(player) * HealFactor(player) * NatureSkill.Factor(player);
        }

        private static float PetAmount(Player player, float amount)
        {
            return amount * SkillMath.Power(player) * (1f + (Progress.AttributePoints(player, "cha") * 0.003f));
        }

        private static string ElementOf(Player player, SkillDef skill)
        {
            string arg = skill.Arg ?? string.Empty;
            if (arg.IndexOf("swap") >= 0)
            {
                string last;
                boltElement.TryGetValue(player.GetPlayerID(), out last);
                string next = last == "fire" ? "frost" : "fire";
                boltElement[player.GetPlayerID()] = next;
                return next;
            }

            string[] parts = arg.Split(':');
            for (int i = 0; i < parts.Length; i++)
            {
                if (IsElement(parts[i]))
                {
                    return parts[i];
                }
            }

            return "blunt";
        }

        private static bool IsElement(string value)
        {
            return value == "blunt" || value == "slash" || value == "pierce" || value == "fire" || value == "frost" || value == "lightning" || value == "poison" || value == "spirit" || value == "arcane";
        }

        private static string LookOf(SkillDef skill)
        {
            if (skill == null || skill.ClassId != "magician" || skill.Op != "pet")
            {
                return string.Empty;
            }

            if (skill.Button == "air" || skill.Button == "water" || skill.Button == "fire" || skill.Button == "earth" || skill.Button == "gair" || skill.Button == "gwater" || skill.Button == "gfire" || skill.Button == "gearth")
            {
                return skill.Button;
            }

            return string.Empty;
        }

        private static string PrefabOf(string arg)
        {
            if (string.IsNullOrEmpty(arg))
            {
                return "Wolf";
            }

            string first = arg.Split(':')[0];
            if (IsElement(first) || first == "sta" || first == "eitr" || first == "bleed")
            {
                return "Wolf";
            }

            return first;
        }

        private static string FormOf(string arg)
        {
            if (string.IsNullOrEmpty(arg))
            {
                return string.Empty;
            }

            return arg.Split(':')[0];
        }

        private struct Aim
        {
            public Character Target;
            public bool TooFar;
        }

        /// <summary>
        /// Locks a hostile skill onto the foe under the crosshair, or says why it missed.
        /// </summary>
        /// <param name="player">The player casting.</param>
        /// <param name="skill">The skill being aimed.</param>
        /// <param name="target">The foe in reach, when the cast can land.</param>
        /// <param name="silent">True to suppress the missing-target message for an attack that can miss.</param>
        /// <returns>True when a foe is close enough to hit.</returns>
        private static bool Acquire(Player player, SkillDef skill, out Character target, bool silent = false)
        {
            Aim aim = FoeAim(player, Reach(player, skill));
            if (aim.Target != null && !aim.TooFar)
            {
                target = aim.Target;
                return true;
            }

            target = null;
            if (silent)
            {
                return false;
            }

            EffectVisuals.Say(player, aim.TooFar ? "Target too far." : "No target.");
            return false;
        }

        private struct HeldAim
        {
            public Aim Value;
            public float Until;
        }

        /// <summary>
        /// The bar tint reuses one aim for a quarter second. A cast still aims fresh.
        /// </summary>
        private static Aim BarAim(Player player, float range)
        {
            int key = AimKey(player, range);
            HeldAim held;
            if (barAim.TryGetValue(key, out held) && Time.time < held.Until)
            {
                return held.Value;
            }

            Aim aim = FoeAim(player, range);
            held.Value = aim;
            held.Until = Time.time + 0.25f;
            barAim[key] = held;
            if (barAim.Count > 24)
            {
                barAim.Clear();
                barAim[key] = held;
            }

            return aim;
        }

        private static int AimKey(Player player, float range)
        {
            int id = player != null ? player.GetInstanceID() : 0;
            return (id * 397) ^ (int)(range * 10f);
        }

        private static Aim FoeAim(Player player, float range)
        {
            if (foeFrame != Time.frameCount)
            {
                foeCache.Clear();
                foeFrame = Time.frameCount;
            }

            int key = AimKey(player, range);
            Aim cached;
            if (foeCache.TryGetValue(key, out cached))
            {
                return cached;
            }

            Aim aim = AimFoe(player, range);
            foeCache[key] = aim;
            return aim;
        }

        private static Aim AimFoe(Player player, float range)
        {
            Aim aim = new Aim();
            if (player == null)
            {
                return aim;
            }

            float dist = Mathf.Max(range + 12f, 20f);
            RaycastHit[] hits = Physics.SphereCastAll(player.GetEyePoint(), 0.35f, player.GetLookDir(), dist);
            System.Array.Sort(hits, delegate (RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            });
            Character foe = null;
            float foeDist = 0f;
            float wall = -1f;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || hit.collider.isTrigger)
                {
                    continue;
                }

                Character character = hit.collider.GetComponentInParent<Character>();
                if (character != null)
                {
                    if (character == player || character.IsDead() || IsFriendly(player, character))
                    {
                        continue;
                    }

                    foe = character;
                    foeDist = hit.distance;
                    break;
                }

                if (IgnoredSolid(hit, player) || hit.collider.transform.IsChildOf(player.transform))
                {
                    continue;
                }

                if (wall < 0f)
                {
                    wall = hit.distance;
                }
            }

            if (foe == null || (wall >= 0f && wall + 1.25f < foeDist))
            {
                return aim;
            }

            float body = Vector3.Distance(player.transform.position, foe.transform.position);
            aim.Target = foe;
            aim.TooFar = foeDist > range || body > range + 2.25f;
            return aim;
        }

        // A touch takes the foe under the crosshair when it is within arm's reach, and otherwise the foe most
        // squarely in front of the caster, so a small or low creature is not missed by the crosshair.
        private static Character TouchTarget(Player player, float reach)
        {
            if (player == null)
            {
                return null;
            }

            Vector3 body = player.GetCenterPoint();
            Character aimed = FoeAim(player, reach).Target;
            if (aimed != null && TouchGap(body, aimed) <= reach)
            {
                return aimed;
            }

            Vector3 forward = player.GetLookDir();
            forward.y = 0f;
            forward.Normalize();
            Character best = null;
            float bestScore = float.MinValue;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == player || foe.IsDead() || IsFriendly(player, foe))
                {
                    continue;
                }

                float gap = TouchGap(body, foe);
                if (gap > reach)
                {
                    continue;
                }

                Vector3 way = foe.GetCenterPoint() - body;
                way.y = 0f;
                float facing = way.magnitude > 0.5f ? Vector3.Dot(forward, way.normalized) : 1f;
                float score = facing - (gap * 0.1f);
                if (facing < 0.5f || score <= bestScore || WallBetween(player, foe))
                {
                    continue;
                }

                best = foe;
                bestScore = score;
            }

            return best;
        }

        private static float TouchGap(Vector3 body, Character foe)
        {
            CapsuleCollider capsule = foe.GetCollider();
            return Vector3.Distance(body, capsule != null ? capsule.ClosestPoint(body) : foe.GetCenterPoint());
        }

        private static bool WallBetween(Player player, Character foe)
        {
            Vector3 eye = player.GetEyePoint();
            Vector3 way = foe.GetCenterPoint() - eye;
            RaycastHit[] hits = Physics.RaycastAll(eye, way.normalized, way.magnitude);
            for (int i = 0; i < hits.Length; i++)
            {
                if (!IgnoredSolid(hits[i], player) && !hits[i].collider.transform.IsChildOf(player.transform)
                    && hits[i].collider.GetComponentInParent<Character>() == null)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IgnoredSolid(RaycastHit hit, Player player)
        {
            if (hit.collider == null || hit.collider.isTrigger)
            {
                return true;
            }

            if (hit.collider.GetComponent<Heightmap>() != null || hit.collider is TerrainCollider)
            {
                return true;
            }

            if (hit.collider.GetComponentInParent<Player>() == player)
            {
                return true;
            }

            string name = hit.collider.name;
            if (string.IsNullOrEmpty(name) && hit.collider.gameObject != null)
            {
                name = hit.collider.gameObject.name;
            }

            return name != null && name.ToLowerInvariant().Contains("water");
        }

        /// <summary>
        /// The creature under this player's crosshair within range, or null when none is.
        /// </summary>
        /// <param name="player">The player looking.</param>
        /// <param name="range">How far the look reaches, in meters.</param>
        /// <returns>The looked-at creature, or null.</returns>
        internal static Character LookedCharacter(Player player, float range)
        {
            return player == null ? null : Look(player, range);
        }

        private static Character Look(Player player, float range)
        {
            if (lookFrame != Time.frameCount)
            {
                lookCache.Clear();
                lookFrame = Time.frameCount;
            }

            int key = AimKey(player, range);
            Character cached;
            if (lookCache.TryGetValue(key, out cached))
            {
                return cached;
            }

            RaycastHit[] hits = Physics.SphereCastAll(player.GetEyePoint(), 0.4f, player.GetLookDir(), range);
            Character best = null;
            float bestDist = range;
            for (int i = 0; i < hits.Length; i++)
            {
                Character character = hits[i].collider.GetComponentInParent<Character>();
                if (character == null || character == player || character.IsDead())
                {
                    continue;
                }

                float body = Vector3.Distance(player.transform.position, character.transform.position);
                if (hits[i].distance > range || body > range + 2.25f)
                {
                    continue;
                }

                if (hits[i].distance < bestDist)
                {
                    best = character;
                    bestDist = hits[i].distance;
                }
            }

            lookCache[key] = best;
            return best;
        }

        internal static void EachEnemy(Vector3 pos, float radius, Player owner, System.Action<Character> action)
        {
            Character[] all = Object.FindObjectsOfType<Character>();
            for (int i = 0; i < all.Length; i++)
            {
                Character character = all[i];
                if (character == null || character.IsDead() || IsFriendly(owner, character))
                {
                    continue;
                }

                if (Vector3.Distance(pos, character.transform.position) <= radius)
                {
                    action(character);
                }
            }
        }

        private static void EachPlayer(Vector3 pos, float radius, System.Action<Player> action)
        {
            if (GameRefs.Players == null)
            {
                return;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player != null && !player.IsDead() && Vector3.Distance(pos, player.transform.position) <= radius)
                {
                    action(player);
                }
            }
        }

        private static void PulseHeal(Vector3 pos, float amount, Player except)
        {
            EachPlayer(pos, 8f, delegate (Player ally)
            {
                if (ally != except)
                {
                    ally.Heal(amount, true);
                }
            });
        }

        private static Player NearestPlayer(Player from, Player except, float range)
        {
            Player best = null;
            float bestDist = range;
            if (GameRefs.Players == null)
            {
                return null;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player == null || player == except || player.IsDead())
                {
                    continue;
                }

                float dist = Vector3.Distance(from.transform.position, player.transform.position);
                if (dist < bestDist)
                {
                    best = player;
                    bestDist = dist;
                }
            }

            return best;
        }

        private static void PickPocket(Player player, SkillDef skill)
        {
            Aim aim = FoeAim(player, Reach(player, skill));
            if (aim.Target == null || aim.TooFar)
            {
                EffectVisuals.Say(player, aim.TooFar ? "Too far away to steal." : "No one near enough to steal from.");
                return;
            }

            Character target = aim.Target;
            if (!(target is Humanoid) || target.IsPlayer() || IsFriendly(player, target))
            {
                EffectVisuals.Say(player, "There is nothing on that one you can steal.");
                return;
            }

            int tier = Experience.TierOf(target);
            int stars = target.GetLevel();
            if (stars < 1)
            {
                stars = 1;
            }

            if (!PocketOpen(target))
            {
                EffectVisuals.Say(player, "Nothing left to steal.");
                return;
            }

            float chance = PickChance(player, skill);
            PickPocketSkill.Raise(player);
            if (UnityEngine.Random.value >= chance)
            {
                MissPocket(player, target, tier, stars);
                Accept();
                return;
            }

            PocketFind found = RollPocket(target, tier, stars);
            if (!GiveItem(player, found.Prefab, found.Count))
            {
                EffectVisuals.Say(player, "You have no room to carry the take.");
                return;
            }

            RememberPurse(target, 0);
            SkillAudit.Detail(found.Prefab + " x" + found.Count + " tier " + tier + " stars " + stars);
            EffectVisuals.Say(player, found.Said);
            Accept();
        }

        private static void MissPocket(Player player, Character target, int tier, int stars)
        {
            bool hidden = Statuses.Has(player, "vc_stealth");
            if (hidden)
            {
                Statuses.Clear(player, "vc_stealth");
                Alert(target, player);
            }

            bool drawn = InFight(player) && UnityEngine.Random.value < 0.5f;
            if (drawn)
            {
                Alert(target, player);
                EachEnemy(player.transform.position, 10f, player, delegate (Character foe)
                {
                    if (foe != target)
                    {
                        Alert(foe, player);
                    }
                });
            }

            if (hidden)
            {
                EffectVisuals.Say(player, "You are caught.");
            }
            else if (drawn)
            {
                EffectVisuals.Say(player, "You are caught, and they turn on you.");
            }
            else
            {
                EffectVisuals.Say(player, "You come away with nothing.");
            }

            SkillAudit.Detail((hidden ? "seen" : "miss") + (drawn ? " aggro" : "") + " tier " + tier + " stars " + stars);
        }

        private static void Alert(Character foe, Player player)
        {
            if (foe == null)
            {
                return;
            }

            BaseAI ai = foe.GetComponent<BaseAI>();
            if (ai == null)
            {
                return;
            }

            ai.SetAggravated(true, BaseAI.AggravatedReason.Damage);
            MonsterAI monster = ai as MonsterAI;
            if (monster != null)
            {
                PointAt(monster, player);
            }
        }

        private struct PocketFind
        {
            public string Prefab;
            public string Said;
            public int Count;
            public int Cost;
        }

        private class PocketRow
        {
            public string Prefab;
            public string Label;
            public int Min;
            public int Max;
            public float Chance;
            public bool ScaleAmount;
            public float Weight;
        }

        // One handful. A surtling core still fits. A chest, an egg, a bar, or a piece of ore does not.
        private const float PocketWeight = 5f;

        private static List<PocketRow>[] biomePockets;
        private static bool pocketsReady;

        private static PocketFind RollPocket(Character target, int tier, int stars)
        {
            EnsurePockets();
            List<PocketRow> rows = biomePockets != null && tier >= 1 && tier <= 8 ? biomePockets[tier] : null;
            HashSet<string> own = OwnDrops(target);
            if (rows == null || rows.Count == 0)
            {
                return NamedTake("Stone", 1);
            }

            float rareWant = Mathf.Lerp(0.15f, 0.85f, (Mathf.Clamp(tier, 1, 8) - 1) / 7f);
            rareWant += (stars - 1) * 0.08f;
            if (rareWant > 0.95f)
            {
                rareWant = 0.95f;
            }

            float total = 0f;
            float[] weights = new float[rows.Count];
            for (int i = 0; i < rows.Count; i++)
            {
                PocketRow row = rows[i];
                float common = Mathf.Max(0.05f, row.Chance);
                float rare = Mathf.Max(0.05f, 1f - row.Chance);
                float weight = Mathf.Lerp(common, rare, rareWant);
                if (own.Contains(row.Prefab))
                {
                    weight *= 4f;
                }

                weights[i] = weight;
                total += weight;
            }

            float roll = UnityEngine.Random.value * total;
            int pick = rows.Count - 1;
            for (int i = 0; i < rows.Count; i++)
            {
                roll -= weights[i];
                if (roll <= 0f)
                {
                    pick = i;
                    break;
                }
            }

            PocketRow chosen = rows[pick];
            int min = chosen.Min < 1 ? 1 : chosen.Min;
            int max = chosen.Max < min ? min : chosen.Max;
            if (chosen.ScaleAmount)
            {
                max *= stars < 1 ? 1 : stars;
            }

            int cap = chosen.Weight > 0f ? (int)(PocketWeight / chosen.Weight) : max;
            if (cap < 1)
            {
                cap = 1;
            }

            if (max > cap)
            {
                max = cap;
            }

            if (min > max)
            {
                min = max;
            }

            PocketFind found = NamedTake(chosen.Prefab, UnityEngine.Random.Range(min, max + 1));
            if (!string.IsNullOrEmpty(chosen.Label))
            {
                found.Said = StolenLine(chosen.Label, found.Count);
            }

            return found;
        }

        private static void EnsurePockets()
        {
            if (pocketsReady || ZNetScene.instance == null || ZNetScene.instance.m_prefabs == null)
            {
                return;
            }

            biomePockets = new List<PocketRow>[9];
            for (int tier = 1; tier <= 8; tier++)
            {
                biomePockets[tier] = new List<PocketRow>();
            }

            List<GameObject> prefabs = ZNetScene.instance.m_prefabs;
            for (int i = 0; i < prefabs.Count; i++)
            {
                GameObject body = prefabs[i];
                if (body == null)
                {
                    continue;
                }

                Character creature = body.GetComponent<Character>();
                CharacterDrop drops = body.GetComponent<CharacterDrop>();
                int tier;
                if (creature == null || drops == null || drops.m_drops == null || !Experience.TryTier(creature, out tier))
                {
                    continue;
                }

                for (int d = 0; d < drops.m_drops.Count; d++)
                {
                    CharacterDrop.Drop drop = drops.m_drops[d];
                    if (drop == null || drop.m_prefab == null || drop.m_onePerPlayer)
                    {
                        continue;
                    }

                    string name = drop.m_prefab.name;
                    if (name.IndexOf("Trophy") >= 0)
                    {
                        continue;
                    }

                    float weight;
                    if (!Pocketable(drop.m_prefab, out weight))
                    {
                        continue;
                    }

                    PocketRow row = FindRow(biomePockets[tier], name);
                    float chance = drop.m_chance <= 0f ? 1f : drop.m_chance;
                    if (row == null)
                    {
                        row = new PocketRow();
                        row.Prefab = name;
                        row.Label = ItemLabel(drop.m_prefab);
                        row.Min = drop.m_amountMin;
                        row.Max = drop.m_amountMax;
                        row.Chance = chance;
                        row.ScaleAmount = drop.m_levelMultiplier && !drop.m_levelMultiplierNotAmount;
                        row.Weight = weight;
                        biomePockets[tier].Add(row);
                        continue;
                    }

                    if (chance > row.Chance)
                    {
                        row.Chance = chance;
                    }

                    if (drop.m_amountMin < row.Min)
                    {
                        row.Min = drop.m_amountMin;
                    }

                    if (drop.m_amountMax > row.Max)
                    {
                        row.Max = drop.m_amountMax;
                    }

                    if (drop.m_levelMultiplier && !drop.m_levelMultiplierNotAmount)
                    {
                        row.ScaleAmount = true;
                    }
                }
            }

            pocketsReady = true;
        }

        private static PocketRow FindRow(List<PocketRow> rows, string name)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Prefab == name)
                {
                    return rows[i];
                }
            }

            return null;
        }

        private static HashSet<string> OwnDrops(Character target)
        {
            HashSet<string> names = new HashSet<string>();
            if (target == null)
            {
                return names;
            }

            CharacterDrop drops = target.GetComponent<CharacterDrop>();
            if (drops == null || drops.m_drops == null)
            {
                return names;
            }

            for (int i = 0; i < drops.m_drops.Count; i++)
            {
                CharacterDrop.Drop drop = drops.m_drops[i];
                if (drop == null || drop.m_prefab == null || drop.m_onePerPlayer || drop.m_prefab.name.IndexOf("Trophy") >= 0 || !Pocketable(drop.m_prefab, out _))
                {
                    continue;
                }

                names.Add(drop.m_prefab.name);
            }

            return names;
        }

        // Quest pieces, anything that will not teleport, and a piece heavier than one handful stay out.
        private static bool Pocketable(GameObject prefab, out float weight)
        {
            weight = 0f;
            if (prefab == null)
            {
                return false;
            }

            ItemDrop item = prefab.GetComponent<ItemDrop>();
            if (item == null || item.m_itemData == null || item.m_itemData.m_shared == null)
            {
                return false;
            }

            ItemDrop.ItemData.SharedData shared = item.m_itemData.m_shared;
            if (shared.m_questItem || !shared.m_teleportable || shared.m_weight > PocketWeight)
            {
                return false;
            }

            weight = shared.m_weight;
            return true;
        }

        private static string ItemLabel(GameObject prefab)
        {
            if (prefab == null)
            {
                return "something";
            }

            ItemDrop item = prefab.GetComponent<ItemDrop>();
            if (item != null && item.m_itemData != null && item.m_itemData.m_shared != null && Localization.instance != null)
            {
                string label = Localization.instance.Localize(item.m_itemData.m_shared.m_name);
                if (!string.IsNullOrEmpty(label))
                {
                    return label;
                }
            }

            return prefab.name;
        }

        private static string StolenLine(string name, int count)
        {
            if (count <= 1)
            {
                return "You've stolen " + name + ".";
            }

            return "You've stolen " + count + " " + name + ".";
        }

        private static PocketFind NamedTake(string prefab, int count)
        {
            if (count < 1)
            {
                count = 1;
            }

            PocketFind found = new PocketFind();
            found.Prefab = prefab;
            found.Count = count;
            found.Said = StolenLine(prefab, count);
            return found;
        }

        private static bool GiveItem(Player player, string name, int amount)
        {
            if (player == null || amount <= 0 || string.IsNullOrEmpty(name) || ObjectDB.instance == null)
            {
                return false;
            }

            GameObject prefab = ObjectDB.instance.GetItemPrefab(name);
            if (prefab == null || player.GetInventory() == null)
            {
                return false;
            }

            return player.GetInventory().AddItem(prefab, amount);
        }

        private static readonly Dictionary<ZDOID, int> purses = new Dictionary<ZDOID, int>();
        private static readonly Dictionary<int, int> localPurses = new Dictionary<int, int>();

        private static bool PocketOpen(Character target)
        {
            ZDOID id = PurseId(target);
            if (!id.IsNone() && purses.ContainsKey(id))
            {
                return false;
            }

            if (id.IsNone() && localPurses.ContainsKey(target.GetInstanceID()))
            {
                return false;
            }

            ZDO zdo = ZdoOf(target);
            if (zdo != null && zdo.GetInt("vc_pocket", -1) >= 0)
            {
                RememberPurse(target, 0);
                return false;
            }

            return true;
        }

        private static void RememberPurse(Character target, int left)
        {
            if (left < 0)
            {
                left = 0;
            }

            ZDOID id = PurseId(target);
            if (!id.IsNone())
            {
                purses[id] = left;
            }
            else
            {
                localPurses[target.GetInstanceID()] = left;
            }

            ZDO zdo = ZdoOf(target);
            if (zdo != null)
            {
                zdo.Set("vc_pocket", left);
            }
        }

        private static ZDOID PurseId(Character target)
        {
            ZDO zdo = ZdoOf(target);
            return zdo != null ? zdo.m_uid : ZDOID.None;
        }

        private static ZDO ZdoOf(Character target)
        {
            if (target == null)
            {
                return null;
            }

            ZNetView view = target.GetComponent<ZNetView>();
            return view != null && view.IsValid() ? view.GetZDO() : null;
        }

        /// <summary>
        /// True when this player is swinging or a foe already has them as a target.
        /// Cloak is the approach, so it stays shut once a fight has started.
        /// </summary>
        /// <param name="player">The player trying to cloak.</param>
        /// <returns>True when a fight is already underway.</returns>
        private static bool InFight(Player player)
        {
            if (player.InAttack())
            {
                return true;
            }

            Character[] all = Object.FindObjectsOfType<Character>();
            for (int i = 0; i < all.Length; i++)
            {
                Character character = all[i];
                if (character == null || character == player || character.IsDead() || IsFriendly(player, character))
                {
                    continue;
                }

                BaseAI ai = character.GetComponent<BaseAI>();
                if (ai != null && ai.GetTargetCreature() == player)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// True when the character is an ally, a tamed creature, or otherwise friendly to this player.
        /// </summary>
        /// <param name="owner">The player whose side is checked.</param>
        /// <param name="character">The creature to test.</param>
        /// <returns>True when that creature is friendly.</returns>
        public static bool FriendlyTo(Player owner, Character character)
        {
            return IsFriendly(owner, character);
        }

        private static bool IsFriendly(Player owner, Character character)
        {
            if (character == null)
            {
                return true;
            }

            if (character is Player)
            {
                return true;
            }

            if (character.IsTamed())
            {
                return true;
            }

            return character.GetFaction() == Character.Faction.Players;
        }

        private struct Nock
        {
            public long PlayerId;
            public float Pierce;
            public float VolleyPierce;
            public float Poison;
            public float Fire;
            public bool Blunt;
            public string Fx;
            public float SnareFactor;
            public float SnareSeconds;
            public float RootFactor;
            public float RootSeconds;
            public float StunSeconds;
            public float Crit;
            public float Mark;
            public bool Splash;
            public bool Volley;
            public bool Double;
            public bool Ricochet;
            public bool MarkLine;
            public int SeekCount;
            public bool Special;
            public SkillDef Skill;
            public string Button;
            public string Label;
        }

        /// <summary>
        /// Combines every primed shot stacked on a player's next arrow into one nock.
        /// Pierce bonuses add, crit multipliers multiply, and poison, fire, snare, root, stun, mark, splash, Volley, Concuss blunt, and Shared Quarry seeking are all kept.
        /// </summary>
        /// <param name="parts">The primed shots stacked on the next arrow, one entry per skill button.</param>
        /// <returns>One nock carrying every stacked effect.</returns>
        private static Nock MergeNocks(List<Nock> parts)
        {
            Nock merged = parts[0];
            if (parts.Count == 1)
            {
                if (merged.Volley)
                {
                    merged.VolleyPierce = merged.Pierce;
                    merged.Pierce = 0f;
                }

                merged.Fx = merged.Button;
                return merged;
            }

            merged.Pierce = 0f;
            merged.VolleyPierce = 0f;
            merged.Poison = 0f;
            merged.Fire = 0f;
            merged.Blunt = false;
            merged.SnareSeconds = 0f;
            merged.SnareFactor = 0f;
            merged.RootSeconds = 0f;
            merged.RootFactor = 0f;
            merged.StunSeconds = 0f;
            merged.Crit = 0f;
            merged.Mark = 0f;
            merged.Splash = false;
            merged.Volley = false;
            merged.Double = false;
            merged.Ricochet = false;
            merged.MarkLine = false;
            merged.SeekCount = 0;
            List<string> labels = new List<string>();
            List<string> buttons = new List<string>();
            for (int i = 0; i < parts.Count; i++)
            {
                Nock part = parts[i];
                if (part.Volley)
                {
                    merged.Volley = true;
                    merged.VolleyPierce += part.Pierce;
                }
                else
                {
                    merged.Pierce += part.Pierce;
                }

                merged.Poison += part.Poison;
                merged.Fire += part.Fire;
                merged.Blunt = merged.Blunt || part.Blunt;
                if (part.SnareSeconds > 0f)
                {
                    merged.SnareFactor = merged.SnareSeconds > 0f ? Mathf.Min(merged.SnareFactor, part.SnareFactor) : part.SnareFactor;
                    merged.SnareSeconds = Mathf.Max(merged.SnareSeconds, part.SnareSeconds);
                }

                if (part.RootSeconds > 0f)
                {
                    merged.RootFactor = merged.RootSeconds > 0f ? Mathf.Min(merged.RootFactor, part.RootFactor) : part.RootFactor;
                    merged.RootSeconds = Mathf.Max(merged.RootSeconds, part.RootSeconds);
                }

                merged.StunSeconds = Mathf.Max(merged.StunSeconds, part.StunSeconds);
                if (part.Crit > 1f)
                {
                    merged.Crit = merged.Crit > 1f ? merged.Crit * part.Crit : part.Crit;
                }

                if (part.Mark > 0f)
                {
                    merged.Mark += part.Mark;
                    merged.Skill = part.Skill;
                }

                merged.Splash = merged.Splash || part.Splash;
                merged.Double = merged.Double || part.Double;
                merged.Ricochet = merged.Ricochet || part.Ricochet;
                merged.MarkLine = merged.MarkLine || part.MarkLine;
                merged.SeekCount = Mathf.Max(merged.SeekCount, part.SeekCount);
                labels.Add(part.Label);
                buttons.Add(part.Button);
            }

            merged.Label = string.Join(" + ", labels.ToArray());
            merged.Fx = string.Join(",", buttons.ToArray());
            merged.Special = merged.Splash || merged.Volley || merged.SeekCount > 0 || merged.RootSeconds > 0f || merged.StunSeconds > 0f || merged.Mark > 0f || merged.Poison > 0f || merged.Fire > 0f || merged.Blunt || merged.SnareSeconds > 0f || !string.IsNullOrEmpty(merged.Fx);
            return merged;
        }

        /// <summary>
        /// Tells whether a Ranger shot with the given button id is stacked on this player's next arrow.
        /// </summary>
        /// <param name="player">The player whose primed arrow is checked. Null has nothing primed.</param>
        /// <param name="button">The skill button id, such as shot for Aimed Shot.</param>
        /// <returns>True when that shot is one of the primed shots on the next arrow.</returns>
        public static bool NockHas(Player player, string button)
        {
            List<Nock> parts;
            if (player == null || string.IsNullOrEmpty(button) || !nocks.TryGetValue(player.GetPlayerID(), out parts))
            {
                return false;
            }

            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].Button == button)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Writes a primed arrow's damage onto the hit the bow projectile copies.
        /// </summary>
        /// <param name="player">The player who fired. Other characters are ignored.</param>
        /// <param name="weapon">The weapon that fired. Only a bow consumes the prime.</param>
        /// <param name="hitData">The hit copied onto the projectile.</param>
        public static void BakeArrow(Player player, ItemDrop.ItemData weapon, HitData hitData)
        {
            hasBaking = false;
            if (player == null || hitData == null || !IsBowWeapon(weapon))
            {
                return;
            }

            List<Nock> parts;
            if (!nocks.TryGetValue(player.GetPlayerID(), out parts) || parts.Count == 0)
            {
                return;
            }

            Nock nock = MergeNocks(parts);
            nocks.Remove(player.GetPlayerID());
            Statuses.Clear(player, "vc_nock");
            HitData.DamageTypes types = hitData.m_damage;
            types.m_pierce += nock.Pierce + (nock.Volley ? nock.VolleyPierce / 3f : nock.VolleyPierce);
            hitData.m_damage = types;
            if (nock.Crit > 1f)
            {
                hitData.ApplyModifier(nock.Crit);
            }

            if (nock.Special)
            {
                baking = nock;
                hasBaking = true;
            }
        }

        /// <summary>
        /// Keeps root, stun, splash, mark, and Volley follow-up arrows on this arrow until it lands.
        /// </summary>
        /// <param name="projectile">The projectile that was just fired.</param>
        /// <param name="owner">The player who fired the arrow.</param>
        /// <param name="velocity">The initial velocity of the arrow.</param>
        /// <param name="hitNoise">The impact noise of the arrow.</param>
        /// <param name="hitData">The hit copied onto the arrow.</param>
        /// <param name="item">The bow item that fired.</param>
        /// <param name="ammo">The arrow item that was fired.</param>
        public static void TagArrow(Projectile projectile, Player owner, Vector3 velocity, float hitNoise, HitData hitData, ItemDrop.ItemData item, ItemDrop.ItemData ammo)
        {
            if (!hasBaking || projectile == null)
            {
                hasBaking = false;
                return;
            }

            Nock nock = baking;
            hasBaking = false;
            if (nock.Blunt)
            {
                MakeBlunt(projectile, hitData);
            }

            // Store the primed shot before its visual is attached, so a visual problem cannot drop the shot's effect.
            flyingNocks[projectile.GetInstanceID()] = nock;
            ArrowFx.Mark(projectile, nock.Fx);
            int extra = (nock.Volley ? 2 : 0) + (nock.Double ? 1 : 0);
            if (extra > 0)
            {
                Nock perArrow = nock;
                perArrow.Volley = false;
                perArrow.Double = false;
                if (nock.Volley)
                {
                    perArrow.Pierce = nock.VolleyPierce / 3f;
                }

                flyingNocks[projectile.GetInstanceID()] = perArrow;
                StartVolleyBurst(projectile, owner, velocity, hitNoise, hitData, item, ammo, perArrow, extra);
                if (nock.SeekCount > 1)
                {
                    // Shared Quarry stacked with Multi Shot or Double Shot: the first arrow also seeks, and the extra seeking arrows carry the same stacked payload.
                    Nock seekArrow = perArrow;
                    seekArrow.SeekCount = nock.SeekCount;
                    StartSharedQuarry(projectile, owner, velocity, hitNoise, hitData, item, ammo, seekArrow);
                }
            }
            else if (nock.SeekCount > 1)
            {
                StartSharedQuarry(projectile, owner, velocity, hitNoise, hitData, item, ammo, nock);
            }
            else
            {
                flyingNocks[projectile.GetInstanceID()] = nock;
            }
        }

        private static void StartVolleyBurst(Projectile first, Player owner, Vector3 velocity, float hitNoise, HitData hitData, ItemDrop.ItemData item, ItemDrop.ItemData ammo, Nock perArrow, int extra)
        {
            if (first == null || owner == null || ZNetScene.instance == null)
            {
                return;
            }

            GameObject prefab = null;
            if (ammo != null && ammo.m_shared != null && ammo.m_shared.m_attack != null)
            {
                prefab = ammo.m_shared.m_attack.m_attackProjectile;
            }

            if (prefab == null && item != null && item.m_shared != null && item.m_shared.m_attack != null)
            {
                prefab = item.m_shared.m_attack.m_attackProjectile;
            }

            if (prefab == null)
            {
                prefab = ZNetScene.instance.GetPrefab(Utils.GetPrefabName(first.gameObject));
            }

            if (prefab == null || prefab.GetComponent<Projectile>() == null)
            {
                return;
            }

            VolleyBurst burst = new GameObject("vc-volley-burst").AddComponent<VolleyBurst>();
            burst.Owner = owner;
            burst.Prefab = prefab;
            burst.OriginOffset = first.transform.position - owner.transform.position;
            burst.Rotation = first.transform.rotation;
            burst.Velocity = velocity;
            burst.HitNoise = hitNoise;
            burst.Hit = hitData != null ? hitData.Clone() : null;
            burst.Weapon = item;
            burst.Ammo = ammo;
            burst.ArrowNock = perArrow;
            burst.OriginalAttack = BowBurstAnimation.Capture(owner);
            burst.Remaining = extra;
            burst.Timer = 0.16f;
        }

        private sealed class VolleyBurst : MonoBehaviour
        {
            public Player Owner;
            public GameObject Prefab;
            public Vector3 OriginOffset;
            public Quaternion Rotation;
            public Vector3 Velocity;
            public float HitNoise;
            public HitData Hit;
            public ItemDrop.ItemData Weapon;
            public ItemDrop.ItemData Ammo;
            public Nock ArrowNock;
            public int Remaining;
            public float Timer;
            public Attack OriginalAttack;

            private void Update()
            {
                if (Owner == null || Owner.IsDead() || Prefab == null || Remaining <= 0)
                {
                    Destroy(gameObject);
                    return;
                }

                Timer -= Time.deltaTime;
                if (Timer > 0f)
                {
                    return;
                }

                if (!ArrowRecovery.HasAmmo(Owner, Ammo))
                {
                    // Out of the fired arrow type: no more extra arrows.
                    Remaining = 0;
                    Destroy(gameObject);
                    return;
                }

                Vector3 spawnAt = Owner.transform.position + OriginOffset;
                PlayVolleyReleaseAnim(Owner, Weapon, OriginalAttack);
                GameObject go = Object.Instantiate(Prefab, spawnAt, Rotation);
                Projectile proj = go != null ? go.GetComponent<Projectile>() : null;
                if (proj != null)
                {
                    if (!ArrowRecovery.TakeAmmo(Owner, Weapon, Ammo))
                    {
                        Remaining = 0;
                        Destroy(gameObject);
                        ZNetScene.instance.Destroy(go);
                        return;
                    }

                    HitData copy = Hit != null ? Hit.Clone() : new HitData();
                    if (copy.GetAttacker() == null)
                    {
                        copy.SetAttacker(Owner);
                    }

                    proj.Setup(Owner, Velocity, HitNoise, copy, Weapon, Ammo);
                    flyingNocks[proj.GetInstanceID()] = ArrowNock;
                }

                PlayVolleyReleaseSfx(Owner, Weapon, spawnAt, Rotation);
                Remaining--;
                if (Remaining <= 0)
                {
                    Destroy(gameObject);
                }
                else
                {
                    Timer = 0.16f;
                }
            }
        }

        private static void PlayVolleyReleaseAnim(Player owner, ItemDrop.ItemData weapon, Attack originalAttack)
        {
            ZSyncAnimation anim = owner.GetZAnim();
            if (anim == null)
            {
                return;
            }

            string trigger = weapon != null && weapon.m_shared != null && weapon.m_shared.m_attack != null && !string.IsNullOrEmpty(weapon.m_shared.m_attack.m_attackAnimation)
                ? weapon.m_shared.m_attack.m_attackAnimation
                : "bow_fire";
            // The bow release animation has its own firing event. Only the burst may fire these follow-up arrows.
            Attack current = BowBurstAnimation.Capture(owner);
            if (originalAttack != null && current == originalAttack)
            {
                BowBurstAnimation.Suppress(originalAttack);
            }
            anim.SetTrigger(trigger);
        }

        private static void PlayVolleyReleaseSfx(Player owner, ItemDrop.ItemData weapon, Vector3 origin, Quaternion rotation)
        {
            EffectList effects = null;
            if (weapon != null && weapon.m_shared != null && weapon.m_shared.m_attack != null)
            {
                Attack atk = weapon.m_shared.m_attack;
                if (atk.m_triggerEffect != null && atk.m_triggerEffect.HasEffects())
                {
                    effects = atk.m_triggerEffect;
                }
                else if (atk.m_burstEffect != null && atk.m_burstEffect.HasEffects())
                {
                    effects = atk.m_burstEffect;
                }
                else if (atk.m_startEffect != null && atk.m_startEffect.HasEffects())
                {
                    effects = atk.m_startEffect;
                }
            }

            if (effects != null)
            {
                State.ClassAudio.ScaleCreated(effects.Create(origin, rotation, null, 1f, -1, ZDOID.None), 1f, State.ClassAudio.IsLocalPlayer(owner));
                return;
            }

            if (ZNetScene.instance != null)
            {
                GameObject sfx = ZNetScene.instance.GetPrefab("sfx_bow_fire");
                if (sfx != null)
                {
                    GameObject created = Object.Instantiate(sfx, origin, rotation);
                    State.ClassAudio.ScaleCreated(new GameObject[] { created }, 1f, State.ClassAudio.IsLocalPlayer(owner));
                }
            }
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<Projectile, Vector3> projectileVelRef =
            HarmonyLib.AccessTools.FieldRefAccess<Projectile, Vector3>("m_vel");
        private static readonly HarmonyLib.AccessTools.FieldRef<Projectile, bool> projectileDidHitRef =
            HarmonyLib.AccessTools.FieldRefAccess<Projectile, bool>("m_didHit");

        private static void StartSharedQuarry(Projectile first, Player owner, Vector3 velocity, float hitNoise, HitData hitData, ItemDrop.ItemData item, ItemDrop.ItemData ammo, Nock nock)
        {
            Nock perArrow = nock;
            perArrow.SeekCount = 0;
            flyingNocks[first.GetInstanceID()] = perArrow;
            if (first == null || owner == null)
            {
                return;
            }

            List<Character> targets = FindSeekTargets(owner, first.transform.position, velocity, nock.SeekCount);
            if (targets.Count == 0)
            {
                return;
            }

            float speed = Mathf.Max(velocity.magnitude, 35f);
            AttachSeeker(first, targets[0], speed);
            if (targets.Count <= 1 || ZNetScene.instance == null)
            {
                return;
            }

            GameObject prefab = null;
            if (ammo != null && ammo.m_shared != null && ammo.m_shared.m_attack != null)
            {
                prefab = ammo.m_shared.m_attack.m_attackProjectile;
            }

            if (prefab == null && item != null && item.m_shared != null && item.m_shared.m_attack != null)
            {
                prefab = item.m_shared.m_attack.m_attackProjectile;
            }

            if (prefab == null)
            {
                prefab = ZNetScene.instance.GetPrefab(Utils.GetPrefabName(first.gameObject));
            }

            if (prefab == null || prefab.GetComponent<Projectile>() == null)
            {
                return;
            }

            SharedQuarryBurst burst = new GameObject("vc-shared-quarry-burst").AddComponent<SharedQuarryBurst>();
            burst.Owner = owner;
            burst.Prefab = prefab;
            burst.Origin = first.transform.position;
            burst.AimDir = velocity.sqrMagnitude > 0.001f ? velocity.normalized : owner.GetLookDir().normalized;
            burst.Speed = speed;
            burst.HitNoise = hitNoise;
            burst.Hit = hitData != null ? hitData.Clone() : null;
            burst.Weapon = item;
            burst.Ammo = ammo;
            burst.ArrowNock = perArrow;
            burst.Targets = targets;
            burst.NextIndex = 1;
            burst.Timer = 0.05f;
        }

        private static List<Character> FindSeekTargets(Player owner, Vector3 origin, Vector3 velocity, int maxTargets)
        {
            List<Character> results = new List<Character>();
            if (owner == null || maxTargets <= 0)
            {
                return results;
            }

            Vector3 aim = velocity.sqrMagnitude > 0.001f ? velocity.normalized : owner.GetLookDir().normalized;
            List<Character> near = new List<Character>();
            Character.GetCharactersInRange(origin, 60f, near);
            List<KeyValuePair<float, Character>> scored = new List<KeyValuePair<float, Character>>();
            for (int i = 0; i < near.Count; i++)
            {
                Character c = near[i];
                if (c == null || c == owner || c.IsDead() || IsFriendly(owner, c))
                {
                    continue;
                }

                Vector3 delta = c.GetCenterPoint() - origin;
                float dist = delta.magnitude;
                if (dist < 0.5f || dist > 60f)
                {
                    continue;
                }

                float dot = Vector3.Dot(delta / dist, aim);
                if (dot < 0.5f)
                {
                    continue;
                }

                float score = ((1f - dot) * 45f) + (dist * 0.35f);
                scored.Add(new KeyValuePair<float, Character>(score, c));
            }

            scored.Sort(delegate (KeyValuePair<float, Character> a, KeyValuePair<float, Character> b)
            {
                return a.Key.CompareTo(b.Key);
            });

            int take = Mathf.Min(maxTargets, scored.Count);
            for (int i = 0; i < take; i++)
            {
                results.Add(scored[i].Value);
            }

            return results;
        }

        private static void AttachSeeker(Projectile projectile, Character target, float speed)
        {
            if (projectile == null || target == null)
            {
                return;
            }

            SeekingArrow seeker = projectile.gameObject.AddComponent<SeekingArrow>();
            seeker.Projectile = projectile;
            seeker.Target = target;
            seeker.Speed = speed;
            seeker.SavedGravity = projectile.m_gravity;
            projectile.m_gravity = 0f;
        }

        private sealed class SharedQuarryBurst : MonoBehaviour
        {
            public Player Owner;
            public GameObject Prefab;
            public Vector3 Origin;
            public Vector3 AimDir;
            public float Speed;
            public float HitNoise;
            public HitData Hit;
            public ItemDrop.ItemData Weapon;
            public ItemDrop.ItemData Ammo;
            public Nock ArrowNock;
            public List<Character> Targets;
            public int NextIndex;
            public float Timer;

            private void Update()
            {
                if (Owner == null || Owner.IsDead() || Prefab == null || Targets == null || NextIndex >= Targets.Count)
                {
                    Destroy(gameObject);
                    return;
                }

                Timer -= Time.deltaTime;
                if (Timer > 0f)
                {
                    return;
                }

                Character target = Targets[NextIndex];
                if (target != null && !target.IsDead())
                {
                    float spreadYaw = (NextIndex % 2 == 1 ? 1f : -1f) * (6f + (NextIndex * 2.5f));
                    Vector3 toTarget = (target.GetCenterPoint() - Origin).normalized;
                    Vector3 launchDir = Vector3.Slerp(AimDir, toTarget, 0.5f);
                    launchDir = Quaternion.AngleAxis(spreadYaw, Vector3.up) * launchDir;
                    launchDir = (launchDir + (Vector3.up * 0.08f)).normalized;
                    Quaternion rot = Quaternion.LookRotation(launchDir);
                    GameObject go = Object.Instantiate(Prefab, Origin, rot);
                    Projectile proj = go != null ? go.GetComponent<Projectile>() : null;
                    if (proj != null)
                    {
                        HitData copy = Hit != null ? Hit.Clone() : new HitData();
                        proj.Setup(Owner, launchDir * Speed, HitNoise, copy, Weapon, Ammo);
                        flyingNocks[proj.GetInstanceID()] = ArrowNock;
                        AttachSeeker(proj, target, Speed);
                    }

                    PlayVolleyReleaseSfx(Owner, Weapon, Origin, rot);
                }

                NextIndex++;
                if (NextIndex >= Targets.Count)
                {
                    Destroy(gameObject);
                }
                else
                {
                    Timer = 0.05f;
                }
            }
        }

        private sealed class SeekingArrow : MonoBehaviour
        {
            private const float TurnRate = 7.5f;
            public Projectile Projectile;
            public Character Target;
            public float Speed;
            public float SavedGravity;

            private void FixedUpdate()
            {
                if (Projectile == null || projectileDidHitRef(Projectile))
                {
                    Destroy(this);
                    return;
                }

                if (Target == null || Target.IsDead())
                {
                    Projectile.m_gravity = SavedGravity;
                    Destroy(this);
                    return;
                }

                Vector3 delta = Target.GetCenterPoint() - Projectile.transform.position;
                if (delta.sqrMagnitude < 0.001f)
                {
                    return;
                }

                Vector3 vel = projectileVelRef(Projectile);
                Vector3 currentDir = vel.sqrMagnitude > 0.001f ? vel.normalized : Projectile.transform.forward;
                Vector3 desiredDir = delta.normalized;
                Vector3 nextDir = Vector3.RotateTowards(currentDir, desiredDir, TurnRate * Time.fixedDeltaTime, 0f);
                float spd = Mathf.Max(vel.magnitude, Speed);
                projectileVelRef(Projectile) = nextDir * spd;
                if (nextDir.sqrMagnitude > 0.001f)
                {
                    Projectile.transform.rotation = Quaternion.LookRotation(nextDir);
                }
            }
        }

        /// <summary>
        /// Applies the part of a primed arrow that is not damage on the hit itself.
        /// </summary>
        /// <param name="projectile">The arrow that hit.</param>
        /// <param name="collider">The collider that stopped the arrow.</param>
        /// <param name="hitPoint">Where the arrow landed.</param>
        public static void DeliverArrow(Projectile projectile, Collider collider, Vector3 hitPoint)
        {
            if (projectile == null)
            {
                return;
            }

            int id = projectile.GetInstanceID();
            Nock nock;
            if (!flyingNocks.TryGetValue(id, out nock))
            {
                return;
            }

            flyingNocks.Remove(id);
            if (collider == null)
            {
                return;
            }

            Character target = collider.GetComponentInParent<Character>();
            if (target == null || target.IsDead())
            {
                return;
            }

            Player player = PlayerById(nock.PlayerId);
            if (IsFriendly(player, target))
            {
                return;
            }

            if (nock.Splash && nock.Pierce > 0f && !(nock.Skill != null && nock.Skill.ClassId == "ranger" && nock.Button == "volley"))
            {
                EachEnemy(target.transform.position, 3.5f, player, delegate (Character foe)
                {
                    if (foe != target)
                    {
                        EffectVisuals.Hit(foe, player, "pierce", nock.Pierce * 0.45f, false);
                    }
                });
            }

            if (nock.Poison > 0f)
            {
                ApplyArrowPoison(target, player, nock.Poison);
            }

            if (nock.Fire > 0f)
            {
                ApplyArrowFire(target, player, nock.Fire);
            }

            if (nock.RootSeconds > 0f)
            {
                ApplySlow(target, nock.RootFactor, nock.RootSeconds, 0f, nock.Skill);
            }

            if (nock.SnareSeconds > 0f)
            {
                ApplySlow(target, nock.SnareFactor, nock.SnareSeconds, 0f, nock.Skill);
                EffectVisuals.Flash(target.transform.position, "slow", 3f);
            }

            if (nock.StunSeconds > 0f && player != null)
            {
                Stagger(player, target, nock.StunSeconds, nock.Skill);
            }

            if (nock.Ricochet && player != null)
            {
                RangerShots.Ricochet(projectile, player, target);
            }

            if (nock.Mark > 0f)
            {
                MarkBow(target, nock.Mark, nock.Skill);
                if (nock.MarkLine && player != null)
                {
                    MarkAlong(player, hitPoint, nock.Mark, target, nock.Skill);
                }
            }
        }


        /// <summary>
        /// Turns a Concuss arrow's pierce damage into blunt damage, including pierce added by stacked shots and Solid Form.
        /// </summary>
        /// <param name="projectile">The arrow that was just fired.</param>
        /// <param name="hitData">The hit the arrow was set up with. Later copies of it, such as Volley and Shared Quarry arrows, are made blunt too.</param>
        private static void MakeBlunt(Projectile projectile, HitData hitData)
        {
            if (hitData != null && hitData.m_damage.m_pierce > 0f)
            {
                HitData.DamageTypes types = hitData.m_damage;
                types.m_blunt += types.m_pierce;
                types.m_pierce = 0f;
                hitData.m_damage = types;
            }

            if (projectile != null && projectile.m_damage.m_pierce > 0f)
            {
                HitData.DamageTypes damage = projectile.m_damage;
                damage.m_blunt += damage.m_pierce;
                damage.m_pierce = 0f;
                projectile.m_damage = damage;
            }
        }

        /// <summary>Most nearby foes a Fire Arrow's fire jumps to after the struck foe.</summary>
        private const int FireArrowJumps = 3;

        /// <summary>Distance in meters a Fire Arrow's fire can jump from one burning foe to the next.</summary>
        private const float FireArrowJumpRange = 5f;

        /// <summary>Share of the previous burn each jump keeps.</summary>
        private const float FireArrowJumpShare = 0.6f;

        /// <summary>
        /// Sets the foe hit by a Fire Arrow burning with the game's 5 second burn, then jumps the fire to up to 3 nearby foes,
        /// each within 5 m of the last burning foe, never burning the same foe twice, with 60% of the previous burn per jump.
        /// </summary>
        /// <param name="target">The foe the arrow hit.</param>
        /// <param name="player">The ranger who fired. Null still applies the burn.</param>
        /// <param name="amount">Total burn damage on the struck foe.</param>
        private static void ApplyArrowFire(Character target, Player player, float amount)
        {
            if (target == null || amount <= 0f || target.IsDead())
            {
                return;
            }

            HashSet<Character> burned = new HashSet<Character>();
            burned.Add(target);
            ApplyBurn(target, player, amount);
            EffectVisuals.Flash(target.GetCenterPoint(), "fire", 3f);

            Character from = target;
            float burn = amount;
            for (int jump = 0; jump < FireArrowJumps; jump++)
            {
                Character next = null;
                float best = float.MaxValue;
                Vector3 at = from.transform.position;
                EachEnemy(at, FireArrowJumpRange, player, delegate (Character foe)
                {
                    if (foe == null || burned.Contains(foe) || foe.IsDead())
                    {
                        return;
                    }

                    float d = Vector3.Distance(at, foe.transform.position);
                    if (d < best)
                    {
                        best = d;
                        next = foe;
                    }
                });

                if (next == null)
                {
                    return;
                }

                burn *= FireArrowJumpShare;
                burned.Add(next);
                ApplyBurn(next, player, burn);
                EffectVisuals.ShowShot(from.GetCenterPoint(), next.GetCenterPoint(), "fire", false);
                EffectVisuals.Flash(next.GetCenterPoint(), "fire", 3f);
                from = next;
            }
        }

        /// <summary>
        /// Applies a Poison Arrow's poison when that arrow hits, as vanilla poison damage on the struck foe.
        /// The poison is delivered on the hit instead of being written onto the bow projectile, so the struck foe receives the poison status.
        /// </summary>
        /// <param name="target">The foe the arrow hit.</param>
        /// <param name="player">The ranger who fired. Null still applies the poison.</param>
        /// <param name="amount">Total poison damage to apply.</param>
        private static void ApplyArrowPoison(Character target, Player player, float amount)
        {
            if (target == null || amount <= 0f || target.IsDead())
            {
                return;
            }

            HitData hit = new HitData();
            HitData.DamageTypes types = hit.m_damage;
            types.m_poison = amount;
            hit.m_damage = types;
            hit.m_point = target.GetCenterPoint();
            hit.m_dir = Vector3.up;
            hit.m_skill = Skills.SkillType.Bows;
            if (player != null)
            {
                hit.SetAttacker(player);
            }

            target.Damage(hit);
            EffectVisuals.Flash(target.transform.position, "poison", 3f);
        }

        /// <summary>
        /// Primes the level 72 Volley (button id arrowrain) on the next bow shot, stacked with any other primed Ranger shots.
        /// </summary>
        /// <param name="player">The ranger priming Volley.</param>
        /// <param name="skill">The Volley skill row.</param>
        public static void ArmVolley(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            ArmArrow(player, skill);
        }

        private static void ArmArrow(Player player, SkillDef skill)
        {
            Nock nock = new Nock();
            nock.PlayerId = player.GetPlayerID();
            nock.Skill = skill;
            string arg = skill.Arg ?? string.Empty;
            if (skill.Op == "trueshot")
            {
                nock.Crit = 1f + skill.A;
                nock.Mark = 0.25f * SkillMath.Power(player) * SkillMath.GrowthMild(player);
                nock.MarkLine = arg.IndexOf("line") >= 0;
                nock.SeekCount = arg.IndexOf("seek") >= 0 ? 5 : 0;
                SkillAudit.Detail("next shot crit " + nock.Crit.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " mark " + nock.Mark.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + (nock.SeekCount > 1 ? " seek " + nock.SeekCount : string.Empty));
            }
            else if (skill.ClassId == "ranger" && skill.Button == "firearrow")
            {
                nock.Fire = HitAmount(player, skill, skill.A) * Mathf.Max(1f, skill.B);
            }
            else if (arg.IndexOf("poison") >= 0 || skill.Op == "dot")
            {
                nock.Poison = HitAmount(player, skill, skill.A) * Mathf.Max(1f, skill.B);
            }
            else if (skill.Op == "slow" && skill.ClassId == "ranger" && skill.Button == "snare")
            {
                nock.SnareFactor = skill.A;
                nock.SnareSeconds = skill.B;
            }
            else if (skill.Op == "root")
            {
                nock.RootFactor = skill.A;
                nock.RootSeconds = skill.B + 2f;
            }
            else if (skill.Op == "stun")
            {
                nock.StunSeconds = skill.A;
                nock.Blunt = skill.ClassId == "ranger" && skill.Button == "jolt";
            }
            else if (skill.ClassId == "ranger" && (skill.Button == "doubleshot" || skill.Button == "ricochet"))
            {
                nock.Double = skill.Button == "doubleshot";
                nock.Ricochet = skill.Button == "ricochet";
            }
            else if (skill.ClassId == "ranger" && skill.Button == "arrowrain")
            {
                // The level 72 Volley adds no damage to the arrow itself; its rain starts where the marker is when the shot is loosed.
            }
            else
            {
                nock.Pierce = HitAmount(player, skill, skill.A);
                nock.Volley = skill.ClassId == "ranger" && skill.Button == "volley";
                // Volley fires three arrows and has no area damage, so its old splash flag is ignored.
                nock.Splash = arg.IndexOf("splash") >= 0 && !nock.Volley;
            }

            nock.Button = skill.Button;
            nock.Label = skill.Name;
            nock.Fx = skill.Button;
            nock.Special = nock.Splash || nock.Volley || nock.SeekCount > 0 || nock.RootSeconds > 0f || nock.StunSeconds > 0f || nock.Mark > 0f || nock.Poison > 0f || nock.Fire > 0f || nock.Blunt || nock.SnareSeconds > 0f || !string.IsNullOrEmpty(nock.Fx);
            long nockId = player.GetPlayerID();
            List<Nock> stack;
            if (skill.ClassId == "ranger" && nocks.TryGetValue(nockId, out stack) && stack.Count > 0 && stack[0].Skill != null && stack[0].Skill.ClassId == "ranger")
            {
                // Double Shot and Multi Shot never share an arrow; the newly primed one takes the other's place first.
                if (nock.Button == "doubleshot" || nock.Button == "volley")
                {
                    string other = nock.Button == "doubleshot" ? "volley" : "doubleshot";
                    stack.RemoveAll(delegate (Nock primed) { return primed.Button == other; });
                }

                int same = -1;
                for (int i = 0; i < stack.Count; i++)
                {
                    if (stack[i].Button == nock.Button)
                    {
                        same = i;
                        break;
                    }
                }

                if (same >= 0)
                {
                    stack[same] = nock;
                }
                else
                {
                    // The list runs oldest to newest, and refreshing a primed shot keeps its place.
                    int limit = NockLimit(player);
                    while (stack.Count >= limit)
                    {
                        stack.RemoveAt(0);
                    }

                    stack.Add(nock);
                }
            }
            else
            {
                stack = new List<Nock>();
                stack.Add(nock);
                nocks[nockId] = stack;
            }

            string label = MergeNocks(stack).Label;
            Statuses.Apply(player, "vc_nock", "bow", 180f, 1f, ValheimClasses.UI.SkillIcons.StatusSprite(skill), label, false);
            EffectVisuals.Say(player, stack.Count > 1 ? label + " ready." : "The next shot is ready.");
            Accept();
        }

        /// <summary>
        /// How many different Ranger shots can be primed on the next arrow: 1 below bow skill 50, 2 from 50, and 3 from 80.
        /// </summary>
        /// <param name="player">The ranger priming the arrow.</param>
        /// <returns>The maximum number of primed shots for the player's vanilla bow skill.</returns>
        private static int NockLimit(Player player)
        {
            float bow = RangerShots.BowLevel(player);
            if (bow >= 80f)
            {
                return 3;
            }

            return bow >= 50f ? 2 : 1;
        }

        private static bool ArrowSkill(SkillDef skill)
        {
            if (skill.Op == "trueshot")
            {
                return true;
            }

            string arg = skill.Arg ?? string.Empty;
            return arg.IndexOf("shot") >= 0;
        }

        private static bool HoldingBow(Player player)
        {
            return WeaponKind(player) == "bow";
        }

        private static bool MeleeWeaponSkill(SkillDef skill)
        {
            // Swing was replaced by Sacred Flame, an aimed spell with spell reach, so only Shield Bash uses melee reach.
            return skill != null && skill.ClassId == "paladin" && skill.Button == "bash";
        }

        private static bool DivineSmite(SkillDef skill)
        {
            return skill != null && skill.ClassId == "paladin" && skill.Button == "rebuke";
        }

        /// <summary>
        /// Swings at the targeted enemy. Damage and light land only on enemies the weapon touches when it comes down.
        /// </summary>
        /// <param name="player">The paladin casting Divine Smite.</param>
        /// <param name="skill">The Divine Smite skill.</param>
        private static void Smite(Player player, SkillDef skill)
        {
            ItemDrop.ItemData weapon = PaladinCleave.RequiredWeapon(player);
            if (weapon == null)
            {
                SkillAudit.Fail(player, skill, "need a melee weapon");
                EffectVisuals.Say(player, "You need a melee weapon in hand.");
                return;
            }

            Aim aim = FoeAim(player, MeleeWeaponReach(player));
            Character smiteTarget = aim.TooFar ? null : aim.Target;

            string element = ElementOf(player, skill);
            float damage = HitAmount(player, skill, skill.A);
            DivineSmiteStrike.PlaySwing(player, weapon, smiteTarget, MeleeWeaponReach(player),
                delegate (Character foe) { return !IsFriendly(player, foe); },
                delegate (Character foe)
                {
                    float dealt = IsUndead(foe) ? damage * 1.45f : damage;
                    dealt = HolyWeapon.MeleeAbilityDamage(player, foe, dealt);
                    EffectVisuals.Hit(foe, player, element, dealt, false);
                });
            Accept();
        }

        // The equipped weapon's own swing. Bows and very long attacks stay at a mace's reach.
        private static float MeleeWeaponReach(Player player)
        {
            const float melee = 2.5f;
            if (player == null)
            {
                return melee;
            }

            ItemDrop.ItemData weapon = player.GetCurrentWeapon();
            if (weapon == null || weapon.m_shared == null || weapon.m_shared.m_attack == null)
            {
                return melee;
            }

            if (weapon.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Bow)
            {
                return melee;
            }

            Skills.SkillType kind = weapon.m_shared.m_skillType;
            if (kind == Skills.SkillType.Bows || kind == Skills.SkillType.Crossbows)
            {
                return melee;
            }

            float range = weapon.m_shared.m_attack.m_attackRange;
            if (range < 2f || range > 4f)
            {
                return melee;
            }

            return range;
        }

        private static bool HoldingShield(Player player)
        {
            if (player == null)
            {
                return false;
            }

            ItemDrop.ItemData left = player.LeftItem;
            return left != null && left.m_shared != null && left.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield;
        }

        private static string WeaponKind(Player player)
        {
            ItemDrop.ItemData weapon = player.GetCurrentWeapon();
            if (weapon == null || weapon.m_shared == null)
            {
                return string.Empty;
            }

            if (weapon.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Bow)
            {
                return "bow";
            }

            Skills.SkillType kind = weapon.m_shared.m_skillType;
            if (kind == Skills.SkillType.Bows || kind == Skills.SkillType.Crossbows)
            {
                return "bow";
            }

            if (kind == Skills.SkillType.Axes)
            {
                return "axe";
            }

            return string.Empty;
        }

        /// <summary>
        /// True when the rogue holds a melee weapon that deals slash or pierce damage.
        /// Empty hands, fists, bows, crossbows, and blunt weapons do not count.
        /// </summary>
        /// <param name="player">The rogue casting Poison Blade.</param>
        /// <returns>True when Poison Blade can coat the equipped weapon.</returns>
        private static bool HoldingSlashOrPierce(Player player)
        {
            if (player == null)
            {
                return false;
            }

            ItemDrop.ItemData weapon = player.GetCurrentWeapon();
            if (weapon == null || weapon.m_shared == null)
            {
                return false;
            }

            if (player.m_unarmedWeapon != null && weapon == player.m_unarmedWeapon.m_itemData)
            {
                return false;
            }

            if (IsBowWeapon(weapon))
            {
                return false;
            }

            return weapon.m_shared.m_damages.m_slash > 0f || weapon.m_shared.m_damages.m_pierce > 0f;
        }

        private static bool IsBowWeapon(ItemDrop.ItemData weapon)
        {
            if (weapon == null || weapon.m_shared == null)
            {
                return false;
            }

            if (weapon.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Bow)
            {
                return true;
            }

            Skills.SkillType kind = weapon.m_shared.m_skillType;
            return kind == Skills.SkillType.Bows || kind == Skills.SkillType.Crossbows;
        }

        private static void MarkBow(Character target, float power, SkillDef skill)
        {
            Statuses.FromSkill(target, "vc_mark", "bow", 16f, power, skill, true);
        }

        private static void MarkAlong(Player player, Vector3 hitPoint, float power, Character already, SkillDef skill)
        {
            Vector3 from = player.transform.position + Vector3.up;
            Character[] all = Object.FindObjectsOfType<Character>();
            for (int i = 0; i < all.Length; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == already || foe.IsDead() || IsFriendly(player, foe))
                {
                    continue;
                }

                if (Vector3.Distance(player.transform.position, foe.transform.position) > BowReach)
                {
                    continue;
                }

                if (SegmentDistance(foe.transform.position + Vector3.up, from, hitPoint) <= 2.5f)
                {
                    MarkBow(foe, power, skill);
                }
            }
        }

        private static float SegmentDistance(Vector3 point, Vector3 from, Vector3 to)
        {
            Vector3 line = to - from;
            float length = line.sqrMagnitude;
            if (length < 0.01f)
            {
                return Vector3.Distance(point, from);
            }

            float along = Mathf.Clamp01(Vector3.Dot(point - from, line) / length);
            return Vector3.Distance(point, from + (line * along));
        }

        /// <summary>
        /// Plays the equipped weapon's basic attack clip for a physical skill.
        /// The trigger alone does not start a weapon hit, so the skill's own damage is the only hit.
        /// </summary>
        /// <param name="player">The player who just landed the skill.</param>
        /// <param name="skill">The skill that was accepted.</param>
        private static void PlaySwing(Player player, SkillDef skill)
        {
            if (player == null || !PhysicalAttack(skill))
            {
                return;
            }

            ZSyncAnimation anim = player.GetZAnim();
            if (BeastlordClaw(skill))
            {
                // Claw is always a one-handed sword slash, whatever weapon is held.
                if (anim != null)
                {
                    player.transform.rotation = player.GetLookYaw();
                    anim.SetTrigger("swing_longsword0");
                }

                return;
            }

            if (MonkFlyingKick.Is(skill))
            {
                // Flying Kick plays its kick during the flight.
                return;
            }

            if (skill.ClassId == "monk" && (skill.Button == "kick" || skill.Button == "flykick"))
            {
                // Kick and Flying Kick play the vanilla unarmed kick, not the unarmed punch.
                if (anim != null)
                {
                    player.transform.rotation = player.GetLookYaw();
                    anim.SetTrigger("unarmed_kick");
                }

                return;
            }

            Attack attack = SwingAttack(player, skill);
            if (anim == null || attack == null || string.IsNullOrEmpty(attack.m_attackAnimation))
            {
                return;
            }

            player.transform.rotation = player.GetLookYaw();
            if (skill.Op == "warbash" || skill.Op == "wargong")
            {
                return;
            }

            if (skill.ClassId == "paladin" && skill.Button == "bash")
            {
                ShieldBashSwing.Play(player);
                return;
            }

            anim.SetTrigger(SwingTrigger(attack));
        }

        private static bool PhysicalAttack(SkillDef skill)
        {
            if (skill == null || ArrowSkill(skill))
            {
                return false;
            }

            string arg = skill.Arg ?? string.Empty;
            if (arg.IndexOf("shot") >= 0)
            {
                return false;
            }

            string op = skill.Op;
            if (op == "leap" || op == "backstab")
            {
                return true;
            }

            if (op == "stun")
            {
                return arg.IndexOf("song") < 0 && arg.IndexOf("spirit") < 0;
            }

            if (UsesEitr(skill))
            {
                return false;
            }

            return op == "bolt" || op == "lifetap" || op == "burst";
        }

        private static Attack SwingAttack(Player player, SkillDef skill)
        {
            ItemDrop.ItemData weapon = player.GetCurrentWeapon();
            if (IsBowWeapon(weapon))
            {
                ItemDrop fists = player.m_unarmedWeapon;
                weapon = fists != null ? fists.m_itemData : null;
            }

            if (weapon == null || weapon.m_shared == null)
            {
                return null;
            }

            return weapon.m_shared.m_attack;
        }

        private static string SwingTrigger(Attack attack)
        {
            if (attack.m_attackChainLevels > 1)
            {
                return attack.m_attackAnimation + "0";
            }

            if (attack.m_attackRandomAnimations >= 2)
            {
                int roll = Random.Range(0, attack.m_attackRandomAnimations);
                return attack.m_attackAnimation + roll.ToString();
            }

            return attack.m_attackAnimation;
        }

        private static void PlayCast(Player player, SkillDef skill)
        {
            if (player == null || skill == null || ZNetScene.instance == null)
            {
                return;
            }

            if (skill.ClassId == "wizard" && (skill.Arg ?? string.Empty).IndexOf("blunt") >= 0)
            {
                WizardSounds.Play(WizardSounds.EarthRelease(), player.GetEyePoint(), 0.85f, 35f, State.ClassAudio.IsLocalPlayer(player));
                return;
            }

            if (MonkMendSound.Is(skill))
            {
                // The bandage sound already played when the cast started.
                return;
            }

            string sound = SoundFor(skill);
            if (string.IsNullOrEmpty(sound))
            {
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(sound);
            if (prefab == null)
            {
                return;
            }

            EffectList list = new EffectList();
            EffectList.EffectData data = new EffectList.EffectData();
            data.m_prefab = prefab;
            data.m_enabled = true;
            list.m_effectPrefabs = new EffectList.EffectData[] { data };
            // Necromancer summons (Tiny Bones, Bones, Big Bones) sound from where the skeleton appears,
            // two meters ahead of the caster, instead of from the caster and stuck to them.
            bool necroSummon = skill.ClassId == "necromancer" && (skill.Op == "pet" || skill.Op == "pet2" || skill.Op == "tiny");
            if (necroSummon)
            {
                Vector3 spawn = player.transform.position + (player.transform.forward * 2f) + Vector3.up;
                State.ClassAudio.ScaleCreated(list.Create(spawn, Quaternion.identity, null, 1f, -1, ZDOID.None), 1f, State.ClassAudio.IsLocalPlayer(player));
                return;
            }

            State.ClassAudio.ScaleCreated(list.Create(player.GetEyePoint(), Quaternion.identity, player.transform, 1f, -1, ZDOID.None), 1f, State.ClassAudio.IsLocalPlayer(player));
        }

        private static string SoundFor(SkillDef skill)
        {
            if (skill.ClassId == "enchanter" && skill.Op == "encecho")
            {
                return "sfx_greydwarf_shaman_attack";
            }

            // Cleric Smite plays its own vanilla cast and impact sounds.
            if (SmiteVfx.Is(skill))
            {
                return null;
            }

            // Lesser Restoration plays the vanilla heal sound on the recipient.
            if (LesserRestoration.Is(skill))
            {
                return null;
            }

            // Paladin Cleanse plays its holy sound shortly after the light begins to spread.
            if (skill.ClassId == "paladin" && skill.Op == "cleanse")
            {
                return null;
            }

            // Divine Smite swings now and sounds its impact when the weapon connects.
            if (DivineSmite(skill))
            {
                return "sfx_sword_swing";
            }

            // These make their own sounds. A shared game sound here would blur them together.
            if (WildSpells.Is(skill) || skill.Op == "arcaneshield" || skill.Op == "treeform")
            {
                return null;
            }

            if (skill.ClassId == "wizard" && (skill.Op == "triad" || skill.Op == "blink" || skill.Op == "recall" || skill.Op == "mark"))
            {
                return null;
            }

            if (ArrowSkill(skill))
            {
                return "sfx_bow_draw";
            }

            string op = skill.Op;
            string arg = skill.Arg ?? string.Empty;
            if (op == "heal" || op == "hot" || op == "healpet" || op == "healsplit" || op == "cleanse")
            {
                return "sfx_Potion_health_Start";
            }

            if (BardKit.Is(skill))
            {
                return null;
            }

            if (op == "song" || op == "aria")
            {
                return "sfx_staff_elder_cast";
            }

            if (op == "light" || op == "clehammer" || op == "clesense" || op == "cleturnundead")
            {
                return "sfx_demister_start";
            }

            if (op == "clewrathhammer" || op == "cleknight")
            {
                return "sfx_staff_elder_cast";
            }

            if (op == "pet" || op == "pet2" || op == "tiny" || op == "shaggy" || op == "leopard" || op == "crocodile" || op == "menagerie")
            {
                if (skill.ClassId == "magician")
                {
                    return ElementalArrive(skill);
                }

                // Tiny Bones and Bones claw their way up with a rattle.
                if (skill.ClassId == "necromancer" && (op == "tiny" || op == "pet2" || skill.Button == "summon"))
                {
                    return "sfx_skeleton_rise";
                }

                return "sfx_spawn";
            }

            if (op == "pickpocket")
            {
                return null;
            }

            if (op == "crashleap")
            {
                return "sfx_jump";
            }

            if (op == "somerassault")
            {
                return "sfx_dodge";
            }

            if (op == "leap" || op == "blink" || op == "stealth" || op == "feign")
            {
                return op == "leap" ? "sfx_jump" : "sfx_dodge";
            }

            if (op == "shield" || op == "cocoon")
            {
                return "sfx_stafffrostorbs_shield_spawn";
            }

            if (arg.IndexOf("lightning") >= 0)
            {
                return "sfx_staff_lightning_fire";
            }

            if (arg.IndexOf("frost") >= 0 || arg.IndexOf("ice") >= 0)
            {
                return "sfx_icestaff_start";
            }

            if (arg.IndexOf("fire") >= 0)
            {
                return "sfx_firestaff_launch";
            }

            if (arg.IndexOf("poison") >= 0)
            {
                return "sfx_Poison_Start";
            }

            if (arg.IndexOf("spirit") >= 0 || arg.IndexOf("arcane") >= 0)
            {
                return "sfx_greydwarf_shaman_attack";
            }

            if (op == "root")
            {
                return skill.ClassId == "paladin" ? "sfx_demister_start" : "sfx_staff_elder_root_swing";
            }

            if (arg.IndexOf("slash") >= 0)
            {
                return "sfx_sword_swing";
            }

            if (arg.IndexOf("pierce") >= 0)
            {
                return "sfx_spear_throw";
            }

            if (arg.IndexOf("blunt") >= 0 || op == "stun" || op == "burst" || op == "taunt")
            {
                return "sfx_club_swing";
            }

            return "sfx_staff_elder_cast";
        }

        private sealed class DelayedBlast : MonoBehaviour
        {
            public long OwnerId;
            public string SkillId;
            public Vector3 Center;
            private float age;

            private void Update()
            {
                age += Time.deltaTime;
                if (age < 1.6f)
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

                SkillDef skill = SkillCatalog.Find(SkillId);
                if (owner != null && skill != null)
                {
                    deliveringDelay = true;
                    Burst(owner, Center, skill);
                    deliveringDelay = false;
                }

                Object.Destroy(gameObject);
            }
        }

        private static Vector3 TrapPoint(Player player)
        {
            Vector3 flat = Vector3.ProjectOnPlane(player.GetLookDir(), Vector3.up);
            if (flat.sqrMagnitude < 0.04f)
            {
                flat = player.transform.forward;
            }

            flat.Normalize();
            Vector3 origin = player.transform.position + (flat * 2.4f) + (Vector3.up * 1.6f);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 5f);
            float best = float.MaxValue;
            Vector3 landed = player.transform.position + (flat * 2.4f);
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider body = hits[i].collider;
                if (body == null || body.transform.IsChildOf(player.transform))
                {
                    continue;
                }

                if (hits[i].distance < best)
                {
                    best = hits[i].distance;
                    landed = hits[i].point;
                    found = true;
                }
            }

            if (!found)
            {
                landed.y = player.transform.position.y;
            }

            return landed + (Vector3.up * 0.05f);
        }

        /// <summary>
        /// Foothold snare: a rope noose, two pegs, and a spring stick. The trigger area stays larger than the loop.
        /// </summary>
        private static void ShowTrap(GameObject trap)
        {
            Material wood = TrapMaterial(false);
            Material cord = TrapMaterial(true);
            Color bark = new Color(0.36f, 0.2f, 0.08f);
            Color rope = new Color(0.62f, 0.46f, 0.24f);
            const int count = 10;
            float radius = 0.46f;
            float chord = 2f * radius * Mathf.Sin(Mathf.PI / count);
            for (int i = 0; i < count; i++)
            {
                float a0 = i * Mathf.PI * 2f / count;
                float a1 = (i + 1) * Mathf.PI * 2f / count;
                float lift = 0.035f + ((i % 2) * 0.012f);
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * radius, lift, Mathf.Sin(a0) * radius);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * radius, lift, Mathf.Sin(a1) * radius);
                PlaceStem(trap, (p0 + p1) * 0.5f, p1 - p0, 0.05f, chord * 1.15f, cord, rope);
            }

            PlaceStem(trap, new Vector3(0f, 0.07f, 0f), Vector3.right, 0.03f, radius * 1.65f, wood, bark);
            PlaceStem(trap, new Vector3(-0.68f, 0.16f, 0.02f), new Vector3(0.16f, 0.32f, 0f), 0.07f, 0.36f, wood, bark);
            PlaceStem(trap, new Vector3(0.68f, 0.16f, 0.02f), new Vector3(-0.16f, 0.32f, 0f), 0.07f, 0.36f, wood, bark);

            Vector3 foot = new Vector3(0f, 0f, -0.72f);
            Vector3 knee = new Vector3(0f, 0.46f, -0.34f);
            Vector3 tip = new Vector3(0f, 0.52f, 0.02f);
            if (!TrySpring(trap, foot, tip))
            {
                PlaceStem(trap, (foot + knee) * 0.5f, knee - foot, 0.06f, Vector3.Distance(foot, knee), wood, bark);
                PlaceStem(trap, (knee + tip) * 0.5f, tip - knee, 0.045f, Vector3.Distance(knee, tip), wood, bark);
            }

            Vector3 hitch = new Vector3(0f, 0.05f, -radius);
            PlaceStem(trap, (tip + hitch) * 0.5f, hitch - tip, 0.018f, Vector3.Distance(tip, hitch), cord, rope);
            PlaceStem(trap, new Vector3(0.14f, 0.05f, 0.12f), new Vector3(0.65f, 0.02f, 0.35f), 0.022f, 0.32f, wood, bark);
            PlaceStem(trap, new Vector3(-0.12f, 0.045f, -0.08f), new Vector3(-0.25f, 0.01f, 0.7f), 0.02f, 0.26f, wood, bark);
        }

        private static bool TrySpring(GameObject trap, Vector3 foot, Vector3 tip)
        {
            if (ZNetScene.instance == null)
            {
                return false;
            }

            string[] names = { "Beech_Sapling", "FirTree_Sapling", "PineTree_Sapling" };
            GameObject prefab = null;
            for (int i = 0; i < names.Length; i++)
            {
                prefab = ZNetScene.instance.GetPrefab(names[i]);
                if (prefab != null)
                {
                    break;
                }
            }

            if (prefab == null)
            {
                return false;
            }

            GameObject hold = new GameObject("vc-hold");
            hold.SetActive(false);
            GameObject copy = Object.Instantiate(prefab, hold.transform);
            copy.name = "vc-spring";
            Component[] parts = copy.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < parts.Length; i++)
            {
                Component part = parts[i];
                if (part == null
                    || part is Transform
                    || part is MeshFilter
                    || part is MeshRenderer
                    || part is SkinnedMeshRenderer)
                {
                    continue;
                }

                Object.DestroyImmediate(part);
            }

            copy.transform.SetParent(trap.transform, false);
            Object.Destroy(hold);
            copy.transform.localPosition = foot;
            Vector3 along = tip - foot;
            if (along.sqrMagnitude > 0.0001f)
            {
                copy.transform.localRotation = Quaternion.FromToRotation(Vector3.up, along.normalized);
            }

            copy.transform.localScale = new Vector3(0.62f, 0.78f, 0.62f);
            return true;
        }

        private static void PlaceStem(GameObject trap, Vector3 pos, Vector3 along, float thick, float length, Material mat, Color fallback)
        {
            if (length < 0.02f)
            {
                return;
            }

            GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Collider body = piece.GetComponent<Collider>();
            if (body != null)
            {
                Object.Destroy(body);
            }

            piece.transform.SetParent(trap.transform, false);
            piece.transform.localPosition = pos;
            if (along.sqrMagnitude > 0.0001f)
            {
                piece.transform.localRotation = Quaternion.FromToRotation(Vector3.up, along.normalized);
            }

            piece.transform.localScale = new Vector3(thick, length * 0.5f, thick);
            Renderer renderer = piece.GetComponent<Renderer>();
            if (renderer == null)
            {
                return;
            }

            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            if (mat != null)
            {
                renderer.sharedMaterial = mat;
                return;
            }

            PaintTrap(renderer, fallback);
        }

        private static Material trapWood;
        private static Material trapCord;
        private static Shader trapShader;
        private static Texture2D trapWhite;

        private static Material TrapMaterial(bool cord)
        {
            if (trapWood == null && ZNetScene.instance != null)
            {
                GameObject wood = ZNetScene.instance.GetPrefab("Wood");
                Renderer sourceRenderer = wood == null ? null : wood.GetComponentInChildren<Renderer>(true);
                Material source = sourceRenderer == null ? null : sourceRenderer.sharedMaterial;
                if (source != null)
                {
                    trapWood = new Material(source);
                    trapWood.name = "vc-trap-wood";
                    trapCord = new Material(source);
                    trapCord.name = "vc-trap-cord";
                    if (trapCord.HasProperty("_Color"))
                    {
                        Color tint = trapCord.GetColor("_Color");
                        trapCord.SetColor("_Color", new Color(
                            Mathf.Clamp01((tint.r * 0.75f) + 0.28f),
                            Mathf.Clamp01((tint.g * 0.65f) + 0.2f),
                            Mathf.Clamp01((tint.b * 0.45f) + 0.1f)));
                    }
                }
            }

            return cord ? trapCord : trapWood;
        }

        private static void PaintTrap(Renderer renderer, Color color)
        {
            if (renderer == null)
            {
                return;
            }

            if (trapShader == null)
            {
                trapShader = Shader.Find("Custom/Piece");
                if (trapShader == null)
                {
                    trapShader = Shader.Find("Custom/Creature");
                }
            }

            if (trapShader == null)
            {
                return;
            }

            if (trapWhite == null)
            {
                trapWhite = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                trapWhite.SetPixel(0, 0, Color.white);
                trapWhite.Apply();
            }

            Material mat = new Material(trapShader);
            mat.name = "vc-trap";
            mat.color = color;
            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", color);
            }

            if (mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", trapWhite);
            }

            if (mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor("_EmissionColor", Color.black);
            }

            if (mat.HasProperty("_Metallic"))
            {
                mat.SetFloat("_Metallic", 0f);
            }

            if (mat.HasProperty("_Glossiness"))
            {
                mat.SetFloat("_Glossiness", 0.04f);
            }

            renderer.sharedMaterial = mat;
        }

        private sealed class RootTrap : MonoBehaviour
        {
            public long OwnerId;
            public string SkillId;
            public float Seconds = 12f;
            public float RootFor = 5f;
            private float age;
            private float scan;
            private readonly List<Character> near = new List<Character>();

            private void Update()
            {
                age += Time.deltaTime;
                if (age >= Seconds)
                {
                    Object.Destroy(gameObject);
                    return;
                }

                scan += Time.deltaTime;
                if (scan < 0.25f)
                {
                    return;
                }

                scan = 0f;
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

                SkillDef skill = SkillCatalog.Find(SkillId);
                near.Clear();
                Character.GetCharactersInRange(transform.position, 2.4f, near);
                Character caught = null;
                for (int i = 0; i < near.Count; i++)
                {
                    Character foe = near[i];
                    if (foe == null || foe == owner || foe is Player || foe.IsTamed() || foe.IsDead())
                    {
                        continue;
                    }

                    caught = foe;
                    break;
                }

                if (caught == null || skill == null)
                {
                    return;
                }

                ApplySlow(caught, Boss(caught) ? 0.55f : skill.A, RootFor, 0f, skill);
                EffectVisuals.Flash(transform.position, "green", 3f);
                Object.Destroy(gameObject);
            }
        }

        private sealed class DecoyLife : MonoBehaviour
        {
            public float Seconds = 8f;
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

                Object.Destroy(gameObject);
            }
        }

        public static bool Boss(Character character)
        {
            if (character == null)
            {
                return false;
            }

            string name = character.gameObject.name.ToLowerInvariant();
            return name.IndexOf("eikthyr") >= 0 || name.IndexOf("gd_king") >= 0 || name.IndexOf("bonemass") >= 0 || name.IndexOf("dragon") >= 0 || name.IndexOf("goblinking") >= 0 || name.IndexOf("seekerqueen") >= 0 || name.IndexOf("fader") >= 0;
        }

        private static void AddPaladinBuffLines(List<string> lines, Player player, SkillDef skill)
        {
            if (skill == null || skill.ClassId != "paladin")
            {
                return;
            }

            if (HolyWeapon.Is(skill))
            {
                lines.Add("Seconds " + HolyWeapon.Duration(player, skill).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
                lines.Add("Bonus damage " + (HolyWeapon.BonusShare(player) * 100f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%");
                lines.Add("Cooldown " + CooldownOf(player, skill).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "s");
            }
            else if (ChannelDivinityUndead.Is(skill))
            {
                float f = ChannelDivinityUndead.Factor(player);
                lines.Add("Heal " + (100f * f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "% of missing health");
                lines.Add("Armor +" + (50f * f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%");
                lines.Add("Damage +" + (25f * f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%");
                lines.Add("Undead damage +" + ChannelDivinityUndead.Percent(player).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%");
                lines.Add("Seconds " + SkillMath.Lasting(player, skill).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        /// <summary>
        /// Reach used by Paladin Cleave before its small margin: the equipped weapon's melee reach.
        /// </summary>
        /// <param name="player">The paladin.</param>
        /// <returns>Reach in meters.</returns>
        internal static float CleaveReach(Player player)
        {
            return MeleeWeaponReach(player);
        }

        /// <summary>
        /// Marks the current Paladin Cleave as accepted.
        /// </summary>
        internal static void AcceptCleave()
        {
            Accept();
        }

        internal static void AcceptMonk()
        {
            Accept();
        }

        internal static float MonkHitDamage(Player player, SkillDef skill)
        {
            return HitAmount(player, skill, skill.A);
        }

        internal static Character MonkAim(Player player, float reach, out bool tooFar)
        {
            Aim aim = FoeAim(player, reach);
            tooFar = aim.TooFar;
            return aim.Target;
        }

        internal static void MonkEachEnemy(Vector3 origin, float radius, Player player, System.Action<Character> action)
        {
            EachEnemy(origin, radius, player, action);
        }

        internal static bool MonkIsBoss(Character foe)
        {
            return Boss(foe);
        }

        internal static void MonkRelease(Character foe, long playerId)
        {
            Release(foe, playerId);
        }

    }

    /// <summary>
    /// Pulses heal or slow around a placed totem.
    /// </summary>
    public class TotemPulse : MonoBehaviour
    {
        public long OwnerId;
        public string SkillId;
        public float Seconds = 12f;
        public float Radius = 8f;
        private float age;
        private float tick;

        private void Update()
        {
            age += Time.deltaTime;
            tick += Time.deltaTime;
            if (age >= Seconds)
            {
                Object.Destroy(gameObject);
                return;
            }

            if (tick < 2f || GameRefs.Players == null)
            {
                return;
            }

            tick = 0f;
            Player owner = null;
            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                if (GameRefs.Players[i] != null && GameRefs.Players[i].GetPlayerID() == OwnerId)
                {
                    owner = GameRefs.Players[i];
                    break;
                }
            }

            if (owner == null)
            {
                return;
            }

            if ((Mathf.FloorToInt(age) % 4) == 0)
            {
                Character[] all = Object.FindObjectsOfType<Character>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] == null || all[i] is Player || all[i].IsTamed())
                    {
                        continue;
                    }

                    if (Vector3.Distance(transform.position, all[i].transform.position) <= Radius)
                    {
                        SkillDef totem = SkillCatalog.Find(SkillId);
                        Statuses.FromSkill(all[i], "vc_slow", "slow", 3f, 0.3f, totem, true, delegate (ClassStatus status)
                        {
                            status.SpeedMul = 0.7f;
                        });
                    }
                }
            }
            else
            {
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Player player = GameRefs.Players[i];
                    if (player != null && Vector3.Distance(transform.position, player.transform.position) <= Radius)
                    {
                        player.Heal(6f, true);
                    }
                }
            }
        }
    
}
}
