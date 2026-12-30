using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cleric high-level manifestations:
    /// - Hammer of Wrath (level 56, op clewrathhammer): purely visual glowing holy hammer orbiting
    ///   the Cleric at ~2 m, swinging and pulsing AoE spirit damage (3.5 m) for 20-30 s by Divinity.
    /// - Celestial Knight (level 66, op cleknight): translucent glowing white armored knight on a
    ///   real CC0 horse (models/celestial_horse.obj) that rides in from ~15 m away, taunts foes
    ///   (12 m), and fights for 10-60 s based on Divinity.
    /// </summary>
    internal static class ClericSummons
    {
        internal const int HammerSlot = 19;
        internal const int KnightSlot = 20;
        internal const string HammerLook = "cle_hammer";
        internal const string KnightLook = "cle_knight";
        internal const string HammerStatus = "vc_hammer_wrath";
        internal const string KnightStatus = "vc_celestial_knight";

        internal const float HammerBaseDuration = 20f;
        internal const float HammerBaseDamage = 30f;
        internal const float HammerOrbitRadius = 2.0f;
        internal const float HammerAoERadius = 3.5f;
        internal const float HammerPulseInterval = 1.25f;

        internal const float KnightMinDuration = 10f;
        internal const float KnightMaxDuration = 60f;
        internal const float KnightBaseHp = 450f;
        internal const float KnightBaseDamage = 38f;
        internal const float KnightTauntRadius = 12f;
        internal const float KnightRideDistance = 15f;

        private const string PetLookKey = "vc_pet";
        private const string HammerRpc = "VC_HammerOfWrath";
        private static ZRoutedRpc listening;
        private static bool hadKnight;
        private static float scanWait;
        private static readonly Dictionary<int, HammerOfWrathVisual> activeHammers = new Dictionary<int, HammerOfWrathVisual>();

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(HammerRpc, OnHammerRpc);
        }

        internal static bool IsHammer(SkillDef skill)
        {
            return skill != null && skill.ClassId == "cleric" && skill.Op == "clewrathhammer";
        }

        internal static bool IsKnight(SkillDef skill)
        {
            return skill != null && skill.ClassId == "cleric" && skill.Op == "cleknight";
        }

        internal static float HammerDuration(Player player)
        {
            return HammerBaseDuration * DivinitySkill.ClericFactor(player);
        }

        internal static float HammerDamage(Player player)
        {
            return HammerBaseDamage * DivinitySkill.ClericFactor(player);
        }

        internal static float KnightDuration(Player player)
        {
            float div = player != null ? DivinitySkill.Level(player) : 0f;
            return Mathf.Lerp(KnightMinDuration, KnightMaxDuration, Mathf.Clamp01(div / 100f));
        }

        internal static float KnightDamage(Player player)
        {
            return KnightBaseDamage * DivinitySkill.ClericFactor(player);
        }

        internal static void CastHammer(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            Register();
            float duration = HammerDuration(player);
            float dmg = HammerDamage(player);

            Statuses.FromSkill(player, HammerStatus, "gold", duration, dmg, skill, true, delegate (ClassStatus st)
            {
                st.Power = dmg;
            });

            HammerOfWrathRunner runner = player.GetComponent<HammerOfWrathRunner>();
            if (runner == null)
            {
                runner = player.gameObject.AddComponent<HammerOfWrathRunner>();
            }

            runner.Begin(player, dmg, duration);

            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZPackage pkg = new ZPackage();
                pkg.Write(id);
                pkg.Write(duration);
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, HammerRpc, pkg);
            }
            else
            {
                SpawnHammerVisual(player, id, duration);
            }

            EffectVisuals.Flash(player.GetCenterPoint() + (player.transform.forward * 1.5f), "spirit", 4f);
        }

        private static void OnHammerRpc(long sender, ZPackage pkg)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            ZDOID id = pkg.ReadZDOID();
            float duration = pkg.ReadSingle();
            Player caster = ResolvePlayer(id);
            SpawnHammerVisual(caster, id, duration);
        }

        internal static Player ResolvePlayer(ZDOID id)
        {
            if (ZNetScene.instance == null || id.IsNone())
            {
                return null;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            return go != null ? go.GetComponent<Player>() : null;
        }

        private static void SpawnHammerVisual(Player caster, ZDOID id, float duration)
        {
            int key = caster != null ? caster.GetInstanceID() : id.GetHashCode();
            HammerOfWrathVisual prev;
            if (activeHammers.TryGetValue(key, out prev) && prev != null)
            {
                Object.Destroy(prev.gameObject);
            }

            GameObject go = new GameObject("vc_hammer_of_wrath_vfx");
            if (caster != null)
            {
                go.transform.position = caster.transform.position;
            }

            HammerOfWrathVisual vfx = go.AddComponent<HammerOfWrathVisual>();
            vfx.Begin(caster, id, key, duration);
            activeHammers[key] = vfx;
        }

        internal static void ForgetHammerVisual(int key, HammerOfWrathVisual visual)
        {
            HammerOfWrathVisual cur;
            if (activeHammers.TryGetValue(key, out cur) && cur == visual)
            {
                activeHammers.Remove(key);
            }
        }

        internal static void CastKnight(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            float factor = DivinitySkill.ClericFactor(player);
            float duration = KnightDuration(player);
            float hp = KnightBaseHp * factor;
            float dmg = KnightBaseDamage * factor;

            Statuses.FromSkill(player, KnightStatus, "gold", duration, dmg, skill, true, delegate (ClassStatus st)
            {
                st.Power = dmg;
            });

            hadKnight = true;
            PetService.Request(player, "Skeleton", hp, dmg, "spirit", KnightSlot, false, false, KnightLook);
            EffectVisuals.Flash(player.GetCenterPoint() + (player.transform.forward * 2f), "spirit", 6f);
        }

        internal static void Tick()
        {
            Register();

            Player local = Player.m_localPlayer;
            if (local != null)
            {
                bool knightOn = !local.IsDead() && Statuses.Has(local, KnightStatus);
                if (hadKnight && !knightOn)
                {
                    hadKnight = false;
                    PetService.DismissLook(local, KnightLook);
                }
                else if (knightOn)
                {
                    hadKnight = true;
                }
            }

            scanWait += Time.deltaTime;
            if (scanWait < 0.2f)
            {
                return;
            }

            scanWait = 0f;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c.IsDead() || c.IsPlayer())
                {
                    continue;
                }

                ZNetView view = GameRefs.View(c);
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                if (zdo == null)
                {
                    continue;
                }

                string look = zdo.GetString(PetLookKey, string.Empty);
                if (look == KnightLook && c.GetComponent<CelestialKnightLook>() == null)
                {
                    c.gameObject.AddComponent<CelestialKnightLook>();
                }
            }
        }

        internal static Material CreateCelestialMaterial(Color tint, Color emission)
        {
            Shader shader = Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            Material mat = new Material(shader);
            if (mat.HasProperty("_Mode"))
            {
                mat.SetFloat("_Mode", 3f);
            }

            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = 3000;
            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", tint);
            }

            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
            }

            return mat;
        }

        internal static void PlaySfx(Vector3 at, bool local, float volume, params string[] names)
        {
            if (ZNetScene.instance == null)
            {
                return;
            }

            GameObject prefab = null;
            for (int i = 0; i < names.Length && prefab == null; i++)
            {
                prefab = ZNetScene.instance.GetPrefab(names[i]);
            }

            if (prefab == null)
            {
                return;
            }

            EffectList list = new EffectList();
            EffectList.EffectData data = new EffectList.EffectData();
            data.m_prefab = prefab;
            data.m_enabled = true;
            list.m_effectPrefabs = new EffectList.EffectData[] { data };
            ClassAudio.ScaleCreated(list.Create(at, Quaternion.identity, null, 1f, -1, ZDOID.None), volume, local);
        }

        internal static void StripComponents(GameObject go)
        {
            Component[] all = go.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Component comp = all[i];
                if (comp is Transform || comp is MeshFilter || comp is Renderer)
                {
                    continue;
                }

                Object.Destroy(comp);
            }
        }

        internal static void ApplyMat(GameObject go, Material mat)
        {
            Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Material[] mats = new Material[rends[i].sharedMaterials.Length];
                for (int m = 0; m < mats.Length; m++)
                {
                    mats[m] = mat;
                }

                rends[i].sharedMaterials = mats;
            }
        }
    }

    /// <summary>
    /// Runs on the casting Cleric to deliver periodic AoE spirit damage and hit sounds
    /// around the Cleric for the duration of Hammer of Wrath.
    /// </summary>
    internal sealed class HammerOfWrathRunner : MonoBehaviour
    {
        private Player caster;
        private float damage;
        private float duration;
        private float elapsed;
        private float nextPulse;
        private bool active;

        internal void Begin(Player owner, float dmg, float seconds)
        {
            caster = owner;
            damage = dmg;
            duration = Mathf.Max(1f, seconds);
            elapsed = 0f;
            nextPulse = 0.45f;
            active = true;
        }

        private void Update()
        {
            if (!active)
            {
                return;
            }

            if (caster == null || caster.IsDead())
            {
                active = false;
                Destroy(this);
                return;
            }

            elapsed += Time.deltaTime;
            while (elapsed >= nextPulse && nextPulse <= duration)
            {
                Pulse();
                nextPulse += ClericSummons.HammerPulseInterval;
            }

            if (elapsed >= duration)
            {
                active = false;
                Destroy(this);
            }
        }

        private void Pulse()
        {
            int hits = 0;
            Vector3 center = caster.transform.position;
            SkillCast.EachEnemy(center, ClericSummons.HammerAoERadius, caster, delegate (Character foe)
            {
                EffectVisuals.Hit(foe, caster, "spirit", damage, false);
                hits++;
            });

            if (hits > 0)
            {
                ClericSummons.PlaySfx(center + Vector3.up, ClassAudio.IsLocalPlayer(caster), 0.9f, "sfx_sledge_hit", "sfx_mace_hit");
                EffectVisuals.Flash(center + Vector3.up, "gold", 3.5f, 2.2f);
            }
        }
    }

    /// <summary>
    /// Purely visual orbiting holy hammer synced to all clients. Orbits the Cleric at ~2 m
    /// while swinging and spinning, then fades out cleanly at the end of the spell.
    /// </summary>
    internal sealed class HammerOfWrathVisual : MonoBehaviour
    {
        private Player caster;
        private ZDOID casterId;
        private int key;
        private float duration;
        private float elapsed;
        private Transform hammerPivot;
        private Material mat;
        private Color baseTint;
        private Color baseEmission;
        private Light glowLight;
        private ParticleSystem sparks;

        internal void Begin(Player owner, ZDOID id, int mapKey, float seconds)
        {
            caster = owner;
            casterId = id;
            key = mapKey;
            duration = Mathf.Max(1f, seconds);
            elapsed = 0f;

            baseTint = new Color(1f, 0.94f, 0.65f, 0.88f);
            baseEmission = new Color(1f, 0.88f, 0.45f, 1f) * 2.2f;
            mat = ClericSummons.CreateCelestialMaterial(baseTint, baseEmission);

            GameObject pivot = new GameObject("hammer_pivot");
            pivot.transform.SetParent(transform, false);
            hammerPivot = pivot.transform;

            bool builtFromItem = false;
            if (ObjectDB.instance != null)
            {
                GameObject itemPrefab = ObjectDB.instance.GetItemPrefab("SledgeIron")
                    ?? ObjectDB.instance.GetItemPrefab("MaceSilver");
                if (itemPrefab != null)
                {
                    Transform attach = itemPrefab.transform.Find("attach");
                    GameObject copy = Object.Instantiate(attach != null ? attach.gameObject : itemPrefab, hammerPivot);
                    ClericSummons.StripComponents(copy);
                    copy.transform.localPosition = Vector3.zero;
                    copy.transform.localRotation = Quaternion.Euler(25f, 0f, -15f);
                    copy.transform.localScale = Vector3.one * 1.6f;
                    ClericSummons.ApplyMat(copy, mat);
                    builtFromItem = true;
                }
            }

            if (!builtFromItem)
            {
                GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ClericSummons.StripComponents(shaft);
                shaft.transform.SetParent(hammerPivot, false);
                shaft.transform.localScale = new Vector3(0.11f, 0.7f, 0.11f);
                ClericSummons.ApplyMat(shaft, mat);

                GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ClericSummons.StripComponents(head);
                head.transform.SetParent(hammerPivot, false);
                head.transform.localPosition = new Vector3(0f, 0.55f, 0f);
                head.transform.localScale = new Vector3(0.65f, 0.34f, 0.34f);
                ClericSummons.ApplyMat(head, mat);
            }

            GameObject lightGo = new GameObject("light");
            lightGo.transform.SetParent(hammerPivot, false);
            glowLight = lightGo.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(1f, 0.92f, 0.6f);
            glowLight.range = 6f;
            glowLight.intensity = 2.2f;

            GameObject psGo = new GameObject("sparks");
            psGo.transform.SetParent(hammerPivot, false);
            sparks = psGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = sparks.main;
            main.startLifetime = 0.55f;
            main.startSpeed = 0.75f;
            main.startSize = 0.09f;
            main.startColor = new Color(1f, 0.94f, 0.6f, 0.85f);
            main.maxParticles = 40;
            ParticleSystem.EmissionModule em = sparks.emission;
            em.rateOverTime = 18f;
            ParticleSystem.ShapeModule shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.35f;
            ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
            Material shared = ArrowFx.TrailMaterial();
            if (psr != null && shared != null)
            {
                psr.sharedMaterial = shared;
            }
        }

        private void LateUpdate()
        {
            if (caster == null)
            {
                caster = ClericSummons.ResolvePlayer(casterId);
                if (caster == null)
                {
                    elapsed += Time.deltaTime;
                    if (elapsed > 2f)
                    {
                        Destroy(gameObject);
                    }

                    return;
                }
            }

            if (caster.IsDead())
            {
                Destroy(gameObject);
                return;
            }

            elapsed += Time.deltaTime;
            if (elapsed >= duration)
            {
                Destroy(gameObject);
                return;
            }

            float fade = elapsed > duration - 0.65f ? Mathf.Clamp01((duration - elapsed) / 0.65f) : 1f;
            float angle = elapsed * 3.1f;
            float bob = Mathf.Sin(elapsed * 5.0f) * 0.16f;
            Vector3 offset = new Vector3(
                Mathf.Cos(angle) * ClericSummons.HammerOrbitRadius,
                1.45f + bob,
                Mathf.Sin(angle) * ClericSummons.HammerOrbitRadius);

            transform.position = caster.transform.position;
            if (hammerPivot != null)
            {
                hammerPivot.localPosition = offset;
                float swingPhase = (elapsed % ClericSummons.HammerPulseInterval) / ClericSummons.HammerPulseInterval;
                float swingPitch = Mathf.Sin(swingPhase * Mathf.PI * 2f) * 48f;
                float tangentDeg = -angle * Mathf.Rad2Deg;
                hammerPivot.localRotation = Quaternion.Euler(swingPitch, tangentDeg, elapsed * 220f);
                hammerPivot.localScale = Vector3.one * Mathf.Lerp(0.35f, 1f, fade);
            }

            if (mat != null)
            {
                if (mat.HasProperty("_Color"))
                {
                    Color c = baseTint;
                    c.a = baseTint.a * fade;
                    mat.SetColor("_Color", c);
                }

                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.SetColor("_EmissionColor", baseEmission * fade);
                }
            }

            if (glowLight != null)
            {
                glowLight.intensity = 2.2f * fade;
            }

            if (sparks != null && fade < 0.25f)
            {
                ParticleSystem.EmissionModule em = sparks.emission;
                em.rateOverTime = 0f;
            }
        }

        private void OnDestroy()
        {
            ClericSummons.ForgetHammerVisual(key, this);
            if (mat != null)
            {
                Destroy(mat);
            }
        }
    }

    /// <summary>
    /// Renders the Celestial Knight as a translucent glowing white armored humanoid knight
    /// riding a real CC0 horse (models/celestial_horse.obj) with procedural galloping,
    /// a 15 m ride-in toward enemies, periodic 12 m taunts, and clean fade-out.
    /// </summary>
    internal sealed class CelestialKnightLook : MonoBehaviour
    {
        private Character self;
        private Transform visualRoot;
        private Vector3 visualBasePos;
        private HorseObjLoader.HorseRig horse;
        private Material glowMat;
        private Color baseTint;
        private Color baseEmission;
        private Light glowLight;

        private float tauntWait;
        private bool ridingIn;
        private Vector3 rideStart;
        private Vector3 rideEnd;
        private float rideElapsed;
        private const float RideDuration = 1.35f;

        private Vector3 lastPos;
        private float gallopPhase;

        private void Start()
        {
            self = GetComponent<Character>();
            if (self != null)
            {
                self.m_name = "Celestial Knight";
                if (self.IsOwner())
                {
                    self.m_runSpeed = Mathf.Max(self.m_runSpeed, 7.5f);
                    self.m_speed = Mathf.Max(self.m_speed, 5.0f);
                }
            }

            baseTint = new Color(0.94f, 0.98f, 1f, 0.62f);
            baseEmission = new Color(0.88f, 0.96f, 1f, 1f) * 2.1f;
            glowMat = ClericSummons.CreateCelestialMaterial(baseTint, baseEmission);

            // Build the real CC0 horse underneath the knight.
            horse = HorseObjLoader.BuildHorse(transform, glowMat);

            // Shift the humanoid skeleton visual onto the horse's saddle and dress it in iron/padded plate armor.
            visualRoot = transform.Find("Visual");
            if (visualRoot != null)
            {
                visualBasePos = new Vector3(0f, 1.08f, 0.05f);
                visualRoot.localPosition = visualBasePos;
            }

            DressKnight(glowMat);
            ClericSummons.ApplyMat(gameObject, glowMat);

            GameObject lightGo = new GameObject("vc_celestial_light");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            glowLight = lightGo.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(0.92f, 0.97f, 1f);
            glowLight.range = 10f;
            glowLight.intensity = 2.8f;

            lastPos = transform.position;

            // Ride in from ~15 m away toward nearby enemies (or in front of the Cleric).
            if (self != null && self.IsOwner())
            {
                SetupRideIn();
            }
        }

        private void DressKnight(Material mat)
        {
            WearArmor("ArmorIronChest", mat);
            WearArmor("ArmorIronLegs", mat);

            if (ObjectDB.instance == null)
            {
                return;
            }

            Transform head = FindBone("Head");
            if (head != null)
            {
                AttachItem(head, "HelmetPadded", "HelmetIron", new Vector3(0f, 0.02f, 0f), Quaternion.identity, 1.08f, mat);
            }

            Transform rightHand = FindBone("RightHand");
            if (rightHand != null)
            {
                AttachItem(rightHand, "SwordSilver", "SwordIron", new Vector3(0f, 0.04f, 0.04f), Quaternion.Euler(90f, 0f, 0f), 1.15f, mat);
            }

            Transform leftHand = FindBone("LeftHand");
            if (leftHand != null)
            {
                AttachItem(leftHand, "ShieldBlackmetal", "ShieldIronSquare", new Vector3(0f, 0.02f, 0.04f), Quaternion.Euler(0f, 90f, 0f), 1.05f, mat);
            }
        }

        private void WearArmor(string itemName, Material mat)
        {
            if (ObjectDB.instance == null)
            {
                return;
            }

            GameObject prefab = ObjectDB.instance.GetItemPrefab(itemName);
            if (prefab == null)
            {
                return;
            }

            SkinnedMeshRenderer body = GetComponentInChildren<SkinnedMeshRenderer>(true);
            foreach (SkinnedMeshRenderer source in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (source.sharedMesh == null || source.bones == null || source.bones.Length == 0)
                {
                    continue;
                }

                Transform[] bones = new Transform[source.bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    string boneName = source.bones[i] != null ? source.bones[i].name : string.Empty;
                    Transform found = FindBone(boneName);
                    bones[i] = found != null ? found : transform;
                }

                GameObject piece = new GameObject("vc_knight_" + itemName);
                piece.layer = gameObject.layer;
                piece.transform.SetParent(body != null ? body.transform : transform, false);
                SkinnedMeshRenderer added = piece.AddComponent<SkinnedMeshRenderer>();
                added.sharedMesh = source.sharedMesh;
                added.bones = bones;
                added.rootBone = body != null ? body.rootBone : transform;
                added.updateWhenOffscreen = true;
                Material[] mats = new Material[source.sharedMaterials.Length];
                for (int m = 0; m < mats.Length; m++)
                {
                    mats[m] = mat;
                }

                added.sharedMaterials = mats;
            }
        }

        private Transform FindBone(string boneName)
        {
            if (string.IsNullOrEmpty(boneName))
            {
                return null;
            }

            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == boneName)
                {
                    return all[i];
                }
            }

            return null;
        }

        private static void AttachItem(Transform parent, string primaryPrefab, string fallbackPrefab, Vector3 pos, Quaternion rot, float scale, Material mat)
        {
            GameObject prefab = ObjectDB.instance.GetItemPrefab(primaryPrefab)
                ?? ObjectDB.instance.GetItemPrefab(fallbackPrefab);
            if (prefab == null)
            {
                return;
            }

            Transform attach = prefab.transform.Find("attach");
            GameObject copy = Object.Instantiate(attach != null ? attach.gameObject : prefab, parent);
            ClericSummons.StripComponents(copy);
            copy.transform.localPosition = pos;
            copy.transform.localRotation = rot;
            copy.transform.localScale = Vector3.one * scale;
            ClericSummons.ApplyMat(copy, mat);
        }

        private void SetupRideIn()
        {
            Player owner = PetService.Owner(self);
            Vector3 anchor = owner != null ? owner.transform.position : transform.position;
            Vector3 forward = owner != null ? owner.transform.forward : transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f)
            {
                forward = Vector3.forward;
            }
            forward.Normalize();

            // Aim for the nearest living enemy within 22 m, or 4 m ahead of the Cleric.
            Vector3 targetPos = anchor + (forward * 4f);
            float bestDist = 22f;
            if (owner != null)
            {
                SkillCast.EachEnemy(anchor, 22f, owner, delegate (Character foe)
                {
                    float d = Vector3.Distance(anchor, foe.transform.position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        Vector3 toward = anchor - foe.transform.position;
                        toward.y = 0f;
                        if (toward.sqrMagnitude > 0.01f)
                        {
                            toward.Normalize();
                        }

                        targetPos = foe.transform.position + (toward * 2.2f);
                    }
                });
            }

            Vector3 dir = targetPos - anchor;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
            {
                dir = forward;
            }
            dir.Normalize();

            rideEnd = SnapFloor(targetPos);
            rideStart = SnapFloor(rideEnd - (dir * ClericSummons.KnightRideDistance));
            transform.position = rideStart;
            transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            lastPos = rideStart;
            ridingIn = true;
            rideElapsed = 0f;
            tauntWait = 0.25f;
        }

        private static Vector3 SnapFloor(Vector3 p)
        {
            float floor;
            if (ZoneSystem.instance != null && ZoneSystem.instance.FindFloor(p + (Vector3.up * 4f), out floor))
            {
                p.y = floor;
            }

            return p;
        }

        private void Update()
        {
            if (self == null || self.IsDead())
            {
                return;
            }

            float dt = Time.deltaTime;
            if (self.IsOwner())
            {
                if (ridingIn)
                {
                    rideElapsed += dt;
                    float t = Mathf.Clamp01(rideElapsed / RideDuration);
                    float eased = 1f - ((1f - t) * (1f - t));
                    Vector3 pos = Vector3.Lerp(rideStart, rideEnd, eased);
                    pos = SnapFloor(pos);
                    Vector3 face = rideEnd - pos;
                    face.y = 0f;
                    if (face.sqrMagnitude > 0.01f)
                    {
                        transform.rotation = Quaternion.LookRotation(face.normalized, Vector3.up);
                    }

                    transform.position = pos;
                    if (t >= 1f)
                    {
                        ridingIn = false;
                        PulseTaunt();
                    }
                }
                else
                {
                    tauntWait -= dt;
                    if (tauntWait <= 0f)
                    {
                        tauntWait = 1.5f;
                        PulseTaunt();
                    }
                }
            }

            AnimateGallop(dt);
        }

        private void AnimateGallop(float dt)
        {
            if (dt <= 0.0001f)
            {
                return;
            }

            Vector3 delta = transform.position - lastPos;
            delta.y = 0f;
            float speed = delta.magnitude / dt;
            lastPos = transform.position;

            bool moving = ridingIn || speed > 0.35f;
            float rate = ridingIn ? 13.5f : (moving ? Mathf.Clamp(speed * 1.9f, 5.5f, 13.5f) : 2.0f);
            gallopPhase += dt * rate;

            float stride = ridingIn ? 1f : (moving ? Mathf.Clamp01(speed / 5.5f) : 0f);
            float bob = moving ? Mathf.Sin(gallopPhase * 2f) * (0.085f * stride) : Mathf.Sin(gallopPhase) * 0.018f;
            float pitch = moving ? Mathf.Sin(gallopPhase) * (5.5f * stride) : 0f;

            if (horse != null && horse.Body != null)
            {
                horse.Body.localPosition = new Vector3(0f, bob, 0f);
                horse.Body.localRotation = Quaternion.Euler(pitch, 0f, 0f);

                float frontAmp = moving ? 28f * stride : 2.5f;
                float backAmp = moving ? 26f * stride : 2.5f;
                if (horse.LegFL != null)
                {
                    horse.LegFL.localRotation = Quaternion.Euler(Mathf.Sin(gallopPhase) * frontAmp, 0f, 0f);
                }

                if (horse.LegFR != null)
                {
                    horse.LegFR.localRotation = Quaternion.Euler(Mathf.Sin(gallopPhase + 0.7f) * frontAmp, 0f, 0f);
                }

                if (horse.LegBL != null)
                {
                    horse.LegBL.localRotation = Quaternion.Euler(Mathf.Sin(gallopPhase + Mathf.PI) * backAmp, 0f, 0f);
                }

                if (horse.LegBR != null)
                {
                    horse.LegBR.localRotation = Quaternion.Euler(Mathf.Sin(gallopPhase + Mathf.PI + 0.7f) * backAmp, 0f, 0f);
                }
            }

            if (visualRoot != null)
            {
                visualRoot.localPosition = visualBasePos + new Vector3(0f, bob, 0f);
            }
        }

        private void PulseTaunt()
        {
            Player owner = PetService.Owner(self);
            if (owner == null)
            {
                return;
            }

            SkillCast.Taunt(owner, ClericSummons.KnightTauntRadius, self);
        }

        private void OnDestroy()
        {
            if (glowMat != null)
            {
                Destroy(glowMat);
            }
        }
    }
}
