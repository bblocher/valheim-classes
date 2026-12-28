using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Shows which primed Ranger shots are on an arrow while it flies.
    /// The firing client writes the stacked shot buttons onto the arrow's ZDO, and every client attaches a colored glow,
    /// sparks, and trail to the arrow: Aimed Shot white, Poison Arrow green, Fire Arrow orange flame, Snare Shot yellow,
    /// Bind Shot blue, Multi Shot cyan, Double Shot pale gold, Ricochet teal, Concuss purple, Trueshot red, and Shared Quarry magenta. Stacked shots show side by side.
    /// The effect is a child of the arrow, so it is removed when the arrow is.
    /// </summary>
    internal static class ArrowFx
    {
        private const string Key = "vc_arrow_fx";

        /// <summary>
        /// Records the primed shot buttons on a fired arrow and shows their effect. Runs on the client that fired the arrow.
        /// </summary>
        /// <param name="projectile">The arrow that was just fired.</param>
        /// <param name="fx">Comma separated skill button ids stacked on the arrow, such as poison,firearrow.</param>
        public static void Mark(Projectile projectile, string fx)
        {
            if (projectile == null || string.IsNullOrEmpty(fx))
            {
                return;
            }

            ZNetView view = projectile.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.IsOwner())
            {
                view.GetZDO().Set(Key, fx);
            }

            Attach(projectile, fx);
        }

        /// <summary>
        /// Attaches the effect to an arrow if its ZDO names primed shots and it has none yet. Runs on every client.
        /// </summary>
        /// <param name="projectile">The arrow to check.</param>
        public static void TryAttach(Projectile projectile)
        {
            if (projectile == null || projectile.GetComponent<ArrowFxVisual>() != null)
            {
                return;
            }

            ZNetView view = projectile.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return;
            }

            string fx = view.GetZDO().GetString(Key, string.Empty);
            if (!string.IsNullOrEmpty(fx))
            {
                Attach(projectile, fx);
            }
        }

        private static void Attach(Projectile projectile, string fx)
        {
            if (projectile.GetComponent<ArrowFxVisual>() != null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            ArrowFxVisual visual = projectile.gameObject.AddComponent<ArrowFxVisual>();
            visual.Build(fx);
        }

        /// <summary>
        /// Color for one primed shot's arrow effect.
        /// </summary>
        /// <param name="button">The skill button id.</param>
        /// <returns>The effect color.</returns>
        internal static Color ColorFor(string button)
        {
            switch (button)
            {
                case "poison": return new Color(0.35f, 1f, 0.2f, 1f);
                case "firearrow": return new Color(1f, 0.45f, 0.08f, 1f);
                case "snare": return new Color(1f, 0.92f, 0.2f, 1f);
                case "bind": return new Color(0.25f, 0.45f, 1f, 1f);
                case "volley": return new Color(0.2f, 0.95f, 1f, 1f);
                case "doubleshot": return new Color(1f, 0.8f, 0.45f, 1f);
                case "ricochet": return new Color(0.1f, 0.85f, 0.6f, 1f);
                case "jolt": return new Color(0.7f, 0.3f, 1f, 1f);
                case "true": return new Color(1f, 0.15f, 0.15f, 1f);
                case "quarry": return new Color(1f, 0.3f, 0.85f, 1f);
                default: return new Color(1f, 1f, 0.95f, 1f);
            }
        }

        private static Material trailMaterial;

        /// <summary>
        /// Material for the arrow trails and sparks, copied from a torch flame when one exists.
        /// </summary>
        /// <returns>The shared material, or null to leave the default.</returns>
        internal static Material TrailMaterial()
        {
            if (trailMaterial != null)
            {
                return trailMaterial;
            }

            ParticleSystem donor = BeamVisual.CloneFlame();
            if (donor != null)
            {
                ParticleSystemRenderer renderer = donor.GetComponent<ParticleSystemRenderer>();
                if (renderer != null)
                {
                    trailMaterial = renderer.sharedMaterial;
                }

                Object.Destroy(donor.gameObject);
            }

            return trailMaterial;
        }
    }

    /// <summary>
    /// The colored glow, sparks, and trails attached to one primed arrow.
    /// </summary>
    internal sealed class ArrowFxVisual : MonoBehaviour
    {
        /// <summary>
        /// Builds one effect per primed shot, spaced across the arrow shaft.
        /// </summary>
        /// <param name="fx">Comma separated skill button ids.</param>
        internal void Build(string fx)
        {
            string[] buttons = fx.Split(',');
            List<string> list = new List<string>();
            for (int i = 0; i < buttons.Length; i++)
            {
                if (!string.IsNullOrEmpty(buttons[i]))
                {
                    list.Add(buttons[i]);
                }
            }

            int count = Mathf.Max(1, list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                float side = (i - ((count - 1) * 0.5f)) * 0.08f;
                BuildOne(list[i], side);
            }
        }

        private void BuildOne(string button, float side)
        {
            Color color = ArrowFx.ColorFor(button);
            GameObject go = new GameObject("vc-arrow-fx-" + button);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(side, 0f, 0f);

            bool fire = button == "firearrow";
            if (fire)
            {
                ParticleSystem flame = BeamVisual.CloneFlame();
                if (flame != null)
                {
                    flame.transform.SetParent(go.transform, false);
                    flame.transform.localPosition = Vector3.zero;
                    ParticleSystem.MainModule flameMain = flame.main;
                    flameMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.35f, 0.05f, 1f), new Color(1f, 0.65f, 0.15f, 1f));
                    flameMain.startSizeMultiplier = flameMain.startSizeMultiplier * 0.35f;
                    flameMain.simulationSpace = ParticleSystemSimulationSpace.World;
                    flame.Play(true);
                }
            }

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(fire ? 0.06f : 0.08f, fire ? 0.12f : 0.16f);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = fire ? 30f : 45f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;
            ParticleSystem.ColorOverLifetimeModule over = ps.colorOverLifetime;
            over.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new GradientColorKey[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            over.color = gradient;
            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            Material material = ArrowFx.TrailMaterial();
            if (renderer != null && material != null)
            {
                renderer.sharedMaterial = material;
            }

            TrailRenderer trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.35f;
            trail.startWidth = 0.09f;
            trail.endWidth = 0f;
            trail.startColor = color;
            Color end = color;
            end.a = 0f;
            trail.endColor = end;
            trail.minVertexDistance = 0.05f;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            if (material != null)
            {
                trail.sharedMaterial = material;
            }

            Light light = go.AddComponent<Light>();
            light.color = color;
            light.range = 2.5f;
            light.intensity = 1.2f;
            light.shadows = LightShadows.None;

            ps.Play(true);
        }
    }

    /// <summary>
    /// Shows primed shot effects on arrows seen by other clients once the arrow's ZDO carries them.
    /// </summary>
    [HarmonyPatch(typeof(Projectile), "Awake")]
    internal static class ArrowFxAwakePatch
    {
        /// <summary>
        /// Starts watching a new arrow for primed shot effects.
        /// </summary>
        /// <param name="__instance">The arrow that woke up.</param>
        public static void Postfix(Projectile __instance)
        {
            if (__instance != null && __instance.GetComponent<ArrowFxWatch>() == null)
            {
                __instance.gameObject.AddComponent<ArrowFxWatch>();
            }
        }
    }

    /// <summary>
    /// Checks an arrow for a short time after it appears, then stops.
    /// </summary>
    internal sealed class ArrowFxWatch : MonoBehaviour
    {
        private float age;
        private float next;

        private void Update()
        {
            age += Time.deltaTime;
            if (age > 3f || GetComponent<ArrowFxVisual>() != null)
            {
                Destroy(this);
                return;
            }

            if (Time.time < next)
            {
                return;
            }

            next = Time.time + 0.1f;
            ArrowFx.TryAttach(GetComponent<Projectile>());
        }
    }
}
