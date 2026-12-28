using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Ranger shots that change a later arrow, the line of a Shared Quarry, and the boar that hunts it.
    /// A boar can be spawned, but AnimalAI has no attack target, so the driver moves it and lands the bites.
    /// </summary>
    public static class RangerKit
    {
        private const float LineReach = 42f;
        private const float LineWidth = 2.25f;
        private const float MarkSeconds = 16f;
        private const float StillSpeed = 0.35f;
        private const float BreakSpeed = 0.6f;
        private const string QuickStepDustRpc = "VC_QuickStepDust";
        private const float QuickStepDustInterval = 0.11f;
        private const float QuickStepMoveSpeed = 1.5f;
        private static float nextQuickStepDust;
        private static int quickStepFoot;

        /// <summary>
        /// Registers the synced Quick Step foot-dust visual effect RPC.
        /// </summary>
        public static void Register()
        {
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.Register<Vector3>(QuickStepDustRpc, OnQuickStepDust);
            }
        }

        /// <summary>
        /// Emits synced dust puffs at the local Ranger's feet while Quick Step is active and the player is running on the ground.
        /// </summary>
        /// <param name="player">The Ranger being updated.</param>
        public static void TickQuickStepDust(Player player)
        {
            if (player == null || player != Player.m_localPlayer || player.IsDead())
            {
                return;
            }

            ClassStatus buff = Statuses.Find(player, "vc_buff");
            if (buff == null || buff.SpeedMul <= 1.001f)
            {
                return;
            }

            if (!player.IsOnGround() || FlatSpeed(player) < QuickStepMoveSpeed)
            {
                return;
            }

            if (Time.time < nextQuickStepDust)
            {
                return;
            }

            nextQuickStepDust = Time.time + QuickStepDustInterval;
            quickStepFoot = (quickStepFoot + 1) & 1;
            Vector3 velocity = player.GetVelocity();
            velocity.y = 0f;
            Vector3 forward = velocity.sqrMagnitude > 0.01f ? velocity.normalized : player.transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            float side = quickStepFoot == 0 ? -0.22f : 0.22f;
            Vector3 footPos = player.transform.position + (right * side) - (forward * 0.25f) + (Vector3.up * 0.08f);
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, QuickStepDustRpc, footPos);
            }
            else
            {
                SpawnQuickStepDust(footPos);
            }
        }

        private static void OnQuickStepDust(long sender, Vector3 at)
        {
            SpawnQuickStepDust(at);
        }

        private static void SpawnQuickStepDust(Vector3 at)
        {
            Puff.Burst(at, new Color(0.68f, 0.58f, 0.44f, 0.62f), 5, 0.16f, 1.35f, 0.75f, 0.35f, 0.5f, 0.48f);
        }

        private struct LineFlight
        {
            public long PlayerId;
            public Vector3 From;
        }

        private static readonly Dictionary<long, Vector3> primedFrom = new Dictionary<long, Vector3>();
        private static readonly Dictionary<int, LineFlight> flights = new Dictionary<int, LineFlight>();

        /// <summary>
        /// Adds the boar driver once, on the machine that owns the creature.
        /// </summary>
        /// <param name="boar">The ranger's living boar. Null and any other creature are ignored.</param>
        public static void Ensure(Character boar)
        {
            if (!IsRangerBoar(boar) || boar.GetComponent<RangerBoarDrive>() != null)
            {
                return;
            }

            ZNetView view = boar.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && !view.IsOwner())
            {
                return;
            }

            boar.gameObject.AddComponent<RangerBoarDrive>();
        }

        /// <summary>
        /// Reads a primed arrow before it is consumed. A still Aimed Shot is flagged, and a Shared Quarry shot remembers the eye.
        /// </summary>
        /// <param name="player">The character loosing the arrow. Null primes nothing.</param>
        /// <param name="weapon">The weapon that is firing. Only a bow can prime.</param>
        /// <param name="stillDraw">Set when this is a ranger Aimed Shot loosed while standing still.</param>
        public static void NoteLine(Player player, ItemDrop.ItemData weapon, out bool stillDraw)
        {
            stillDraw = false;
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            primedFrom.Remove(id);
            if (ClassSave.GetClassId(player) != "ranger" || !IsBow(weapon))
            {
                return;
            }

            ClassStatus nock = Statuses.Find(player, "vc_nock");
            if (nock == null || string.IsNullOrEmpty(nock.m_name))
            {
                return;
            }

            SkillDef shot = SkillMath.Best(player, "shot");
            if (shot != null && (nock.m_name == shot.Name || SkillCast.NockHas(player, shot.Button)) && FlatSpeed(player) <= StillSpeed)
            {
                stillDraw = true;
            }

            SkillDef line = SkillMath.Best(player, "true");
            if (line == null || line.Arg == null || line.Arg.IndexOf("line") < 0 || (nock.m_name != line.Name && !SkillCast.NockHas(player, line.Button)))
            {
                return;
            }

            primedFrom[id] = player.GetEyePoint();
        }

        /// <summary>
        /// Adds Solid Form's damage bonus onto an Aimed Shot that was loosed while standing still.
        /// </summary>
        /// <param name="player">The ranger who fired. Other classes are ignored.</param>
        /// <param name="hitData">The hit copied onto the arrow. Null does nothing.</param>
        /// <param name="stillDraw">True when NoteLine saw a still Aimed Shot.</param>
        public static void AddStillDraw(Player player, HitData hitData, bool stillDraw)
        {
            if (!stillDraw || player == null || hitData == null || ClassSave.GetClassId(player) != "ranger")
            {
                return;
            }

            if (SkillMath.Stat(player, "rngDraw") <= 0f)
            {
                return;
            }

            hitData.ApplyModifier(1f + StillDrawBonus(player));
        }

        /// <summary>Ranger level where Solid Form is learned and its bonus is 5%.</summary>
        private const int StillDrawStartLevel = 38;

        /// <summary>
        /// Solid Form's damage bonus for an Aimed Shot loosed while standing still: 5% at level 38, rising linearly to 20% at level 80.
        /// </summary>
        /// <param name="player">The ranger whose level sets the bonus.</param>
        /// <returns>The bonus as a fraction, from 0.05 to 0.20.</returns>
        public static float StillDrawBonus(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : StillDrawStartLevel;
            float t = Mathf.Clamp01((level - StillDrawStartLevel) / (float)(80 - StillDrawStartLevel));
            return 0.05f + (0.15f * t);
        }

        /// <summary>
        /// Remembers a Shared Quarry arrow until it hits.
        /// </summary>
        /// <param name="projectile">The projectile that was just set up. Null does nothing.</param>
        /// <param name="owner">The character that fired. Ignored unless it is a ranger with a primed line.</param>
        public static void ArmFlight(Projectile projectile, Character owner)
        {
            Player player = owner as Player;
            if (projectile == null || player == null)
            {
                return;
            }

            Vector3 from;
            if (!primedFrom.TryGetValue(player.GetPlayerID(), out from))
            {
                return;
            }

            primedFrom.Remove(player.GetPlayerID());
            if (flights.Count > 24)
            {
                flights.Clear();
            }

            LineFlight flight = new LineFlight();
            flight.PlayerId = player.GetPlayerID();
            flight.From = from;
            flights[projectile.GetInstanceID()] = flight;
        }

        /// <summary>
        /// Marks every foe along a Shared Quarry arrow, including foes past the body it stuck in.
        /// The vanilla arrow stops on the first body, so the quarry line is extended through that point.
        /// </summary>
        /// <param name="projectile">The arrow that hit. An arrow that was not a line shot is ignored.</param>
        /// <param name="collider">The collider that stopped the arrow. Terrain has no character.</param>
        /// <param name="hitPoint">The world point of the hit. The line runs from the eye through this point.</param>
        public static void DeliverLine(Projectile projectile, Collider collider, Vector3 hitPoint)
        {
            if (projectile == null)
            {
                return;
            }

            int id = projectile.GetInstanceID();
            LineFlight flight;
            if (!flights.TryGetValue(id, out flight))
            {
                return;
            }

            flights.Remove(id);
            Player player = Find(flight.PlayerId);
            if (player == null || player.IsDead() || ClassSave.GetClassId(player) != "ranger")
            {
                return;
            }

            Vector3 dir = hitPoint - flight.From;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.25f)
            {
                dir = player.transform.forward;
                dir.y = 0f;
            }

            if (dir.sqrMagnitude < 0.01f)
            {
                return;
            }

            Vector3 end = flight.From + (dir.normalized * LineReach);
            SkillDef skill = SkillMath.Best(player, "true");
            float power = 0.35f * SkillMath.Power(player) * SkillMath.GrowthMild(player);
            if (power < 0.05f)
            {
                power = 0.05f;
            }

            int marked = 0;
            Character direct = collider != null ? collider.GetComponentInParent<Character>() : null;
            if (MarkFoe(player, direct, power, skill))
            {
                marked++;
            }

            List<Character> near = new List<Character>();
            Character.GetCharactersInRange(player.transform.position, LineReach + 4f, near);
            for (int i = 0; i < near.Count; i++)
            {
                Character foe = near[i];
                if (foe == direct || !IsFoe(foe))
                {
                    continue;
                }

                Vector3 point = foe.transform.position + Vector3.up;
                if (SegmentDistance(point, flight.From, end) > LineWidth)
                {
                    continue;
                }

                if (MarkFoe(player, foe, power, skill))
                {
                    marked++;
                }
            }

            if (marked > 0)
            {
                EffectVisuals.Say(player, "The line is marked.");
            }
        }

        /// <summary>
        /// Drops camouflage once the ranger takes a real step.
        /// </summary>
        /// <param name="player">The ranger who might be hidden. Other classes are ignored.</param>
        public static void BreakCamouflage(Player player)
        {
            if (player == null || ClassSave.GetClassId(player) != "ranger" || !Statuses.Has(player, "vc_stealth"))
            {
                return;
            }

            if (FlatSpeed(player) < BreakSpeed)
            {
                return;
            }

            Statuses.Clear(player, "vc_stealth");
            EffectVisuals.Say(player, "You moved.");
        }

        /// <summary>
        /// The marked quarry the boar should bite, or the nearest close foe when nothing is marked.
        /// </summary>
        /// <param name="owner">The ranger the boar follows. Null returns null.</param>
        /// <returns>The foe to chase, or null when nothing is in range.</returns>
        public static Character PickQuarry(Player owner)
        {
            if (owner == null)
            {
                return null;
            }

            List<Character> near = new List<Character>();
            Character.GetCharactersInRange(owner.transform.position, 48f, near);
            Character marked = null;
            float markedDist = 48f;
            Character close = null;
            float closeDist = 16f;
            for (int i = 0; i < near.Count; i++)
            {
                Character foe = near[i];
                if (!IsFoe(foe))
                {
                    continue;
                }

                float dist = Vector3.Distance(owner.transform.position, foe.transform.position);
                ClassStatus mark = Statuses.Find(foe, "vc_mark");
                if (mark != null && mark.Token == "bow" && mark.Power > 0.001f && dist < markedDist)
                {
                    marked = foe;
                    markedDist = dist;
                }

                if (dist < closeDist)
                {
                    close = foe;
                    closeDist = dist;
                }
            }

            return marked != null ? marked : close;
        }

        /// <summary>
        /// Pierce for one boar bite before Hunter's Mark. The mark itself is applied when the hit lands.
        /// </summary>
        /// <param name="owner">The ranger whose level scales the bite.</param>
        /// <param name="mark">The boar's pet mark. Null uses only the base bite.</param>
        /// <returns>The pierce amount before the quarry mark.</returns>
        public static float BiteAmount(Player owner, PetMark mark)
        {
            float bonus = 8f;
            if (mark != null)
            {
                bonus = mark.BaseBonus > 0f ? mark.BaseBonus : mark.Bonus;
            }

            int level = owner != null ? Progress.GetLevel(owner) : 1;
            return (8f + bonus) * PetService.DamageScale(level) * SkillMath.Power(owner);
        }

        /// <summary>
        /// Steps a boar toward a point on the ground. It stops inside <paramref name="stop"/>.
        /// </summary>
        /// <param name="boar">The boar to move. Null does nothing.</param>
        /// <param name="dest">World point to approach.</param>
        /// <param name="speed">Meters per second along the ground.</param>
        /// <param name="stop">Distance at which the boar is close enough and should not step.</param>
        public static void MoveToward(Character boar, Vector3 dest, float speed, float stop)
        {
            if (boar == null)
            {
                return;
            }

            Vector3 pos = boar.transform.position;
            Vector3 flat = dest - pos;
            flat.y = 0f;
            float dist = flat.magnitude;
            if (dist <= stop || dist < 0.05f)
            {
                return;
            }

            Vector3 step = flat.normalized * Mathf.Min(dist - stop, speed * Time.deltaTime);
            Vector3 next = pos + step;
            next.y = Mathf.MoveTowards(pos.y, dest.y, Time.deltaTime * 4f);
            boar.transform.position = next;
            boar.transform.rotation = Quaternion.LookRotation(flat.normalized);
            Rigidbody body = boar.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.position = next;
            }
        }

        /// <summary>
        /// True when this creature is a living boar owned by a ranger.
        /// </summary>
        /// <param name="boar">The creature to test. Null is not a ranger boar.</param>
        /// <returns>True when the driver should run this boar.</returns>
        public static bool IsRangerBoar(Character boar)
        {
            if (boar == null || boar.IsDead())
            {
                return false;
            }

            PetMark mark = boar.GetComponent<PetMark>();
            if (mark == null || mark.PrefabName != "Boar")
            {
                return false;
            }

            Player owner = PetService.Owner(boar);
            return owner != null && ClassSave.GetClassId(owner) == "ranger";
        }

        /// <summary>
        /// True when this creature is a living Companion owned by a ranger (Boar, Wolf, or Neck).
        /// </summary>
        /// <param name="companion">The creature to test. Null is not a ranger companion.</param>
        /// <returns>True when the creature is a ranger's primary companion.</returns>
        public static bool IsRangerCompanion(Character companion)
        {
            if (companion == null || companion.IsDead())
            {
                return false;
            }

            PetMark mark = companion.GetComponent<PetMark>();
            if (mark == null || mark.Slot != 0)
            {
                return false;
            }

            Player owner = PetService.Owner(companion);
            return owner != null && ClassSave.GetClassId(owner) == "ranger";
        }

        /// <summary>
        /// True when the boar and a bow mark should treat this creature as a quarry.
        /// </summary>
        /// <param name="creature">The creature to test. Players, tames, and pets are not quarries.</param>
        /// <returns>True when it can be marked and bitten.</returns>
        public static bool IsFoe(Character creature)
        {
            if (creature == null || creature.IsDead() || creature is Player || creature.IsTamed())
            {
                return false;
            }

            if (creature.GetComponent<PetMark>() != null || creature.GetFaction() == Character.Faction.Players)
            {
                return false;
            }

            return true;
        }

        private static bool MarkFoe(Player player, Character foe, float power, SkillDef skill)
        {
            if (!IsFoe(foe))
            {
                return false;
            }

            Statuses.FromSkill(foe, "vc_mark", "bow", MarkSeconds, power, skill, true);
            EffectVisuals.Flash(foe.transform.position + Vector3.up, "gold", 3f);
            return true;
        }

        private static float FlatSpeed(Player player)
        {
            Vector3 velocity = player.GetVelocity();
            velocity.y = 0f;
            return velocity.magnitude;
        }

        private static bool IsBow(ItemDrop.ItemData weapon)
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

        private static Player Find(long id)
        {
            List<Player> players = GameRefs.Players;
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null && player.GetPlayerID() == id)
                {
                    return player;
                }
            }

            return null;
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
    }

    /// <summary>
    /// Moves a ranger's boar onto its quarry and bites. AnimalAI cannot point a boar at a foe.
    /// </summary>
    public class RangerBoarDrive : MonoBehaviour
    {
        private float nextPick;
        private float nextBite;
        private Character quarry;

        private void LateUpdate()
        {
            Character self = GetComponent<Character>();
            if (!RangerKit.IsRangerBoar(self))
            {
                return;
            }

            ZNetView view = GetComponent<ZNetView>();
            if (view != null && view.IsValid() && !view.IsOwner())
            {
                return;
            }

            AnimalAI brain = GetComponent<AnimalAI>();
            if (brain != null && brain.enabled)
            {
                brain.enabled = false;
            }

            if (self.m_name == "Companion")
            {
                self.m_name = "Boar";
            }

            Player owner = PetService.Owner(self);
            if (owner == null || owner.IsDead())
            {
                return;
            }

            if (Time.time >= nextPick || quarry == null || quarry.IsDead() || !RangerKit.IsFoe(quarry))
            {
                nextPick = Time.time + 0.25f;
                quarry = RangerKit.PickQuarry(owner);
            }

            if (quarry == null)
            {
                RangerKit.MoveToward(self, owner.transform.position + (owner.transform.right * 1.5f), 5.5f, 2.8f);
                return;
            }

            Vector3 look = quarry.transform.position - self.transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f)
            {
                self.transform.rotation = Quaternion.LookRotation(look.normalized);
            }

            if (look.magnitude > 2.15f)
            {
                Vector3 dest = quarry.transform.position;
                Vector3 fromOwner = dest - owner.transform.position;
                if (fromOwner.magnitude > 30f)
                {
                    dest = owner.transform.position + (fromOwner.normalized * 30f);
                }

                RangerKit.MoveToward(self, dest, 7f, 0.4f);
                return;
            }

            if (Time.time < nextBite)
            {
                return;
            }

            nextBite = Time.time + 1.35f;
            EffectVisuals.Hit(quarry, self, "pierce", RangerKit.BiteAmount(owner, self.GetComponent<PetMark>()), true);
        }
    }

    /// <summary>
    /// Puts Solid Form and a Shared Quarry prime on the arrow as it is baked.
    /// </summary>
    [HarmonyPatch(typeof(SkillCast), nameof(SkillCast.BakeArrow))]
    public static class RangerDrawPatch
    {
        /// <summary>
        /// Notes a still Aimed Shot and a Shared Quarry nock before the prime is consumed.
        /// </summary>
        /// <param name="player">The character firing. Null primes nothing.</param>
        /// <param name="weapon">The weapon that is firing. Only a bow is noted.</param>
        /// <param name="__state">True when Solid Form should add its damage bonus after the bake.</param>
        public static void Prefix(Player player, ItemDrop.ItemData weapon, out bool __state)
        {
            RangerKit.NoteLine(player, weapon, out __state);
        }

        /// <summary>
        /// Adds the still-draw pierce after the primed arrow's own damage is written.
        /// </summary>
        /// <param name="player">The character who fired.</param>
        /// <param name="hitData">The hit copied onto the projectile.</param>
        /// <param name="__state">True when the prefix saw a still Aimed Shot.</param>
        public static void Postfix(Player player, HitData hitData, bool __state)
        {
            RangerKit.AddStillDraw(player, hitData, __state);
        }
    }

    /// <summary>
    /// Attaches a primed Shared Quarry line to the projectile that was just fired.
    /// </summary>
    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
    public static class RangerLineArmPatch
    {
        /// <summary>
        /// Stores the eye point on this arrow when the ranger loosed Shared Quarry.
        /// </summary>
        /// <param name="__instance">The projectile that was just set up.</param>
        /// <param name="owner">The character that fired.</param>
        public static void Postfix(Projectile __instance, Character owner)
        {
            RangerKit.ArmFlight(__instance, owner);
        }
    }

    /// <summary>
    /// Marks the quarry line when a Shared Quarry arrow hits.
    /// </summary>
    [HarmonyPatch(typeof(Projectile), nameof(Projectile.OnHit))]
    public static class RangerLineHitPatch
    {
        /// <summary>
        /// Marks foes along the shot, past the body that stopped the arrow.
        /// </summary>
        /// <param name="__instance">The arrow that hit.</param>
        /// <param name="collider">The collider that was hit.</param>
        /// <param name="hitPoint">The world point of the hit.</param>
        public static void Postfix(Projectile __instance, Collider collider, Vector3 hitPoint)
        {
            RangerKit.DeliverLine(__instance, collider, hitPoint);
        }
    }

    /// <summary>
    /// Breaks camouflage when the ranger walks, and wakes the boar driver.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.Update))]
    public static class RangerPlayerPatch
    {
        /// <summary>
        /// Clears a step out of camouflage and makes sure the boar has its driver.
        /// </summary>
        /// <param name="__instance">The player who just updated.</param>
        public static void Postfix(Player __instance)
        {
            if (__instance == null || ClassSave.GetClassId(__instance) != "ranger")
            {
                return;
            }

            RangerKit.BreakCamouflage(__instance);
            RangerKit.TickQuickStepDust(__instance);
            RangerKit.Ensure(PetService.Pet(__instance, 0));
        }
    }

    /// <summary>
    /// Wakes the boar driver from the animal itself, in case the owner's player update is not running here.
    /// </summary>
    [HarmonyPatch(typeof(AnimalAI), nameof(AnimalAI.UpdateAI))]
    public static class RangerBoarWakePatch
    {
        /// <summary>
        /// Adds the driver the first time a ranger boar thinks.
        /// </summary>
        /// <param name="__instance">The animal that just thought.</param>
        public static void Postfix(AnimalAI __instance)
        {
            if (__instance == null)
            {
                return;
            }

            RangerKit.Ensure(__instance.GetComponent<Character>());
        }
    }

    /// <summary>
    /// Hunter's Mark makes the ranger's boar hit harder. Bow marks already do that for arrows.
    /// </summary>
    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    public static class RangerBoarMarkPatch
    {
        /// <summary>
        /// Multiplies a ranger boar's hit when the quarry wears a bow mark.
        /// </summary>
        /// <param name="__instance">The creature being hit.</param>
        /// <param name="hit">The hit about to land. Null does nothing.</param>
        public static void Prefix(Character __instance, HitData hit)
        {
            if (hit == null || __instance == null)
            {
                return;
            }

            Character source = hit.GetAttacker();
            if (source == null || source is Player || !RangerKit.IsRangerCompanion(source))
            {
                return;
            }

            ClassStatus mark = Statuses.Find(__instance, "vc_mark");
            if (mark == null || mark.Token != "bow" || mark.Power <= 0.001f)
            {
                return;
            }

            hit.ApplyModifier(1f + mark.Power);
        }
    }
}
