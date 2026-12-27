using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Dresses Big Bones on every client that draws him: iron plate armor rebound to his own bones so it moves with him,
    /// a bejeweled golden crown snug on his skull, and a sword more than twice as large as before.
    /// </summary>
    public sealed class BigBonesDress : MonoBehaviour
    {
        private const string Added = "vc_bigbones_part";
        // 1.5x in 0.3.157; 2.2x that again makes the blade a little more than twice as large.
        private const float SwordScale = 3.3f;
        private readonly HashSet<ItemDrop.ItemData> tuned = new HashSet<ItemDrop.ItemData>();
        private float next;
        private bool dressed;
        private Renderer crownDrawn;

        // The highest point of the worn crown, or lowest possible when none is drawn.
        internal float CrownTop => crownDrawn != null ? crownDrawn.bounds.max.y : float.MinValue;

        private void Start()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return;
            }

            try
            {
                Dress();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Valheim Classes could not dress Big Bones: " + e);
            }
        }

        private void Dress()
        {
            if (dressed)
            {
                return;
            }

            dressed = true;
            RoyalTrumpet.PlayIfNew(this);
            WearArmor("ArmorIronChest");
            WearArmor("ArmorIronLegs");
            Crown();
        }

        private SkinnedMeshRenderer Body()
        {
            SkinnedMeshRenderer[] all = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (SkinnedMeshRenderer r in all)
            {
                if (r != null && r.name == "Skeleton")
                {
                    return r;
                }
            }

            return all.Length > 0 ? all[0] : null;
        }

        private Transform FindBone(string name)
        {
            Transform[] all = GetComponentsInChildren<Transform>(true);
            foreach (Transform t in all)
            {
                if (t.name == name)
                {
                    return t;
                }
            }

            return null;
        }

        // The iron armor is skinned to the player rig, whose bones share the skeleton's names, so it is rebound bone for bone.
        private void WearArmor(string item)
        {
            GameObject prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(item) : null;
            if (prefab == null)
            {
                return;
            }

            SkinnedMeshRenderer body = Body();
            foreach (SkinnedMeshRenderer source in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (source.sharedMesh == null || source.bones == null || source.bones.Length == 0)
                {
                    continue;
                }

                Transform[] bones = new Transform[source.bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    string name = source.bones[i] != null ? source.bones[i].name : string.Empty;
                    Transform bone = FindBone(name);
                    bones[i] = bone != null ? bone : transform;
                }

                GameObject piece = new GameObject(Added);
                piece.layer = gameObject.layer;
                piece.transform.SetParent(body != null ? body.transform : transform, false);
                SkinnedMeshRenderer added = piece.AddComponent<SkinnedMeshRenderer>();
                added.sharedMesh = source.sharedMesh;
                added.sharedMaterials = source.sharedMaterials;
                added.bones = bones;
                added.rootBone = body != null && body.rootBone != null ? body.rootBone : bones[0];
                added.localBounds = new Bounds(new Vector3(0f, 1f, 0f), new Vector3(4f, 4f, 4f));
                added.updateWhenOffscreen = true;
                return;
            }
        }

        private static Material gold;

        private static Material Gold(Material basis)
        {
            if (gold != null)
            {
                return gold;
            }

            gold = basis != null ? new Material(basis) : new Material(Shader.Find("Standard"));
            gold.name = "vc_bigbones_gold";
            if (gold.HasProperty("_Color"))
            {
                gold.color = new Color(1f, 0.78f, 0.25f, 1f);
            }

            gold.mainTexture = Texture2D.whiteTexture;
            if (gold.HasProperty("_Metalness"))
            {
                gold.SetFloat("_Metalness", 0.85f);
            }

            if (gold.HasProperty("_Metallic"))
            {
                gold.SetFloat("_Metallic", 0.85f);
            }

            if (gold.HasProperty("_Glossiness"))
            {
                gold.SetFloat("_Glossiness", 0.72f);
            }

            return gold;
        }

        private static readonly Material[] gems = new Material[3];
        private static readonly Color[] GemColors =
        {
            new Color(0.72f, 0.04f, 0.10f, 1f),
            new Color(0.08f, 0.18f, 0.80f, 1f),
            new Color(0.04f, 0.55f, 0.22f, 1f),
        };

        // Glossy colored stones: low metalness, high gloss, and a faint emissive tint so the facets catch the eye.
        private static Material Gem(Material basis, int kind)
        {
            if (gems[kind] != null)
            {
                return gems[kind];
            }

            Material made = basis != null ? new Material(basis) : new Material(Shader.Find("Standard"));
            made.name = "vc_bigbones_gem" + kind;
            Color c = GemColors[kind];
            if (made.HasProperty("_Color"))
            {
                made.color = c;
            }

            made.mainTexture = Texture2D.whiteTexture;
            if (made.HasProperty("_Metalness"))
            {
                made.SetFloat("_Metalness", 0.1f);
            }

            if (made.HasProperty("_Metallic"))
            {
                made.SetFloat("_Metallic", 0.1f);
            }

            if (made.HasProperty("_Glossiness"))
            {
                made.SetFloat("_Glossiness", 0.95f);
            }

            if (made.HasProperty("_EmissionColor"))
            {
                made.EnableKeyword("_EMISSION");
                made.SetColor("_EmissionColor", c * 0.45f);
            }

            gems[kind] = made;
            return made;
        }

        private void Crown()
        {
            Transform head = FindBone("Helmet_attach");
            if (head == null)
            {
                head = FindBone("Head");
            }

            if (head == null)
            {
                return;
            }

            SkinnedMeshRenderer body = Body();
            Material basis = body != null ? body.sharedMaterial : null;
            GameObject crown = new GameObject(Added);
            crown.layer = gameObject.layer;
            crown.transform.SetParent(head, false);
            // Helmet_attach sits below the top of the skull; its local axes follow the head bone.
            // Stand the crown upright in the world, lowered a little from the old 0.1 offset so the band rests snug
            // on the upper skull and brow instead of floating slightly high.
            crown.transform.rotation = Quaternion.identity;
            float bodyScale = Mathf.Abs(transform.lossyScale.x);
            crown.transform.position = head.position + (Vector3.up * (0.065f * transform.lossyScale.y));
            // The skeleton's Helmet_attach hangs under an Armature scaled 100x (the player's cancels that with 0.01),
            // so a crown left at local scale 1 comes out about a hundred times too large.
            // Size it in world units instead: the crown mesh is about as wide as an iron helmet (0.21 m),
            // and it grows with Big Bones' own body scale so it sits on his doubled skull.
            float bone = Mathf.Abs(head.lossyScale.x);
            crown.transform.localScale = Vector3.one * (bone > 0.0001f ? bodyScale / bone : 1f);

            crown.AddComponent<MeshFilter>().sharedMesh = CrownMesh();
            MeshRenderer renderer = crown.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { Gold(basis), Gem(basis, 0), Gem(basis, 1), Gem(basis, 2) };
            crownDrawn = renderer;
        }

        // The same crown on its own, for the ash Cremation leaves behind.
        internal static GameObject LooseCrown(float scale)
        {
            GameObject crown = new GameObject(Added);
            crown.transform.localScale = Vector3.one * scale;
            crown.AddComponent<MeshFilter>().sharedMesh = CrownMesh();
            // Take the skeleton's own material as the base, as the worn crown does.
            GameObject skeleton = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(PetService.TinyPrefab) : null;
            SkinnedMeshRenderer body = skeleton != null ? skeleton.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            Material basis = body != null ? body.sharedMaterial : null;
            crown.AddComponent<MeshRenderer>().sharedMaterials = new[] { Gold(basis), Gem(basis, 0), Gem(basis, 1), Gem(basis, 2) };
            return crown;
        }

        private static Mesh crownMesh;

        private const int CrownSides = 48;
        private const float BandRadius = 0.105f;
        private const int SpireCount = 5;

        private static Mesh CrownMesh()
        {
            if (crownMesh != null)
            {
                return crownMesh;
            }

            List<Vector3> v = new List<Vector3>();
            List<int>[] sub = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };

            Band(v, sub[0]);
            for (int k = 0; k < SpireCount; k++)
            {
                // The front spire faces +Z, the skeleton's face.
                float a = (Mathf.PI * 0.5f) + (k * Mathf.PI * 2f / SpireCount);
                bool front = k == 0;
                Spire(v, sub[0], a, front ? 0.125f : 0.095f, front ? 1.15f : 1f);
            }

            // Gems around the band, alternating ruby, sapphire, and emerald, with a larger ruby centerpiece on the front.
            const int gemCount = 10;
            for (int g = 0; g < gemCount; g++)
            {
                float a = (Mathf.PI * 0.5f) + ((g + 0.5f) * Mathf.PI * 2f / gemCount);
                int kind = g % 3;
                Stone(v, sub[0], sub[kind + 1], a, 0.027f, 0.013f, 0.019f);
            }

            Stone(v, sub[0], sub[1], Mathf.PI * 0.5f, 0.027f, 0.019f, 0.027f);

            Mesh mesh = new Mesh();
            mesh.name = Added;
            mesh.SetVertices(v);
            mesh.subMeshCount = 4;
            for (int i = 0; i < 4; i++)
            {
                mesh.SetTriangles(sub[i], i);
            }

            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            crownMesh = mesh;
            return mesh;
        }

        // A solid circlet: thick outer and inner walls, a closed top and bottom, and raised beveled rims
        // around the upper and lower edges, revolved around the vertical axis.
        private static void Band(List<Vector3> v, List<int> t)
        {
            float r = BandRadius;
            // Cross-section (radius offset from r, height), traced around the outside.
            Vector2[] profile =
            {
                new Vector2(0.004f, 0.000f),
                new Vector2(0.013f, 0.004f),
                new Vector2(0.013f, 0.011f),
                new Vector2(0.006f, 0.015f),
                new Vector2(0.006f, 0.040f),
                new Vector2(0.013f, 0.044f),
                new Vector2(0.013f, 0.051f),
                new Vector2(0.004f, 0.055f),
                new Vector2(-0.014f, 0.055f),
                new Vector2(-0.014f, 0.000f),
            };

            int n = profile.Length;
            int start = v.Count;
            for (int s = 0; s <= CrownSides; s++)
            {
                float a = s / (float)CrownSides * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                for (int p = 0; p < n; p++)
                {
                    v.Add((dir * (r + profile[p].x)) + (Vector3.up * profile[p].y));
                }
            }

            for (int s = 0; s < CrownSides; s++)
            {
                for (int p = 0; p < n; p++)
                {
                    int q = (p + 1) % n;
                    int a = start + (s * n) + p;
                    int b = start + ((s + 1) * n) + p;
                    int c = start + ((s + 1) * n) + q;
                    int d = start + (s * n) + q;
                    Quad(t, a, b, c, d);
                }
            }
        }

        // A sculpted royal spire: a pointed fleur-de-lis plate with two side lobes and a stem, given real thickness,
        // standing on the band, with a small golden orb finial at its tip.
        private static void Spire(List<Vector3> v, List<int> t, float angle, float height, float width)
        {
            Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 tangent = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            Vector3 origin = radial * (BandRadius + 0.002f);
            float baseY = 0.05f;

            // Outline in (across, up) units of the spire, traced counter-clockwise from the bottom left.
            Vector2[] shape =
            {
                new Vector2(-0.020f, 0.000f),
                new Vector2(0.020f, 0.000f),
                new Vector2(0.020f, 0.018f),
                new Vector2(0.034f, 0.022f),
                new Vector2(0.044f, 0.036f),
                new Vector2(0.040f, 0.052f),
                new Vector2(0.026f, 0.058f),
                new Vector2(0.016f, 0.050f),
                new Vector2(0.014f, 0.062f),
                new Vector2(0.000f, 0.100f),
                new Vector2(-0.014f, 0.062f),
                new Vector2(-0.016f, 0.050f),
                new Vector2(-0.026f, 0.058f),
                new Vector2(-0.040f, 0.052f),
                new Vector2(-0.044f, 0.036f),
                new Vector2(-0.034f, 0.022f),
                new Vector2(-0.020f, 0.018f),
            };

            int n = shape.Length;
            float half = 0.006f;
            int front = v.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = origin + (tangent * (shape[i].x * width)) + (Vector3.up * (baseY + (shape[i].y * height / 0.1f)));
                v.Add(p + (radial * half));
            }

            int back = v.Count;
            for (int i = 0; i < n; i++)
            {
                v.Add(v[front + i] - (radial * (half * 2f)));
            }

            // Fan triangulation from the stem center works because the outline is star-shaped around it.
            Vector3 mid = origin + (Vector3.up * (baseY + (0.035f * height / 0.1f)));
            int cf = v.Count;
            v.Add(mid + (radial * half));
            int cb = v.Count;
            v.Add(mid - (radial * half));
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Tri(t, cf, front + i, front + j);
                Tri(t, cb, back + j, back + i);
                Quad(t, front + i, back + i, back + j, front + j);
            }

            float tipY = baseY + height;
            Orb(v, t, origin + (Vector3.up * (tipY + 0.009f)), 0.010f * width);
        }

        private static void Orb(List<Vector3> v, List<int> t, Vector3 center, float radius)
        {
            const int rings = 6;
            const int segs = 10;
            int start = v.Count;
            for (int y = 0; y <= rings; y++)
            {
                float phi = y / (float)rings * Mathf.PI;
                for (int x = 0; x <= segs; x++)
                {
                    float th = x / (float)segs * Mathf.PI * 2f;
                    v.Add(center + (new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th)) * radius));
                }
            }

            for (int y = 0; y < rings; y++)
            {
                for (int x = 0; x < segs; x++)
                {
                    int a = start + (y * (segs + 1)) + x;
                    int b = a + segs + 1;
                    Quad(t, a, a + 1, b + 1, b);
                }
            }
        }

        // A faceted gem in a raised golden bezel, set into the outer face of the band and facing outward.
        private static void Stone(List<Vector3> v, List<int> goldTris, List<int> gemTris, float angle, float y, float radius, float depth)
        {
            Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 tangent = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            Vector3 up = Vector3.up;
            Vector3 face = (radial * (BandRadius + 0.006f)) + (up * y);
            const int segs = 8;

            // Bezel: a gold collar from inside the band wall out past the band, with a rim lip.
            float bezelOuter = radius * 1.35f;
            float bezelInner = radius * 1.05f;
            float lip = depth * 0.45f;
            int b0 = v.Count;
            for (int s = 0; s <= segs; s++)
            {
                float th = s / (float)segs * Mathf.PI * 2f;
                Vector3 ring = (tangent * Mathf.Cos(th)) + (up * Mathf.Sin(th));
                v.Add(face - (radial * 0.006f) + (ring * bezelOuter));
                v.Add(face + (radial * lip) + (ring * bezelOuter));
                v.Add(face + (radial * lip) + (ring * bezelInner));
            }

            for (int s = 0; s < segs; s++)
            {
                int a = b0 + (s * 3);
                int b = a + 3;
                Quad(goldTris, a, b, b + 1, a + 1);
                Quad(goldTris, a + 1, b + 1, b + 2, a + 2);
            }

            // Gem: a brilliant cut with a flat table, a girdle, and a pavilion point, standing proud of the bezel.
            Vector3 table = face + (radial * (lip + (depth * 0.35f)));
            Vector3 girdle = face + (radial * (lip * 0.6f));
            Vector3 point = face - (radial * 0.002f);
            int gt = v.Count;
            v.Add(table);
            int gg = v.Count;
            for (int s = 0; s <= segs; s++)
            {
                float th = (s / (float)segs * Mathf.PI * 2f) + (Mathf.PI / segs);
                v.Add(girdle + (((tangent * Mathf.Cos(th)) + (up * Mathf.Sin(th))) * radius));
            }

            int gp = v.Count;
            v.Add(point);
            for (int s = 0; s < segs; s++)
            {
                Tri(gemTris, gt, gg + s, gg + s + 1);
                Tri(gemTris, gp, gg + s + 1, gg + s);
            }

            // Table cap so the top facet reads flat.
            int tc = v.Count;
            float tableR = radius * 0.55f;
            for (int s = 0; s <= segs; s++)
            {
                float th = (s / (float)segs * Mathf.PI * 2f) + (Mathf.PI / segs);
                v.Add(table + (((tangent * Mathf.Cos(th)) + (up * Mathf.Sin(th))) * tableR));
            }

            for (int s = 0; s < segs; s++)
            {
                Tri(gemTris, gt, tc + s, tc + s + 1);
            }
        }

        private static void Tri(List<int> t, int a, int b, int c)
        {
            t.Add(a); t.Add(b); t.Add(c);
            t.Add(a); t.Add(c); t.Add(b);
        }

        private static void Quad(List<int> t, int a, int b, int c, int d)
        {
            t.Add(a); t.Add(b); t.Add(c);
            t.Add(a); t.Add(c); t.Add(d);
            t.Add(a); t.Add(c); t.Add(b);
            t.Add(a); t.Add(d); t.Add(c);
        }

        private void Update()
        {
            if (Time.time < next)
            {
                return;
            }

            next = Time.time + 0.5f;
            GrowSword();
            TuneAttacks();
        }

        // The held sword is drawn under the right hand attach point. It grows past the body's own doubling.
        private void GrowSword()
        {
            Transform hand = FindBone("RightHand_Attach");
            if (hand == null)
            {
                return;
            }

            for (int i = 0; i < hand.childCount; i++)
            {
                Transform child = hand.GetChild(i);
                if (child.name.StartsWith(Added))
                {
                    continue;
                }

                if (child.GetComponent<BigBonesSword>() == null)
                {
                    child.gameObject.AddComponent<BigBonesSword>();
                    child.localScale = child.localScale * SwordScale;
                }
            }
        }

        // A longer, wider swing that also sweeps low, so small creatures on the ground are still caught,
        // and that does not stop on the ground.
        private void TuneAttacks()
        {
            Humanoid human = GetComponent<Humanoid>();
            Inventory inventory = human != null ? human.GetInventory() : null;
            if (inventory == null)
            {
                return;
            }

            foreach (ItemDrop.ItemData item in inventory.GetAllItems())
            {
                if (item == null || item.m_shared == null || item.m_shared.m_attack == null || !tuned.Add(item))
                {
                    continue;
                }

                ItemDrop.ItemData.SharedData shared = item.m_shared;
                shared.m_attack = Reach(shared.m_attack);
                if (shared.m_secondaryAttack != null && !string.IsNullOrEmpty(shared.m_secondaryAttack.m_attackAnimation))
                {
                    shared.m_secondaryAttack = Reach(shared.m_secondaryAttack);
                }
            }
        }

        // Scaled with the larger blade: longer reach, a wider swing, and deeper low sweeps. The arc stays under 180
        // degrees, because the game only throws away hits behind the attacker below that.
        private static Attack Reach(Attack attack)
        {
            Attack copy = attack.Clone();
            copy.m_attackRange = Mathf.Max(attack.m_attackRange * 4.4f, 7.9f);
            copy.m_attackRayWidth = Mathf.Max(attack.m_attackRayWidth * 5.5f, 3.3f);
            copy.m_attackHeight = 2f;
            copy.m_attackHeightChar1 = -1.3f;
            copy.m_attackHeightChar2 = 1.5f;
            copy.m_attackRayWidthCharExtra = 0.66f;
            copy.m_attackAngle = 150f;
            copy.m_hitTerrain = false;
            copy.m_lowerDamagePerHit = false;
            return copy;
        }
    }

    /// <summary>Marks a sword visual that Big Bones has already enlarged.</summary>
    public sealed class BigBonesSword : MonoBehaviour
    {
    }
}
