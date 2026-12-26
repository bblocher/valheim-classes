using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Three red claw marks that sweep across the foe Beastlord Claw just hit, following the one-handed slash.
    /// </summary>
    public class ClawTrail : MonoBehaviour
    {
        private const int Marks = 3;
        private const int Points = 14;
        private const float SweepSeconds = 0.22f;
        private const float FadeSeconds = 0.28f;
        private const float Radius = 0.75f;
        private const float Spacing = 0.16f;

        private readonly LineRenderer[] marks = new LineRenderer[Marks];
        private readonly Vector3[][] paths = new Vector3[Marks][];
        private float elapsed;

        /// <summary>
        /// Draws the claw slash on the foe, angled like a right-hand slash from upper right to lower left.
        /// </summary>
        /// <param name="player">The beastlord who slashed.</param>
        /// <param name="target">The foe that was hit.</param>
        public static void Show(Player player, Character target)
        {
            if (player == null || target == null)
            {
                return;
            }

            Vector3 center = target.GetCenterPoint();
            Vector3 forward = target.transform.position - player.transform.position;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = player.transform.forward;
            }

            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            // Stand the marks on the side of the foe facing the beastlord.
            center -= forward * (target.GetRadius() * 0.6f);

            GameObject root = new GameObject("vc-claw-trail");
            root.transform.position = center;
            ClawTrail trail = root.AddComponent<ClawTrail>();
            trail.Build(center, right, forward);
        }

        private void Build(Vector3 center, Vector3 right, Vector3 forward)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Particles/Standard Unlit");
            }

            // Slash runs from upper right down to lower left, as a one-handed right-hand slash does.
            Vector3 along = (right * 0.75f - Vector3.up * 0.66f).normalized;
            // Sideways across the stroke, in the plane facing the beastlord, so the three marks sit side by side.
            Vector3 across = Vector3.Cross(forward, along).normalized;
            if (across.sqrMagnitude < 0.001f)
            {
                across = right;
            }

            for (int m = 0; m < Marks; m++)
            {
                GameObject go = new GameObject("vc-claw-mark");
                go.transform.SetParent(transform, false);
                LineRenderer line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 0;
                line.startWidth = 0.07f;
                line.endWidth = 0.015f;
                line.numCapVertices = 2;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                if (shader != null)
                {
                    line.material = new Material(shader);
                }

                Color red = new Color(0.95f, 0.08f, 0.06f, 1f);
                line.startColor = red;
                line.endColor = red;
                marks[m] = line;

                float offset = (m - 1) * Spacing;
                Vector3[] path = new Vector3[Points];
                for (int i = 0; i < Points; i++)
                {
                    float t = i / (float)(Points - 1);
                    float angle = Mathf.Lerp(-55f, 55f, t) * Mathf.Deg2Rad;
                    // Bow the mark so it reads as a curved claw stroke.
                    Vector3 p = center + (along * Mathf.Sin(angle) * Radius) + (across * offset) - (across * (1f - Mathf.Cos(angle)) * 0.25f);
                    path[i] = p;
                }

                paths[m] = path;
            }
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            float sweep = Mathf.Clamp01(elapsed / SweepSeconds);
            float fade = elapsed <= SweepSeconds ? 1f : 1f - Mathf.Clamp01((elapsed - SweepSeconds) / FadeSeconds);
            int shown = Mathf.Clamp(Mathf.CeilToInt(sweep * Points), 0, Points);
            for (int m = 0; m < Marks; m++)
            {
                LineRenderer line = marks[m];
                if (line == null)
                {
                    continue;
                }

                line.positionCount = shown;
                for (int i = 0; i < shown; i++)
                {
                    line.SetPosition(i, paths[m][i]);
                }

                Color red = new Color(0.95f, 0.08f, 0.06f, fade);
                line.startColor = red;
                line.endColor = new Color(0.95f, 0.08f, 0.06f, fade * 0.6f);
            }

            if (elapsed >= SweepSeconds + FadeSeconds)
            {
                Destroy(gameObject);
            }
        }
    }
}
