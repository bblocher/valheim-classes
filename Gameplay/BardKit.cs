using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Bard stab, coda, the battle-song pierce bonus, and the Ease song's stamina cut.
    /// Songs stay on the shared song op. This does not start or stop them.
    /// </summary>
    public static class BardKit
    {
        private const string StabOp = "brdstab";
        private const string CodaOp = "brdcoda";
        private const float StabReach = 4.2f;
        private const float Earshot = 20f;
        private const float BattleFloor = 0.5f;
        private const float EaseFloor = 0.2f;
        private const float EaseCap = 0.55f;

        /// <summary>
        /// Pierce into the foe in front of the bard. Costs stamina. Misses spend nothing.
        /// </summary>
        /// <param name="player">The bard stabbing. A null player or any other class does not land.</param>
        /// <param name="skill">The stab or Drive row. Its A is the base pierce before charisma, level, Accent, and a battle song.</param>
        /// <returns>True when the pierce landed.</returns>
        [ClassCast(StabOp)]
        public static bool Stab(Player player, SkillDef skill)
        {
            if (!IsBard(player) || skill == null)
            {
                return false;
            }

            bool tooFar;
            Character foe = FrontFoe(player, StabReach, out tooFar);
            if (foe == null)
            {
                EffectVisuals.Say(player, tooFar ? "Target too far." : "No target.");
                return false;
            }

            EffectVisuals.Hit(foe, player, "pierce", Strike(player, skill), true);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Pierce every foe around the bard. Costs stamina. An empty circle spends nothing.
        /// </summary>
        /// <param name="player">The bard. A null player or any other class does not land.</param>
        /// <param name="skill">The Coda row. A is the base pierce. B is the radius in meters.</param>
        /// <returns>True when at least one foe was hit.</returns>
        [ClassCast(CodaOp)]
        public static bool Coda(Player player, SkillDef skill)
        {
            if (!IsBard(player) || skill == null)
            {
                return false;
            }

            float radius = CodaRadius(skill);
            int hits = 0;
            List<Character> all = Character.GetAllCharacters();
            if (all != null)
            {
                Vector3 at = player.transform.position;
                float amount = Strike(player, skill);
                for (int i = 0; i < all.Count; i++)
                {
                    Character foe = all[i];
                    if (!HostileNear(player, foe, at, radius))
                    {
                        continue;
                    }

                    EffectVisuals.Hit(foe, player, "pierce", amount, false);
                    hits++;
                }
            }

            if (hits == 0)
            {
                EffectVisuals.Say(player, "No one is close enough.");
                return false;
            }

            EffectVisuals.Flash(player.transform.position, "pierce", radius + 1.5f);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Refuses Stab and Coda before the shared cast spends stamina, when nothing is there to hit.
        /// The shared hook still spends if a handler returns false, so the miss has to stop here.
        /// </summary>
        [HarmonyPatch(typeof(SkillCast), nameof(SkillCast.Use))]
        public static class CastGate
        {
            /// <summary>
            /// Stops a bard Stab or Coda that has no foe in reach.
            /// </summary>
            /// <param name="player">The player pressing the skill. Other classes are left alone.</param>
            /// <param name="skill">The row about to be cast. Other ops are left alone.</param>
            /// <returns>False when this cast should not run. True when the shared cast should continue.</returns>
            public static bool Prefix(Player player, SkillDef skill)
            {
                if (player == null || skill == null || !IsOurOp(skill.Op) || !IsBard(player))
                {
                    return true;
                }

                if (skill.Op == CodaOp)
                {
                    if (FoesNear(player, CodaRadius(skill)) > 0)
                    {
                        return true;
                    }

                    EffectVisuals.Say(player, "No one is close enough.");
                    return false;
                }

                bool tooFar;
                if (FrontFoe(player, StabReach, out tooFar) != null)
                {
                    return true;
                }

                EffectVisuals.Say(player, tooFar ? "Target too far." : "No target.");
                return false;
            }
        }

        /// <summary>
        /// Adds Accent and the battle-song bonus to a bard's class pierce hits.
        /// Weapon swings are left to the song's own damage and attack-speed tokens.
        /// </summary>
        [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
        public static class PiercePatch
        {
            /// <summary>
            /// Multiplies pierce on a bard class hit while Accent or a battle song is up.
            /// </summary>
            /// <param name="hit">The hit about to land. Null, weapon swings, and other classes are left alone.</param>
            public static void Prefix(HitData hit)
            {
                if (hit == null || !EffectVisuals.IsClassHit(hit.m_statusEffectHash))
                {
                    return;
                }

                if (ZNet.instance != null && !ZNet.instance.IsServer())
                {
                    return;
                }

                Player bard = hit.GetAttacker() as Player;
                float mul = PierceMul(bard);
                if (mul <= 1.001f)
                {
                    return;
                }

                HitData.DamageTypes damage = hit.m_damage;
                if (damage.m_pierce <= 0f)
                {
                    return;
                }

                damage.m_pierce *= mul;
                hit.m_damage = damage;
            }
        }

        /// <summary>
        /// While Ease is playing, the bard and anyone in earshot spend less stamina.
        /// </summary>
        [HarmonyPatch(typeof(Player), nameof(Player.UseStamina))]
        public static class EasePatch
        {
            /// <summary>
            /// Shrinks a stamina cost when a bard in earshot is singing Ease.
            /// </summary>
            /// <param name="__instance">The player about to spend stamina. Null spends nothing.</param>
            /// <param name="v">The stamina cost. A nearby Ease song lowers it.</param>
            public static void Prefix(Player __instance, ref float v)
            {
                if (__instance == null || v <= 0f)
                {
                    return;
                }

                float cut = EaseCut(__instance);
                if (cut <= 0f)
                {
                    return;
                }

                v *= 1f - cut;
            }
        }

        private static bool IsBard(Player player)
        {
            return player != null && ClassSave.GetClassId(player) == "bard";
        }

        private static bool IsOurOp(string op)
        {
            return op == StabOp || op == CodaOp;
        }

        private static float Strike(Player player, SkillDef skill)
        {
            float cha = 1f + (Progress.AttributePoints(player, "cha") * 0.003f);
            return skill.A * SkillMath.Power(player) * SkillMath.Growth(player) * cha;
        }

        private static float PierceMul(Player bard)
        {
            if (!IsBard(bard))
            {
                return 1f;
            }

            float mul = 1f + SkillMath.Stat(bard, "accent");
            if (!SkillCast.AnySong(bard, "damage") && !SkillCast.AnySong(bard, "attack"))
            {
                return mul;
            }

            float sung = SkillCast.BestSongValue(bard, "damage");
            float march = SkillCast.BestSongValue(bard, "attack");
            if (march > sung)
            {
                sung = march;
            }

            // The floor shows while the song is still swelling. SongValue already doubles sung under Aria,
            // so the floor is added again and the whole battle bonus doubles with the songs.
            float extra = BattleFloor + sung;
            if (Statuses.Has(bard, "vc_aria"))
            {
                extra += BattleFloor;
            }

            return mul + extra;
        }

        private static float EaseCut(Player listener)
        {
            if (listener == null || GameRefs.Players == null)
            {
                return 0f;
            }

            float best = 0f;
            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player bard = GameRefs.Players[i];
                if (!IsBard(bard) || bard.IsDead())
                {
                    continue;
                }

                if (Vector3.Distance(bard.transform.position, listener.transform.position) > Earshot)
                {
                    continue;
                }

                if (!SkillCast.AnySong(bard, "ease"))
                {
                    continue;
                }

                float cut = SkillCast.BestSongValue(bard, "ease");
                if (cut < EaseFloor)
                {
                    cut = EaseFloor;
                }

                if (cut > best)
                {
                    best = cut;
                }
            }

            if (best > EaseCap)
            {
                best = EaseCap;
            }

            return best;
        }

        private static float CodaRadius(SkillDef skill)
        {
            float radius = skill != null && skill.B > 0f ? skill.B : 4.5f;
            if (radius > 5.5f)
            {
                radius = 5.5f;
            }

            return radius;
        }

        private static int FoesNear(Player player, float radius)
        {
            List<Character> all = Character.GetAllCharacters();
            if (player == null || all == null)
            {
                return 0;
            }

            int count = 0;
            Vector3 at = player.transform.position;
            for (int i = 0; i < all.Count; i++)
            {
                if (HostileNear(player, all[i], at, radius))
                {
                    count++;
                }
            }

            return count;
        }

        private static bool HostileNear(Player player, Character foe, Vector3 at, float radius)
        {
            if (foe == null || foe == player || foe.IsDead() || SkillCast.FriendlyTo(player, foe))
            {
                return false;
            }

            return Vector3.Distance(at, foe.transform.position) <= radius;
        }

        private static Character FrontFoe(Player player, float reach, out bool tooFar)
        {
            tooFar = false;
            if (player == null)
            {
                return null;
            }

            float dist = reach + 12f;
            if (dist < 20f)
            {
                dist = 20f;
            }

            RaycastHit[] hits = Physics.SphereCastAll(player.GetEyePoint(), 0.35f, player.GetLookDir(), dist);
            if (hits != null && hits.Length > 0)
            {
                SortHits(hits);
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
                        if (character == player || character.IsDead() || SkillCast.FriendlyTo(player, character))
                        {
                            continue;
                        }

                        foe = character;
                        foeDist = hit.distance;
                        break;
                    }

                    if (wall < 0f && SolidWall(hit, player))
                    {
                        wall = hit.distance;
                    }
                }

                bool blocked = foe != null && wall >= 0f && wall + 1.25f < foeDist;
                if (blocked || (foe == null && wall >= 0f))
                {
                    return null;
                }

                if (foe != null)
                {
                    float body = Vector3.Distance(player.transform.position, foe.transform.position);
                    if (foeDist <= reach && body <= reach + 2.25f)
                    {
                        return foe;
                    }

                    tooFar = true;
                    return null;
                }
            }

            return BodyFoe(player, reach, out tooFar);
        }

        private static Character BodyFoe(Player player, float reach, out bool tooFar)
        {
            tooFar = false;
            Vector3 forward = player.GetLookDir();
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f)
            {
                return null;
            }

            forward.Normalize();
            Vector3 origin = player.transform.position;
            Character best = null;
            float bestDot = 0.45f;
            bool farther = false;
            List<Character> all = Character.GetAllCharacters();
            if (all == null)
            {
                return null;
            }

            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == player || foe.IsDead() || SkillCast.FriendlyTo(player, foe))
                {
                    continue;
                }

                Vector3 gap = foe.transform.position - origin;
                gap.y = 0f;
                float dist = gap.magnitude;
                if (dist < 0.05f)
                {
                    continue;
                }

                float dot = Vector3.Dot(forward, gap / dist);
                if (dist <= reach + 1.25f && dot > bestDot)
                {
                    best = foe;
                    bestDot = dot;
                    farther = false;
                }
                else if (best == null && dist <= reach + 3.5f && dot > 0.65f)
                {
                    farther = true;
                }
            }

            if (best != null)
            {
                return best;
            }

            tooFar = farther;
            return null;
        }

        private static bool SolidWall(RaycastHit hit, Player player)
        {
            if (hit.collider == null || hit.collider.isTrigger)
            {
                return false;
            }

            if (hit.collider.GetComponent<Heightmap>() != null || hit.collider is TerrainCollider)
            {
                return false;
            }

            if (hit.collider.GetComponentInParent<Player>() == player || hit.collider.transform.IsChildOf(player.transform))
            {
                return false;
            }

            string name = hit.collider.name;
            if (string.IsNullOrEmpty(name) && hit.collider.gameObject != null)
            {
                name = hit.collider.gameObject.name;
            }

            return name == null || name.ToLowerInvariant().IndexOf("water") < 0;
        }

        private static void SortHits(RaycastHit[] hits)
        {
            for (int i = 1; i < hits.Length; i++)
            {
                RaycastHit key = hits[i];
                int j = i - 1;
                while (j >= 0 && hits[j].distance > key.distance)
                {
                    hits[j + 1] = hits[j];
                    j--;
                }

                hits[j + 1] = key;
            }
        }
    }
}
