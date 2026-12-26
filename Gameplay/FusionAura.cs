using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // A short red-gold aura around a wolf while Pack Fusion combines the pack: two turning rings that climb the body,
    // and a light. Each client builds its own from the fusion message.
    internal sealed class FusionAura : MonoBehaviour
    {
        private const int Points = 33;

        private readonly List<LineRenderer> rings = new List<LineRenderer>();
        private System.Func<Character> find;
        private Character wolf;
        private Light glow;
        private float born;
        private float life;

        internal static void Around(System.Func<Character> find, float seconds)
        {
            GameObject go = new GameObject("vc-fusion-aura");
            FusionAura aura = go.AddComponent<FusionAura>();
            aura.find = find;
            aura.life = seconds;
            aura.born = Time.time;
        }

        private void Update()
        {
            float age = Time.time - born;
            if (age >= life)
            {
                Destroy(gameObject);
                return;
            }

            // The alpha wolf can arrive a moment after the message, so keep looking for it.
            if (wolf == null)
            {
                wolf = find != null ? find() : null;
                if (wolf == null)
                {
                    return;
                }
            }

            if (rings.Count == 0 && !Build())
            {
                return;
            }

            transform.position = wolf.transform.position;
            float size = Mathf.Max(1f, wolf.transform.localScale.x);
            float fade = Mathf.Clamp01((life - age) / 0.4f);
            for (int r = 0; r < rings.Count; r++)
            {
                LineRenderer ring = rings[r];
                float climb = Mathf.Repeat((age * 1.1f) + (r / (float)rings.Count), 1f);
                float radius = (1.25f - (0.5f * climb)) * size;
                float turn = age * (r % 2 == 0 ? 5f : -5f);
                for (int i = 0; i < Points; i++)
                {
                    float a = (i / (float)(Points - 1) * Mathf.PI * 2f) + turn;
                    float wave = Mathf.Sin((a * 3f) + (age * 9f)) * 0.1f;
                    ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, (0.15f + (1.5f * climb) + wave) * size, Mathf.Sin(a) * radius));
                }

                Color color = new Color(1f, 0.3f + (0.35f * climb), 0.12f, fade * (1f - (0.5f * climb)));
                ring.startColor = color;
                ring.endColor = color;
            }

            if (glow != null)
            {
                glow.intensity = 2.2f * fade;
            }
        }

        private bool Build()
        {
            Material material = WizardSpire.Glow();
            if (material == null)
            {
                return false;
            }

            for (int r = 0; r < 3; r++)
            {
                GameObject go = new GameObject("ring");
                go.transform.SetParent(transform, false);
                LineRenderer line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.sharedMaterial = material;
                line.positionCount = Points;
                line.widthMultiplier = 0.12f;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                rings.Add(line);
            }

            glow = gameObject.AddComponent<Light>();
            glow.color = new Color(1f, 0.4f, 0.15f);
            glow.range = 5f;
            return true;
        }
    }
}
