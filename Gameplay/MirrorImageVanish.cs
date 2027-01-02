using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    internal sealed class MirrorImageGone : MonoBehaviour
    {
    }

    /// <summary>Removes Mirror Image copies without the skeleton's ragdoll, death effects, or drops.</summary>
    internal static class MirrorImageVanish
    {
        private const string Key = "vc_mirror_image";
        private const string Rpc = "VC_MirrorImageVanish";
        private static ZRoutedRpc listening;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, Vector3>(Rpc, OnRpc);
        }

        internal static bool IsMirror(Character character)
        {
            if (character == null || character is Player)
            {
                return false;
            }

            if (character.gameObject.name == "vc_mirror_image" || character.GetComponent<MirrorImageGone>() != null)
            {
                return true;
            }

            ZNetView view = character.GetComponent<ZNetView>();
            return view != null && view.IsValid() && view.GetZDO().GetBool(Key, false);
        }

        internal static void Prepare(GameObject body, bool mark)
        {
            Character ch = body.GetComponent<Character>();
            if (ch != null)
            {
                ch.m_deathEffects = new EffectList();
            }

            foreach (CharacterDrop drop in body.GetComponentsInChildren<CharacterDrop>(true))
            {
                if (drop == null)
                {
                    continue;
                }

                drop.SetDropsEnabled(false);
                if (drop.m_drops != null)
                {
                    drop.m_drops = new List<CharacterDrop.Drop>();
                }

                Object.Destroy(drop);
            }

            if (mark)
            {
                ZNetView view = body.GetComponent<ZNetView>();
                if (view != null && view.IsValid() && view.IsOwner())
                {
                    view.GetZDO().Set(Key, true);
                }
                Register();
            }
        }

        internal static void Vanish(GameObject body)
        {
            if (body == null || body.GetComponent<MirrorImageGone>() != null)
            {
                return;
            }

            body.AddComponent<MirrorImageGone>();
            Vector3 position = body.transform.position;
            Prepare(body, false);
            MirrorImage.Forget(body);

            Humanoid humanoid = body.GetComponent<Humanoid>();
            if (humanoid != null && humanoid.GetInventory() != null)
            {
                humanoid.GetInventory().RemoveAll();
            }

            ZNetView view = body.GetComponent<ZNetView>();
            try
            {
                if (view != null && view.IsValid())
                {
                    Character mirror = body.GetComponent<Character>();
                    ZDOID id = mirror != null ? mirror.GetZDOID() : ZDOID.None;
                    if (ZRoutedRpc.instance != null && !id.IsNone())
                    {
                        Register();
                        ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, position);
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not share Mirror Image mist: " + ex.Message);
            }

            RemoveLocal(body, position);
        }

        private static void OnRpc(long sender, ZDOID id, Vector3 position)
        {
            if ((ZNet.instance != null && sender == ZNet.GetUID()) || ZNetScene.instance == null)
            {
                return;
            }

            GameObject body = ZNetScene.instance.FindInstance(id);
            if (body == null)
            {
                ShowMist(position);
                return;
            }

            if (body.GetComponent<MirrorImageGone>() != null)
            {
                return;
            }

            Character ch = body.GetComponent<Character>();
            if (!IsMirror(ch))
            {
                return;
            }

            body.AddComponent<MirrorImageGone>();
            Prepare(body, false);
            MirrorImage.Forget(body);
            RemoveLocal(body, position);
        }

        private static void RemoveLocal(GameObject body, Vector3 position)
        {
            try
            {
                if (CanRender())
                {
                    MirrorImageFade fade = ShowMist(position);
                    Transform visual = body.transform.Find("vc_mirror_visual");
                    if (visual != null && fade != null)
                    {
                        fade.AddBody(visual);
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not show Mirror Image mist: " + ex.Message);
            }

            foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer != null)
                {
                    renderer.enabled = false;
                }
            }

            foreach (Collider collider in body.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }

            ZNetView view = body.GetComponent<ZNetView>();
            if (ZNetScene.instance != null && view != null)
            {
                if (view.IsValid() && !view.IsOwner())
                {
                    view.ClaimOwnership();
                }
                ZNetScene.instance.Destroy(body);
            }
            else
            {
                Object.Destroy(body);
            }
        }

        private static bool CanRender()
        {
            return !((ZNet.instance != null && ZNet.instance.IsDedicated())
                || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null);
        }

        private static MirrorImageFade ShowMist(Vector3 position)
        {
            if (!CanRender())
            {
                return null;
            }

            GameObject root = new GameObject("vc_mirror_image_mist");
            root.transform.position = position;
            MirrorImageFade fade = root.AddComponent<MirrorImageFade>();
            try
            {
                fade.BuildMist();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not build Mirror Image mist: " + ex.Message);
            }
            return fade;
        }
    }

    internal sealed class MirrorImageFade : MonoBehaviour
    {
        private const float BodySeconds = 0.35f;
        private static readonly string[] Prefabs = { "vfx_Potion_eitr_minor", "vfx_ghost_spawn", "vfx_Cold" };
        private readonly List<Material> materials = new List<Material>();
        private GameObject body;
        private float age;

        internal void BuildMist()
        {
            string source;
            BuildMistInternal(out source);
        }

        private int BuildMistInternal(out string source)
        {
            source = "none";
            if (ZNetScene.instance == null)
            {
                Debug.LogWarning("Valheim Classes: ZNetScene is unavailable for Mirror Image mist.");
                return 0;
            }

            for (int p = 0; p < Prefabs.Length; p++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(Prefabs[p]);
                if (prefab == null)
                {
                    continue;
                }

                GameObject hold = new GameObject("vc_mirror_mist_hold");
                hold.SetActive(false);
                GameObject copy = null;
                try
                {
                    // Strip networking and timed destruction before Awake can run.
                    copy = Instantiate(prefab, hold.transform, false);
                    copy.name = "vc_mirror_mist";
                    Component[] parts = copy.GetComponentsInChildren<Component>(true);
                    for (int i = parts.Length - 1; i >= 0; i--)
                    {
                        Component part = parts[i];
                        if (part == null || part is Transform || part is ParticleSystem || part is ParticleSystemRenderer)
                        {
                            continue;
                        }
                        DestroyImmediate(part);
                    }

                    ParticleSystem[] systems = copy.GetComponentsInChildren<ParticleSystem>(true);
                    Material donor = null;
                    foreach (ParticleSystem ps in systems)
                    {
                        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
                        if (pr != null && pr.sharedMaterial != null && pr.sharedMaterial.shader != null)
                        {
                            if (donor == null || ps.name == "soft cloud")
                            {
                                donor = pr.sharedMaterial;
                            }
                        }
                    }

                    if (donor == null)
                    {
                        continue;
                    }

                    // The flare's material is unlit, so the mist stays visible at night.
                    Material unlit = null;
                    foreach (ParticleSystem ps in systems)
                    {
                        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
                        if (ps.name == "flare" && pr != null && pr.sharedMaterial != null && pr.sharedMaterial.shader != null)
                        {
                            unlit = pr.sharedMaterial;
                        }
                    }

                    int count = 0;
                    List<ParticleSystem> used = new List<ParticleSystem>();
                    foreach (ParticleSystem ps in systems)
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
                        bool choose = ps.name == "soft cloud" || ps.name == "flakes";
                        if (Prefabs[p] != "vfx_Potion_eitr_minor")
                        {
                            choose = pr != null && pr.sharedMaterial != null && pr.sharedMaterial.shader != null;
                        }

                        if (!choose || pr == null)
                        {
                            if (pr != null)
                            {
                                pr.enabled = false;
                            }
                            ParticleSystem.EmissionModule off = ps.emission;
                            off.enabled = false;
                            continue;
                        }

                        bool cloud = ps.name == "soft cloud" || (Prefabs[p] != "vfx_Potion_eitr_minor" && count == 0);
                        Material original = pr.sharedMaterial != null && pr.sharedMaterial.shader != null ? pr.sharedMaterial : donor;
                        Material mat;
                        if (cloud && unlit != null && unlit.HasProperty("_MainTex") && original.HasProperty("_MainTex"))
                        {
                            mat = new Material(unlit);
                            if (original.GetTexture("_MainTex") != null)
                            {
                                mat.SetTexture("_MainTex", original.GetTexture("_MainTex"));
                            }
                            if (mat.HasProperty("_TintColor"))
                            {
                                mat.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
                            }
                        }
                        else
                        {
                            mat = new Material(original);
                        }
                        materials.Add(mat);
                        pr.sharedMaterials = new Material[] { mat };
                        pr.enabled = true;
                        pr.renderMode = ParticleSystemRenderMode.Billboard;
                        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        pr.receiveShadows = false;
                        pr.maxParticleSize = 1f;
                        ps.gameObject.SetActive(true);
                        for (Transform t = ps.transform; t != null && t != hold.transform; t = t.parent)
                        {
                            t.gameObject.SetActive(true);
                            t.gameObject.layer = 0;
                        }

                        ps.transform.localPosition = Vector3.zero;
                        ps.transform.localRotation = Quaternion.identity;
                        ps.transform.localScale = Vector3.one;
                        if (ps.transform.parent != copy.transform)
                        {
                            ps.transform.SetParent(copy.transform, false);
                            ps.transform.localPosition = Vector3.zero;
                        }

                        ParticleSystem.MainModule main = ps.main;
                        main.loop = false;
                        main.duration = 2f;
                        main.startDelay = 0f;
                        main.playOnAwake = false;
                        main.stopAction = ParticleSystemStopAction.None;
                        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                        main.simulationSpace = ParticleSystemSimulationSpace.Local;
                        main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, cloud ? 0.9f : 1.3f);
                        main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.4f);
                        main.startSize3D = false;
                        main.startSize = new ParticleSystem.MinMaxCurve(cloud ? 0.9f : 0.2f, cloud ? 1.5f : 0.35f);
                        main.startColor = cloud ? new Color(0.65f, 0.25f, 1f, 0.9f) : new Color(0.80f, 0.40f, 1f, 1f);
                        main.gravityModifier = -0.04f;
                        main.maxParticles = 48;

                        ParticleSystem.EmissionModule emission = ps.emission;
                        emission.enabled = true;
                        emission.SetBursts(new ParticleSystem.Burst[0]);
                        emission.rateOverDistance = 0f;
                        emission.rateOverTime = 0f;

                        ParticleSystem.ShapeModule shape = ps.shape;
                        shape.enabled = true;
                        shape.shapeType = ParticleSystemShapeType.Sphere;
                        shape.radius = 0.8f;

                        ParticleSystem.ColorOverLifetimeModule colors = ps.colorOverLifetime;
                        colors.enabled = true;
                        Gradient gradient = new Gradient();
                        gradient.SetKeys(
                            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                            new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
                        colors.color = new ParticleSystem.MinMaxGradient(gradient);

                        ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
                        velocity.enabled = false;
                        ParticleSystem.ForceOverLifetimeModule force = ps.forceOverLifetime;
                        force.enabled = false;
                        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
                        size.enabled = false;
                        ParticleSystem.TrailModule trails = ps.trails;
                        trails.enabled = false;
                        ParticleSystem.SubEmittersModule sub = ps.subEmitters;
                        sub.enabled = false;
                        ParticleSystem.CollisionModule collision = ps.collision;
                        collision.enabled = false;
                        ParticleSystem.ExternalForcesModule external = ps.externalForces;
                        external.enabled = false;

                        used.Add(ps);
                        count++;
                    }

                    if (count == 0)
                    {
                        continue;
                    }

                    copy.transform.SetParent(transform, false);
                    copy.transform.localPosition = Vector3.up;
                    copy.transform.localRotation = Quaternion.identity;
                    copy.transform.localScale = Vector3.one;
                    copy.SetActive(true);

                    foreach (ParticleSystem ps in used)
                    {
                        ps.Play(false);
                        ps.Emit(ps.name == "flakes" ? 12 : 24);
                    }
                    source = Prefabs[p];
                    copy = null;
                    return count;
                }
                finally
                {
                    if (copy != null)
                    {
                        DestroyImmediate(copy);
                    }
                    DestroyImmediate(hold);
                }
            }

            Debug.LogWarning("Valheim Classes: no vanilla Mirror Image mist prefab with a material was found.");
            return 0;
        }

        internal void AddBody(Transform visual)
        {
            GameObject pivot = new GameObject("vc_mirror_image_fade");
            pivot.transform.position = visual.position;
            foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }

            visual.SetParent(pivot.transform, true);
            body = pivot;

            foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer != null)
                {
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (body != null)
            {
                float t = Mathf.Clamp01(age / BodySeconds);
                body.transform.localScale = Vector3.one * (1f - t * t);
                body.transform.position += Vector3.up * (0.35f * Time.deltaTime);
                if (t >= 1f)
                {
                    Destroy(body);
                    body = null;
                }
            }

            if (age >= 1.6f)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (body != null)
            {
                Destroy(body);
            }
            foreach (Material mat in materials)
            {
                if (mat != null)
                {
                    Destroy(mat);
                }
            }
            materials.Clear();
        }
    }

    [HarmonyPatch(typeof(Character), "CheckDeath")]
    internal static class MirrorImageCheckDeathPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Character __instance)
        {
            if (__instance == null || __instance is Player)
            {
                return true;
            }
            if (__instance.IsDead() && __instance.GetComponent<MirrorImageGone>() == null)
            {
                return true;
            }

            ZNetView view = __instance.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || __instance.GetHealth() > 0f || !MirrorImageVanish.IsMirror(__instance))
            {
                return true;
            }
            if (__instance.GetComponent<MirrorImageGone>() != null)
            {
                return false;
            }

            MirrorImageVanish.Vanish(__instance.gameObject);
            return false;
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
    internal static class MirrorImageDeathPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Character __instance)
        {
            if (!MirrorImageVanish.IsMirror(__instance))
            {
                return true;
            }

            MirrorImageVanish.Vanish(__instance.gameObject);
            return false;
        }
    }

    [HarmonyPatch(typeof(CharacterDrop), "OnDeath")]
    internal static class MirrorImageDropPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(CharacterDrop __instance)
        {
            return __instance == null || !MirrorImageVanish.IsMirror(__instance.GetComponentInParent<Character>());
        }
    }
}
