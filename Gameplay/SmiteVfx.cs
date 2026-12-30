using System;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cleric Smite (level 2): a small white-gold holy bolt that flies from the cleric's hand to the target,
    /// with a vanilla staff casting sound and a soft holy flash and silver-weapon hit on impact.
    /// Level 62 Wrath keeps the spirit bolt.
    /// </summary>
    internal static class SmiteVfx
    {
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
            bool local = ClassAudio.IsLocalPlayer(player);
            bolt.Local = local;
            PlayVanilla(from, local, "sfx_staff_elder_cast");
        }

        internal static void Impact(Vector3 at, bool local)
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
            PlayVanilla(at, local, "sfx_silvermace_hit", "sfx_sledge_hit");
        }

        // Same creation and volume path as SkillCast.PlayCast, so Smite matches the other spells.
        private static void PlayVanilla(Vector3 at, bool local, params string[] names)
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
            ClassAudio.ScaleCreated(list.Create(at, Quaternion.identity, null, 1f, -1, ZDOID.None), 1f, local);
        }
    }

    internal class SmiteBolt : MonoBehaviour
    {
        internal Character Target;
        internal bool Local;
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
                SmiteVfx.Impact(next, Local);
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
