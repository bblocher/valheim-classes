using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Fades a glow in, lets it breathe gently, and fades it out before removing it.
    /// </summary>
    public sealed class SoftGlow : MonoBehaviour
    {
        private const float FadeSeconds = 1.2f;
        private LineRenderer[] lines = new LineRenderer[0];
        private Color[] starts = new Color[0];
        private Light glow;
        private MeshRenderer[] meshes = new MeshRenderer[0];
        private Color[] meshColors = new Color[0];
        private float strength;
        private float level;
        private bool released;

        /// <summary>True while the effect is close to running out, so it dims early.</summary>
        public bool Ending;

        /// <summary>
        /// Remembers the full colors and brightness, then starts from invisible.
        /// </summary>
        public void Begin()
        {
            lines = GetComponentsInChildren<LineRenderer>(true);
            starts = new Color[lines.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                starts[i] = lines[i].startColor;
            }

            meshes = GetComponentsInChildren<MeshRenderer>(true);
            meshColors = new Color[meshes.Length];
            for (int i = 0; i < meshes.Length; i++)
            {
                meshColors[i] = meshes[i].sharedMaterial != null ? meshes[i].sharedMaterial.color : Color.white;
            }

            glow = GetComponent<Light>();
            strength = glow == null ? 0f : glow.intensity;
            Paint();
        }

        /// <summary>
        /// Fades out and then destroys this object.
        /// </summary>
        public void Release()
        {
            released = true;
        }

        private void Update()
        {
            float goal = released || Ending ? 0f : 1f;
            level = Mathf.MoveTowards(level, goal, Time.deltaTime / FadeSeconds);
            if (released && level <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            Paint();
        }

        private void Paint()
        {
            float soft = level * level * (3f - (2f * level));
            float shown = soft * (0.8f + (0.2f * Mathf.Sin(Time.time * 2f)));
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] == null)
                {
                    continue;
                }

                Color color = starts[i];
                color.a *= shown;
                lines[i].startColor = color;
                lines[i].endColor = color;
            }

            if (glow != null)
            {
                glow.intensity = strength * shown;
            }

            for (int i = 0; i < meshes.Length; i++)
            {
                if (meshes[i] == null || meshes[i].sharedMaterial == null)
                {
                    continue;
                }

                Color color = meshColors[i];
                color.a *= shown;
                meshes[i].sharedMaterial.color = color;
            }
        }
    }
}
