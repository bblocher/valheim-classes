using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Red drips on a creature while the rogue Bleed is on it, like the drops Wet puts on a character.
    /// The creature's owner writes the bleed end time to its ZDO so every client can show the drips.
    /// </summary>
    public static class BleedDrips
    {
        /// <summary>Status id of the rogue Bleed.</summary>
        public const string Status = "vc_roguebleed";

        private const string Key = "vc_bleed_until";
        private const string ObjectName = "vc-bleed-drips";
        private static readonly Dictionary<int, GameObject> shown = new Dictionary<int, GameObject>();
        private static readonly Color Blood = new Color(0.62f, 0.02f, 0.03f, 0.95f);
        private static Material dropMaterial;
        private static float wait;

        /// <summary>
        /// Marks the creature as bleeding until the bleed's remaining time runs out.
        /// Only the creature's owner writes the mark.
        /// </summary>
        /// <param name="character">The bleeding creature.</param>
        /// <param name="secondsLeft">Seconds until the bleed ends.</param>
        public static void Mark(Character character, float secondsLeft)
        {
            ZDO zdo = ViewOf(character);
            if (zdo == null || !character.GetComponent<ZNetView>().IsOwner() || ZNet.instance == null)
            {
                return;
            }

            zdo.Set(Key, (float)(ZNet.instance.GetTimeSeconds() + Mathf.Max(0.1f, secondsLeft)));
        }

        /// <summary>
        /// Removes the bleeding mark when the bleed ends.
        /// Only the creature's owner clears the mark.
        /// </summary>
        /// <param name="character">The creature whose bleed ended.</param>
        public static void Clear(Character character)
        {
            ZDO zdo = ViewOf(character);
            if (zdo == null || !character.GetComponent<ZNetView>().IsOwner())
            {
                return;
            }

            zdo.Set(Key, 0f);
        }

        /// <summary>
        /// Shows or hides the red drips on every loaded creature, four times a second.
        /// </summary>
        public static void Tick()
        {
            wait += Time.deltaTime;
            if (wait < 0.25f)
            {
                return;
            }

            wait = 0f;
            if (ZNet.instance == null)
            {
                return;
            }

            double now = ZNet.instance.GetTimeSeconds();
            List<Character> all = Character.GetAllCharacters();
            HashSet<int> alive = new HashSet<int>();
            for (int i = 0; i < all.Count; i++)
            {
                Character character = all[i];
                if (character == null)
                {
                    continue;
                }

                int id = character.GetInstanceID();
                alive.Add(id);
                ZDO zdo = ViewOf(character);
                float until = zdo == null ? 0f : zdo.GetFloat(Key, 0f);
                bool bleeding = until > 0f && now < until && !character.IsDead();
                GameObject current;
                shown.TryGetValue(id, out current);
                if (bleeding && current == null)
                {
                    shown[id] = Build(character);
                }
                else if (!bleeding && current != null)
                {
                    Object.Destroy(current);
                    shown.Remove(id);
                }
                else if (!bleeding)
                {
                    shown.Remove(id);
                }
            }

            List<int> gone = null;
            foreach (KeyValuePair<int, GameObject> pair in shown)
            {
                if (!alive.Contains(pair.Key))
                {
                    if (gone == null)
                    {
                        gone = new List<int>();
                    }

                    gone.Add(pair.Key);
                }
            }

            if (gone != null)
            {
                for (int i = 0; i < gone.Count; i++)
                {
                    if (shown[gone[i]] != null)
                    {
                        Object.Destroy(shown[gone[i]]);
                    }

                    shown.Remove(gone[i]);
                }
            }
        }

        private static ZDO ViewOf(Character character)
        {
            if (character == null)
            {
                return null;
            }

            ZNetView view = character.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return null;
            }

            return view.GetZDO();
        }

        private static GameObject Build(Character character)
        {
            GameObject go = new GameObject(ObjectName);
            go.transform.SetParent(character.transform, false);
            float radius = Mathf.Max(0.25f, character.GetRadius());
            Vector3 top = character.GetTopPoint();
            float height = Mathf.Max(0.6f, top.y - character.transform.position.y);
            go.transform.position = character.transform.position + Vector3.up * height * 0.6f;

            ParticleSystem drops = go.AddComponent<ParticleSystem>();
            drops.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = drops.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.09f);
            main.startColor = Blood;
            main.gravityModifier = 1.1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;

            ParticleSystem.EmissionModule emission = drops.emission;
            emission.rateOverTime = 9f;

            ParticleSystem.ShapeModule shape = drops.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(radius * 1.6f, height * 0.55f, radius * 1.6f);

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = DropMaterial();
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 2.2f;
                renderer.velocityScale = 0.08f;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            drops.Play();
            return go;
        }

        private static Material DropMaterial()
        {
            if (dropMaterial != null)
            {
                return dropMaterial;
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Particles/Standard Unlit");
            }

            if (shader == null)
            {
                return null;
            }

            dropMaterial = new Material(shader);
            dropMaterial.color = Color.white;
            return dropMaterial;
        }
    }
}
