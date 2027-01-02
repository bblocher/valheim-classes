using HarmonyLib;
using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Enchanter Mirror Image (formerly Decoy, keeping button id decoy).
    /// Spawns 1 to 5 illusionary copies of the caster wearing the caster's current armor and weapon,
    /// drawing nearby foes' aggro and popping in a violet shimmer when destroyed or expired.
    /// </summary>
    internal static class MirrorImage
    {
        private static readonly Dictionary<long, List<GameObject>> activeClones = new Dictionary<long, List<GameObject>>();

        /// <summary>
        /// Number of mirror images. Class level and Enchantment each add up to two copies.
        /// </summary>
        /// <param name="level">The Enchanter's class level.</param>
        /// <param name="enchantment">The Enchanter's Enchantment skill level.</param>
        /// <returns>Copy count from 1 to 5.</returns>
        internal static int CountFor(int level, float enchantment)
        {
            float extra = 2f * EnchanterKit.LevelProgress(level) + 2f * Mathf.Clamp01(enchantment / 100f);
            return Mathf.Clamp(1 + Mathf.FloorToInt(extra + 0.5f), 1, 5);
        }

        /// <summary>
        /// Duration of the mirror images in seconds, scaled by level and Enchantment skill.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Mirror Image skill row.</param>
        /// <returns>Duration in seconds.</returns>
        internal static float Duration(Player player, SkillDef skill)
        {
            float baseSec = skill != null && skill.B > 1f ? skill.B : 14f;
            if (player == null)
            {
                return baseSec;
            }

            return baseSec * EnchanterKit.UtilityScale(player);
        }

        /// <summary>
        /// Health of each mirror image: 10% of the caster's maximum health.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Mirror Image skill row.</param>
        /// <returns>Max health per clone.</returns>
        internal static float Health(Player player, SkillDef skill)
        {
            return player != null ? player.GetMaxHealth() * 0.1f : 0f;
        }

        /// <summary>
        /// Casts Mirror Image, replacing any previous mirror images owned by this player.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Mirror Image skill definition.</param>
        internal static void Cast(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            ClearFor(player.GetPlayerID());

            int level = Progress.GetLevel(player);
            int count = CountFor(level, EnchantmentSkill.Level(player));
            float seconds = Duration(player, skill);
            float hp = Health(player, skill);

            List<GameObject> spawned = new List<GameObject>(count);
            Vector3 forward = player.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = Vector3.forward;
            }
            else
            {
                forward.Normalize();
            }

            for (int i = 0; i < count; i++)
            {
                TrySpawn(player, forward, i, count, hp, seconds, spawned);
            }

            // A failed copy must not leave the cast short of the count the tooltip shows.
            for (int attempt = 0; spawned.Count < count && attempt < count; attempt++)
            {
                TrySpawn(player, forward, spawned.Count, count, hp, seconds, spawned);
            }

            activeClones[player.GetPlayerID()] = spawned;
            EnchantmentSkill.Train(player, 1.0f);
            EffectVisuals.Flash(player.transform.position, "violet", 4f);
            EffectVisuals.Say(player, skill.Name + " (" + spawned.Count + ").");
        }


        private static void TrySpawn(Player player, Vector3 forward, int index, int count, float hp, float seconds, List<GameObject> spawned)
        {
            float angleDeg = count == 1 ? 0f : Mathf.Lerp(-70f, 70f, (float)index / (count - 1));
            Vector3 dir = Quaternion.Euler(0f, angleDeg, 0f) * forward;
            Vector3 pos = player.transform.position + (dir * 2.4f);
            float ground;
            if (ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(pos, out ground))
            {
                pos.y = ground;
            }

            GameObject clone = null;
            try
            {
                clone = SpawnOne(player, pos, Quaternion.LookRotation(dir, Vector3.up), hp, seconds);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: Mirror Image copy failed: " + ex.Message);
            }

            if (clone == null)
            {
                return;
            }

            spawned.Add(clone);
            MirrorImageLife life = clone.GetComponent<MirrorImageLife>();
            if (life != null)
            {
                life.Index = spawned.Count - 1;
                life.Count = count;
            }
            Character ch = clone.GetComponent<Character>();
            if (ch != null)
            {
                TauntNearby(player, ch, 12f);
            }
        }

        private static GameObject SpawnOne(Player caster, Vector3 pos, Quaternion rot, float hp, float seconds)
        {
            if (ZNetScene.instance == null)
            {
                return null;
            }

            GameObject skelPrefab = ZNetScene.instance.GetPrefab("Skeleton");
            if (skelPrefab == null)
            {
                return null;
            }

            GameObject body = Object.Instantiate(skelPrefab, pos, rot);
            body.name = "vc_mirror_image";

            Character ch = body.GetComponent<Character>();
            if (ch != null)
            {
                ch.m_faction = Character.Faction.Players;
                ch.SetTamed(true);
                ch.m_name = caster.GetPlayerName();
                ch.SetMaxHealth(hp);
                ch.SetHealth(hp);
            }

            // Strip drops so mirror images never drop bones or trophies.
            CharacterDrop drop = body.GetComponent<CharacterDrop>();
            if (drop != null)
            {
                Object.Destroy(drop);
            }

            // Skeletons roll a random weapon and shield in Start, after this spawn returns.
            // Those rolls were showing up as shields the caster was not using.
            StripSkeletonGear(body);

            // Hide the skeleton's own renderers and replace with a copy of the caster's current appearance.
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
            }

            MonsterAI ai = body.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.enabled = false;
            }

            AttachPlayerVisual(body, caster);

            MirrorImageLife life = body.AddComponent<MirrorImageLife>();
            life.Seconds = seconds;
            life.OwnerId = caster.GetPlayerID();
            life.Caster = caster;
            EffectVisuals.Flash(pos, "violet", 2.2f);
            return body;
        }

        private static void StripSkeletonGear(GameObject body)
        {
            Humanoid hum = body.GetComponent<Humanoid>();
            if (hum == null)
            {
                return;
            }

            hum.m_defaultItems = new GameObject[0];
            hum.m_randomWeapon = new GameObject[0];
            hum.m_randomArmor = new GameObject[0];
            hum.m_randomShield = new GameObject[0];
            hum.m_randomSets = new Humanoid.ItemSet[0];
            hum.m_randomItems = new Humanoid.RandomItem[0];
        }

        private static void AttachPlayerVisual(GameObject host, Player caster)
        {
            if (ZNetScene.instance == null || caster == null)
            {
                return;
            }

            GameObject playerPrefab = ZNetScene.instance.GetPrefab("Player");
            if (playerPrefab == null)
            {
                return;
            }

            Transform visualSrc = playerPrefab.transform.Find("Visual");
            if (visualSrc == null)
            {
                return;
            }

            GameObject hold = new GameObject("vc_mirror_hold");
            hold.SetActive(false);
            GameObject visual = Object.Instantiate(visualSrc.gameObject, hold.transform);
            visual.name = "vc_mirror_visual";

            foreach (Component comp in visual.GetComponentsInChildren<Component>(true))
            {
                if (comp == null
                    || comp is Transform
                    || comp is Animator
                    || comp is SkinnedMeshRenderer
                    || comp is MeshRenderer
                    || comp is MeshFilter
                    || comp is LODGroup)
                {
                    continue;
                }

                Object.DestroyImmediate(comp);
            }

            visual.transform.SetParent(host.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            Object.DestroyImmediate(hold);
            visual.SetActive(true);

            VisEquipment vis = host.GetComponent<VisEquipment>();
            if (vis == null)
            {
                vis = host.AddComponent<VisEquipment>();
            }

            VisEquipment srcVis = caster.GetComponent<VisEquipment>();
            if (srcVis != null)
            {
                CopyVisStructure(vis, visual.transform, srcVis);
            }

            vis.m_isPlayer = true;
            vis.SetModel(caster.GetPlayerModel());
            vis.SetHairItem(caster.GetHair().GetStableHashCode());
            vis.SetBeardItem(caster.GetBeard().GetStableHashCode());
            vis.SetHairColor(caster.GetHairColor());

            Inventory inv = caster.GetInventory();
            if (inv == null)
            {
                return;
            }

            List<ItemDrop.ItemData> equipped = inv.GetEquippedItems();
            for (int i = 0; i < equipped.Count; i++)
            {
                ItemDrop.ItemData item = equipped[i];
                if (item == null || item.m_dropPrefab == null)
                {
                    continue;
                }

                int hash = item.m_dropPrefab.name.GetStableHashCode();
                switch (item.m_shared.m_itemType)
                {
                    case ItemDrop.ItemData.ItemType.Helmet:
                        vis.SetHelmetItem(hash);
                        break;
                    case ItemDrop.ItemData.ItemType.Chest:
                        vis.SetChestItem(hash);
                        break;
                    case ItemDrop.ItemData.ItemType.Legs:
                        vis.SetLegItem(hash);
                        break;
                    case ItemDrop.ItemData.ItemType.Shoulder:
                        vis.SetShoulderItem(hash, item.m_variant, item.m_quality);
                        break;
                    case ItemDrop.ItemData.ItemType.Utility:
                        vis.SetUtilityItem(hash);
                        break;
                    case ItemDrop.ItemData.ItemType.OneHandedWeapon:
                    case ItemDrop.ItemData.ItemType.TwoHandedWeapon:
                        vis.SetRightItem(hash, item.m_quality);
                        break;
                    case ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft:
                    case ItemDrop.ItemData.ItemType.Bow:
                    case ItemDrop.ItemData.ItemType.Shield:
                    case ItemDrop.ItemData.ItemType.Torch:
                        vis.SetLeftItem(hash, item.m_variant, item.m_quality);
                        break;
                }
            }
        }

        private static void CopyVisStructure(VisEquipment dst, Transform visualRoot, VisEquipment src)
        {
            dst.m_bodyModel = visualRoot.GetComponentInChildren<SkinnedMeshRenderer>(true);
            dst.m_models = src.m_models;
            dst.m_leftHand = FindChildByName(visualRoot, src.m_leftHand != null ? src.m_leftHand.name : "LeftHand_Attach");
            dst.m_rightHand = FindChildByName(visualRoot, src.m_rightHand != null ? src.m_rightHand.name : "RightHand_Attach");
            dst.m_helmet = FindChildByName(visualRoot, src.m_helmet != null ? src.m_helmet.name : "Helmet_attach");
            dst.m_backShield = FindChildByName(visualRoot, src.m_backShield != null ? src.m_backShield.name : "BackShield_attach");
            dst.m_backMelee = FindChildByName(visualRoot, src.m_backMelee != null ? src.m_backMelee.name : "BackOneHanded_attach");
            dst.m_backTwohandedMelee = FindChildByName(visualRoot, src.m_backTwohandedMelee != null ? src.m_backTwohandedMelee.name : "BackTwohanded_attach");
            dst.m_backBow = FindChildByName(visualRoot, src.m_backBow != null ? src.m_backBow.name : "BackBow_attach");
            dst.m_backTool = FindChildByName(visualRoot, src.m_backTool != null ? src.m_backTool.name : "BackTool_attach");
            dst.m_backAtgeir = FindChildByName(visualRoot, src.m_backAtgeir != null ? src.m_backAtgeir.name : "BackAtgeir_attach");
            dst.m_isPlayer = true;
        }

        private static Transform FindChildByName(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                {
                    return t;
                }
            }

            return null;
        }

        private static void TauntNearby(Player caster, Character decoy, float radius)
        {
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe.IsDead() || foe is Player || foe.IsTamed() || foe == decoy)
                {
                    continue;
                }

                if (Vector3.Distance(foe.transform.position, decoy.transform.position) > radius)
                {
                    continue;
                }

                MonsterAI ai = foe.GetComponent<MonsterAI>();
                if (ai != null && CanTarget(caster, foe, ai) && BaseAI.IsEnemy(foe, decoy))
                {
                    Character current = ai.GetTargetCreature();
                    if (current != null && !current.IsDead() && current.gameObject.name == "vc_mirror_image"
                        && living.Exists(l => l != null && l.ch == current))
                    {
                        // Keep foes spread across the copies they are already chasing.
                        SkillCast.PointAt(ai, current);
                    }
                    else
                    {
                        SkillCast.PointAt(ai, decoy);
                    }
                }
            }
        }

        internal static void ClearFor(long ownerId)
        {
            List<GameObject> existing;
            if (!activeClones.TryGetValue(ownerId, out existing))
            {
                return;
            }

            for (int i = 0; i < existing.Count; i++)
            {
                DestroyClone(existing[i]);
            }

            activeClones.Remove(ownerId);
        }

        private static void DestroyClone(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            EffectVisuals.Flash(go.transform.position, "violet", 2f);
            if (ZNetScene.instance != null && go.GetComponent<ZNetView>() != null)
            {
                ZNetScene.instance.Destroy(go);
                return;
            }

            Object.Destroy(go);
        }

        private static bool CanTarget(Player caster, Character foe, MonsterAI ai)
        {
            if (caster == null || foe == null || ai == null || !ai.enabled || foe.IsDead() || foe is Player || foe.IsTamed())
            {
                return false;
            }

            if (foe.m_faction == Character.Faction.Players || foe.gameObject.name == "vc_mirror_image")
            {
                return false;
            }

            return !Statuses.Has(foe, "vc_sleep") && !Statuses.Has(foe, "vc_bard_sleep");
        }

        internal static void KeepTarget(MonsterAI ai, ref bool canHearTarget, ref bool canSeeTarget)
        {
            if (living.Count == 0 || ai == null)
            {
                return;
            }

            Character foe = ai.GetComponent<Character>();
            if (foe == null)
            {
                return;
            }

            Character current = ai.GetTargetCreature();
            MirrorImageLife best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < living.Count; i++)
            {
                MirrorImageLife life = living[i];
                if (life == null || life.ch == null || life.ch.IsDead() || life.Caster == null)
                {
                    continue;
                }

                if (!CanTarget(life.Caster, foe, ai) || !BaseAI.IsEnemy(foe, life.ch))
                {
                    continue;
                }

                float distance = Vector3.Distance(foe.transform.position, life.transform.position);
                float toCaster = Vector3.Distance(foe.transform.position, life.Caster.transform.position);
                bool retained = current == life.ch && (distance <= 20f || toCaster <= 20f);
                if (!retained && distance > 12f && toCaster > 12f)
                {
                    continue;
                }

                if (retained)
                {
                    best = life;
                    break;
                }

                if (distance < bestDistance)
                {
                    best = life;
                    bestDistance = distance;
                }
            }

            if (best != null)
            {
                SkillCast.PointAt(ai, best.ch);
                canHearTarget = true;
                canSeeTarget = true;
            }
        }

        private static readonly List<MirrorImageLife> living = new List<MirrorImageLife>();

        private sealed class MirrorImageLife : MonoBehaviour
        {
            public float Seconds = 14f;
            public long OwnerId;
            internal Player Caster;
            internal int Index;
            internal int Count = 1;
            internal Character ch;
            private float age;
            private bool initialized;
            private float angle;
            private float radius = 5f;
            private float direction = 1f;
            private float destinationAge;
            private float stuckTimer;
            private float tauntTimer = 0.5f;
            private Vector3 stuckStart;
            private Vector3 lastPosition;
            private Animator animator;
            private bool animatorReady;
            private bool hasForward;
            private bool hasSide;
            private bool hasGround;
            private float animationSpeed;
            private int obstacleMask;

            private void OnEnable()
            {
                ch = GetComponent<Character>();
                if (!living.Contains(this))
                {
                    living.Add(this);
                }
            }

            private void OnDestroy()
            {
                living.Remove(this);
            }

            private static Vector3 Flat(Vector3 v)
            {
                v.y = 0f;
                return v;
            }

            private static Vector3 Offset(float degrees, float distance)
            {
                return Quaternion.Euler(0f, degrees, 0f) * Vector3.forward * distance;
            }

            private void Initialize()
            {
                initialized = true;
                obstacleMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "blocker");
                Vector3 from = Flat(transform.position - Caster.transform.position);
                angle = from.sqrMagnitude > 0.01f ? Mathf.Atan2(from.x, from.z) * Mathf.Rad2Deg : UnityEngine.Random.Range(0f, 360f);
                direction = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                stuckStart = transform.position;
                lastPosition = transform.position;
                ch.m_turnSpeed = Mathf.Max(ch.m_turnSpeed, 600f);
                ch.m_runTurnSpeed = Mathf.Max(ch.m_runTurnSpeed, 600f);
                ch.SetWalk(false);

                Vector3 forward = Flat(Caster.transform.forward);
                float center = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                float first = Count > 1 ? center + Index * 360f / Count + UnityEngine.Random.Range(-15f, 15f)
                    : angle + direction * UnityEngine.Random.Range(60f, 110f);
                Choose(first);
            }

            private bool ClearPath(Vector3 from, Vector3 to)
            {
                return !Physics.Linecast(from + Vector3.up, new Vector3(to.x, from.y + 1f, to.z), obstacleMask, QueryTriggerInteraction.Ignore);
            }

            private void Choose(float preferred)
            {
                angle = preferred;
                radius = UnityEngine.Random.Range(3.5f, 7.5f);
                destinationAge = 0f;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    float candidateAngle = attempt == 0 ? preferred : preferred + (attempt % 2 == 0 ? -1f : 1f) * ((attempt + 1) / 2) * 35f;
                    float candidateRadius = attempt < 4 ? radius : 3.5f;
                    Vector3 point = Caster.transform.position + Offset(candidateAngle, candidateRadius);
                    if (ClearPath(Caster.transform.position, point))
                    {
                        angle = candidateAngle;
                        radius = candidateRadius;
                        return;
                    }
                }

                radius = 3.5f;
            }

            private void NextDestination()
            {
                if (UnityEngine.Random.value < 0.25f)
                {
                    direction = -direction;
                }

                Choose(angle + direction * UnityEngine.Random.Range(65f, 115f));
            }

            private void FixedUpdate()
            {
                if (ch == null || ch.IsDead() || age >= Seconds || !ch.IsOwner())
                {
                    return;
                }

                if (Caster == null || Caster.IsDead())
                {
                    ch.SetMoveDir(Vector3.zero);
                    ch.SetRun(false);
                    return;
                }

                if (!initialized)
                {
                    Initialize();
                }

                float dt = Time.fixedDeltaTime;
                destinationAge += dt;
                Vector3 casterPos = Caster.transform.position;
                float fromCaster = Flat(transform.position - casterPos).magnitude;

                stuckTimer += dt;
                if (stuckTimer >= 1.2f)
                {
                    bool stuck = Flat(transform.position - stuckStart).magnitude < 0.6f;
                    stuckTimer = 0f;
                    stuckStart = transform.position;
                    if (stuck)
                    {
                        direction = -direction;
                        NextDestination();
                    }
                }

                if (fromCaster > 20f)
                {
                    Reposition();
                }

                Vector3 destination = casterPos + Offset(angle, radius);
                Vector3 delta = Flat(destination - transform.position);
                if (fromCaster > 10f)
                {
                    // Run straight back into the area around a caster who has moved away.
                    delta = Flat(destination - transform.position);
                }
                else if (delta.magnitude < 1f || destinationAge > 4f)
                {
                    NextDestination();
                    destination = casterPos + Offset(angle, radius);
                    delta = Flat(destination - transform.position);
                }

                if (delta.sqrMagnitude < 0.001f)
                {
                    delta = Vector3.forward;
                }

                Vector3 dir = delta.normalized;
                float run = Mathf.Max(7f, Caster.m_runSpeed);
                float speed = run * 0.85f;
                if (fromCaster > 10f)
                {
                    speed = run * 1.5f + Mathf.Min(8f, (fromCaster - 10f) * 0.5f);
                }
                else if (delta.magnitude > 6f || Caster.GetVelocity().sqrMagnitude > 1f)
                {
                    speed = run * 1.15f;
                }

                ch.m_runSpeed = speed;
                ch.SetRun(true);
                ch.SetLookDir(dir);
                ch.SetMoveDir(dir);

                tauntTimer -= dt;
                if (tauntTimer <= 0f)
                {
                    tauntTimer = 0.5f;
                    TauntNearby(Caster, ch, 12f);
                }
            }

            private void Reposition()
            {
                Vector3 casterPos = Caster.transform.position;
                Vector3 point = casterPos + Vector3.up * 0.2f;
                for (int i = 0; i < 8; i++)
                {
                    float candidate = angle + i * 45f;
                    Vector3 attempt = casterPos + Offset(candidate, 3.5f);
                    if (ClearPath(casterPos, attempt))
                    {
                        point = attempt + Vector3.up * 0.2f;
                        break;
                    }
                }

                transform.position = point;
                Rigidbody body = GetComponent<Rigidbody>();
                if (body != null)
                {
                    body.position = point;
                    body.linearVelocity = Vector3.zero;
                }

                lastPosition = point;
                stuckStart = point;
                NextDestination();
            }

            private void LateUpdate()
            {
                if (!initialized)
                {
                    return;
                }

                float dt = Time.deltaTime;
                if (dt <= 0f)
                {
                    return;
                }

                Vector3 moved = Flat(transform.position - lastPosition);
                lastPosition = transform.position;
                float speed = moved.magnitude / dt;
                animationSpeed = Mathf.Lerp(animationSpeed, speed, 1f - Mathf.Exp(-15f * dt));

                if (animator == null)
                {
                    Transform visual = transform.Find("vc_mirror_visual");
                    if (visual != null)
                    {
                        animator = visual.GetComponentInChildren<Animator>(true);
                    }
                }

                if (animator == null || !animator.isInitialized)
                {
                    return;
                }

                if (!animatorReady)
                {
                    animatorReady = true;
                    animator.applyRootMotion = false;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    foreach (AnimatorControllerParameter p in animator.parameters)
                    {
                        if (p.type == AnimatorControllerParameterType.Float && p.name == "forward_speed")
                        {
                            hasForward = true;
                        }
                        else if (p.type == AnimatorControllerParameterType.Float && p.name == "sideway_speed")
                        {
                            hasSide = true;
                        }
                        else if (p.type == AnimatorControllerParameterType.Bool && p.name == "onGround")
                        {
                            hasGround = true;
                        }
                    }
                }

                if (hasForward)
                {
                    animator.SetFloat("forward_speed", animationSpeed > 0.5f ? Mathf.Clamp(animationSpeed, 8f, 12f) : 0f);
                }

                if (hasSide)
                {
                    animator.SetFloat("sideway_speed", 0f);
                }

                if (hasGround)
                {
                    animator.SetBool("onGround", true);
                }
            }

            private void Update()
            {
                age += Time.deltaTime;
                HideSkeletonRenderers();
                if (age >= Seconds || (ch != null && ch.IsDead()))
                {
                    living.Remove(this);
                    DestroyClone(gameObject);
                }
            }

            private void HideSkeletonRenderers()
            {
                Transform visual = transform.Find("vc_mirror_visual");
                foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer == null)
                    {
                        continue;
                    }

                    if (visual != null && (renderer.transform == visual || renderer.transform.IsChildOf(visual)))
                    {
                        continue;
                    }

                    renderer.enabled = false;
                }
            }
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    internal static class MirrorImageDamagePatch
    {
        /// <summary>Mirror images deal no damage.</summary>
        /// <param name="hit">The incoming hit.</param>
        private static void Prefix(HitData hit)
        {
            if (hit == null)
            {
                return;
            }

            Character attacker = hit.GetAttacker();
            if (attacker == null || attacker.gameObject.name != "vc_mirror_image")
            {
                return;
            }

            hit.m_damage.m_damage = 0f;
            hit.m_damage.m_blunt = 0f;
            hit.m_damage.m_slash = 0f;
            hit.m_damage.m_pierce = 0f;
            hit.m_damage.m_chop = 0f;
            hit.m_damage.m_pickaxe = 0f;
            hit.m_damage.m_fire = 0f;
            hit.m_damage.m_frost = 0f;
            hit.m_damage.m_lightning = 0f;
            hit.m_damage.m_poison = 0f;
            hit.m_damage.m_spirit = 0f;
        }
    }
    [HarmonyPatch(typeof(MonsterAI), "UpdateTarget")]
    internal static class MirrorImageTargetPatch
    {
        private static void Postfix(MonsterAI __instance, ref bool canHearTarget, ref bool canSeeTarget)
        {
            MirrorImage.KeepTarget(__instance, ref canHearTarget, ref canSeeTarget);
        }
    }
}
