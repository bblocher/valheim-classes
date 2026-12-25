using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Adds the vchpbars dev command, which toggles health bars on every creature showing current HP / max HP.
    /// </summary>
    [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
    public static class HealthBarCommand
    {
        private static bool added;

        /// <summary>
        /// Registers vchpbars once. Running it again turns the health bars off.
        /// </summary>
        public static void Postfix()
        {
            if (added)
            {
                return;
            }

            added = true;
            new Terminal.ConsoleCommand(
                "vchpbars",
                "Toggle debug health bars on all creatures, showing current HP / max HP.",
                delegate (Terminal.ConsoleEventArgs args)
                {
                    CreatureHealthBars.Enabled = !CreatureHealthBars.Enabled;
                    if (!CreatureHealthBars.Enabled)
                    {
                        CreatureHealthBars.Clear();
                    }

                    args.Context.AddString(CreatureHealthBars.Enabled ? "Health bars on." : "Health bars off.");
                },
                true);
        }
    }

    /// <summary>
    /// Debug health bars drawn above creatures while vchpbars is on.
    /// </summary>
    public static class CreatureHealthBars
    {
        /// <summary>True while the debug health bars are shown.</summary>
        public static bool Enabled;

        private sealed class Bar
        {
            public GameObject Root;
            public Transform Fill;
            public TextMesh Label;
        }

        private static readonly Dictionary<int, Bar> bars = new Dictionary<int, Bar>();
        private static readonly List<int> stale = new List<int>();
        private static Font font;

        /// <summary>
        /// Updates or hides the debug health bars.
        /// </summary>
        public static void Tick()
        {
            if (!Enabled)
            {
                return;
            }

            Camera cam = Camera.main;
            List<Character> all = Character.GetAllCharacters();
            HashSet<int> seen = new HashSet<int>();
            for (int i = 0; i < all.Count; i++)
            {
                Character character = all[i];
                if (character == null || character.IsDead())
                {
                    continue;
                }

                int id = character.GetInstanceID();
                seen.Add(id);
                Bar bar;
                if (!bars.TryGetValue(id, out bar) || bar.Root == null)
                {
                    bar = Build();
                    bars[id] = bar;
                }

                float max = Mathf.Max(1f, character.GetMaxHealth());
                float hp = Mathf.Clamp(character.GetHealth(), 0f, max);
                float ratio = hp / max;
                bar.Root.transform.position = character.transform.position + (Vector3.up * (character.GetHeight() + 0.45f));
                if (cam != null)
                {
                    bar.Root.transform.rotation = Quaternion.LookRotation(bar.Root.transform.position - cam.transform.position);
                }

                bar.Fill.localScale = new Vector3(Mathf.Max(0.001f, ratio), 1f, 1f);
                bar.Fill.localPosition = new Vector3((ratio - 1f) * 0.5f, 0f, -0.01f);
                bar.Label.text = Mathf.CeilToInt(hp) + " / " + Mathf.CeilToInt(max);
            }

            stale.Clear();
            foreach (KeyValuePair<int, Bar> pair in bars)
            {
                if (!seen.Contains(pair.Key) || pair.Value.Root == null)
                {
                    stale.Add(pair.Key);
                }
            }

            for (int i = 0; i < stale.Count; i++)
            {
                Bar bar;
                if (bars.TryGetValue(stale[i], out bar) && bar.Root != null)
                {
                    Object.Destroy(bar.Root);
                }

                bars.Remove(stale[i]);
            }
        }

        /// <summary>
        /// Destroys every debug health bar.
        /// </summary>
        public static void Clear()
        {
            foreach (KeyValuePair<int, Bar> pair in bars)
            {
                if (pair.Value.Root != null)
                {
                    Object.Destroy(pair.Value.Root);
                }
            }

            bars.Clear();
        }

        private static Bar Build()
        {
            Bar bar = new Bar();
            bar.Root = new GameObject("vc-hpbar");
            GameObject back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            back.name = "back";
            Object.Destroy(back.GetComponent<Collider>());
            back.transform.SetParent(bar.Root.transform, false);
            back.transform.localScale = new Vector3(1.1f, 0.12f, 1f);
            SetColor(back, new Color(0.08f, 0.08f, 0.08f, 0.85f));

            GameObject fill = GameObject.CreatePrimitive(PrimitiveType.Quad);
            fill.name = "fill";
            Object.Destroy(fill.GetComponent<Collider>());
            fill.transform.SetParent(bar.Root.transform, false);
            fill.transform.localScale = new Vector3(1f, 0.08f, 1f);
            SetColor(fill, new Color(0.75f, 0.12f, 0.12f, 0.95f));
            bar.Fill = fill.transform;

            GameObject text = new GameObject("label");
            text.transform.SetParent(bar.Root.transform, false);
            text.transform.localPosition = new Vector3(0f, 0.16f, -0.02f);
            TextMesh label = text.AddComponent<TextMesh>();
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.characterSize = 0.06f;
            label.fontSize = 48;
            label.color = Color.white;
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }

            if (font != null)
            {
                label.font = font;
                MeshRenderer renderer = text.GetComponent<MeshRenderer>();
                if (renderer != null)
                {
                    renderer.sharedMaterial = font.material;
                }
            }

            bar.Label = label;
            return bar;
        }

        private static void SetColor(GameObject go, Color color)
        {
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null)
            {
                return;
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                renderer.material = new Material(shader);
            }

            renderer.material.color = color;
        }
    }
}
