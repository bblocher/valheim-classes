using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Turn Undead visuals, synced to every client as local-only effects:
    /// a dark black smoke burst erupts around the target, a ghostly see-through animated vanilla Wraith
    /// (chains stripped) rises from the smoke with a wraith shriek, lunges toward the target playing its
    /// attack animation, then dissolves into dark mist. For the full fear duration, the fleeing undead
    /// trails dark smoke wisps and carries a faint sickly green glow until fear ends or the target dies.
    /// </summary>
    internal static class TurnUndeadVfx
    {
        private const string Rpc = "VC_TurnUndeadVfx";
        private static ZRoutedRpc listening;
        private static Texture2D smokeTexture;

        internal const float RiseDuration = 0.55f;
        internal const float LungeDuration = 1.75f;
        internal const float DissolveDuration = 0.65f;
        internal const float WraithTotalDuration = RiseDuration + LungeDuration + DissolveDuration;
        internal const float VanillaWraithHeight = 2.52f;

        /// <summary>Computed local-space pose and opacity for the Turn Undead wraith at one timestamp.</summary>
        internal struct WraithPose
        {
            public int Phase; // 0 = rise, 1 = lunge, 2 = dissolve, 3 = finished
            public Vector3 Position;
            public Quaternion Rotation;
            public float Scale;
            public float Alpha;
        }

        /// <summary>Registers the Turn Undead visual RPC on the current routed RPC instance.</summary>
        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, Vector3, float>(Rpc, OnVfxRpc);
        }

        /// <summary>
        /// Shows the Turn Undead effect on this client and broadcasts it to all other clients.
        /// </summary>
        /// <param name="target">The undead creature that was turned.</param>
        /// <param name="duration">Fear duration in seconds.</param>
        internal static void Broadcast(Character target, float duration)
        {
            if (target == null)
            {
                return;
            }

            Register();
            ZDOID id = target.GetZDOID();
            Vector3 pos = target.transform.position;
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, pos, duration);
                return;
            }

            Spawn(id, pos, duration);
        }

        private static void OnVfxRpc(long sender, ZDOID id, Vector3 pos, float duration)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            Spawn(id, pos, duration);
        }

        private static void Spawn(ZDOID id, Vector3 pos, float duration)
        {
            Transform follow = null;
            if (ZNetScene.instance != null && !id.IsNone())
            {
                GameObject inst = ZNetScene.instance.FindInstance(id);
                if (inst != null)
                {
                    follow = inst.transform;
                    pos = inst.transform.position;
                }
            }

            GameObject go = new GameObject("vc_turn_undead_vfx");
            go.transform.position = pos;
            TurnUndeadHaunt haunt = go.AddComponent<TurnUndeadHaunt>();
            haunt.Init(follow, pos, Mathf.Clamp(duration, 2f, 14f));
        }

        /// <summary>
        /// Evaluates the wraith's world position, facing, scale, and opacity across its rise,
        /// lunge/sweep, and dissolve phases, always positioned relative to the target's bounds.
        /// </summary>
        /// <param name="age">Elapsed seconds since cast.</param>
        /// <param name="targetPos">Current world position of the target's feet.</param>
        /// <param name="behindDir">Horizontal unit vector pointing behind the target from the viewer.</param>
        /// <param name="targetHeight">Target's measured height in meters.</param>
        /// <param name="targetRadius">Target's measured horizontal radius in meters.</param>
        /// <returns>The pose for this instant.</returns>
        internal static WraithPose EvaluateWraithPose(float age, Vector3 targetPos, Vector3 behindDir, float targetHeight, float targetRadius)
        {
            WraithPose pose = new WraithPose();
            if (age >= WraithTotalDuration)
            {
                pose.Phase = 3;
                pose.Position = targetPos;
                pose.Rotation = Quaternion.identity;
                pose.Scale = 0f;
                pose.Alpha = 0f;
                return pose;
            }

            Vector3 behind = new Vector3(behindDir.x, 0f, behindDir.z);
            if (behind.sqrMagnitude < 0.0001f)
            {
                behind = Vector3.back;
            }
            else
            {
                behind.Normalize();
            }

            Vector3 right = Vector3.Cross(Vector3.up, behind);
            if (right.sqrMagnitude < 0.0001f)
            {
                right = Vector3.right;
            }
            else
            {
                right.Normalize();
            }

            float h = Mathf.Clamp(targetHeight, 1.0f, 5.0f);
            float r = Mathf.Clamp(targetRadius, 0.35f, 2.0f);
            float baseScale = Mathf.Clamp((h * 1.25f) / VanillaWraithHeight, 0.55f, 1.9f);

            float dist;
            float lateral = 0f;
            float yOffset;
            float pitch;

            if (age < RiseDuration)
            {
                pose.Phase = 0;
                float u = Mathf.Clamp01(age / RiseDuration);
                float s = u * u * (3f - 2f * u);
                dist = r + 1.45f;
                yOffset = Mathf.Lerp(-0.40f * h, 0.18f * h, s);
                pose.Scale = baseScale * Mathf.Lerp(0.55f, 1.0f, s);
                pose.Alpha = Mathf.Lerp(0f, 0.68f, Mathf.Clamp01(u * 1.35f));
                pitch = Mathf.Lerp(2f, 8f, s);
            }
            else if (age < RiseDuration + LungeDuration)
            {
                pose.Phase = 1;
                float u = Mathf.Clamp01((age - RiseDuration) / LungeDuration);
                // Sweep forward from behind the target into a close strike arc, then pull slightly back.
                float forwardArc = Mathf.Sin(Mathf.Clamp01(u / 0.65f) * (Mathf.PI * 0.5f));
                float retreat = u > 0.65f ? Mathf.Clamp01((u - 0.65f) / 0.35f) : 0f;
                float retreatSmooth = retreat * retreat * (3f - 2f * retreat);
                dist = Mathf.Lerp(r + 1.45f, r + 0.22f, forwardArc) + (0.40f * retreatSmooth);
                lateral = Mathf.Sin(u * Mathf.PI * 1.25f) * (0.35f * r + 0.25f);
                // Lift slightly on wind-up, swoop down on the claw swipe, lift into dissolve.
                float swoop = Mathf.Sin(u * Mathf.PI * 2f) * 0.12f * h;
                yOffset = (0.18f * h) + swoop + (0.08f * h * retreatSmooth);
                pose.Scale = baseScale * (1.0f + 0.08f * Mathf.Sin(u * Mathf.PI));
                pose.Alpha = 0.68f;
                pitch = Mathf.Lerp(8f, 17f, forwardArc) - (7f * retreatSmooth);
            }
            else
            {
                pose.Phase = 2;
                float u = Mathf.Clamp01((age - RiseDuration - LungeDuration) / DissolveDuration);
                float s = u * u * (3f - 2f * u);
                dist = (r + 0.62f) + (0.55f * s);
                lateral = Mathf.Sin(Mathf.PI * 1.25f) * (0.35f * r + 0.25f) * (1f - s);
                yOffset = Mathf.Lerp(0.26f * h, 0.68f * h, s);
                pose.Scale = baseScale * Mathf.Lerp(1.0f, 1.24f, s);
                pose.Alpha = 0.68f * (1f - s);
                pitch = Mathf.Lerp(10f, 0f, s);
            }

            pose.Position = targetPos + (behind * dist) + (right * lateral) + (Vector3.up * yOffset);

            Vector3 toTarget = targetPos - pose.Position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.0001f)
            {
                toTarget = -behind;
            }
            else
            {
                toTarget.Normalize();
            }

            float halfYaw = Mathf.Atan2(toTarget.x, toTarget.z) * 0.5f;
            float halfPitch = pitch * Mathf.Deg2Rad * 0.5f;
            Quaternion yawQ = new Quaternion(0f, Mathf.Sin(halfYaw), 0f, Mathf.Cos(halfYaw));
            Quaternion pitchQ = new Quaternion(Mathf.Sin(halfPitch), 0f, 0f, Mathf.Cos(halfPitch));
            pose.Rotation = yawQ * pitchQ;
            return pose;
        }

        /// <summary>
        /// Builds a translucent dark ghostly material (same shader approach as the Celestial Knight,
        /// tinted dark and keeping the Wraith's robe texture when present).
        /// </summary>
        /// <param name="source">The Wraith renderer material whose main texture is kept.</param>
        /// <returns>A new translucent dark material, or null if no shader is available.</returns>
        internal static Material MakeSpectralMaterial(Material source)
        {
            Texture mainTex = source != null && source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
            // With the dark Wraith texture attached, a cool smoky multiplier keeps robe folds and tattered edges visible;
            // without a texture, use a dark charcoal-indigo tint directly.
            Color tint = mainTex != null
                ? new Color(0.72f, 0.78f, 0.90f, 0.68f)
                : new Color(0.14f, 0.16f, 0.22f, 0.68f);

            Material m = ClericSummons.CreateGhostlySilhouetteMaterial(tint);
            if (m != null)
            {
                if (mainTex != null && m.HasProperty("_MainTex"))
                {
                    m.SetTexture("_MainTex", mainTex);
                }

                m.renderQueue = 3000;
            }

            return m;
        }

        /// <summary>
        /// Soft circular cloud texture for procedural dark smoke bursts and fleeing wisps.
        /// </summary>
        internal static Texture2D GetSmokeTexture()
        {
            if (smokeTexture != null)
            {
                return smokeTexture;
            }

            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a);
                    // Subtle wispy edge variation so puffs read as smoke rather than flat discs.
                    float angle = Mathf.Atan2(dy, dx);
                    float wisp = 0.85f + 0.15f * Mathf.Sin(angle * 3f + d * 4f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a * wisp));
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            smokeTexture = tex;
            return smokeTexture;
        }

        /// <summary>Creates a soft alpha-blended material for dark smoke particles.</summary>
        internal static Material CreateSmokeMaterial()
        {
            Material m = ClericSummons.CreateGhostlySilhouetteMaterial(Color.white);
            if (m != null && m.HasProperty("_MainTex"))
            {
                m.SetTexture("_MainTex", GetSmokeTexture());
            }

            return m;
        }

        /// <summary>
        /// Spawns a local-only dark black smoke burst at the given world position.
        /// </summary>
        internal static void SpawnSmokeBurst(Vector3 pos, float targetHeight, float targetRadius, int count, Color coreColor, float sizeMul, float lifetime)
        {
            GameObject go = new GameObject("vc_turn_undead_smoke_burst");
            go.transform.position = pos + Vector3.up * (targetHeight * 0.42f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f * sizeMul, 2.2f * sizeMul);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f * sizeMul, 1.45f * sizeMul);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = coreColor;
            main.gravityModifier = -0.14f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count + 8;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Mathf.Clamp(targetRadius + 0.35f, 0.45f, 1.8f);

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(coreColor.r, coreColor.g, coreColor.b), 0f),
                    new GradientColorKey(new Color(coreColor.r * 0.7f, coreColor.g * 0.7f, coreColor.b * 0.8f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(coreColor.a, 0.14f),
                    new GradientAlphaKey(coreColor.a * 0.65f, 0.55f),
                    new GradientAlphaKey(0f, 1f),
                });
            col.color = new ParticleSystem.MinMaxGradient(g);

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.55f),
                new Keyframe(0.35f, 1.0f),
                new Keyframe(1f, 1.45f));
            sol.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            Material mat = CreateSmokeMaterial();
            if (pr != null && mat != null)
            {
                pr.sharedMaterial = mat;
                pr.renderMode = ParticleSystemRenderMode.Billboard;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
            }

            ps.Play(true);
            Object.Destroy(go, lifetime + 1.2f);
            if (mat != null)
            {
                Object.Destroy(mat, lifetime + 1.3f);
            }
        }

        /// <summary>
        /// Creates a continuous world-space dark smoke wisp emitter that trails behind the fleeing undead.
        /// </summary>
        internal static GameObject CreateFleeWisps(Transform parent, float targetHeight, float targetRadius, out Material createdMat)
        {
            GameObject go = new GameObject("vc_turn_undead_wisps");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * (targetHeight * 0.45f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.20f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.06f, 0.05f, 0.09f, 0.62f);
            main.gravityModifier = -0.10f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 16f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Mathf.Clamp(targetRadius * 0.7f, 0.25f, 1.0f);

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.08f, 0.06f, 0.11f), 0f),
                    new GradientColorKey(new Color(0.03f, 0.03f, 0.05f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.58f, 0.20f),
                    new GradientAlphaKey(0.32f, 0.65f),
                    new GradientAlphaKey(0f, 1f),
                });
            col.color = new ParticleSystem.MinMaxGradient(g);

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.6f),
                new Keyframe(0.5f, 1.0f),
                new Keyframe(1f, 1.35f)));

            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            createdMat = CreateSmokeMaterial();
            if (pr != null && createdMat != null)
            {
                pr.sharedMaterial = createdMat;
                pr.renderMode = ParticleSystemRenderMode.Billboard;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
            }

            ps.Play(true);
            return go;
        }

        /// <summary>
        /// Strips all gameplay, network, physics, lighting, LOD, and clutter components from a borrowed
        /// visual copy so only Transform, Animator, renderers, and particle systems remain.
        /// </summary>
        internal static void StripVisualCopy(GameObject copy)
        {
            if (copy == null)
            {
                return;
            }

            Component[] parts = copy.GetComponentsInChildren<Component>(true);
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                Component part = parts[i];
                if (part == null
                    || part is Transform
                    || part is Animator
                    || part is SkinnedMeshRenderer
                    || part is MeshRenderer
                    || part is MeshFilter
                    || part is ParticleSystem
                    || part is ParticleSystemRenderer)
                {
                    continue;
                }

                try
                {
                    Object.DestroyImmediate(part);
                }
                catch (System.Exception)
                {
                    // Ignore component teardown complaints on a stripped visual copy.
                }
            }
        }
    }

    /// <summary>
    /// Drives one Turn Undead haunt: dark smoke burst, animated ghostly Wraith rising, shrieking,
    /// lunging with its attack animation, and dissolving into mist, while the feared undead trails
    /// dark smoke wisps and a faint sickly green glow for the full fear duration.
    /// </summary>
    internal sealed class TurnUndeadHaunt : MonoBehaviour
    {
        private Transform follow;
        private Character targetCharacter;
        private Vector3 lastPos;
        private Vector3 behindDir;
        private float age;
        private float duration;
        private float targetHeight = 1.8f;
        private float targetRadius = 0.55f;

        private GameObject wraithRoot;
        private Animator wraithAnimator;
        private readonly List<Material> wraithMats = new List<Material>();
        private readonly List<Color> wraithBaseColors = new List<Color>();
        private bool lungeTriggered;
        private bool dissolveSpawned;

        private GameObject fleeWisps;
        private Material fleeWispMat;
        private Light sicklyGlow;
        private bool fearEnded;

        /// <summary>Starts the haunt.</summary>
        /// <param name="target">Transform of the turned undead, or null to stay at the cast position.</param>
        /// <param name="pos">World position of the target at cast time.</param>
        /// <param name="fearSeconds">Fear duration in seconds.</param>
        internal void Init(Transform target, Vector3 pos, float fearSeconds)
        {
            follow = target;
            lastPos = pos;
            duration = fearSeconds;

            if (target != null)
            {
                targetCharacter = target.GetComponent<Character>();
                if (targetCharacter != null)
                {
                    targetHeight = Mathf.Clamp(targetCharacter.GetTopPoint().y - target.position.y, 1.0f, 5.0f);
                    targetRadius = Mathf.Clamp(targetCharacter.GetRadius(), 0.35f, 2.0f);
                }
            }

            // Pick a stable "behind the target from the viewer" direction so the wraith rises behind the mob and lunges toward it.
            Camera cam = Camera.main;
            if (cam != null)
            {
                behindDir = pos - cam.transform.position;
                behindDir.y = 0f;
            }

            if (behindDir.sqrMagnitude < 0.01f)
            {
                behindDir = follow != null ? -follow.forward : Vector3.back;
                behindDir.y = 0f;
            }

            if (behindDir.sqrMagnitude < 0.01f)
            {
                behindDir = Vector3.back;
            }
            else
            {
                behindDir.Normalize();
            }

            // 1. Dark black smoke burst around the undead target.
            TurnUndeadVfx.SpawnSmokeBurst(pos, targetHeight, targetRadius, 36, new Color(0.04f, 0.04f, 0.06f, 0.88f), 1.0f, 1.8f);

            // 2. Animated translucent dark Wraith rising out of the smoke.
            BuildAnimatedWraith();

            // 3. Vanilla wraith shriek sound.
            ClericSummons.PlaySfx(pos + Vector3.up * targetHeight, false, 0.85f, "sfx_wraith_alerted", "sfx_ghost_alert", "sfx_wraith_attack");

            // 4. Ongoing dark smoke wisps + faint sickly green glow on the fleeing target.
            fleeWisps = TurnUndeadVfx.CreateFleeWisps(transform, targetHeight, targetRadius, out fleeWispMat);

            GameObject lightGo = new GameObject("vc_turn_undead_glow");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = Vector3.up * (targetHeight * 0.55f);
            sicklyGlow = lightGo.AddComponent<Light>();
            sicklyGlow.type = LightType.Point;
            sicklyGlow.color = new Color(0.30f, 0.62f, 0.25f);
            sicklyGlow.range = 3.2f;
            sicklyGlow.intensity = 0.65f;
            sicklyGlow.shadows = LightShadows.None;
        }

        private void BuildAnimatedWraith()
        {
            if (ZNetScene.instance == null)
            {
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab("Wraith");
            if (prefab == null)
            {
                return;
            }

            Transform visualSrc = prefab.transform.Find("Visual") ?? prefab.transform;

            GameObject hold = new GameObject("vc_turn_undead_wraith_hold");
            hold.SetActive(false);
            GameObject copy = Object.Instantiate(visualSrc.gameObject, hold.transform);
            copy.name = "vc_wraith_visual";
            TurnUndeadVfx.StripVisualCopy(copy);

            // Remove all chain renderers completely so no floating chains ever appear.
            SkinnedMeshRenderer[] skins = copy.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skins.Length; i++)
            {
                SkinnedMeshRenderer smr = skins[i];
                if (smr == null)
                {
                    continue;
                }

                if (smr.name.IndexOf("chain", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Object.DestroyImmediate(smr.gameObject);
                    continue;
                }

                Material spectral = TurnUndeadVfx.MakeSpectralMaterial(smr.sharedMaterial);
                if (spectral != null)
                {
                    Material[] mats = new Material[Mathf.Max(1, smr.sharedMaterials.Length)];
                    for (int m = 0; m < mats.Length; m++)
                    {
                        mats[m] = spectral;
                    }

                    smr.sharedMaterials = mats;
                    wraithMats.Add(spectral);
                    wraithBaseColors.Add(spectral.HasProperty("_Color") ? spectral.GetColor("_Color") : Color.white);
                }

                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                smr.receiveShadows = false;
            }

            // Keep the Wraith's own armature-attached dark smoke subtle and looping; disable inactive extras.
            foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps == null)
                {
                    continue;
                }

                if (!ps.gameObject.activeSelf)
                {
                    continue;
                }

                ParticleSystem.MainModule main = ps.main;
                main.loop = true;
                main.startColor = new Color(0.05f, 0.05f, 0.08f, 0.48f);
                ps.Play(true);
            }

            wraithRoot = new GameObject("vc_turn_undead_wraith");
            wraithRoot.transform.SetParent(transform, false);
            copy.transform.SetParent(wraithRoot.transform, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one;
            Object.DestroyImmediate(hold);

            wraithAnimator = copy.GetComponentInChildren<Animator>(true);
            if (wraithAnimator != null && wraithAnimator.runtimeAnimatorController != null)
            {
                wraithAnimator.enabled = true;
                wraithAnimator.applyRootMotion = false;
                wraithAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                wraithAnimator.Rebind();
                wraithAnimator.Update(0f);
                SetBool(wraithAnimator, "wakeup", false);
                SetBool(wraithAnimator, "inWater", false);
                SetBool(wraithAnimator, "dead", false);
                SetFloat(wraithAnimator, "forward_speed", 3.5f);
            }

            TurnUndeadVfx.WraithPose initial = TurnUndeadVfx.EvaluateWraithPose(0f, lastPos, behindDir, targetHeight, targetRadius);
            wraithRoot.transform.position = initial.Position;
            wraithRoot.transform.rotation = initial.Rotation;
            wraithRoot.transform.localScale = Vector3.one * initial.Scale;
            SetWraithAlpha(initial.Alpha);
        }

        private void LateUpdate()
        {
            age += Time.deltaTime;

            bool targetDead = targetCharacter != null && targetCharacter.IsDead();
            if (follow != null && !targetDead)
            {
                lastPos = follow.position;
            }

            transform.position = lastPos;

            // Drive the animated Wraith through rise -> lunge/attack -> dissolve -> destroy.
            if (wraithRoot != null)
            {
                TurnUndeadVfx.WraithPose pose = TurnUndeadVfx.EvaluateWraithPose(age, lastPos, behindDir, targetHeight, targetRadius);
                if (pose.Phase < 3)
                {
                    wraithRoot.transform.position = pose.Position;
                    wraithRoot.transform.rotation = pose.Rotation;
                    wraithRoot.transform.localScale = Vector3.one * pose.Scale;
                    SetWraithAlpha(pose.Alpha);

                    if (pose.Phase == 1 && !lungeTriggered)
                    {
                        lungeTriggered = true;
                        if (wraithAnimator != null && wraithAnimator.runtimeAnimatorController != null)
                        {
                            SetTrigger(wraithAnimator, "attack");
                        }

                        ClericSummons.PlaySfx(pose.Position, false, 0.70f, "sfx_wraith_attack", "sfx_ghost_attack");
                    }

                    if (pose.Phase == 2 && !dissolveSpawned)
                    {
                        dissolveSpawned = true;
                        TurnUndeadVfx.SpawnSmokeBurst(pose.Position - Vector3.up * (targetHeight * 0.2f), targetHeight, targetRadius * 0.85f, 28, new Color(0.06f, 0.07f, 0.11f, 0.72f), 0.9f, 1.4f);
                        foreach (ParticleSystem ps in wraithRoot.GetComponentsInChildren<ParticleSystem>(true))
                        {
                            ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                        }
                    }
                }
                else
                {
                    Destroy(wraithRoot);
                    wraithRoot = null;
                    wraithAnimator = null;
                }
            }

            // End ongoing fleeing wisps & sickly glow when fear expires or the target dies.
            if (!fearEnded && (age >= duration || targetDead || follow == null))
            {
                fearEnded = true;
                StopEmitter(fleeWisps);
                fleeWisps = null;
                if (sicklyGlow != null)
                {
                    sicklyGlow.enabled = false;
                }
            }

            if (!fearEnded && sicklyGlow != null)
            {
                float fadeIn = Mathf.Clamp01(age / 0.35f);
                float flicker = 0.58f + 0.14f * Mathf.Sin(age * 6.5f);
                sicklyGlow.intensity = fadeIn * flicker;
            }

            // Destroy haunt once both the wraith sequence and the fear trail have finished.
            if (fearEnded && wraithRoot == null && age > Mathf.Max(duration, TurnUndeadVfx.WraithTotalDuration) + 1.8f)
            {
                Destroy(gameObject);
            }
        }

        private void SetWraithAlpha(float alpha)
        {
            float clamped = Mathf.Clamp01(alpha);
            for (int i = 0; i < wraithMats.Count; i++)
            {
                Material m = wraithMats[i];
                if (m == null)
                {
                    continue;
                }

                Color c = wraithBaseColors[i];
                c.a = clamped;
                if (m.HasProperty("_Color"))
                {
                    m.SetColor("_Color", c);
                }
            }
        }

        private static void StopEmitter(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            go.transform.SetParent(null, true);
            Destroy(go, 1.8f);
        }

        private static void SetBool(Animator anim, string name, bool value)
        {
            if (HasParam(anim, name, AnimatorControllerParameterType.Bool))
            {
                anim.SetBool(name, value);
            }
        }

        private static void SetFloat(Animator anim, string name, float value)
        {
            if (HasParam(anim, name, AnimatorControllerParameterType.Float))
            {
                anim.SetFloat(name, value);
            }
        }

        private static void SetTrigger(Animator anim, string name)
        {
            if (HasParam(anim, name, AnimatorControllerParameterType.Trigger))
            {
                anim.SetTrigger(name);
            }
        }

        private static bool HasParam(Animator anim, string name, AnimatorControllerParameterType type)
        {
            AnimatorControllerParameter[] parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].name == name && parameters[i].type == type)
                {
                    return true;
                }
            }

            return false;
        }

        private void OnDestroy()
        {
            if (wraithRoot != null)
            {
                Destroy(wraithRoot);
            }

            if (fleeWisps != null)
            {
                StopEmitter(fleeWisps);
            }

            for (int i = 0; i < wraithMats.Count; i++)
            {
                if (wraithMats[i] != null)
                {
                    Destroy(wraithMats[i]);
                }
            }

            if (fleeWispMat != null)
            {
                Destroy(fleeWispMat);
            }
        }
    }
}
