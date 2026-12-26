using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Reshapes a Valheim creature into one of the Beastlord's own beasts. The form is written on the network record,
    /// so every client gives the same creature the same size, coat, speed, and reach.
    /// </summary>
    public sealed class BeastForm : MonoBehaviour
    {
        internal const string Key = "vc_form";
        internal const string Leopard = "leopard";
        internal const string Giant = "giant";

        private const float GiantScale = 5f;

        private static readonly Dictionary<int, Material> coats = new Dictionary<int, Material>();
        private static Texture2D fur;

        private readonly HashSet<ItemDrop.ItemData> tuned = new HashSet<ItemDrop.ItemData>();
        private string form = string.Empty;
        private float next;

        /// <summary>
        /// Stamps a form on a freshly spawned creature and applies it. Runs on the server.
        /// </summary>
        /// <param name="go">The creature.</param>
        /// <param name="form">The form name.</param>
        internal static void Set(GameObject go, string form)
        {
            ZNetView view = go.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.GetZDO() != null)
            {
                view.GetZDO().Set(Key, form);
            }

            Apply(go);
        }

        /// <summary>
        /// Applies the form to creatures this client has not reshaped yet.
        /// </summary>
        internal static void Sweep()
        {
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && !(all[i] is Player))
                {
                    Apply(all[i].gameObject);
                }
            }
        }

        private static void Apply(GameObject go)
        {
            if (go.GetComponent<BeastForm>() != null || ZNetScene.instance == null)
            {
                return;
            }

            ZNetView view = go.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            string form = zdo != null ? zdo.GetString(Key, string.Empty) : string.Empty;
            if (form.Length == 0)
            {
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
            Character character = go.GetComponent<Character>();
            Character model = prefab != null ? prefab.GetComponent<Character>() : null;
            if (character == null || model == null)
            {
                return;
            }

            go.AddComponent<BeastForm>().form = form;
            if (form == Leopard)
            {
                // Longer and narrower than a wolf.
                go.transform.localScale = Vector3.Scale(prefab.transform.localScale, new Vector3(0.9f, 0.95f, 1.15f));
                Speed(character, model, 1.35f);
                Paint(go);
                return;
            }

            go.transform.localScale = prefab.transform.localScale * GiantScale;
            Speed(character, model, 1.6f);
            character.m_staggerDamageFactor = 0f;
            MonsterAI ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.m_fleeIfLowHealth = 0f;
                ai.m_fleeIfNotAlerted = false;
                ai.m_fleeIfHurtWhenTargetCantBeReached = false;
                ai.m_afraidOfFire = false;
                ai.m_avoidFire = false;
            }
        }

        private static void Speed(Character character, Character model, float factor)
        {
            character.m_speed = model.m_speed * factor;
            character.m_runSpeed = model.m_runSpeed * factor;
            character.m_turnSpeed = model.m_turnSpeed * factor;
            character.m_runTurnSpeed = model.m_runTurnSpeed * factor;
            character.m_acceleration = model.m_acceleration * factor;
        }

        // The creature's attacks arrive after it spawns, so keep watching for them.
        private void Update()
        {
            if (Time.time < next)
            {
                return;
            }

            next = Time.time + 0.25f;
            Humanoid human = GetComponent<Humanoid>();
            Inventory inventory = human != null ? human.GetInventory() : null;
            if (inventory == null)
            {
                return;
            }

            List<ItemDrop.ItemData> items = inventory.GetAllItems();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].m_shared != null && tuned.Add(items[i]))
                {
                    Tune(items[i]);
                }
            }
        }

        // Gives this one creature its own copy of the attack, so wild creatures of the same kind are untouched.
        private void Tune(ItemDrop.ItemData item)
        {
            ItemDrop.ItemData.SharedData shared = new ItemDrop.ItemData.SharedData();
            FieldInfo[] fields = typeof(ItemDrop.ItemData.SharedData).GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                fields[i].SetValue(shared, fields[i].GetValue(item.m_shared));
            }

            if (form == Leopard)
            {
                shared.m_aiAttackInterval *= 0.65f;
                item.m_shared = shared;
                return;
            }

            shared.m_aiAttackRange = Mathf.Max(6f, shared.m_aiAttackRange * GiantScale);
            shared.m_attack = Reach(shared.m_attack, shared.m_aiAttackRange);
            shared.m_secondaryAttack = Reach(shared.m_secondaryAttack, shared.m_aiAttackRange);
            item.m_shared = shared;
        }

        // The swing has to start low enough to hit small foes and reach past the giant's own body.
        private static Attack Reach(Attack attack, float range)
        {
            if (attack == null)
            {
                return null;
            }

            Attack copy = attack.Clone();
            copy.m_attackRange = Mathf.Max(range, attack.m_attackRange * GiantScale);
            copy.m_attackOffset = attack.m_attackOffset * GiantScale;
            copy.m_attackHeight = Mathf.Min(attack.m_attackHeight * GiantScale, 1.2f);
            copy.m_attackRayWidth = Mathf.Max(1.5f, attack.m_attackRayWidth * GiantScale);
            return copy;
        }

        private static void Paint(GameObject go)
        {
            SkinnedMeshRenderer[] renderers = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Material[] materials = renderers[r].sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] != null)
                    {
                        materials[i] = Coat(materials[i]);
                    }
                }

                renderers[r].sharedMaterials = materials;
            }
        }

        private static Material Coat(Material source)
        {
            Material coat;
            if (coats.TryGetValue(source.GetInstanceID(), out coat) && coat != null)
            {
                return coat;
            }

            coat = new Material(source);
            coat.name = "vc_snow_leopard";
            coat.mainTexture = Fur();
            if (coat.HasProperty("_Color"))
            {
                coat.color = Color.white;
            }

            if (coat.HasProperty("_EmissionColor"))
            {
                coat.SetColor("_EmissionColor", Color.black);
            }

            coats[source.GetInstanceID()] = coat;
            return coat;
        }

        // Pale silver-white fur with broken charcoal rosettes. The pattern wraps at the edges.
        private static Texture2D Fur()
        {
            if (fur != null)
            {
                return fur;
            }

            const int size = 512;
            const int cell = 32;
            System.Random random = new System.Random(40);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float grain = Mathf.PerlinNoise(x * 0.35f, y * 0.09f) - 0.5f;
                    float patch = Mathf.PerlinNoise(x * 0.025f, y * 0.025f) - 0.5f;
                    float shade = 0.82f + (grain * 0.16f) + (patch * 0.1f);
                    pixels[(y * size) + x] = new Color(shade * 0.97f, shade * 0.99f, shade * 1.02f, 1f);
                }
            }

            Color charcoal = new Color(0.17f, 0.17f, 0.19f, 1f);
            for (int gy = 0; gy < size / cell; gy++)
            {
                for (int gx = 0; gx < size / cell; gx++)
                {
                    int cx = (gx * cell) + random.Next(6, cell - 6);
                    int cy = (gy * cell) + random.Next(6, cell - 6);
                    bool dot = random.Next(4) == 0;
                    float radius = dot ? 3f + (float)(random.NextDouble() * 2d) : 8f + (float)(random.NextDouble() * 4d);
                    float phase = (float)(random.NextDouble() * Mathf.PI * 2f);
                    for (int y = -14; y <= 14; y++)
                    {
                        for (int x = -14; x <= 14; x++)
                        {
                            float d = Mathf.Sqrt((x * x) + (y * y));
                            if (d > radius)
                            {
                                continue;
                            }

                            int at = ((((cy + y) % size + size) % size) * size) + (((cx + x) % size + size) % size);
                            if (dot)
                            {
                                pixels[at] = charcoal;
                            }
                            else if (d > radius - 4f)
                            {
                                // Gaps in the ring are what make a rosette.
                                if (Mathf.Sin((Mathf.Atan2(y, x) * 3f) + phase) > -0.45f)
                                {
                                    pixels[at] = charcoal;
                                }
                            }
                            else
                            {
                                pixels[at] = Color.Lerp(pixels[at], new Color(0.5f, 0.47f, 0.44f, 1f), 0.6f);
                            }
                        }
                    }
                }
            }

            fur = new Texture2D(size, size, TextureFormat.RGBA32, true);
            fur.name = "vc_snow_leopard_fur";
            fur.SetPixels(pixels);
            fur.Apply(true);
            return fur;
        }
    }
}
