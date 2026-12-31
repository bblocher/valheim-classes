using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Hidden IDestructible target on the Celestial Knight so hostile MonsterAI creatures can lock
    /// onto and swing at the knight via StaticTarget without instantiating any vanilla creature prefab.
    /// </summary>
    internal sealed class CelestialKnightTarget : MonoBehaviour, IDestructible
    {
        internal float MaxHp = 450f;
        internal float Hp = 450f;
        internal CelestialKnightController Controller;

        public void Damage(HitData hit)
        {
            if (hit == null || Hp <= 0f)
            {
                return;
            }

            float total = hit.GetTotalDamage();
            if (total > 0f)
            {
                Hp = Mathf.Max(0f, Hp - total);
                EffectVisuals.Flash(transform.position + Vector3.up * 1.4f, "gold", 1.8f);
                if (Hp <= 0f && Controller != null)
                {
                    Controller.TriggerEarlyDeparture();
                }
            }
        }

        public DestructibleType GetDestructibleType()
        {
            return DestructibleType.Character;
        }
    }

    /// <summary>
    /// Fully custom Celestial Knight MonoBehaviour (zero vanilla creature, humanoid, or AI prefab).
    /// Builds one GameObject hierarchy from loose CC0 meshes (models/celestial_horse.obj +
    /// models/celestial_knight.obj) with a translucent white-gold celestial skin, rim glow,
    /// point light, drifting motes, arrival column of light, 7 CC0/PD SFX, custom gallop/charge/
    /// sword-swing animation, 12 m MonsterAI taunt onto its own StaticTarget+IDestructible collider,
    /// real HitData spirit damage, and ZRoutedRpc multiplayer sync.
    /// </summary>
    internal sealed class CelestialKnightController : MonoBehaviour
    {
        private static readonly FieldInfo MonsterTargetCreature = AccessTools.Field(typeof(MonsterAI), "m_targetCreature");
        private static readonly FieldInfo MonsterTargetStatic = AccessTools.Field(typeof(MonsterAI), "m_targetStatic");
        private static readonly MethodInfo BaseAiAlertMethod = AccessTools.Method(typeof(BaseAI), "Alert");

        private Player owner;
        private ZDOID ownerId;
        private int ownerKey;
        private bool authoritative;

        private float duration;
        private float elapsed;
        private float damage;
        private bool departed;

        private HorseObjLoader.HorseRig horse;
        private CelestialKnightLoader.KnightRig knight;
        private Transform riderPivot;
        private readonly List<Material> instanceMats = new List<Material>();
        private Light glowLight;
        private GameObject arrivalBeam;
        private Material beamMat;
        private StaticTarget staticTarget;
        private CelestialKnightTarget destructible;

        // Ride-in & combat state
        private bool ridingIn = true;
        private Vector3 rideStart;
        private Vector3 rideEnd;
        private float rideElapsed;
        private const float RideDuration = 1.45f;

        private float gallopPhase;
        private float hoofWait;
        private float tauntWait;
        private float attackCooldown;
        private float swingElapsed = -1f;
        private bool swingHitApplied;
        private const float SwingDuration = 0.58f;
        private Character currentTarget;

        private Color baseTint;
        private Color baseEmission;
        private float baseLightIntensity = 2.3f;

        internal void Begin(Player caster, ZDOID casterId, int key, Vector3 spawnPos, Vector3 rallyPos, float dur, float dmg, float hp, bool isAuthoritative)
        {
            owner = caster;
            ownerId = casterId;
            ownerKey = key;
            authoritative = isAuthoritative;
            duration = Mathf.Max(4f, dur);
            damage = Mathf.Max(10f, dmg);

            rideStart = SnapGround(spawnPos);
            rideEnd = SnapGround(rallyPos);
            transform.position = rideStart;
            Vector3 flat = rideEnd - rideStart;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
            }

            // Build hidden collider + StaticTarget + IDestructible so MonsterAI can target the knight directly
            CapsuleCollider col = gameObject.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.35f, 0.05f);
            col.radius = 0.85f;
            col.height = 2.6f;
            col.isTrigger = false;

            staticTarget = gameObject.AddComponent<StaticTarget>();
            staticTarget.m_primaryTarget = true;
            staticTarget.m_randomTarget = false;

            destructible = gameObject.AddComponent<CelestialKnightTarget>();
            destructible.MaxHp = Mathf.Max(150f, hp);
            destructible.Hp = destructible.MaxHp;
            destructible.Controller = this;

            try
            {
                BuildVisuals();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: celestial knight visuals failed: " + ex.Message);
                BuildFallbackVisuals();
            }

            try
            {
                SpawnArrivalColumn(rideStart);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: celestial knight arrival column failed: " + ex.Message);
            }

            try
            {
                CelestialKnightAudio.PlayArrive(rideStart);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: celestial knight arrival sound failed: " + ex.Message);
            }

            Debug.Log("Valheim Classes: celestial knight spawn position " + rideStart.ToString("F2")
                + " rally " + rideEnd.ToString("F2")
                + " authoritative " + authoritative
                + " horse " + (horse != null)
                + " knight " + (knight != null));
        }

        internal void TriggerEarlyDeparture()
        {
            if (departed)
            {
                return;
            }

            float remaining = duration - elapsed;
            if (remaining > 1.25f)
            {
                elapsed = duration - 1.2f;
            }
        }

        private void BuildVisuals()
        {
            baseTint = new Color(1.0f, 0.97f, 0.88f, 0.72f);
            baseEmission = new Color(1.0f, 0.92f, 0.70f, 1.0f) * 1.95f;

            Material horseMat = CreateCelestialSkinMaterial(
                new Color(0.95f, 0.96f, 1.0f, 0.68f),
                new Color(0.88f, 0.92f, 1.0f, 1.0f) * 1.75f);
            Material knightMat = CreateCelestialSkinMaterial(baseTint, baseEmission);
            instanceMats.Add(horseMat);
            instanceMats.Add(knightMat);

            if (horseMat == null || knightMat == null)
            {
                Debug.LogWarning("Valheim Classes: celestial knight material was null; building a visible fallback.");
            }

            horse = HorseObjLoader.BuildHorse(transform, horseMat);

            GameObject pivotGo = new GameObject("RiderPivot");
            pivotGo.transform.SetParent(transform, false);
            pivotGo.transform.localPosition = Vector3.zero;
            pivotGo.transform.localRotation = Quaternion.identity;
            riderPivot = pivotGo.transform;

            knight = CelestialKnightLoader.BuildKnight(riderPivot, knightMat);

            int horseParts = CountHorseParts(horse);
            int knightParts = knight != null ? knight.Renderers.Count : 0;
            Debug.Log("Valheim Classes: celestial knight model load horse=" + (horse != null && horseParts > 0)
                + " horseParts=" + horseParts
                + " knight=" + (knight != null && knightParts > 0)
                + " knightParts=" + knightParts);

            if (horseMat == null || knightMat == null || horse == null || horseParts == 0 || knight == null || knightParts == 0)
            {
                Debug.LogWarning("Valheim Classes: celestial knight model incomplete (horseParts=" + horseParts + ", knightParts=" + knightParts + "); adding a visible fallback.");
                BuildFallbackVisuals();
            }

            // Warm white-gold point light
            GameObject lightGo = new GameObject("CelestialLight");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.2f, 0.1f);
            glowLight = lightGo.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(1.0f, 0.95f, 0.78f, 1f);
            glowLight.range = 10f;
            glowLight.intensity = 0f;

            BuildTrailingMotes();
        }

        private static Material CreateCelestialSkinMaterial(Color tint, Color emission)
        {
            Material mat = ClericSummons.CreateCelestialMaterial(tint, emission);
            Texture2D skin = CelestialKnightLoader.LoadCelestialSkinTexture();
            if (mat == null)
            {
                return null;
            }

            if (skin != null && mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", skin);
            }

            if (mat.HasProperty("_Metallic"))
            {
                mat.SetFloat("_Metallic", 0.35f);
            }

            if (mat.HasProperty("_Glossiness"))
            {
                mat.SetFloat("_Glossiness", 0.85f);
            }

            return mat;
        }

        private void BuildTrailingMotes()
        {
            GameObject psGo = new GameObject("CelestialMotes");
            psGo.transform.SetParent(transform, false);
            psGo.transform.localPosition = new Vector3(0f, 1.0f, -0.2f);

            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.20f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.98f, 0.90f, 0.85f),
                new Color(1.0f, 0.86f, 0.52f, 0.75f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.18f;
            main.maxParticles = 60;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 24f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.05f;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.98f, 0.90f), 0f), new GradientColorKey(new Color(1f, 0.85f, 0.45f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.25f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            ParticleSystemRenderer r = psGo.GetComponent<ParticleSystemRenderer>();
            if (r != null)
            {
                Shader s = Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");
                if (s != null)
                {
                    Material pm = new Material(s);
                    pm.color = new Color(1f, 0.96f, 0.82f, 0.9f);
                    r.sharedMaterial = pm;
                    instanceMats.Add(pm);
                }
            }
        }

        private void SpawnArrivalColumn(Vector3 pos)
        {
            arrivalBeam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arrivalBeam.name = "CelestialArrivalColumn";
            Collider c = arrivalBeam.GetComponent<Collider>();
            if (c != null)
            {
                Destroy(c);
            }

            arrivalBeam.transform.position = pos + Vector3.up * 4.5f;
            arrivalBeam.transform.localScale = new Vector3(1.65f, 4.5f, 1.65f);
            beamMat = ClericSummons.CreateCelestialMaterial(
                new Color(1.0f, 0.96f, 0.82f, 0.48f),
                new Color(1.0f, 0.92f, 0.65f, 1f) * 2.6f);
            MeshRenderer mr = arrivalBeam.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = beamMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            elapsed += dt;

            // Update arrival column of light (fades out over 1.4 s)
            if (arrivalBeam != null)
            {
                float beamT = elapsed / 1.4f;
                if (beamT >= 1f)
                {
                    Destroy(arrivalBeam);
                    arrivalBeam = null;
                    if (beamMat != null)
                    {
                        Destroy(beamMat);
                        beamMat = null;
                    }
                }
                else if (beamMat != null)
                {
                    float a = 0.48f * (1f - beamT);
                    arrivalBeam.transform.localScale = new Vector3(1.65f * (1f - 0.35f * beamT), 4.5f, 1.65f * (1f - 0.35f * beamT));
                    if (beamMat.HasProperty("_Color"))
                    {
                        beamMat.SetColor("_Color", new Color(1.0f, 0.96f, 0.82f, a));
                    }
                }
            }

            // Fade-in (first 0.8 s) and fade-out (final 1.2 s)
            float fade = 1f;
            if (elapsed < 0.8f)
            {
                fade = Mathf.Clamp01(elapsed / 0.8f);
            }
            else if (elapsed >= duration - 1.2f)
            {
                if (!departed)
                {
                    departed = true;
                    CelestialKnightAudio.PlayDepart(transform.position);
                    EffectVisuals.Flash(transform.position + Vector3.up * 1.4f, "gold", 3.5f);
                }

                fade = Mathf.Clamp01((duration - elapsed) / 1.2f);
            }

            if (elapsed >= duration)
            {
                Destroy(gameObject);
                return;
            }

            ApplyFadeAndShimmer(fade);

            float moveSpeed = 0f;
            if (ridingIn)
            {
                rideElapsed += dt;
                float t = Mathf.Clamp01(rideElapsed / RideDuration);
                float smooth = t * t * (3f - 2f * t);
                Vector3 nextPos = Vector3.Lerp(rideStart, rideEnd, smooth);
                nextPos = SnapGround(nextPos);
                Vector3 step = nextPos - transform.position;
                moveSpeed = step.magnitude / Mathf.Max(0.001f, dt);
                transform.position = nextPos;
                step.y = 0f;
                if (step.sqrMagnitude > 0.0001f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(step.normalized, Vector3.up), dt * 10f);
                }

                if (t >= 1f)
                {
                    ridingIn = false;
                    PerformTauntPulse();
                    tauntWait = 2.5f;
                }
            }
            else
            {
                moveSpeed = UpdateCombatMovement(dt);
            }

            // Rhythmic galloping hoofbeats while moving
            if (moveSpeed > 2.0f)
            {
                hoofWait -= dt;
                if (hoofWait <= 0f)
                {
                    CelestialKnightAudio.PlayHooves(transform.position);
                    hoofWait = moveSpeed > 7f ? 0.58f : 0.85f;
                }
            }

            AnimateMountAndRider(dt, moveSpeed);
        }

        private float UpdateCombatMovement(float dt)
        {
            tauntWait -= dt;
            if (tauntWait <= 0f)
            {
                tauntWait = 2.5f;
                PerformTauntPulse();
            }

            if (attackCooldown > 0f)
            {
                attackCooldown -= dt;
            }

            // Update active sword swing
            if (swingElapsed >= 0f)
            {
                swingElapsed += dt;
                if (!swingHitApplied && swingElapsed >= SwingDuration * 0.42f)
                {
                    swingHitApplied = true;
                    ApplySwordHit();
                }

                if (swingElapsed >= SwingDuration)
                {
                    swingElapsed = -1f;
                }
            }

            // Resolve owner if needed
            if (owner == null)
            {
                owner = ClericSummons.FindPlayerById(ownerId);
            }

            Vector3 anchor = owner != null ? owner.transform.position : transform.position;
            currentTarget = FindNearestEnemy(transform.position, anchor, 18f);

            Vector3 goal;
            float desiredDist;
            float maxSpeed;

            if (currentTarget != null)
            {
                goal = currentTarget.transform.position;
                desiredDist = 2.6f;
                maxSpeed = 9.5f;
            }
            else
            {
                // Patrol / escort beside the Cleric
                float angle = elapsed * 0.9f;
                goal = anchor + new Vector3(Mathf.Cos(angle) * 3.6f, 0f, Mathf.Sin(angle) * 3.6f);
                desiredDist = 0.6f;
                maxSpeed = 6.5f;
            }

            Vector3 toGoal = goal - transform.position;
            toGoal.y = 0f;
            float dist = toGoal.magnitude;
            float speed = 0f;

            if (dist > 0.1f)
            {
                Quaternion wantRot = Quaternion.LookRotation(toGoal.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, wantRot, dt * 8f);
            }

            if (dist > desiredDist)
            {
                speed = Mathf.Min(maxSpeed, (dist - desiredDist) * 4.5f + 2.5f);
                Vector3 nextPos = transform.position + toGoal.normalized * (speed * dt);
                transform.position = SnapGround(nextPos);
            }

            // Start sword swing when in melee range of an enemy
            if (currentTarget != null && dist <= 3.4f && attackCooldown <= 0f && swingElapsed < 0f)
            {
                swingElapsed = 0f;
                swingHitApplied = false;
                attackCooldown = 1.35f;
                CelestialKnightAudio.PlayWhoosh(transform.position + Vector3.up * 1.8f);
            }

            return speed;
        }

        private void PerformTauntPulse()
        {
            CelestialKnightAudio.PlayTaunt(transform.position + Vector3.up * 2.0f);
            EffectVisuals.Flash(transform.position + Vector3.up * 1.1f, "gold", 3.2f);

            if (!authoritative || staticTarget == null)
            {
                Debug.Log("Valheim Classes: celestial knight taunt skipped authoritative=" + authoritative + " targets 0");
                return;
            }

            List<Character> all = Character.GetAllCharacters();
            float rSq = ClericSummons.KnightTauntRadius * ClericSummons.KnightTauntRadius;
            int taunted = 0;
            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c.IsDead() || c.IsPlayer() || c.IsTamed())
                {
                    continue;
                }

                if ((c.transform.position - transform.position).sqrMagnitude > rSq)
                {
                    continue;
                }

                MonsterAI ai = c.GetComponent<MonsterAI>();
                if (ai == null)
                {
                    continue;
                }

                // Force MonsterAI onto the Celestial Knight's StaticTarget + IDestructible collider
                MonsterTargetCreature?.SetValue(ai, null);
                MonsterTargetStatic?.SetValue(ai, staticTarget);
                ai.SetAggravated(true, BaseAI.AggravatedReason.Damage);
                BaseAiAlertMethod?.Invoke(ai, null);
                taunted++;
            }

            Debug.Log("Valheim Classes: celestial knight taunted " + taunted + " targets at " + transform.position.ToString("F2"));
        }

        private void ApplySwordHit()
        {
            if (!authoritative)
            {
                return;
            }

            Vector3 strikeCenter = transform.position + transform.forward * 2.0f + Vector3.up * 1.3f;
            List<Character> all = Character.GetAllCharacters();
            bool hitAny = false;
            float cleaveSq = 2.8f * 2.8f;

            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c.IsDead() || c.IsPlayer() || c.IsTamed())
                {
                    continue;
                }

                if ((c.transform.position - strikeCenter).sqrMagnitude > cleaveSq)
                {
                    continue;
                }

                HitData hit = new HitData();
                hit.m_damage.m_spirit = damage;
                hit.m_damage.m_slash = damage * 0.25f;
                hit.m_point = c.GetCenterPoint();
                hit.m_dir = (c.transform.position - transform.position).normalized;
                hit.m_pushForce = 3.5f;
                hit.m_attacker = ownerId;
                hit.m_hitType = HitData.HitType.PlayerHit;
                c.Damage(hit);
                EffectVisuals.Flash(c.GetCenterPoint(), "spirit", 2.0f);
                hitAny = true;
            }

            if (hitAny)
            {
                CelestialKnightAudio.PlayHit(strikeCenter);
            }
        }

        private static Character FindNearestEnemy(Vector3 from, Vector3 anchor, float maxRange)
        {
            List<Character> all = Character.GetAllCharacters();
            Character best = null;
            float bestDist = maxRange * maxRange;
            float anchorMaxSq = (maxRange + 6f) * (maxRange + 6f);

            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c.IsDead() || c.IsPlayer() || c.IsTamed())
                {
                    continue;
                }

                if ((c.transform.position - anchor).sqrMagnitude > anchorMaxSq)
                {
                    continue;
                }

                float d = (c.transform.position - from).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }

            return best;
        }

        private void AnimateMountAndRider(float dt, float speed)
        {
            bool moving = speed > 0.4f;
            float strideRate = moving ? Mathf.Clamp(speed * 1.45f, 4.5f, 13.5f) : 1.6f;
            gallopPhase += dt * strideRate;

            float swingAmp = moving ? Mathf.Clamp(speed * 4.5f, 16f, 40f) : 2.5f;
            float bob = moving ? Mathf.Sin(gallopPhase * 2f) * 0.08f : Mathf.Sin(gallopPhase) * 0.02f;
            float bodyPitch = moving ? Mathf.Cos(gallopPhase * 2f) * 5.5f : 0f;

            if (horse != null)
            {
                if (horse.Body != null)
                {
                    horse.Body.localPosition = new Vector3(0f, bob, 0f);
                    horse.Body.localRotation = Quaternion.Euler(bodyPitch, 0f, 0f);
                }

                float fl = Mathf.Sin(gallopPhase) * swingAmp;
                float fr = Mathf.Sin(gallopPhase + 0.55f) * swingAmp;
                float bl = Mathf.Sin(gallopPhase + Mathf.PI) * swingAmp;
                float br = Mathf.Sin(gallopPhase + Mathf.PI + 0.55f) * swingAmp;

                if (horse.LegFL != null) horse.LegFL.localRotation = Quaternion.Euler(fl, 0f, 0f);
                if (horse.LegFR != null) horse.LegFR.localRotation = Quaternion.Euler(fr, 0f, 0f);
                if (horse.LegBL != null) horse.LegBL.localRotation = Quaternion.Euler(bl, 0f, 0f);
                if (horse.LegBR != null) horse.LegBR.localRotation = Quaternion.Euler(br, 0f, 0f);
            }

            if (riderPivot != null)
            {
                // Rider bobs cleanly in sync with the horse's gallop
                riderPivot.localPosition = new Vector3(0f, bob * 1.05f, 0f);
                riderPivot.localRotation = Quaternion.Euler(bodyPitch * 0.55f + (ridingIn ? 8f : 0f), 0f, 0f);
            }

            if (knight != null)
            {
                // Sword arm: lance/charge pose while riding in, dramatic overhead-to-forward slash during swings
                if (knight.ArmR != null)
                {
                    if (swingElapsed >= 0f)
                    {
                        float p = Mathf.Clamp01(swingElapsed / SwingDuration);
                        float pitch = p < 0.35f
                            ? Mathf.Lerp(0f, -68f, p / 0.35f)
                            : Mathf.Lerp(-68f, 52f, (p - 0.35f) / 0.65f);
                        float yaw = p < 0.35f ? -15f : Mathf.Lerp(-15f, -35f, (p - 0.35f) / 0.65f);
                        knight.ArmR.localRotation = Quaternion.Euler(pitch, yaw, 0f);
                    }
                    else if (ridingIn)
                    {
                        // Heroic forward sword charge pose
                        knight.ArmR.localRotation = Quaternion.Euler(26f, -12f, 0f);
                    }
                    else
                    {
                        knight.ArmR.localRotation = Quaternion.Euler(Mathf.Sin(gallopPhase) * 6f, 0f, 0f);
                    }
                }

                // Shield arm: braced forward while charging or swinging
                if (knight.ArmL != null)
                {
                    float brace = ridingIn ? -12f : Mathf.Sin(gallopPhase + 1.2f) * 4f;
                    knight.ArmL.localRotation = Quaternion.Euler(brace, ridingIn ? 14f : 0f, 0f);
                }
            }
        }

        private void ApplyFadeAndShimmer(float fade)
        {
            float shimmer = 0.90f + 0.14f * Mathf.Sin(elapsed * 4.5f);
            for (int i = 0; i < instanceMats.Count; i++)
            {
                Material m = instanceMats[i];
                if (m == null)
                {
                    continue;
                }

                if (m.HasProperty("_Color"))
                {
                    Color c = m.GetColor("_Color");
                    c.a = (i == 0 ? 0.68f : 0.74f) * fade;
                    m.SetColor("_Color", c);
                }

                if (m.HasProperty("_EmissionColor"))
                {
                    Color em = (i == 0 ? new Color(0.88f, 0.92f, 1.0f, 1f) * 1.75f : baseEmission) * (fade * shimmer);
                    m.SetColor("_EmissionColor", em);
                }
            }

            if (glowLight != null)
            {
                glowLight.intensity = baseLightIntensity * fade * shimmer;
            }
        }

        private Vector3 SnapGround(Vector3 pos)
        {
            // ZoneSystem.GetSolidHeight raycasts the Default layer. The knight's own
            // capsule is on Default and has no rigidbody, so that ray lands on the
            // capsule and lifts the knight by about its own height every frame.
            Vector3 origin = pos + Vector3.up * 1000f;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 2000f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hitCollider = hits[i].collider;
                if (hitCollider == null || hitCollider.isTrigger)
                {
                    continue;
                }

                if (hitCollider.transform == transform || hitCollider.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (hitCollider.attachedRigidbody != null)
                {
                    continue;
                }

                if (hits[i].point.y > best)
                {
                    best = hits[i].point.y;
                    found = true;
                }
            }

            if (found)
            {
                pos.y = best;
            }

            return pos;
        }

        private static int CountHorseParts(HorseObjLoader.HorseRig rig)
        {
            if (rig == null)
            {
                return 0;
            }

            int n = 0;
            if (rig.Body != null) n++;
            if (rig.LegFL != null) n++;
            if (rig.LegFR != null) n++;
            if (rig.LegBL != null) n++;
            if (rig.LegBR != null) n++;
            return n;
        }

        private void BuildFallbackVisuals()
        {
            if (transform.Find("vc_celestial_fallback") != null)
            {
                return;
            }

            GameObject root = new GameObject("vc_celestial_fallback");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = Vector3.zero;

            Material mat = ClericSummons.CreateCelestialMaterial(
                new Color(1.0f, 0.96f, 0.82f, 0.85f),
                new Color(1.0f, 0.92f, 0.65f, 1f) * 2.2f);
            if (mat != null)
            {
                instanceMats.Add(mat);
            }

            MakeFallbackPart(root.transform, PrimitiveType.Capsule, "fallback_horse", new Vector3(0f, 1.15f, 0.1f), new Vector3(0.9f, 0.7f, 1.8f), Quaternion.Euler(90f, 0f, 0f), mat);
            MakeFallbackPart(root.transform, PrimitiveType.Capsule, "fallback_rider", new Vector3(0f, 2.15f, 0.05f), new Vector3(0.55f, 0.7f, 0.45f), Quaternion.identity, mat);
            MakeFallbackPart(root.transform, PrimitiveType.Cube, "fallback_sword", new Vector3(0.45f, 2.35f, 0.35f), new Vector3(0.12f, 1.1f, 0.12f), Quaternion.identity, mat);
            Debug.Log("Valheim Classes: celestial knight fallback visual spawned at " + transform.position.ToString("F2"));
        }

        private static void MakeFallbackPart(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 scale, Quaternion rot, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                Object.Destroy(col);
            }

            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void OnDestroy()
        {
            ClericSummons.ForgetKnight(ownerKey, this);
            if (arrivalBeam != null)
            {
                Destroy(arrivalBeam);
            }

            if (beamMat != null)
            {
                Destroy(beamMat);
            }

            for (int i = 0; i < instanceMats.Count; i++)
            {
                if (instanceMats[i] != null)
                {
                    Destroy(instanceMats[i]);
                }
            }

            instanceMats.Clear();
        }
    }
}
