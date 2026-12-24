using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Murder of Crows. Each crow is a one-health flying creature that wears the crow mesh.
    /// It stuns and hits one foe once, then stays beside it so the foe turns on the crow.
    /// </summary>
    public static class CrowSwarm
    {
        private const string Key = "vc_crow";
        private const float Life = 20f;
        private const float FindRange = 20f;
        private const float Speed = 13f;
        private const float StunSeconds = 1f;
        private static readonly AccessTools.FieldRef<Character, Rigidbody> bodyRef = AccessTools.FieldRefAccess<Character, Rigidbody>("m_body");
        private static readonly List<Brain> flock = new List<Brain>();

        /// <summary>
        /// Crows at this level: two when the skill is learned and ten at level 80.
        /// </summary>
        /// <param name="level">The druid's level.</param>
        /// <param name="learned">The level that teaches the skill.</param>
        /// <returns>A count from 2 to 10.</returns>
        public static int Count(int level, int learned)
        {
            float part = learned >= 80 ? 1f : Mathf.Clamp01((level - learned) / (float)(80 - learned));
            return Mathf.RoundToInt(Mathf.Lerp(2f, 10f, part));
        }

        /// <summary>
        /// True when this creature is one of the summoned crows.
        /// </summary>
        /// <param name="creature">The creature to check.</param>
        /// <returns>True for a crow.</returns>
        public static bool IsCrow(Character creature)
        {
            return creature != null && creature.GetComponent<Look>() != null;
        }

        /// <summary>
        /// Calls a fresh flock. Any crows this druid still has are sent away first.
        /// </summary>
        /// <param name="player">The druid.</param>
        /// <param name="count">How many crows to call.</param>
        /// <param name="damage">The direct physical damage of each crow's one hit.</param>
        /// <returns>False when there is no foe in reach or the game has no creature to carry the crow.</returns>
        public static bool Summon(Player player, int count, float damage)
        {
            if (player == null || ZNetScene.instance == null)
            {
                return false;
            }

            List<Character> foes = Foes(player.transform.position);
            if (foes.Count == 0)
            {
                EffectVisuals.Say(player, "No target.");
                return false;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab("Bat");
            if (prefab == null)
            {
                prefab = ZNetScene.instance.GetPrefab("Deathsquito");
            }

            if (prefab == null)
            {
                EffectVisuals.Say(player, "That summon is missing.");
                return false;
            }

            for (int i = flock.Count - 1; i >= 0; i--)
            {
                if (flock[i] == null)
                {
                    flock.RemoveAt(i);
                }
                else if (flock[i].Caster == player)
                {
                    Remove(flock[i].gameObject);
                    flock.RemoveAt(i);
                }
            }

            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                Vector3 start = player.transform.position + new Vector3(Mathf.Cos(angle) * 1.5f, 2.5f + ((i % 3) * 0.35f), Mathf.Sin(angle) * 1.5f);
                GameObject go = Object.Instantiate(prefab, start, player.transform.rotation);
                Character crow = go.GetComponent<Character>();
                ZNetView view = go.GetComponent<ZNetView>();
                if (crow == null || view == null || !view.IsValid())
                {
                    Remove(go);
                    continue;
                }

                view.GetZDO().Persistent = false;
                view.GetZDO().Set(Key, true);
                crow.SetTamed(true);
                crow.m_faction = Character.Faction.Players;
                crow.SetMaxHealth(1f);
                crow.SetHealth(1f);
                Dress(crow);
                Brain brain = go.AddComponent<Brain>();
                brain.Caster = player;
                brain.Target = foes[i % foes.Count];
                brain.Damage = damage;
                brain.Index = i;
                flock.Add(brain);
            }

            return true;
        }

        private static List<Character> Foes(Vector3 from)
        {
            List<Character> found = new List<Character>();
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe.IsDead() || foe is Player || foe.IsTamed() || foe.GetFaction() == Character.Faction.Players)
                {
                    continue;
                }

                // Passive wildlife is left alone so the flock goes for real enemies.
                if (foe.GetFaction() == Character.Faction.AnimalsVeg)
                {
                    continue;
                }

                if (Vector3.Distance(from, foe.transform.position) <= FindRange)
                {
                    found.Add(foe);
                }
            }

            found.Sort((a, b) => Vector3.Distance(from, a.transform.position).CompareTo(Vector3.Distance(from, b.transform.position)));
            return found;
        }

        private static void Remove(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            ZNetView view = go.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && ZNetScene.instance != null)
            {
                view.ClaimOwnership();
                ZNetScene.instance.Destroy(go);
                return;
            }

            Object.Destroy(go);
        }

        // Turns the carrier creature into a crow: no AI, loot, or sounds of its own, and the crow mesh in its place.
        private static void Dress(Character crow)
        {
            if (crow == null || crow.GetComponent<Look>() != null)
            {
                return;
            }

            crow.m_name = "Crow";
            BaseAI ai = crow.GetComponent<BaseAI>();
            if (ai != null)
            {
                ai.enabled = false;
            }

            CharacterDrop drop = crow.GetComponent<CharacterDrop>();
            if (drop != null)
            {
                Object.Destroy(drop);
            }

            AudioSource[] sounds = crow.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < sounds.Length; i++)
            {
                sounds[i].mute = true;
            }

            crow.gameObject.AddComponent<Look>().Build();
        }

        /// <summary>
        /// The crow mesh that stands in for the carrier creature on every machine.
        /// </summary>
        private sealed class Look : MonoBehaviour
        {
            private GameObject mesh;
            private Renderer[] own = new Renderer[0];
            private Animator[] animators = new Animator[0];
            private float age;

            public void Build()
            {
                if (ZNetScene.instance == null)
                {
                    return;
                }

                GameObject prefab = ZNetScene.instance.GetPrefab("Crow");
                if (prefab == null)
                {
                    prefab = ZNetScene.instance.GetPrefab("Seagal");
                }

                if (prefab == null)
                {
                    return;
                }

                own = GetComponentsInChildren<Renderer>(true);
                GameObject hold = new GameObject("vc-crow-hold");
                hold.SetActive(false);
                GameObject copy = Object.Instantiate(prefab, hold.transform);
                copy.name = "vc-crow-mesh";
                RandomFlyingBird bird = copy.GetComponent<RandomFlyingBird>();
                if (bird != null)
                {
                    if (!bird.m_singleModel && bird.m_landedModel != null)
                    {
                        bird.m_landedModel.SetActive(false);
                    }

                    if (bird.m_flyingModel != null)
                    {
                        bird.m_flyingModel.SetActive(true);
                    }
                }

                ShapeBody.Strip(copy);
                copy.transform.SetParent(transform, false);
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localRotation = Quaternion.identity;
                Object.DestroyImmediate(hold);
                mesh = copy;
                animators = copy.GetComponentsInChildren<Animator>(true);
            }

            private void LateUpdate()
            {
                if (mesh != null)
                {
                    for (int i = 0; i < own.Length; i++)
                    {
                        if (own[i] != null)
                        {
                            own[i].enabled = false;
                        }
                    }
                }

                for (int i = 0; i < animators.Length; i++)
                {
                    Animator anim = animators[i];
                    if (anim != null && anim.runtimeAnimatorController != null)
                    {
                        anim.SetBool("flying", true);
                        anim.SetBool("flapping", true);
                    }
                }

                // A crow whose caster left has nobody to steer it, so whoever owns it removes it.
                age += Time.deltaTime;
                if (age > 2f && GetComponent<Brain>() == null)
                {
                    ZNetView view = GetComponent<ZNetView>();
                    if (view != null && view.IsValid() && view.IsOwner())
                    {
                        Remove(gameObject);
                    }
                }
            }
        }

        /// <summary>
        /// Steers one crow on the caster's machine.
        /// </summary>
        private sealed class Brain : MonoBehaviour
        {
            public Player Caster;
            public Character Target;
            public float Damage;
            public int Index;
            private bool struck;
            private float age;
            private float nextCall;

            public void Drive(Character crow)
            {
                age += Time.fixedDeltaTime;
                if (age > Life || Caster == null || Caster.IsDead())
                {
                    Remove(gameObject);
                    return;
                }

                if (Target == null || Target.IsDead())
                {
                    List<Character> foes = Foes(Caster.transform.position);
                    Target = foes.Count > 0 ? foes[Index % foes.Count] : null;
                }

                Rigidbody body = bodyRef(crow);
                if (body == null)
                {
                    return;
                }

                body.useGravity = false;
                Vector3 here = transform.position;
                Vector3 goal;
                if (Target == null)
                {
                    goal = Caster.transform.position + Ring(1.5f) + (Vector3.up * 2.2f);
                }
                else
                {
                    float reach = Target.GetRadius() + 0.7f;
                    float height = Mathf.Clamp(Target.GetCenterPoint().y - Target.transform.position.y, 0.6f, 1.5f);
                    goal = Target.transform.position + Ring(reach) + (Vector3.up * height);
                    Vector3 flat = Target.transform.position - here;
                    flat.y = 0f;
                    if (!struck && flat.magnitude <= reach + 0.6f && Mathf.Abs(goal.y - here.y) < 1.5f)
                    {
                        Strike();
                    }

                    if (struck && Time.time >= nextCall)
                    {
                        nextCall = Time.time + 1f;
                        SkillCast.PointAt(Target.GetComponent<MonsterAI>(), crow);
                    }
                }

                Vector3 way = goal - here;
                Vector3 velocity = Vector3.ClampMagnitude(way * 6f, Speed);
                body.linearVelocity = velocity;
                Vector3 face = Target != null ? Target.transform.position - here : velocity;
                face.y = 0f;
                if (face.sqrMagnitude > 0.05f)
                {
                    Quaternion turn = Quaternion.LookRotation(face.normalized);
                    transform.rotation = turn;
                    body.rotation = turn;
                }
            }

            private Vector3 Ring(float radius)
            {
                float angle = (Index * 2.4f) + (age * 1.8f);
                return new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            }

            private void Strike()
            {
                struck = true;
                SkillCast.QuickStun(Caster, Target, StunSeconds);
                EffectVisuals.Hit(Target, Caster, "pierce", Damage, false);
            }
        }

        [HarmonyPatch(typeof(Character), "CustomFixedUpdate")]
        private static class FlightPatch
        {
            /// <summary>
            /// Steers a crow after the game's own movement step.
            /// </summary>
            /// <param name="__instance">The creature the game just moved.</param>
            private static void Postfix(Character __instance)
            {
                if (flock.Count == 0 || __instance is Player)
                {
                    return;
                }

                Brain brain = __instance.GetComponent<Brain>();
                ZNetView view = __instance.GetComponent<ZNetView>();
                if (brain != null && view != null && view.IsValid() && view.IsOwner())
                {
                    brain.Drive(__instance);
                }
            }
        }

        [HarmonyPatch(typeof(Character), "Awake")]
        private static class ArrivePatch
        {
            /// <summary>
            /// Dresses a crow that another machine summoned.
            /// </summary>
            /// <param name="__instance">The creature that just appeared.</param>
            private static void Postfix(Character __instance)
            {
                ZNetView view = __instance.GetComponent<ZNetView>();
                if (view != null && view.IsValid() && view.GetZDO().GetBool(Key, false))
                {
                    Dress(__instance);
                }
            }
        }

        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class OneHitPatch
        {
            /// <summary>
            /// Any enemy hit kills a crow, with no loot or corpse. Players and pets cannot hurt it.
            /// </summary>
            /// <param name="__instance">The creature being hit.</param>
            /// <param name="hit">The incoming hit.</param>
            /// <returns>False for a crow, so the game's damage does not run.</returns>
            private static bool Prefix(Character __instance, HitData hit)
            {
                if (!IsCrow(__instance))
                {
                    return true;
                }

                ZNetView view = __instance.GetComponent<ZNetView>();
                if (view == null || !view.IsValid() || !view.IsOwner() || hit == null || hit.GetTotalDamage() <= 0f)
                {
                    return false;
                }

                Character attacker = hit.GetAttacker();
                if (attacker != null && (attacker is Player || attacker.IsTamed()))
                {
                    return false;
                }

                EffectVisuals.Flash(__instance.transform.position, "blunt", 2f);
                Remove(__instance.gameObject);
                return false;
            }
        }
    }
}
