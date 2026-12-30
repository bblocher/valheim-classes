using System;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cleric Smite (level 2): a small white-gold holy bolt that flies from the cleric's hand to the target,
    /// with a short bright chime on cast and a soft holy flash and bell on impact.
    /// Level 62 Wrath keeps the spirit bolt.
    /// </summary>
    internal static class SmiteVfx
    {
        private static AudioClip castClip;
        private static AudioClip impactClip;

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "cleric" && skill.Button == "smite";
        }

        internal static void Show(Player player, Character target)
        {
            if (player == null || target == null)
            {
                return;
            }

            Vector3 from = player.transform.position + (Vector3.up * 1.3f) + (player.transform.forward * 0.4f);
            Vector3 to = target.transform.position + Vector3.up;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "vc_smite_bolt";
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.Destroy(col);
            }

            go.transform.position = from;
            go.transform.localScale = new Vector3(0.16f, 0.16f, 0.34f);
            Vector3 dir = to - from;
            if (dir.sqrMagnitude > 0.01f)
            {
                go.transform.rotation = Quaternion.LookRotation(dir.normalized);
            }

            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && shader != null)
            {
                Material mat = new Material(shader);
                mat.color = new Color(1f, 0.97f, 0.82f, 0.95f);
                rend.material = mat;
            }

            Light light = go.AddComponent<Light>();
            light.color = new Color(1f, 0.95f, 0.75f);
            light.range = 2.5f;
            light.intensity = 1.6f;

            TrailRenderer trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.18f;
            trail.startWidth = 0.12f;
            trail.endWidth = 0.01f;
            trail.material = rend != null ? rend.material : null;
            trail.startColor = new Color(1f, 0.95f, 0.75f, 0.8f);
            trail.endColor = new Color(1f, 0.9f, 0.6f, 0f);

            SmiteBolt bolt = go.AddComponent<SmiteBolt>();
            bolt.Target = target;
            bolt.To = to;
            bolt.Speed = Mathf.Max(14f, dir.magnitude / 0.3f);
            Play(CastClip(), from, 0.7f, 25f, ClassAudio.IsLocalPlayer(player));
        }

        internal static void Impact(Vector3 at)
        {
            EffectVisuals.Flash(at, "gold", 1.6f);
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "vc_smite_flash";
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.Destroy(col);
            }

            go.transform.position = at;
            go.transform.localScale = Vector3.one * 0.25f;
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && shader != null)
            {
                Material mat = new Material(shader);
                mat.color = new Color(1f, 0.98f, 0.86f, 0.7f);
                rend.material = mat;
            }

            SmiteFlash flash = go.AddComponent<SmiteFlash>();
            flash.Rend = rend;
            Play(ImpactClip(), at, 0.75f, 25f, true);
        }

        private static void Play(AudioClip clip, Vector3 at, float volume, float range, bool local)
        {
            if (clip == null)
            {
                return;
            }

            GameObject root = new GameObject("vc_smite_sfx");
            root.transform.position = at;
            AudioSource source = root.AddComponent<AudioSource>();
            source.clip = clip;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = range;
            ClassAudio.RouteSfxMixer(source);
            ClassAudio.Apply(source, volume, local);
            source.Play();
            UnityEngine.Object.Destroy(root, clip.length + 0.2f);
        }

        // Short rising bright chime: two high partials with a quick attack.
        private static AudioClip CastClip()
        {
            if (castClip != null)
            {
                return castClip;
            }

            int rate = 22050;
            int n = (int)(rate * 0.35f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Min(1f, t / 0.008f) * Mathf.Exp(-t * 11f);
                float f = 1320f + (440f * Mathf.Clamp01(t / 0.12f));
                data[i] = env * (0.55f * Mathf.Sin(2f * Mathf.PI * f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * f * 2f * t));
            }

            castClip = GroveCastVfx.Clip("vc_smite_cast", data, rate);
            return castClip;
        }

        // Soft holy bell on impact: lower fundamental with a gentle shimmer and short decay.
        private static AudioClip ImpactClip()
        {
            if (impactClip != null)
            {
                return impactClip;
            }

            int rate = 22050;
            int n = (int)(rate * 0.6f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-t * 6f);
                float v = 0.6f * Mathf.Sin(2f * Mathf.PI * 660f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * 990f * t) + 0.12f * Mathf.Sin(2f * Mathf.PI * 1760f * t);
                data[i] = env * v;
            }

            impactClip = GroveCastVfx.Clip("vc_smite_impact", data, rate);
            return impactClip;
        }
    }

    internal class SmiteBolt : MonoBehaviour
    {
        internal Character Target;
        internal Vector3 To;
        internal float Speed = 16f;
        private float life;

        private void Update()
        {
            life += Time.deltaTime;
            if (Target != null)
            {
                To = Target.transform.position + Vector3.up;
            }

            Vector3 pos = transform.position;
            Vector3 next = Vector3.MoveTowards(pos, To, Speed * Time.deltaTime);
            Vector3 dir = next - pos;
            if (dir.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(dir.normalized);
            }

            transform.position = next;
            if ((next - To).sqrMagnitude < 0.04f || life > 2f)
            {
                SmiteVfx.Impact(next);
                TrailRenderer trail = GetComponent<TrailRenderer>();
                if (trail != null)
                {
                    trail.transform.SetParent(null, true);
                    UnityEngine.Object.Destroy(trail.gameObject, trail.time);
                }
                else
                {
                    UnityEngine.Object.Destroy(gameObject);
                }
            }
        }
    }

    internal class SmiteFlash : MonoBehaviour
    {
        internal Renderer Rend;
        private float life;

        private void Update()
        {
            life += Time.deltaTime;
            float t = Mathf.Clamp01(life / 0.25f);
            transform.localScale = Vector3.one * Mathf.Lerp(0.25f, 0.9f, t);
            if (Rend != null)
            {
                Color c = Rend.material.color;
                c.a = 0.7f * (1f - t);
                Rend.material.color = c;
            }

            if (t >= 1f)
            {
                UnityEngine.Object.Destroy(gameObject);
            }
        }
    }
}
