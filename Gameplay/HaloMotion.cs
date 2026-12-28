using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Gives the Bless halo a slow turn, a gentle bob, and a subtle shimmer in its gold colors.
    /// </summary>
    public sealed class HaloMotion : MonoBehaviour
    {
        private const float TurnDegreesPerSecond = 35f;
        private const float BobHeight = 0.035f;
        private const float BobSpeed = 1.6f;
        private const float ShimmerSpeed = 3.2f;

        private Vector3 basePosition;
        private LineRenderer core;
        private Light glow;
        private float glowStrength;
        private float age;

        private void Start()
        {
            basePosition = transform.localPosition;
            Transform coreChild = transform.Find("vc-halo-core");
            core = coreChild != null ? coreChild.GetComponent<LineRenderer>() : null;
            glow = GetComponent<Light>();
            glowStrength = glow != null ? glow.intensity : 0f;
        }

        private void LateUpdate()
        {
            age += Time.deltaTime;
            transform.Rotate(0f, TurnDegreesPerSecond * Time.deltaTime, 0f, Space.Self);
            transform.localPosition = basePosition + (Vector3.up * (Mathf.Sin(age * BobSpeed) * BobHeight));

            float shimmer = 0.5f + (0.5f * Mathf.Sin(age * ShimmerSpeed));
            if (core != null)
            {
                Color color = Color.Lerp(new Color(1f, 0.86f, 0.45f, 0.85f), new Color(1f, 0.98f, 0.82f, 1f), shimmer);
                core.startColor = color;
                core.endColor = color;
            }

            if (glow != null && glowStrength > 0f)
            {
                glow.intensity = glowStrength * (0.85f + (0.15f * shimmer));
            }
        }
    }
}
