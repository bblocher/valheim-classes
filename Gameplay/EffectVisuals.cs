using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Colored flashes and simple status icons. Flipbook effects can replace these later.
    /// </summary>
    public static class EffectVisuals
    {
        private static readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>();
        private static readonly List<FlyingBolt> flying = new List<FlyingBolt>();
        private static FlyingBolt latest;
        private static GameObject smokePrefab;
        private static bool smokeSought;

        private sealed class FlyingBolt
        {
            public GameObject Go;
            public Vector3 To;
            public float Speed;
            public bool Spin;
            public int BornFrame;
            public float Born;
            public Character Track;
            public HitData Impact;
            public bool ImpactFlash;
            public string Element;
            public System.Action OnArrive;
            public System.Action Extra;
            public bool Delivered;
            public bool Dim;
        }

        /// <summary>
        /// Campfire smoke puffs at the cast point. They are the game's own smoke mesh, not a particle quad.
        /// A made-up particle shader draws as magenta squares in this build. The puffs are not parented to the player.
        /// </summary>
        /// <param name="point">World position under the caster.</param>
        /// <param name="seconds">How long the cloud lasts.</param>
        /// <param name="radius">How wide the slow reaches. The cloud stays tighter than that.</param>
        public static void Puff(Vector3 point, float seconds, float radius)
        {
            GameObject prefab = SmokePrefab();
            if (prefab == null)
            {
                return;
            }

            if (seconds < 1f)
            {
                seconds = 1f;
            }

            float spread = 1.6f;
            if (radius > 0f)
            {
                spread = Mathf.Clamp(radius * 0.18f, 1.4f, 2.6f);
            }

            int count = 14;
            for (int i = 0; i < count; i++)
            {
                float ang = i * (360f / count) * Mathf.Deg2Rad;
                float reach = i < 4 ? 0.35f : spread * UnityEngine.Random.Range(0.4f, 1f);
                Vector3 at = point + new Vector3(Mathf.Cos(ang) * reach, 0.2f, Mathf.Sin(ang) * reach);
                GameObject puff = Object.Instantiate(prefab, at, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
                puff.name = "vc-smoke";
                puff.transform.localScale = Vector3.one * UnityEngine.Random.Range(1.8f, 2.8f);
                Collider[] cols = puff.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++)
                {
                    Object.DestroyImmediate(cols[c]);
                }

                Smoke smoke = puff.GetComponent<Smoke>();
                if (smoke == null)
                {
                    Object.Destroy(puff, seconds);
                    continue;
                }

                smoke.m_ttl = seconds;
                if (smoke.m_fadetime < 0.5f)
                {
                    smoke.m_fadetime = 1.5f;
                }
            }
        }

        /// <summary>
        /// The puff a campfire spawns. Taken from the fire pit, then the bonfire, then the hearth.
        /// </summary>
        /// <returns>The smoke prefab, or null when none of those pieces are loaded.</returns>
        private static GameObject SmokePrefab()
        {
            if (smokeSought)
            {
                return smokePrefab;
            }

            smokeSought = true;
            if (ZNetScene.instance == null)
            {
                smokeSought = false;
                return null;
            }

            string[] donors = { "fire_pit", "bonfire", "hearth" };
            for (int i = 0; i < donors.Length; i++)
            {
                GameObject piece = ZNetScene.instance.GetPrefab(donors[i]);
                if (piece == null)
                {
                    continue;
                }

                SmokeSpawner spawner = piece.GetComponentInChildren<SmokeSpawner>(true);
                if (spawner != null && spawner.m_smokePrefab != null)
                {
                    smokePrefab = spawner.m_smokePrefab;
                    return smokePrefab;
                }
            }

            Debug.LogWarning("Valheim Classes could not find campfire smoke.");
            return null;
        }

        /// <summary>
        /// Sends five of the element's real projectiles out from a point. Earth throws mace heads.
        /// </summary>
        /// <param name="origin">Center, usually the elemental's feet.</param>
        /// <param name="kind">An element name, or a vanilla item prefab such as MaceIron.</param>
        /// <param name="spin">True when the bodies should tumble.</param>
        /// <param name="radius">How far the bodies fly.</param>
        /// <param name="onArrive">Work to run when a body in the ring arrives. Null draws the ring only.</param>
        public static void Ring(Vector3 origin, string kind, bool spin, float radius, System.Action onArrive = null)
        {
            float reach = radius > 1f ? radius : 4f;
            Vector3 chest = origin + (Vector3.up * 1.1f);
            const int count = 5;
            for (int i = 0; i < count; i++)
            {
                float ang = i * (360f / count) * Mathf.Deg2Rad;
                Vector3 end = origin + new Vector3(Mathf.Cos(ang) * reach, 0.4f, Mathf.Sin(ang) * reach);
                ShowShot(chest, end, kind, spin, onArrive);
            }
        }

        /// <summary>
        /// Plays the game's own hit effect for an element. Earth uses an iron sledge slam. A light is the fallback.
        /// </summary>
        /// <param name="point">World position of the hit.</param>
        /// <param name="element">fire, frost, lightning, or blunt.</param>
        public static void Impact(Vector3 point, string element)
        {
            Impact(point, element, true);
        }

        /// <summary>
        /// Plays the game's own hit effect for an element, scaled by the Self or Others class SFX volume.
        /// </summary>
        /// <param name="point">World position of the hit.</param>
        /// <param name="element">fire, frost, lightning, or blunt.</param>
        /// <param name="isLocalPlayer">True when the hit belongs to the local player's ability.</param>
        public static void Impact(Vector3 point, string element, bool isLocalPlayer)
        {
            if (ZNetScene.instance == null)
            {
                Flash(point, element, 5f);
                return;
            }

            if (element == "blunt")
            {
                if (PlayAttackHit("SledgeIron", point, isLocalPlayer) || PlayAttackHit("MaceIron", point, isLocalPlayer))
                {
                    return;
                }

                Flash(point, element, 5f);
                return;
            }

            string name = ShotPrefab(element);
            GameObject prefab = ZNetScene.instance.GetPrefab(name);
            Projectile shot = prefab != null ? prefab.GetComponent<Projectile>() : null;
            if (shot != null && shot.m_hitEffects != null && shot.m_hitEffects.m_effectPrefabs != null && shot.m_hitEffects.m_effectPrefabs.Length > 0)
            {
                State.ClassAudio.ScaleCreated(shot.m_hitEffects.Create(point + Vector3.up, Quaternion.identity, null, 1f, -1, ZDOID.None), 1f, isLocalPlayer);
                return;
            }

            Flash(point, element, 5f);
        }

        /// <summary>
        /// A colored light that stays for the effect. Parent it to a bracing elemental so the light follows.
        /// </summary>
        /// <param name="parent">The elemental, or null for a light left on the ground.</param>
        /// <param name="point">World position used when there is no parent.</param>
        /// <param name="token">Color name, usually the element.</param>
        /// <param name="seconds">How long the light stays.</param>
        /// <param name="range">Light radius.</param>
        public static void HoldLight(Transform parent, Vector3 point, string token, float seconds, float range)
        {
            if (seconds < 0.3f)
            {
                seconds = 0.3f;
            }

            GameObject go = new GameObject("vc-manifest");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            }
            else
            {
                go.transform.position = point + Vector3.up;
            }

            Light light = go.AddComponent<Light>();
            light.color = ColorOf(token);
            light.range = range > 1f ? range : 4f;
            light.intensity = 2.4f;
            UnityEngine.Object.Destroy(go, seconds);
        }

        private static bool PlayAttackHit(string itemName, Vector3 point, bool isLocalPlayer)
        {
            if (ZNetScene.instance == null)
            {
                return false;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(itemName);
            if (prefab == null)
            {
                return false;
            }

            ItemDrop item = prefab.GetComponent<ItemDrop>();
            if (item == null || item.m_itemData == null || item.m_itemData.m_shared == null || item.m_itemData.m_shared.m_attack == null)
            {
                return false;
            }

            EffectList fx = item.m_itemData.m_shared.m_attack.m_hitEffect;
            if (fx == null || fx.m_effectPrefabs == null || fx.m_effectPrefabs.Length == 0)
            {
                return false;
            }

            State.ClassAudio.ScaleCreated(fx.Create(point + Vector3.up, Quaternion.identity, null, 1f, -1, ZDOID.None), 1f, isLocalPlayer);
            return true;
        }

        public static void Flash(Vector3 point, string token, float range)
        {
            Flash(point, token, range, 3.5f);
        }

        /// <summary>
        /// A short colored light at a world point, with its own strength.
        /// </summary>
        /// <param name="point">World position of the light.</param>
        /// <param name="token">Color name, usually the element.</param>
        /// <param name="range">Light radius.</param>
        /// <param name="intensity">Light strength.</param>
        public static void Flash(Vector3 point, string token, float range, float intensity)
        {
            GameObject go = new GameObject("vc-flash");
            go.transform.position = point;
            Light light = go.AddComponent<Light>();
            light.color = ColorOf(token);
            light.range = range;
            light.intensity = intensity;
            Object.Destroy(go, 0.35f);
        }

        /// <summary>When true, the next spell shot and its impact light are dimmed. Used by Necromancer Lifetap.</summary>
        internal static bool DimNextShot;

        public static GameObject AttachGlow(Character character, string token)
        {
            if (character == null)
            {
                return null;
            }

            GameObject go = new GameObject("vc-glow");
            go.transform.SetParent(character.transform, false);
            go.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            Light light = go.AddComponent<Light>();
            light.color = ColorOf(token);
            light.range = 3.5f;
            light.intensity = 1.1f;
            return go;
        }

        /// <summary>
        /// A translucent gold ring with a soft glow that floats over the character's head. It fades in and breathes.
        /// </summary>
        /// <param name="character">The character who wears the halo.</param>
        /// <returns>The halo object, or null when there is no character.</returns>
        public static GameObject AttachHalo(Character character)
        {
            if (character == null)
            {
                return null;
            }

            GameObject go = new GameObject("vc-halo");
            go.transform.SetParent(character.transform, false);
            float top = 2.1f;
            Collider body = character.GetComponent<Collider>();
            if (body != null)
            {
                top = Mathf.Max(1.6f, body.bounds.max.y - character.transform.position.y + 0.25f);
            }

            go.transform.localPosition = new Vector3(0f, top, 0f);

            // Wide faint outer glow, soft middle glow, and a bright thin golden core.
            GameObject outer = new GameObject("vc-halo-outer");
            outer.transform.SetParent(go.transform, false);
            Ring(outer, 0.33f, 0.26f, new Color(1f, 0.78f, 0.28f, 0.10f), 96);
            GameObject soft = new GameObject("vc-halo-soft");
            soft.transform.SetParent(go.transform, false);
            Ring(soft, 0.325f, 0.13f, new Color(1f, 0.86f, 0.42f, 0.28f), 96);
            GameObject core = new GameObject("vc-halo-core");
            core.transform.SetParent(go.transform, false);
            Ring(core, 0.32f, 0.035f, new Color(1f, 0.95f, 0.72f, 0.95f), 96);

            // Small golden sparkles drifting along the ring.
            GameObject sparks = new GameObject("vc-halo-sparks");
            sparks.transform.SetParent(go.transform, false);
            ParticleSystem ps = sparks.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.08f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.55f, 0.9f), new Color(1f, 0.98f, 0.8f, 0.9f));
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 40;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 14f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.32f;
            shape.radiusThickness = 0.1f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystemRenderer renderer = sparks.GetComponent<ParticleSystemRenderer>();
            Material sparkMaterial = ArrowFx.TrailMaterial();
            if (renderer != null && sparkMaterial != null)
            {
                renderer.sharedMaterial = sparkMaterial;
            }

            ps.Play(true);

            Light light = go.AddComponent<Light>();
            light.color = new Color(1f, 0.86f, 0.4f, 1f);
            // Short range and low strength keep the halo light above the head instead of washing over the body and shield.
            light.range = 1.4f;
            light.intensity = 0.7f;
            go.AddComponent<HaloMotion>();
            go.AddComponent<SoftGlow>().Begin();
            return go;
        }

        /// <summary>
        /// Cleric Holy Barrier's glow: a bright white-gold light with three translucent white-gold
        /// shields orbiting the protected target.
        /// </summary>
        public static GameObject AttachBarrierGlow(Character character)
        {
            if (character == null)
            {
                return null;
            }

            GameObject go = new GameObject("vc-holy-barrier");
            go.transform.SetParent(character.transform, false);
            go.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            Light light = go.AddComponent<Light>();
            light.color = new Color(1f, 0.96f, 0.82f, 1f);
            light.range = 3.0f;
            light.intensity = 1.0f;
            GameObject orbit = new GameObject("vc-holy-barrier-shield");
            orbit.transform.SetParent(go.transform, false);
            orbit.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            FaithShield shield = orbit.AddComponent<FaithShield>();
            shield.Build(character, new Color(1f, 0.98f, 0.90f, 1f));
            go.AddComponent<SoftGlow>().Begin();
            return go;
        }

        /// <summary>
        /// A glowing red downward arrow that floats above a marked or exposed mob.
        /// </summary>
        /// <param name="character">The marked or exposed mob.</param>
        /// <returns>The indicator object, or null when there is no character.</returns>
        public static GameObject AttachMarkIndicator(Character character)
        {
            if (character == null)
            {
                return null;
            }

            GameObject go = new GameObject("vc-mark-indicator");
            go.transform.SetParent(character.transform, false);
            MarkIndicator indicator = go.AddComponent<MarkIndicator>();
            indicator.Build(character);
            go.AddComponent<SoftGlow>().Begin();
            return go;
        }

        /// <summary>
        /// Shield Of Faith's glow: a dim gold light low on the character, with a golden shield circling them.
        /// </summary>
        /// <param name="character">The shielded character.</param>
        /// <returns>The glow object, or null when there is no character.</returns>
        public static GameObject AttachFaithGlow(Character character)
        {
            if (character == null)
            {
                return null;
            }

            GameObject go = new GameObject("vc-faith");
            go.transform.SetParent(character.transform, false);
            go.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            Light light = go.AddComponent<Light>();
            light.color = new Color(1f, 0.8f, 0.3f, 1f);
            light.range = 2.8f;
            light.intensity = 0.9f;
            GameObject orbit = new GameObject("vc-faith-shield");
            orbit.transform.SetParent(go.transform, false);
            orbit.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            FaithShield shield = orbit.AddComponent<FaithShield>();
            shield.Build(character);
            go.AddComponent<SoftGlow>().Begin();
            return go;
        }

        private static void Ring(GameObject go, float radius, float width, Color color)
        {
            Ring(go, radius, width, color, 32);
        }

        private static void Ring(GameObject go, float radius, float width, Color color, int points)
        {
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = points;
            for (int i = 0; i < points; i++)
            {
                float ang = i * (360f / points) * Mathf.Deg2Rad;
                line.SetPosition(i, new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius));
            }

            line.startWidth = width;
            line.endWidth = width;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                line.material = new Material(shader);
            }

            line.startColor = color;
            line.endColor = color;
        }

        /// <summary>
        /// Moves spell bolts that are still in the air. Call once a frame while a player is in game.
        /// </summary>
        public static void Tick()
        {
            NecromancerSounds.Register();
            GrimPossessionVfx.Tick();
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                FlyingBolt bolt = flying[i];
                if (bolt.Go == null)
                {
                    Deliver(bolt);
                    flying.RemoveAt(i);
                    continue;
                }

                if (bolt.Spin)
                {
                    bolt.Go.transform.Rotate(900f * Time.deltaTime, 420f * Time.deltaTime, 0f, Space.Self);
                }

                if (bolt.Track != null)
                {
                    if (bolt.Track.IsDead())
                    {
                        bolt.Track = null;
                        bolt.Impact = null;
                        bolt.Extra = null;
                    }
                    else
                    {
                        bolt.To = bolt.Track.transform.position + Vector3.up;
                        if (!bolt.Spin)
                        {
                            Vector3 aim = bolt.To - bolt.Go.transform.position;
                            if (aim.sqrMagnitude > 0.01f)
                            {
                                bolt.Go.transform.rotation = Quaternion.LookRotation(aim.normalized);
                            }
                        }
                    }
                }

                bolt.Go.transform.position = Vector3.MoveTowards(bolt.Go.transform.position, bolt.To, bolt.Speed * Time.deltaTime);
                bool arrived = Vector3.Distance(bolt.Go.transform.position, bolt.To) <= 0.3f
                    || Time.time - bolt.Born >= 3f;
                if (arrived)
                {
                    Deliver(bolt);
                    UnityEngine.Object.Destroy(bolt.Go);
                    flying.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Lands a class hit. When this hit also fires a projectile, the hit waits until that projectile arrives.
        /// </summary>
        /// <param name="target">The character who takes the hit.</param>
        /// <param name="attacker">The character who cast it. Null for a hit with no owner.</param>
        /// <param name="element">Damage element, such as fire or blunt.</param>
        /// <param name="amount">Hit amount before resists.</param>
        /// <param name="flash">True when a projectile or impact flash should play.</param>
        public static void Hit(Character target, Character attacker, string element, float amount, bool flash)
        {
            Hit(target, attacker, element, amount, flash, Skills.SkillType.None);
        }

        /// <summary>
        /// Lands a spell hit that carries a skill type, so a hit that trains its own skill can say so.
        /// </summary>
        /// <param name="target">The character who takes the hit.</param>
        /// <param name="attacker">The character who cast it. Null for a hit with no owner.</param>
        /// <param name="element">Damage element name.</param>
        /// <param name="amount">Hit amount before resists.</param>
        /// <param name="flash">True when an impact flash should play.</param>
        /// <param name="source">Skill type stored on the hit.</param>
        public static void Hit(Character target, Character attacker, string element, float amount, bool flash, Skills.SkillType source)
        {
            Hit(target, attacker, element, amount, flash, source, false);
        }

        /// <summary>
        /// Lands a spell hit that carries a skill type, and says whether it is part of Paladin Sacred Flame so Divinity trains from its fire half.
        /// </summary>
        /// <param name="target">The character who takes the hit.</param>
        /// <param name="attacker">The character who cast it. Null for a hit with no owner.</param>
        /// <param name="element">Damage element name.</param>
        /// <param name="amount">Hit amount before resists.</param>
        /// <param name="flash">True when an impact flash should play.</param>
        /// <param name="source">Skill type stored on the hit.</param>
        /// <param name="sacredFlame">True when the hit is part of Paladin Sacred Flame.</param>
        public static void Hit(Character target, Character attacker, string element, float amount, bool flash, Skills.SkillType source, bool sacredFlame)
        {
            if (target == null || amount <= 0f || target == attacker)
            {
                return;
            }

            HitData hit = new HitData();
            // Spirit, fire, and poison never reach the instant hit. Valheim peels them off and
            // tries a damage-over-time, and meadows creatures are immune to spirit, so the
            // first caster spells only flashed. Frost is peeled into armor as well. Put the
            // resisted amount on the plain damage field, which is applied immediately.
            if (IsSpellElement(element) || element == "arcane")
            {
                HitData.DamageTypes types = hit.m_damage;
                types.m_damage += amount * (element == "arcane" ? 1f : ElementFactor(target, element));
                hit.m_damage = types;
            }
            else
            {
                ApplyElement(hit, element, amount);
            }

            hit.m_point = target.transform.position + Vector3.up;
            hit.m_dir = (target.transform.position - (attacker != null ? attacker.transform.position : target.transform.position)).normalized;
            if (hit.m_dir.sqrMagnitude < 0.01f)
            {
                hit.m_dir = Vector3.forward;
            }

            hit.m_skill = source;
            DivinitySkill.NoteHit(attacker, element, amount, sacredFlame);
            hit.m_toolTier = 99;
            hit.m_statusEffectHash = 4242;
            hit.m_radius = 0f;
            hit.m_healthReturn = 0f;
            if (attacker != null)
            {
                hit.SetAttacker(attacker);
            }

            if (flash && attacker != null && Hang(target, attacker, element, hit))
            {
                return;
            }

            if (flash)
            {
                Flash(target.transform.position + Vector3.up, element, 4f);
            }

            target.Damage(hit);
        }

        /// <summary>
        /// Lands a hit that is half blunt and half spirit.
        /// The spirit half uses the same immediate damage path as other spirit spells, scaled by the target's spirit resist.
        /// </summary>
        /// <param name="target">The character who takes the hit.</param>
        /// <param name="attacker">The character who cast it. Null for a hit with no owner.</param>
        /// <param name="amount">Full hit amount before the split and before resists.</param>
        /// <param name="mark">Status hash carried by the hit, so the owner of the target can tell which spell landed.</param>
        public static void HitHalfSpirit(Character target, Character attacker, float amount, int mark)
        {
            if (target == null || amount <= 0f || target == attacker)
            {
                return;
            }

            float half = amount * 0.5f;
            HitData hit = new HitData();
            HitData.DamageTypes types = hit.m_damage;
            types.m_blunt += half;
            types.m_damage += half * ElementFactor(target, "spirit");
            hit.m_damage = types;
            hit.m_point = target.transform.position + Vector3.up;
            hit.m_dir = (target.transform.position - (attacker != null ? attacker.transform.position : target.transform.position)).normalized;
            if (hit.m_dir.sqrMagnitude < 0.01f)
            {
                hit.m_dir = Vector3.forward;
            }

            hit.m_toolTier = 99;
            hit.m_statusEffectHash = mark;
            hit.m_radius = 0f;
            hit.m_healthReturn = 0f;
            if (attacker != null)
            {
                hit.SetAttacker(attacker);
            }

            target.Damage(hit);
        }

        /// <summary>
        /// Runs work when the shot just fired at this character arrives.
        /// If that shot is not carrying a hit, the work runs now.
        /// </summary>
        /// <param name="target">The character the shot is flying toward.</param>
        /// <param name="extra">Stun, heal, or another effect that belongs to the hit.</param>
        public static void AfterShot(Character target, System.Action extra)
        {
            if (extra == null)
            {
                return;
            }

            if (target == null)
            {
                extra();
                return;
            }

            int frame = Time.frameCount;
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                FlyingBolt bolt = flying[i];
                if (bolt.Track != target || bolt.Impact == null || bolt.BornFrame != frame)
                {
                    continue;
                }

                System.Action prior = bolt.Extra;
                bolt.Extra = prior == null ? extra : delegate { prior(); extra(); };
                return;
            }

            extra();
        }

        private static bool Hang(Character target, Character attacker, string element, HitData hit)
        {
            FlyingBolt bolt = ClaimShot(target);
            if (bolt == null && (IsSpellElement(element) || element == "arcane"))
            {
                int before = flying.Count;
                ShowShot(attacker.transform.position + (Vector3.up * 1.2f), target.transform.position + Vector3.up, element, false, null);
                if (flying.Count > before)
                {
                    bolt = latest;
                }
            }

            if (bolt == null)
            {
                return false;
            }

            bolt.Track = target;
            bolt.Impact = hit;
            bolt.ImpactFlash = true;
            bolt.Element = element;
            return true;
        }

        private static FlyingBolt ClaimShot(Character target)
        {
            if (target == null)
            {
                return null;
            }

            Vector3 chest = target.transform.position + Vector3.up;
            int frame = Time.frameCount;
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                FlyingBolt bolt = flying[i];
                if (bolt.BornFrame != frame || bolt.Impact != null || bolt.OnArrive != null || bolt.Go == null)
                {
                    continue;
                }

                if (Vector3.Distance(bolt.To, chest) > 2.5f)
                {
                    continue;
                }

                return bolt;
            }

            return null;
        }

        private static void Deliver(FlyingBolt bolt)
        {
            if (bolt == null || bolt.Delivered)
            {
                return;
            }

            bolt.Delivered = true;
            bool landed = false;
            if (bolt.Impact != null && bolt.Track != null && !bolt.Track.IsDead())
            {
                Vector3 at = bolt.Track.transform.position + Vector3.up;
                bolt.Impact.m_point = at;
                if (bolt.Go != null)
                {
                    Vector3 dir = bolt.Track.transform.position - bolt.Go.transform.position;
                    if (dir.sqrMagnitude > 0.01f)
                    {
                        bolt.Impact.m_dir = dir.normalized;
                    }
                }

                if (bolt.ImpactFlash)
                {
                    if (bolt.Dim)
                    {
                        Flash(at, bolt.Element, 1.5f, 0.7f);
                    }
                    else
                    {
                        Flash(at, bolt.Element, 4f);
                    }
                }

                bolt.Track.Damage(bolt.Impact);
                landed = true;
            }

            if (bolt.OnArrive != null)
            {
                bolt.OnArrive();
            }

            if (bolt.Extra != null && (bolt.Impact == null || landed))
            {
                bolt.Extra();
            }
        }

        private static bool IsSpellElement(string element)
        {
            return element == "fire" || element == "frost" || element == "lightning" || element == "poison" || element == "spirit";
        }

        // Hits the mod lands itself, which skip the reactions meant for weapon swings.
        /// <summary>Status hash carried by concentration skill hits so training dummy XP can be skipped across clients.</summary>
        internal const int ConcentrationHitHash = 4243;

        internal static bool IsClassHit(int hash)
        {
            return hash == 4242 || hash == ConcentrationHitHash || hash == VampiricTouch.HitMark || Cremation.IsHit(hash) || SacredBurn.IsHit(hash);
        }

        /// <summary>
        /// Valheim's resist table. Immune and Ignore still deal the full hit, because a class
        /// spell that those flags would erase is the starter bolt of several classes.
        /// </summary>
        internal static float ElementFactor(Character target, string element)
        {
            HitData.DamageModifiers mods = target.m_damageModifiers;
            HitData.DamageModifier mod;
            switch (element)
            {
                case "fire":
                    mod = mods.m_fire;
                    break;
                case "frost":
                    mod = mods.m_frost;
                    break;
                case "lightning":
                    mod = mods.m_lightning;
                    break;
                case "poison":
                    mod = mods.m_poison;
                    break;
                case "spirit":
                    mod = mods.m_spirit;
                    break;
                default:
                    return 1f;
            }

            switch (mod)
            {
                case HitData.DamageModifier.Resistant:
                    return 0.5f;
                case HitData.DamageModifier.SlightlyResistant:
                    return 0.75f;
                case HitData.DamageModifier.VeryResistant:
                    return 0.25f;
                case HitData.DamageModifier.Weak:
                    return 1.5f;
                case HitData.DamageModifier.SlightlyWeak:
                    return 1.25f;
                case HitData.DamageModifier.VeryWeak:
                    return 2f;
                default:
                    return 1f;
            }
        }

        /// <summary>
        /// Flies a visible projectile from one point to another.
        /// A hit hung on that shot waits until the shot arrives.
        /// </summary>
        /// <param name="from">Start, usually the caster's chest.</param>
        /// <param name="to">End, usually the target's chest.</param>
        /// <param name="kind">An element name, or a vanilla prefab name such as AxeIron.</param>
        /// <param name="spin">True when the body should tumble, as a thrown axe does.</param>
        /// <param name="onArrive">Work to run when the shot reaches its end. Null draws the shot only.</param>
        public static void ShowShot(Vector3 from, Vector3 to, string kind, bool spin, System.Action onArrive = null)
        {
            if (string.IsNullOrEmpty(kind))
            {
                return;
            }

            GameObject go = new GameObject("vc-shot");
            go.transform.position = from;
            Vector3 dir = to - from;
            if (!spin && dir.sqrMagnitude > 0.01f)
            {
                go.transform.rotation = Quaternion.LookRotation(dir.normalized);
            }

            string prefab = ShotPrefab(kind);
            bool body = Attach(prefab, go.transform);
            bool dim = DimNextShot;
            DimNextShot = false;
            if (IsSpellElement(kind) || kind == "arcane" || !body)
            {
                Light light = go.AddComponent<Light>();
                light.color = ColorOf(kind);
                if (dim)
                {
                    light.range = 1.6f;
                    light.intensity = body ? 0.65f : 0.9f;
                }
                else
                {
                    light.range = 4f;
                    light.intensity = body ? 3f : 5f;
                }
            }

            float distance = Vector3.Distance(from, to);
            latest = new FlyingBolt
            {
                Go = go,
                To = to,
                Speed = Mathf.Max(9f, distance / 0.4f),
                Spin = spin,
                BornFrame = Time.frameCount,
                Born = Time.time,
                OnArrive = onArrive,
                Dim = dim
            };
            flying.Add(latest);
        }

        private static string ShotPrefab(string kind)
        {
            switch (kind)
            {
                case "fire":
                    return "staff_fireball_projectile";
                case "frost":
                    return "staff_iceshard_projectile";
                case "lightning":
                    return "staff_lightning_projectile";
                case "poison":
                    return "staff_greenroots_projectile";
                case "spirit":
                case "arcane":
                    return "staff_skeleton_projectile";
                default:
                    return kind;
            }
        }

        private static bool Attach(string prefabName, Transform parent)
        {
            if (ZNetScene.instance == null || string.IsNullOrEmpty(prefabName))
            {
                return false;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (prefab == null)
            {
                return false;
            }

            GameObject hold = new GameObject("vc-hold");
            hold.SetActive(false);
            GameObject copy = Object.Instantiate(prefab, hold.transform);
            copy.name = "vc-body";
            Component[] parts = copy.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < parts.Length; i++)
            {
                Component part = parts[i];
                if (part == null
                    || part is Transform
                    || part is MeshFilter
                    || part is MeshRenderer
                    || part is ParticleSystem
                    || part is ParticleSystemRenderer
                    || part is TrailRenderer
                    || part is Light)
                {
                    continue;
                }

                Object.Destroy(part);
            }

            MeshRenderer[] meshes = copy.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < meshes.Length; i++)
            {
                meshes[i].enabled = true;
            }

            copy.transform.SetParent(parent, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            Object.Destroy(hold);
            return true;
        }

        public static void ApplyElement(HitData hit, string element, float amount)
        {
            if (hit == null)
            {
                return;
            }

            switch (element)
            {
                case "slash":
                    hit.m_damage.m_slash += amount;
                    break;
                case "pierce":
                    hit.m_damage.m_pierce += amount;
                    break;
                case "fire":
                    hit.m_damage.m_fire += amount;
                    break;
                case "frost":
                    hit.m_damage.m_frost += amount;
                    break;
                case "lightning":
                    hit.m_damage.m_lightning += amount;
                    break;
                case "poison":
                    hit.m_damage.m_poison += amount;
                    break;
                case "spirit":
                    hit.m_damage.m_spirit += amount;
                    break;
                default:
                    hit.m_damage.m_blunt += amount;
                    break;
            }
        }

        public static Sprite Icon(string token)
        {
            if (string.IsNullOrEmpty(token))
            {
                token = "buff";
            }

            Sprite sprite;
            if (icons.TryGetValue(token, out sprite))
            {
                return sprite;
            }

            Texture2D tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            Color color = ColorOf(token);
            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    float dx = x - 15.5f;
                    float dy = y - 15.5f;
                    bool inside = (dx * dx) + (dy * dy) < 190f && (dx * dx) + (dy * dy) > 40f;
                    if (token == "heal" || token == "regen")
                    {
                        inside = Mathf.Abs(dx) < 4f || Mathf.Abs(dy) < 4f;
                    }
                    else if (token == "slow" || token == "root")
                    {
                        inside = y > 6 && y < 12 && Mathf.Abs(dx) < 12f;
                    }

                    tex.SetPixel(x, y, inside ? color : clear);
                }
            }

            tex.Apply();
            sprite = Sprite.Create(tex, new Rect(0f, 0f, 32f, 32f), new Vector2(0.5f, 0.5f), 32f);
            icons[token] = sprite;
            return sprite;
        }

        public static Color ColorOf(string token)
        {
            switch (token)
            {
                case "fire":
                case "orange":
                    return new Color(1f, 0.45f, 0.1f);
                case "frost":
                case "blue":
                    return new Color(0.45f, 0.8f, 1f);
                case "lightning":
                    return new Color(0.85f, 0.85f, 0.3f);
                case "poison":
                case "green":
                    return new Color(0.3f, 0.85f, 0.35f);
                case "spirit":
                case "arcane":
                case "gold":
                    return new Color(1f, 0.85f, 0.4f);
                case "violet":
                case "dot":
                    return new Color(0.65f, 0.35f, 0.9f);
                case "heal":
                case "regen":
                    return new Color(0.4f, 1f, 0.55f);
                case "slow":
                    return new Color(0.55f, 0.7f, 1f);
                case "blunt":
                    return new Color(0.72f, 0.66f, 0.55f);
                case "shield":
                case "armor":
                    return new Color(0.75f, 0.75f, 0.85f);
                case "song":
                    return new Color(1f, 0.7f, 0.85f);
                case "pet":
                    return new Color(0.9f, 0.6f, 0.3f);
                case "white":
                    return Color.white;
                default:
                    return new Color(0.95f, 0.85f, 0.55f);
            }
        }

        public static void Say(Player player, string text)
        {
            SkillAudit.Heard(text);
            if (player != null && player == Player.m_localPlayer)
            {
                player.Message(MessageHud.MessageType.Center, text);
            }
        }
    }
}
