using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Dresses Big Bones on every client that draws him: iron plate armor rebound to his own bones so it moves with him,
    /// a golden crown on top of his skull, and a sword half again as large as the doubled skeleton sword.
    /// </summary>
    public sealed class BigBonesDress : MonoBehaviour
    {
        private const string Added = "vc_bigbones_part";
        private const float SwordScale = 1.5f;
        private readonly HashSet<ItemDrop.ItemData> tuned = new HashSet<ItemDrop.ItemData>();
        private float next;
        private bool dressed;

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
                gold.SetFloat("_Metalness", 0.8f);
            }

            if (gold.HasProperty("_Glossiness"))
            {
                gold.SetFloat("_Glossiness", 0.6f);
            }

            return gold;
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
            // Helmet_attach sits at the top of the skull; its local axes follow the head bone.
            // Stand the crown upright in the world, resting on the top of the skull.
            crown.transform.rotation = Quaternion.identity;
            crown.transform.position = head.position + (Vector3.up * (0.1f * transform.lossyScale.y));
            // The skeleton's Helmet_attach hangs under an Armature scaled 100x (the player's cancels that with 0.01),
            // so a crown left at local scale 1 comes out about a hundred times too large.
            // Size it in world units instead: the crown mesh is about as wide as an iron helmet (0.21 m),
            // and it grows with Big Bones' own body scale so it sits on his doubled skull.
            float bone = Mathf.Abs(head.lossyScale.x);
            float bodyScale = Mathf.Abs(transform.lossyScale.x);
            crown.transform.localScale = Vector3.one * (bone > 0.0001f ? bodyScale / bone : 1f);

            Mesh mesh = CrownMesh();
            crown.AddComponent<MeshFilter>().sharedMesh = mesh;
            crown.AddComponent<MeshRenderer>().sharedMaterial = Gold(basis);
        }

        // A band with five points, built in the head's local space and turned upright below.
        private static Mesh crownMesh;

        private static Mesh CrownMesh()
        {
            if (crownMesh != null)
            {
                return crownMesh;
            }

            List<Vector3> v = new List<Vector3>();
            List<int> t = new List<int>();
            const int sides = 24;
            float radius = 0.105f;
            float band = 0.045f;
            float point = 0.075f;
            for (int s = 0; s <= sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f;
                float spike = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(a * 5f)), 3f) * point;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(dir * radius);
                v.Add((dir * radius) + (Vector3.up * (band + spike)));
                v.Add(dir * (radius - 0.012f));
                v.Add((dir * (radius - 0.012f)) + (Vector3.up * (band + spike)));
            }

            for (int s = 0; s < sides; s++)
            {
                int a = s * 4;
                int b = a + 4;
                Quad(t, a, b, b + 1, a + 1);
                Quad(t, a + 3, b + 3, b + 2, a + 2);
                Quad(t, a + 1, b + 1, b + 3, a + 3);
                Quad(t, a + 2, b + 2, b, a);
            }

            Mesh mesh = new Mesh();
            mesh.name = Added;
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            crownMesh = mesh;
            return mesh;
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
                shared.m_aiAttackRange = Mathf.Max(shared.m_aiAttackRange, 3.2f);
                shared.m_attack = Reach(shared.m_attack);
                if (shared.m_secondaryAttack != null && !string.IsNullOrEmpty(shared.m_secondaryAttack.m_attackAnimation))
                {
                    shared.m_secondaryAttack = Reach(shared.m_secondaryAttack);
                }
            }
        }

        private static Attack Reach(Attack attack)
        {
            Attack copy = attack.Clone();
            copy.m_attackRange = Mathf.Max(attack.m_attackRange * 2f, 3.6f);
            copy.m_attackRayWidth = Mathf.Max(attack.m_attackRayWidth * 2.5f, 1.5f);
            copy.m_attackHeight = 0.9f;
            copy.m_attackHeightChar1 = -0.6f;
            copy.m_attackHeightChar2 = 0.7f;
            copy.m_attackRayWidthCharExtra = 0.3f;
            copy.m_attackAngle = Mathf.Max(attack.m_attackAngle, 120f);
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
