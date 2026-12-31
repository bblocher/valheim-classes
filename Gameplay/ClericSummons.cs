using System.Collections.Generic;
using HarmonyLib;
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

        private const string HammerRpc = "VC_HammerOfWrath";
        private const string KnightRpc = "VC_CelestialKnight";
        private static ZRoutedRpc listening;
        private static readonly Dictionary<int, HammerOfWrathVisual> activeHammers = new Dictionary<int, HammerOfWrathVisual>();
        private static readonly Dictionary<int, CelestialKnightController> activeKnights = new Dictionary<int, CelestialKnightController>();

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(HammerRpc, OnHammerRpc);
            listening.Register<ZPackage>(KnightRpc, OnKnightRpc);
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

            Register();
            float factor = DivinitySkill.ClericFactor(player);
            float duration = KnightDuration(player);
            float hp = KnightBaseHp * factor;
            float dmg = KnightBaseDamage * factor;

            Statuses.FromSkill(player, KnightStatus, "gold", duration, dmg, skill, true, delegate (ClassStatus st)
            {
                st.Power = dmg;
            });

            Vector3 fwd = player.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f)
            {
                fwd = Vector3.forward;
            }

            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            Vector3 spawnPos = player.transform.position - (fwd * KnightRideDistance) + (right * 3.5f);
            Vector3 rallyPos = player.transform.position + (fwd * 3.2f);
            ZDOID id = player.GetZDOID();

            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZPackage pkg = new ZPackage();
                pkg.Write(id);
                pkg.Write(spawnPos);
                pkg.Write(rallyPos);
                pkg.Write(duration);
                pkg.Write(dmg);
                pkg.Write(hp);
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, KnightRpc, pkg);
            }
            else
            {
                SpawnKnightLocal(player, id, spawnPos, rallyPos, duration, dmg, hp, true);
            }
        }

        private static void OnKnightRpc(long sender, ZPackage pkg)
        {
            if (pkg == null)
            {
                return;
            }

            ZDOID id = pkg.ReadZDOID();
            Vector3 spawnPos = pkg.ReadVector3();
            Vector3 rallyPos = pkg.ReadVector3();
            float duration = pkg.ReadSingle();
            float dmg = pkg.ReadSingle();
            float hp = pkg.ReadSingle();

            Player caster = FindPlayerById(id);
            bool isAuth = IsLocalKnightAuthority(sender, caster, id);
            SpawnKnightLocal(caster, id, spawnPos, rallyPos, duration, dmg, hp, isAuth);
        }

        private static readonly System.Reflection.FieldInfo RoutedIdField = AccessTools.Field(typeof(ZRoutedRpc), "m_id");

        private static bool IsLocalKnightAuthority(long sender, Player caster, ZDOID id)
        {
            Player local = Player.m_localPlayer;
            if (local == null)
            {
                return false;
            }

            if (id.IsNone() || local.GetZDOID() == id || caster == local)
            {
                return true;
            }

            try
            {
                if (RoutedIdField != null && ZRoutedRpc.instance != null)
                {
                    long localPeer = (long)RoutedIdField.GetValue(ZRoutedRpc.instance);
                    if (sender == localPeer)
                    {
                        return true;
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: celestial knight authority check failed: " + ex.Message);
            }

            if (Player.GetAllPlayers().Count <= 1)
            {
                return true;
            }

            return false;
        }

        private static void SpawnKnightLocal(Player caster, ZDOID id, Vector3 spawnPos, Vector3 rallyPos, float duration, float dmg, float hp, bool isAuth)
        {
            int key = id.IsNone() ? (caster != null ? caster.GetInstanceID() : 0) : id.GetHashCode();
            if (activeKnights.TryGetValue(key, out CelestialKnightController prev) && prev != null)
            {
                Object.Destroy(prev.gameObject);
            }

            GameObject go = new GameObject("VC_CelestialKnight");
            CelestialKnightController ctrl = go.AddComponent<CelestialKnightController>();
            activeKnights[key] = ctrl;
            ctrl.Begin(caster, id, key, spawnPos, rallyPos, duration, dmg, hp, isAuth);
        }

        internal static void ForgetKnight(int key, CelestialKnightController ctrl)
        {
            if (activeKnights.TryGetValue(key, out CelestialKnightController cur) && cur == ctrl)
            {
                activeKnights.Remove(key);
            }
        }

        internal static Player FindPlayerById(ZDOID id)
        {
            if (id.IsNone())
            {
                return Player.m_localPlayer;
            }

            List<Player> players = Player.GetAllPlayers();
            for (int i = 0; i < players.Count; i++)
            {
                Player p = players[i];
                if (p != null && p.GetZDOID() == id)
                {
                    return p;
                }
            }

            return null;
        }

        internal static void Tick()
        {
            Register();
        }

        /// <summary>
        /// Creates a ghostly translucent silhouette material using a shader that ships with Valheim
        /// (Sprites/Default -> Particles/Standard Unlit -> Standard) with Cull Off, ZWrite Off,
        /// alpha blending, and vertex color multiplication so per-vertex Fresnel rim glow renders cleanly.
        /// </summary>
        internal static Material CreateGhostlySilhouetteMaterial(Color tint)
        {
            Shader shader = Shader.Find("Sprites/Default")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("UI/Default");
            if (shader == null)
            {
                Debug.LogWarning("Valheim Classes: ghostly silhouette shader missing.");
                return null;
            }

            Material mat = new Material(shader);
            if (mat.HasProperty("_Mode"))
            {
                mat.SetFloat("_Mode", 2f); // Fade
            }

            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            }

            if (mat.HasProperty("_DstBlend"))
            {
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }

            if (mat.HasProperty("_ZWrite"))
            {
                mat.SetInt("_ZWrite", 0);
            }

            if (mat.HasProperty("_Cull"))
            {
                mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            }

            mat.renderQueue = 3000;
            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", tint);
            }

            return mat;
        }

        internal static Material CreateCelestialMaterial(Color tint, Color emission)
        {
            Shader shader = Shader.Find("Standard") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Particles/Standard Unlit");
            if (shader == null)
            {
                Debug.LogWarning("Valheim Classes: celestial shader missing (Standard, Sprites/Default, Unlit/Color). Using a fallback material.");
                Shader fallbackShader = Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
                if (fallbackShader == null)
                {
                    Debug.LogWarning("Valheim Classes: no usable celestial shader was found.");
                    return null;
                }

                Material fallback = new Material(fallbackShader);

                fallback.color = tint;
                if (fallback.HasProperty("_Cull"))
                {
                    fallback.SetInt("_Cull", 0);
                }

                return fallback;
            }

            Material mat = new Material(shader);
            if (mat.HasProperty("_Cull"))
            {
                mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            }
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
}
