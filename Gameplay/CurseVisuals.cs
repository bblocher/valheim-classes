using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Shows the skulls that orbit the head of a cursed creature. Every client builds them from the creature's synced Curse state.
    /// </summary>
    internal static class CurseVisuals
    {
        private const float ScanGap = 0.2f;

        private static readonly Dictionary<int, CurseHalo> halos = new Dictionary<int, CurseHalo>();
        private static float nextScan;

        /// <summary>
        /// Gives every newly cursed creature its ring of skulls.
        /// </summary>
        internal static void Tick()
        {
            if (Player.m_localPlayer == null || Time.time < nextScan)
            {
                return;
            }

            nextScan = Time.time + ScanGap;
            List<Character> creatures = Character.GetAllCharacters();
            for (int i = 0; i < creatures.Count; i++)
            {
                Character creature = creatures[i];
                if (creature == null || creature is Player || creature.IsDead() || creature.IsBoss() || Curse.Stacks(creature) <= 0)
                {
                    continue;
                }

                int id = creature.GetInstanceID();
                CurseHalo halo;
                if (halos.TryGetValue(id, out halo) && halo != null)
                {
                    continue;
                }

                GameObject root = new GameObject("vc-curse-halo");
                halo = root.AddComponent<CurseHalo>();
                halo.Begin(creature);
                halos[id] = halo;
            }
        }
    }

    /// <summary>
    /// The skulls circling one cursed creature, one for each damage type Curse has changed.
    /// </summary>
    internal sealed class CurseHalo : MonoBehaviour
    {
        private const float ResistSize = 0.435f;
        private const float WeakSize = ResistSize * 1.45f;
        private const float Margin = 0.49f;
        private const float DegreesPerSecond = 55f;
        private const float ReadGap = 0.1f;

        private sealed class Skull
        {
            public int Type;
            public bool Weak;
            public Transform Body;
        }

        private readonly List<Skull> skulls = new List<Skull>();
        private readonly List<int> types = new List<int>();
        private readonly List<bool> weak = new List<bool>();
        private Character target;
        private bool hasHead;
        private float reach;
        private float spin;
        private float nextRead;

        /// <summary>
        /// Starts following one cursed creature.
        /// </summary>
        /// <param name="creature">The creature the skulls circle.</param>
        internal void Begin(Character creature)
        {
            target = creature;
            try
            {
                creature.GetHeadPoint();
                hasHead = true;
            }
            catch (System.Exception)
            {
                // Creatures without a head bone use the top of their collider.
                hasHead = false;
            }

            Read();
            Place();
        }

        private void LateUpdate()
        {
            if (target == null || target.IsDead())
            {
                Destroy(gameObject);
                return;
            }

            if (Time.time >= nextRead && !Read())
            {
                Destroy(gameObject);
                return;
            }

            spin = Mathf.Repeat(spin + (DegreesPerSecond * Time.deltaTime), 360f);
            Place();
        }

        // Matches the skulls to the Curse state. A type that turns into a weakness keeps its skull, which grows.
        private bool Read()
        {
            nextRead = Time.time + ReadGap;
            if (!Curse.ReadChanges(target, types, weak))
            {
                return false;
            }

            for (int i = skulls.Count - 1; i >= 0; i--)
            {
                if (!types.Contains(skulls[i].Type))
                {
                    Destroy(skulls[i].Body.gameObject);
                    skulls.RemoveAt(i);
                }
            }

            for (int i = 0; i < types.Count; i++)
            {
                Skull skull = null;
                for (int j = 0; j < skulls.Count; j++)
                {
                    if (skulls[j].Type == types[i])
                    {
                        skull = skulls[j];
                        break;
                    }
                }

                if (skull == null)
                {
                    skull = new Skull { Type = types[i], Weak = weak[i], Body = CurseSkullBuilder.Build(types[i]) };
                    skull.Body.SetParent(transform, false);
                    skulls.Add(skull);
                    Resize(skull);
                }
                else if (skull.Weak != weak[i])
                {
                    skull.Weak = weak[i];
                    Resize(skull);
                }
            }

            Measure();
            return skulls.Count > 0;
        }

        private static void Resize(Skull skull)
        {
            float size = skull.Weak ? WeakSize : ResistSize;
            skull.Body.localScale = Vector3.one * size;
            LightningArcs arcs = skull.Body.GetComponentInChildren<LightningArcs>();
            if (arcs != null)
            {
                arcs.SetSize(size);
            }
        }

        // Farthest the creature's body reaches sideways from its center, kept as a running maximum while it animates.
        private void Measure()
        {
            Vector3 middle = target.transform.position;
            float widest = 0f;
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
            {
                if (!(renderer is SkinnedMeshRenderer) && !(renderer is MeshRenderer))
                {
                    continue;
                }

                Bounds bounds = renderer.bounds;
                widest = Mathf.Max(widest, Mathf.Abs(bounds.max.x - middle.x), Mathf.Abs(middle.x - bounds.min.x));
                widest = Mathf.Max(widest, Mathf.Abs(bounds.max.z - middle.z), Mathf.Abs(middle.z - bounds.min.z));
            }

            // Animated bounds can be far larger than the model, so they are capped against the collider.
            float radius = target.GetRadius();
            widest = Mathf.Min(widest, Mathf.Max(3f, radius * 3f));
            reach = Mathf.Max(reach, radius, widest);
        }

        private void Place()
        {
            float height = hasHead ? target.GetHeadPoint().y : target.GetTopPoint().y - 0.25f;
            Vector3 middle = target.transform.position;
            transform.position = new Vector3(middle.x, height, middle.z);
            float radius = reach + Margin;
            for (int i = 0; i < skulls.Count; i++)
            {
                float angle = (spin * Mathf.Deg2Rad) + (2f * Mathf.PI * i / skulls.Count);
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                skulls[i].Body.localPosition = outward * radius;
                skulls[i].Body.localRotation = Quaternion.LookRotation(outward, Vector3.up);
            }
        }
    }

    /// <summary>
    /// Flickering jagged arcs around a lightning skull.
    /// </summary>
    internal sealed class LightningArcs : MonoBehaviour
    {
        private const int Points = 6;
        private const float Gap = 0.06f;

        private readonly List<LineRenderer> arcs = new List<LineRenderer>();
        private float next;

        /// <summary>
        /// Adds one arc to the set.
        /// </summary>
        /// <param name="arc">A line that lives in the skull's own space.</param>
        internal void Add(LineRenderer arc)
        {
            arc.positionCount = Points;
            arcs.Add(arc);
        }

        /// <summary>
        /// Thickens or thins the arcs to match the skull's size.
        /// </summary>
        /// <param name="size">World size of the skull.</param>
        internal void SetSize(float size)
        {
            for (int i = 0; i < arcs.Count; i++)
            {
                arcs[i].widthMultiplier = size * 0.05f;
            }
        }

        private void Update()
        {
            if (Time.time < next)
            {
                return;
            }

            next = Time.time + Gap;
            for (int i = 0; i < arcs.Count; i++)
            {
                LineRenderer arc = arcs[i];
                arc.enabled = Random.value > 0.25f;
                Vector3 from = Random.onUnitSphere * 0.62f;
                Vector3 to = Vector3.Slerp(from, Random.onUnitSphere * 0.62f, 0.5f);
                for (int p = 0; p < Points; p++)
                {
                    Vector3 point = Vector3.Slerp(from, to, p / (float)(Points - 1));
                    arc.SetPosition(p, point + (Random.insideUnitSphere * 0.14f));
                }
            }
        }
    }
}
