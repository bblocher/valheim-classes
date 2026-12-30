using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Sentinel Retaliate (level 25, button riposte): for 5 seconds, absorbs a level-scaled fraction
    /// of incoming hits (10% at level 25 to 80% at level 80) before they hit the player or shield,
    /// glows equipped shields progressively whiter as damage builds (synced via RPC, both shields
    /// with Turtle King), then releases all stored damage at once as a 5 m blunt burst.
    /// </summary>
    public class RetaliateEffect : MonoBehaviour
    {
        internal const string Status = "vc_retaliate";
        internal const float Duration = 5f;
        internal const float Radius = 5f;
        internal const int MaxBurstHits = 5;

        private const string GlowRpc = "VC_RetaliateGlow";
        private const string BurstRpc = "VC_RetaliateBurstScaled";

        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> LeftItemObj =
            AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_leftItemInstance");
        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightItemObj =
            AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightItemInstance");
        private static readonly AccessTools.FieldRef<VisEquipment, int> LeftItemName =
            AccessTools.FieldRefAccess<VisEquipment, int>("m_leftItem");
        private static readonly AccessTools.FieldRef<VisEquipment, int> RightItemName =
            AccessTools.FieldRefAccess<VisEquipment, int>("m_rightItem");

        private static ZRoutedRpc listening;

        private Player player;
        private bool active;
        private float elapsed;
        private float stored;
        private int absorbedHits;
        private float absorbFraction;
        private float lastSentGlow;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, float>(GlowRpc, OnGlowRpc);
            listening.Register<Vector3, float, float>(BurstRpc, OnBurstRpc);
        }

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "warrior" && skill.Op == "warriposte";
        }

        internal static float AbsorbFraction(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 25;
            float span = Mathf.Clamp01((level - 25f) / 55f);
            return Mathf.Lerp(0.10f, 0.80f, span);
        }

        internal static float Cooldown(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 25;
            float span = Mathf.Clamp01((level - 25f) / 55f);
            return Mathf.Lerp(300f, 60f, span);
        }

        internal static bool IsActive(Player player)
        {
            if (player == null)
            {
                return false;
            }

            RetaliateEffect fx = player.GetComponent<RetaliateEffect>();
            return fx != null && fx.active;
        }

        internal static float StoredOf(Player player)
        {
            if (player == null)
            {
                return 0f;
            }

            RetaliateEffect fx = player.GetComponent<RetaliateEffect>();
            return fx != null && fx.active ? fx.stored : 0f;
        }

        internal static bool Begin(Player player, SkillDef skill)
        {
            if (player == null || skill == null || !WarriorKit.IsWarrior(player))
            {
                return false;
            }

            if (!HasShield(player))
            {
                EffectVisuals.Say(player, "You need a shield equipped.");
                return false;
            }

            if (!player.IsBlocking())
            {
                EffectVisuals.Say(player, "You need to be blocking.");
                return false;
            }

            Register();
            RetaliateEffect fx = player.GetComponent<RetaliateEffect>();
            if (fx == null)
            {
                fx = player.gameObject.AddComponent<RetaliateEffect>();
            }

            fx.StartRetaliate(player, skill);
            return true;
        }

        private static bool HasShield(Player owner)
        {
            return owner != null && (TurtleKing.IsShield(owner.LeftItem) || TurtleKing.IsShield(owner.RightItem));
        }

        // Ends as soon as the Sentinel stops blocking or no longer holds a shield.
        // An early end releases all absorbed damage, so the burst matches what was stored.
        internal bool CheckRequirements()
        {
            if (!active)
            {
                return false;
            }

            if (player == null || player.IsDead() || DownedBody.IsDowned(player))
            {
                End(false);
                return false;
            }

            if (!HasShield(player) || !player.IsBlocking())
            {
                End(true);
                return false;
            }

            return true;
        }

        private void StartRetaliate(Player owner, SkillDef skill)
        {
            player = owner;
            active = true;
            elapsed = 0f;
            stored = 0f;
            absorbedHits = 0;
            absorbFraction = AbsorbFraction(owner);
            lastSentGlow = -1f;

            Statuses.FromSkill(owner, Status, "gold", Duration, absorbFraction, skill, true, delegate (ClassStatus st)
            {
                st.Power = absorbFraction;
                st.Absorb = 0f;
                st.IconText = "5s 0";
            });

            PlaySound(owner.GetCenterPoint(), ClassAudio.IsLocalPlayer(owner), "sfx_metal_shield_blocked", "sfx_perfectblock");
        }

        internal void AbsorbHit(HitData hit)
        {
            if (!active || player == null || hit == null || player.IsDead())
            {
                return;
            }

            if (!CheckRequirements())
            {
                return;
            }

            if (hit.GetAttacker() == player)
            {
                return;
            }

            float total = hit.GetTotalDamage();
            if (total <= 0.01f)
            {
                return;
            }

            float fraction = Mathf.Clamp(absorbFraction, 0.05f, 0.95f);
            float taken = total * fraction;
            stored += taken;
            if (absorbedHits < MaxBurstHits)
            {
                absorbedHits++;
            }

            // Reduce the hit before BlockAttack and ApplyDamage run so the absorbed portion
            // never hits the player, never costs block stamina, and never damages the shield.
            float remain = 1f - fraction;
            hit.ApplyModifier(remain);
            hit.m_pushForce *= remain;

            UpdateStatus();
            BroadcastGlow(GlowLevel());
        }

        private void Update()
        {
            if (!active)
            {
                return;
            }

            if (!CheckRequirements())
            {
                return;
            }

            elapsed += Time.deltaTime;
            UpdateStatus();

            if (elapsed >= Duration)
            {
                End(true);
            }
        }

        private void LateUpdate()
        {
            if (active)
            {
                CheckRequirements();
            }
        }

        private void OnDisable()
        {
            if (active)
            {
                End(false);
            }
        }

        private void UpdateStatus()
        {
            ClassStatus st = Statuses.Find(player, Status);
            if (st == null)
            {
                return;
            }

            float left = Mathf.Max(0f, Duration - elapsed);
            st.Power = absorbFraction;
            st.Absorb = stored;
            st.IconText = Mathf.CeilToInt(left).ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "s " + Mathf.RoundToInt(stored).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private float GlowLevel()
        {
            float cap = player != null ? Mathf.Max(40f, player.GetMaxHealth() * 0.75f) : 100f;
            float share = Mathf.Clamp01(stored / cap);
            // Starts at the normal shield and builds slowly: 12.5% white at 25% of the cap,
            // about 35% at half, and fully white at the cap.
            return share * Mathf.Sqrt(share);
        }

        private void End(bool release)
        {
            active = false;
            float amount = stored;
            float intensity = Mathf.Clamp01((absorbedHits - 1f) / (MaxBurstHits - 1f));
            stored = 0f;
            absorbedHits = 0;

            if (player != null)
            {
                Statuses.Clear(player, Status);
                BroadcastGlow(0f);

                if (release && amount > 0.5f)
                {
                    float wall = SkillMath.Stat(player, "warwall");
                    float dealt = amount * (1f + Mathf.Max(0f, wall));
                    Vector3 center = player.transform.position;
                    SkillCast.EachEnemy(center, Radius, player, delegate (Character foe)
                    {
                        EffectVisuals.Hit(foe, player, "blunt", dealt, false);
                    });

                    BroadcastBurst(center, Radius, intensity, ClassAudio.IsLocalPlayer(player));
                }
            }
        }

        private void BroadcastGlow(float glow)
        {
            if (player == null)
            {
                return;
            }

            lastSentGlow = glow;
            Register();
            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, GlowRpc, id, glow);
                return;
            }

            ApplyGlowLocal(player, glow);
        }

        private static void OnGlowRpc(long sender, ZDOID id, float glow)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Player target = go != null ? go.GetComponent<Player>() : null;
            if (target != null)
            {
                ApplyGlowLocal(target, glow);
            }
        }

        private static void ApplyGlowLocal(Player target, float glow)
        {
            RetaliateShieldGlow comp = target.GetComponent<RetaliateShieldGlow>();
            if (glow <= 0.001f)
            {
                if (comp != null)
                {
                    comp.Clear();
                }

                return;
            }

            if (comp == null)
            {
                comp = target.gameObject.AddComponent<RetaliateShieldGlow>();
            }

            comp.SetGlow(target, glow);
        }

        private static void BroadcastBurst(Vector3 pos, float radius, float intensity, bool local)
        {
            Register();
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, BurstRpc, pos, radius, intensity);
                return;
            }

            DrawBurst(pos, radius, intensity, local);
        }

        private static void OnBurstRpc(long sender, Vector3 pos, float radius, float intensity)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            DrawBurst(pos, radius, intensity, State.ClassAudio.IsLocalSender(sender));
        }

        private static void DrawBurst(Vector3 pos, float radius, float intensity, bool local)
        {
            intensity = Mathf.Clamp01(intensity);
            EffectVisuals.Flash(pos + Vector3.up, "gold", Mathf.Lerp(4.5f, 12f, intensity), Mathf.Lerp(2.5f, 8f, intensity));
            GameObject ringGo = new GameObject("vc_retaliate_burst");
            ringGo.transform.position = pos + (Vector3.up * 0.9f);
            RetaliateShockwave wave = ringGo.AddComponent<RetaliateShockwave>();
            wave.MaxRadius = radius;
            wave.Intensity = intensity;
            wave.AddSparks(intensity);

            if (intensity > 0f)
            {
                GameObject innerGo = new GameObject("vc_retaliate_inner_burst");
                innerGo.transform.position = pos + (Vector3.up * Mathf.Lerp(0.4f, 1.4f, intensity));
                RetaliateShockwave inner = innerGo.AddComponent<RetaliateShockwave>();
                inner.MaxRadius = radius * Mathf.Lerp(0.4f, 0.8f, intensity);
                inner.Intensity = intensity;
            }

            PlaySoundVolume(pos + Vector3.up, local, Mathf.Lerp(0.6f, 1.7f, intensity), "sfx_sledge_hit", "sfx_metal_shield_blocked");
            if (local && GameCamera.instance != null)
            {
                GameCamera.instance.AddShake(pos, radius * 2f, Mathf.Lerp(0.1f, 0.7f, intensity), false);
            }
        }

        private static void PlaySound(Vector3 at, bool local, params string[] names)
        {
            PlaySoundVolume(at, local, 1f, names);
        }

        private static void PlaySoundVolume(Vector3 at, bool local, float volume, params string[] names)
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

        // VisEquipment stores the equipped item as an integer prefab hash.
        internal static bool IsShieldPrefabHash(int itemHash)
        {
            if (itemHash == 0 || ObjectDB.instance == null)
            {
                return false;
            }

            GameObject prefab = ObjectDB.instance.GetItemPrefab(itemHash);
            ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
            return drop != null && drop.m_itemData != null && drop.m_itemData.m_shared != null
                && drop.m_itemData.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield;
        }

        internal static void CollectShieldObjects(Player target, List<GameObject> output)
        {
            output.Clear();
            if (target == null)
            {
                return;
            }

            VisEquipment vis = target.GetComponent<VisEquipment>();
            if (vis == null)
            {
                return;
            }

            GameObject leftObj = LeftItemObj(vis);
            if (leftObj != null && IsShieldPrefabHash(LeftItemName(vis)))
            {
                output.Add(leftObj);
            }

            GameObject rightObj = RightItemObj(vis);
            if (rightObj != null && IsShieldPrefabHash(RightItemName(vis)))
            {
                output.Add(rightObj);
            }
        }
    }

    /// <summary>
    /// Tints and lights the Sentinel's equipped shield(s) progressively whiter during Retaliate.
    /// </summary>
    internal class RetaliateShieldGlow : MonoBehaviour
    {
        private sealed class SavedMat
        {
            public Material Mat;
            public bool HadColor;
            public Color OrigColor;
            public bool HadEmission;
            public Color OrigEmission;
            public bool HadEmissionKeyword;
        }

        private Player target;
        private float glow;
        private float targetGlow;
        private const float GlowPerSecond = 0.6f;
        private readonly List<GameObject> shields = new List<GameObject>();
        private readonly List<SavedMat> saved = new List<SavedMat>();
        private readonly List<Light> lights = new List<Light>();

        internal void SetGlow(Player owner, float level)
        {
            target = owner;
            targetGlow = Mathf.Clamp01(level);
        }

        internal void Clear()
        {
            targetGlow = 0f;
            glow = 0f;
            Restore();
        }

        private void LateUpdate()
        {
            if (target != null && !target.IsDead() && glow < targetGlow)
            {
                glow = Mathf.MoveTowards(glow, targetGlow, GlowPerSecond * Time.deltaTime);
                if (saved.Count == 0 && lights.Count == 0)
                {
                    Refresh();
                }
                else
                {
                    Color whiteTint = Color.white * (1f + (glow * 1.4f));
                    Color emission = Color.white * (glow * 2.4f);
                    for (int i = 0; i < saved.Count; i++)
                    {
                        SavedMat entry = saved[i];
                        if (entry.Mat == null)
                        {
                            continue;
                        }

                        if (entry.HadColor)
                        {
                            entry.Mat.SetColor("_Color", Color.Lerp(entry.OrigColor, whiteTint, glow * 0.85f));
                        }

                        if (entry.HadEmission)
                        {
                            entry.Mat.SetColor("_EmissionColor", entry.OrigEmission + emission);
                        }
                    }

                    for (int i = 0; i < lights.Count; i++)
                    {
                        if (lights[i] != null)
                        {
                            lights[i].intensity = 3.3f * glow;
                            lights[i].range = 1.6f + (glow * 2.4f);
                        }
                    }
                }
            }

            if (glow <= 0.001f || target == null || target.IsDead())
            {
                if (saved.Count > 0 || lights.Count > 0)
                {
                    Restore();
                }

                return;
            }

            // Re-apply if a shield object was swapped or re-equipped.
            bool missing = saved.Count == 0 && lights.Count == 0;
            for (int i = 0; i < lights.Count && !missing; i++)
            {
                if (lights[i] == null)
                {
                    missing = true;
                }
            }

            if (missing)
            {
                Refresh();
            }
        }

        private void Refresh()
        {
            Restore();
            if (target == null || glow <= 0.001f)
            {
                return;
            }

            RetaliateEffect.CollectShieldObjects(target, shields);
            Color whiteTint = Color.white * (1f + (glow * 1.4f));
            Color emission = Color.white * (glow * 2.4f);

            for (int s = 0; s < shields.Count; s++)
            {
                GameObject shield = shields[s];
                if (shield == null)
                {
                    continue;
                }

                Renderer[] renderers = shield.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Renderer rend = renderers[r];
                    if (rend == null)
                    {
                        continue;
                    }

                    Material[] mats = rend.materials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Material mat = mats[m];
                        if (mat == null)
                        {
                            continue;
                        }

                        SavedMat entry = new SavedMat { Mat = mat };
                        if (mat.HasProperty("_Color"))
                        {
                            entry.HadColor = true;
                            entry.OrigColor = mat.GetColor("_Color");
                            mat.SetColor("_Color", Color.Lerp(entry.OrigColor, whiteTint, glow * 0.85f));
                        }

                        if (mat.HasProperty("_EmissionColor"))
                        {
                            entry.HadEmission = true;
                            entry.OrigEmission = mat.GetColor("_EmissionColor");
                            entry.HadEmissionKeyword = mat.IsKeywordEnabled("_EMISSION");
                            mat.EnableKeyword("_EMISSION");
                            mat.SetColor("_EmissionColor", entry.OrigEmission + emission);
                        }

                        saved.Add(entry);
                    }
                }

                GameObject lightGo = new GameObject("vc_retaliate_shield_light");
                lightGo.transform.SetParent(shield.transform, false);
                lightGo.transform.localPosition = Vector3.zero;
                Light light = lightGo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = Color.white;
                light.intensity = 3.3f * glow;
                light.range = 1.6f + (glow * 2.4f);
                lights.Add(light);
            }
        }

        private void Restore()
        {
            for (int i = 0; i < saved.Count; i++)
            {
                SavedMat entry = saved[i];
                if (entry.Mat == null)
                {
                    continue;
                }

                if (entry.HadColor)
                {
                    entry.Mat.SetColor("_Color", entry.OrigColor);
                }

                if (entry.HadEmission)
                {
                    entry.Mat.SetColor("_EmissionColor", entry.OrigEmission);
                    if (!entry.HadEmissionKeyword)
                    {
                        entry.Mat.DisableKeyword("_EMISSION");
                    }
                }
            }

            saved.Clear();
            for (int i = 0; i < lights.Count; i++)
            {
                if (lights[i] != null)
                {
                    Object.Destroy(lights[i].gameObject);
                }
            }

            lights.Clear();
        }

        private void OnDisable()
        {
            Restore();
        }

        private void OnDestroy()
        {
            Restore();
        }
    }

    internal class RetaliateShockwave : MonoBehaviour
    {
        internal float MaxRadius = 5f;
        internal float Intensity;
        private const float Life = 0.45f;
        private const int Segments = 36;
        private LineRenderer line;
        private float age;

        private void Start()
        {
            line = gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = Segments;
            line.startWidth = 0.28f;
            line.endWidth = 0.28f;
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            if (shader != null)
            {
                line.material = new Material(shader);
            }

            UpdateRing(0.4f, 0.95f);
        }

        private Material sparkMaterial;

        internal void AddSparks(float intensity)
        {
            GameObject go = new GameObject("sparks");
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            int count = Mathf.RoundToInt(Mathf.Lerp(12f, 80f, intensity));
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.5f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 0.45f;
            // Keep the sparks within the unchanged damage radius.
            main.startSpeed = new ParticleSystem.MinMaxCurve(Mathf.Lerp(3f, 6f, intensity), Mathf.Lerp(5f, 10f, intensity));
            main.startSize = new ParticleSystem.MinMaxCurve(Mathf.Lerp(0.08f, 0.16f, intensity), Mathf.Lerp(0.14f, 0.30f, intensity));
            main.startColor = Color.Lerp(new Color(1f, 0.82f, 0.45f, 0.75f), Color.white, intensity);
            main.maxParticles = count;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.3f;

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            Material shared = ArrowFx.TrailMaterial();
            if (shared != null)
            {
                renderer.sharedMaterial = shared;
            }
            else
            {
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                if (shader != null)
                {
                    sparkMaterial = new Material(shader);
                    renderer.sharedMaterial = sparkMaterial;
                }
            }

            ps.Play();
            ps.Emit(count);
        }

        private void OnDestroy()
        {
            if (sparkMaterial != null)
            {
                Object.Destroy(sparkMaterial);
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / Life);
            float radius = Mathf.Lerp(0.5f, MaxRadius, 1f - ((1f - t) * (1f - t)));
            float alpha = Mathf.Lerp(0.65f, 1f, Intensity) * (1f - t);
            UpdateRing(radius, alpha);
            if (t >= 1f)
            {
                Object.Destroy(gameObject);
            }
        }

        private void UpdateRing(float radius, float alpha)
        {
            if (line == null)
            {
                return;
            }

            Color c = new Color(1f, 0.98f, 0.92f, alpha);
            line.startColor = c;
            line.endColor = c;
            line.startWidth = Mathf.Lerp(Mathf.Lerp(0.20f, 0.60f, Intensity), 0.06f, Mathf.Clamp01(age / Life));
            line.endWidth = line.startWidth;
            for (int i = 0; i < Segments; i++)
            {
                float a = (i / (float)Segments) * Mathf.PI * 2f;
                line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
        }
    }

    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    [HarmonyPriority(Priority.First)]
    internal static class RetaliateRpcDamagePatch
    {
        private static void Prefix(Character __instance, HitData hit)
        {
            Player player = __instance as Player;
            if (player == null || hit == null)
            {
                return;
            }

            ZNetView view = GameRefs.View(player);
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            RetaliateEffect fx = player.GetComponent<RetaliateEffect>();
            if (fx != null)
            {
                fx.AbsorbHit(hit);
            }
        }
    }

    internal static class RetaliateRequirementCheck
    {
        internal static void Check(Humanoid human)
        {
            Player player = human as Player;
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }

            RetaliateEffect fx = player.GetComponent<RetaliateEffect>();
            if (fx != null)
            {
                fx.CheckRequirements();
            }
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
    internal static class RetaliateControlsPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Player __instance)
        {
            RetaliateRequirementCheck.Check(__instance);
        }
    }

    [HarmonyPatch(typeof(Humanoid))]
    internal static class RetaliateEquipmentPatch
    {
        private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Humanoid), nameof(Humanoid.UnequipItem));
            yield return AccessTools.Method(typeof(Humanoid), nameof(Humanoid.UnequipAllItems));
            yield return AccessTools.Method(typeof(Humanoid), nameof(Humanoid.HideHandItems));
            yield return AccessTools.Method(typeof(Humanoid), nameof(Humanoid.EquipItem));
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Humanoid __instance)
        {
            RetaliateRequirementCheck.Check(__instance);
        }
    }
}
