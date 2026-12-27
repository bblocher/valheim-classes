using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Shows briars wrapped around every character carrying Druid Thorns.
    /// The client that holds the Thorns status keeps its end time on the character's network record, so every nearby client sees the same wrap.
    /// </summary>
    internal static class ThornsWrap
    {
        private const string UntilKey = "vc_thorns_until";
        private const string FlashKey = "vc_thorns_flash";
        private const string Rpc = "VC_ThornsWrap";
        private const float ScanGap = 0.2f;
        private const float PublishGap = 1f;

        private sealed class Held
        {
            public Character Character;
            public float Left;
            public float Next;
        }

        private static readonly Dictionary<int, ThornsBriar> shown = new Dictionary<int, ThornsBriar>();
        private static readonly Dictionary<int, Held> held = new Dictionary<int, Held>();
        private static readonly List<int> gone = new List<int>();
        private static ZRoutedRpc listening;
        private static float nextScan;

        /// <summary>
        /// Registers the message that asks a character's owner to record its Thorns, once for each world joined.
        /// </summary>
        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, float, float>(Rpc, OnWrap);
        }

        /// <summary>
        /// Notes that this character carries Thorns for this much longer. Called on the client that holds the status.
        /// </summary>
        /// <param name="character">The character with Thorns.</param>
        /// <param name="secondsLeft">Seconds until Thorns ends.</param>
        internal static void Hold(Character character, float secondsLeft)
        {
            if (character == null)
            {
                return;
            }

            int id = character.GetInstanceID();
            Held entry;
            if (!held.TryGetValue(id, out entry))
            {
                entry = new Held { Character = character };
                held[id] = entry;
            }

            entry.Character = character;
            entry.Left = secondsLeft;
            if (Time.time >= entry.Next)
            {
                entry.Next = Time.time + PublishGap;
                Publish(character, Mathf.Max(0.5f, secondsLeft), -1f);
            }
        }

        /// <summary>
        /// Notes that Thorns has ended on this character. Called on the client that held the status.
        /// </summary>
        /// <param name="character">The character whose Thorns ended.</param>
        internal static void Release(Character character)
        {
            if (character == null)
            {
                return;
            }

            if (held.Remove(character.GetInstanceID()))
            {
                Publish(character, 0f, -1f);
            }
        }

        /// <summary>
        /// Notes that Thorns just returned damage, so the briars flash.
        /// </summary>
        /// <param name="character">The character whose Thorns struck back.</param>
        internal static void Flash(Character character)
        {
            if (character == null || ZNet.instance == null)
            {
                return;
            }

            Publish(character, -1f, (float)ZNet.instance.GetTimeSeconds());
        }

        // until below zero leaves the end time alone; flash below zero leaves the flash alone.
        private static void Publish(Character character, float secondsLeft, float flash)
        {
            ZNetView view = character.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || view.GetZDO() == null || ZNet.instance == null)
            {
                return;
            }

            float until = secondsLeft < 0f ? -1f : secondsLeft <= 0f ? 0f : (float)ZNet.instance.GetTimeSeconds() + secondsLeft;
            ZDO zdo = view.GetZDO();
            if (zdo.IsOwner())
            {
                Write(zdo, until, flash);
                return;
            }

            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(zdo.GetOwner(), Rpc, zdo.m_uid, until, flash);
            }
        }

        private static void OnWrap(long sender, ZDOID id, float until, float flash)
        {
            ZDO zdo = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(id) : null;
            if (zdo != null && zdo.IsOwner())
            {
                Write(zdo, until, flash);
            }
        }

        private static void Write(ZDO zdo, float until, float flash)
        {
            if (until >= 0f && Mathf.Abs(zdo.GetFloat(UntilKey, 0f) - until) > 0.05f)
            {
                zdo.Set(UntilKey, until);
            }

            if (flash >= 0f)
            {
                zdo.Set(FlashKey, flash);
            }
        }

        /// <summary>
        /// Keeps the wraps of the characters this client holds published, and shows or removes briars on every loaded character. Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            if (ZNet.instance == null)
            {
                if (shown.Count > 0 || held.Count > 0)
                {
                    ClearAll();
                }

                return;
            }

            double now = ZNet.instance.GetTimeSeconds();
            gone.Clear();
            foreach (KeyValuePair<int, Held> pair in held)
            {
                Held entry = pair.Value;
                if (entry.Character == null || entry.Character.IsDead())
                {
                    gone.Add(pair.Key);
                    continue;
                }

                if (Time.time >= entry.Next)
                {
                    entry.Next = Time.time + PublishGap;
                    Publish(entry.Character, Mathf.Max(0.5f, entry.Left), -1f);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                Held entry = held[gone[i]];
                if (entry.Character != null)
                {
                    Publish(entry.Character, 0f, -1f);
                }

                held.Remove(gone[i]);
            }

            if (Time.time < nextScan)
            {
                return;
            }

            nextScan = Time.time + ScanGap;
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
                ZNetView view = character.GetComponent<ZNetView>();
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                float until = zdo == null ? 0f : zdo.GetFloat(UntilKey, 0f);
                bool wrapped = !character.IsDead() && ((until > 0f && now < until) || LocallyHeld(character, id));
                ThornsBriar briar;
                shown.TryGetValue(id, out briar);
                if (wrapped && briar == null)
                {
                    GameObject root = new GameObject("vc-thorns-wrap");
                    briar = root.AddComponent<ThornsBriar>();
                    briar.Begin(character);
                    shown[id] = briar;
                }
                else if (!wrapped && briar != null)
                {
                    if (briar != null)
                    {
                        briar.Finish();
                    }

                    shown.Remove(id);
                }
                else if (briar == null)
                {
                    shown.Remove(id);
                }

                if (wrapped && briar != null && zdo != null)
                {
                    briar.NoteFlash(zdo.GetFloat(FlashKey, 0f), now);
                }
            }

            gone.Clear();
            foreach (KeyValuePair<int, ThornsBriar> pair in shown)
            {
                if (!alive.Contains(pair.Key) || pair.Value == null)
                {
                    gone.Add(pair.Key);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                if (shown[gone[i]] != null)
                {
                    shown[gone[i]].Finish();
                }

                shown.Remove(gone[i]);
            }
        }

        // The holder sees its own briars at once, before the network record catches up.
        private static bool LocallyHeld(Character character, int id)
        {
            Held entry;
            if (held.TryGetValue(id, out entry) && entry.Character == character)
            {
                return true;
            }

            if (!(character is Player))
            {
                return false;
            }

            SEMan seman = character.GetSEMan();
            if (seman == null)
            {
                return false;
            }

            List<StatusEffect> rows = seman.GetStatusEffects();
            for (int i = 0; rows != null && i < rows.Count; i++)
            {
                ClassStatus status = rows[i] as ClassStatus;
                if (status != null && status.Thorns > 0f)
                {
                    return true;
                }
            }

            return false;
        }

        private static void ClearAll()
        {
            foreach (KeyValuePair<int, ThornsBriar> pair in shown)
            {
                if (pair.Value != null)
                {
                    Object.Destroy(pair.Value.gameObject);
                }
            }

            shown.Clear();
            held.Clear();
        }
    }

    /// <summary>
    /// The briars wrapped around one character. They follow it, grow in, breathe, flash when Thorns strikes back,
    /// and unwind before removing themselves.
    /// </summary>
    internal sealed class ThornsBriar : MonoBehaviour
    {
        private const float UnwindSeconds = 0.6f;
        private const float FlashSeconds = 0.45f;

        private static readonly Material[] materials = new Material[2];

        private Character target;
        private List<ThornsGeometry.Vine> vines;
        private readonly GroveGeometry.Sheet wood = new GroveGeometry.Sheet();
        private readonly GroveGeometry.Sheet thorns = new GroveGeometry.Sheet();
        private readonly Mesh[] meshes = new Mesh[2];
        private readonly MeshRenderer[] renderers = new MeshRenderer[2];
        private float age;
        private float ending = -1f;
        private float flashAge = 99f;
        private float lastFlash = -1f;
        private float shapeRadius;
        private float shapeHeight;
        private float nextShape;
        private Vector3 lastPoint;
        private Quaternion lastTurn = Quaternion.identity;
        private Transform hips;
        private Transform chest;
        private bool onTorso;
        private bool torsoChecked;

        /// <summary>
        /// Starts the wrap on a character.
        /// </summary>
        /// <param name="character">The character carrying Thorns.</param>
        internal void Begin(Character character)
        {
            target = character;
            lastPoint = character.transform.position;
            lastTurn = character.transform.rotation;
            for (int i = 0; i < 2; i++)
            {
                GameObject go = new GameObject(i == 0 ? "briars" : "thorns");
                go.transform.SetParent(transform, false);
                Mesh mesh = new Mesh();
                mesh.name = "vc_thorns_wrap";
                mesh.MarkDynamic();
                meshes[i] = mesh;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = Surface(i == 1);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[i] = renderer;
            }

            Shape();
            Follow();
        }

        /// <summary>
        /// Records the synced time of the latest Thorns strike, and starts a flash when it changes.
        /// </summary>
        /// <param name="flash">Network time of the latest strike, or 0 for none.</param>
        /// <param name="now">Current network time.</param>
        internal void NoteFlash(float flash, double now)
        {
            if (flash <= 0f || flash == lastFlash)
            {
                return;
            }

            bool first = lastFlash < 0f;
            lastFlash = flash;
            if (!first && now - flash < 1.5f && ending < 0f)
            {
                flashAge = 0f;
            }
        }

        /// <summary>
        /// Unwinds the briars and removes them.
        /// </summary>
        internal void Finish()
        {
            if (ending < 0f)
            {
                ending = 0f;
            }
        }

        private void Shape()
        {
            if (target == null)
            {
                return;
            }

            if (!torsoChecked)
            {
                torsoChecked = true;
                FindTorso();
            }

            CapsuleCollider capsule = target.GetCollider();
            Transform space = target.transform;
            Vector3 center;
            int direction;
            float radius;
            float height;
            if (capsule != null)
            {
                Transform ct = capsule.transform;
                center = space.InverseTransformPoint(ct.TransformPoint(capsule.center));
                Vector3 axis = capsule.direction == 0 ? ct.right : capsule.direction == 2 ? ct.forward : ct.up;
                Vector3 local = space.InverseTransformDirection(axis);
                direction = Mathf.Abs(local.x) > Mathf.Abs(local.y) && Mathf.Abs(local.x) > Mathf.Abs(local.z) ? 0 : Mathf.Abs(local.z) > Mathf.Abs(local.y) ? 2 : 1;
                Vector3 scale = ct.lossyScale;
                Vector3 own = space.lossyScale;
                float across = direction == 0 ? Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)) : direction == 2 ? Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y)) : Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                float along = direction == 0 ? Mathf.Abs(scale.x) : direction == 2 ? Mathf.Abs(scale.z) : Mathf.Abs(scale.y);
                float unit = Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(own.x), Mathf.Max(Mathf.Abs(own.y), Mathf.Abs(own.z))));
                radius = capsule.radius * across / unit;
                height = capsule.height * along / unit;
            }
            else
            {
                radius = Mathf.Max(0.2f, target.GetRadius());
                height = Mathf.Max(0.6f, target.GetHeight());
                center = Vector3.up * height * 0.5f;
                direction = 1;
            }

            shapeRadius = radius;
            shapeHeight = height;
            onTorso = hips != null && chest != null;
            if (onTorso)
            {
                // A humanoid torso is far slimmer than its capsule (a player's capsule is 0.5 m in radius), so the briars
                // are laid out in the torso's own frame: an oval a little wider side to side than front to back,
                // from the waist up to the upper chest, sized with the body.
                float unit = Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(space.lossyScale.x), Mathf.Max(Mathf.Abs(space.lossyScale.y), Mathf.Abs(space.lossyScale.z))));
                float torso = Vector3.Distance(hips.position, chest.position) / unit;
                // Shorter or taller torsos scale the oval a little.
                float fit = torso > 0.05f ? Mathf.Clamp(torso / TorsoLength, 0.8f, 1.25f) : 1f;
                float wide = TorsoHalfWidth * fit;
                float deep = TorsoHalfDepth * fit;
                // The layout spans 70% of its height, so size it to reach from the waist up past the chest toward the shoulders.
                float span = torso > 0.05f ? torso * 1.3f : TorsoLength * 1.3f;
                float tall = span / 0.7f;
                vines = ThornsGeometry.Briars(Vector3.zero, 1, wide, deep, tall, false, target.GetInstanceID());
                torsoFrom = -tall * 0.36f;
                torsoTo = tall * 0.34f;
                return;
            }

            // Creatures without a humanoid spine: hug a snugger share of the collider instead of its full width.
            float snug = radius * SnugShare;
            bool upright = direction == 1 && target is Player;
            if (target is Player)
            {
                snug = Mathf.Min(snug, TorsoHalfWidth);
            }

            vines = ThornsGeometry.Briars(center, direction, snug, snug * 0.86f, height, upright, target.GetInstanceID());
        }

        private const float SnugShare = 0.6f;
        private const float TorsoHalfWidth = 0.235f;
        private const float TorsoHalfDepth = 0.19f;
        private const float TorsoLength = 0.32f;
        private float torsoFrom;
        private float torsoTo;

        // Finds the hips and chest bones of a humanoid rig, when the character has one.
        private void FindTorso()
        {
            hips = null;
            chest = null;
            GameObject visual = target.GetVisual();
            Animator animator = visual != null ? visual.GetComponentInChildren<Animator>(true) : null;
            if (animator == null)
            {
                animator = target.GetComponentInChildren<Animator>(true);
            }

            if (animator == null || !animator.isHuman)
            {
                return;
            }

            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            chest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            if (chest == null)
            {
                chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            }

            if (chest == null)
            {
                chest = animator.GetBoneTransform(HumanBodyBones.Neck);
            }
        }

        private void Follow()
        {
            if (target != null)
            {
                lastPoint = target.transform.position;
                lastTurn = target.transform.rotation;
                Vector3 scale = target.transform.lossyScale;
                transform.localScale = scale;
            }

            if (onTorso && hips != null && chest != null && target != null)
            {
                // Ride the torso: the wrap sits between the hips and the chest and leans with the spine.
                Vector3 up = chest.position - hips.position;
                if (up.sqrMagnitude > 0.0001f)
                {
                    up.Normalize();
                    Vector3 forward = Vector3.ProjectOnPlane(target.transform.forward, up);
                    if (forward.sqrMagnitude < 0.0001f)
                    {
                        forward = Vector3.ProjectOnPlane(hips.forward, up);
                    }

                    if (forward.sqrMagnitude > 0.0001f)
                    {
                        Quaternion turn = Quaternion.LookRotation(forward.normalized, up);
                        Vector3 middle = Vector3.Lerp(hips.position, chest.position, 0.5f);
                        // The layout is centered on its own middle, so shift it to sit between waist and upper chest.
                        float middleAlong = (torsoFrom + torsoTo) * 0.5f;
                        float unit = Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(target.transform.lossyScale.x), Mathf.Max(Mathf.Abs(target.transform.lossyScale.y), Mathf.Abs(target.transform.lossyScale.z))));
                        transform.localScale = target.transform.lossyScale;
                        transform.SetPositionAndRotation(middle - (up * middleAlong * unit), turn);
                        return;
                    }
                }
            }

            transform.SetPositionAndRotation(lastPoint, lastTurn);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            flashAge += dt;
            if (target == null || target.IsDead())
            {
                Finish();
            }

            if (ending >= 0f)
            {
                ending += dt;
                if (ending >= UnwindSeconds)
                {
                    Destroy(gameObject);
                    return;
                }
            }

            Follow();
            nextShape -= dt;
            if (target != null && nextShape <= 0f)
            {
                nextShape = 0.5f;
                CapsuleCollider capsule = target.GetCollider();
                if (capsule != null && (Mathf.Abs(capsule.radius - shapeRadius) > shapeRadius * 0.08f || Mathf.Abs(capsule.height - shapeHeight) > shapeHeight * 0.08f))
                {
                    Shape();
                }
            }

            if (vines == null)
            {
                return;
            }

            float unwind = ending < 0f ? 0f : Mathf.Clamp01(ending / UnwindSeconds);
            float flash = flashAge < FlashSeconds ? 1f - (flashAge / FlashSeconds) : 0f;
            flash *= flash;
            ThornsGeometry.Build(vines, age, unwind, flash, wood, thorns);
            Fill(meshes[0], wood);
            Fill(meshes[1], thorns);
        }

        private static void Fill(Mesh mesh, GroveGeometry.Sheet sheet)
        {
            mesh.Clear();
            mesh.SetVertices(sheet.Points);
            mesh.SetNormals(sheet.Normals);
            mesh.SetUVs(0, sheet.Uv);
            mesh.SetTriangles(sheet.Triangles, 0);
            mesh.RecalculateBounds();
        }

        private static Material Surface(bool thorn)
        {
            int kind = thorn ? 1 : 0;
            if (materials[kind] != null)
            {
                return materials[kind];
            }

            Texture2D texture = new Texture2D(64, 64, TextureFormat.RGBA32, true);
            texture.wrapMode = TextureWrapMode.Repeat;
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    Vector3 c = ThornsGeometry.Paint(thorn, x / 64f, y / 64f);
                    texture.SetPixel(x, y, new Color(c.x, c.y, c.z, 1f));
                }
            }

            texture.Apply();
            Material basis = null;
            GameObject wolf = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Wolf") : null;
            SkinnedMeshRenderer skin = wolf != null ? wolf.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            if (skin != null)
            {
                basis = skin.sharedMaterial;
            }

            Material material = basis != null ? new Material(basis) : new Material(Shader.Find("Sprites/Default"));
            material.name = "vc_thorns_wrap";
            material.mainTexture = texture;
            if (material.HasProperty("_Color"))
            {
                material.color = Color.white;
            }

            if (material.HasProperty("_BumpMap"))
            {
                material.SetTexture("_BumpMap", null);
            }

            if (material.HasProperty("_MetallicGlossMap"))
            {
                material.SetTexture("_MetallicGlossMap", null);
            }

            if (material.HasProperty("_Glossiness"))
            {
                material.SetFloat("_Glossiness", thorn ? 0.35f : 0.12f);
            }

            if (material.HasProperty("_EmissionMap"))
            {
                material.SetTexture("_EmissionMap", null);
            }

            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", thorn ? new Color(0.08f, 0.12f, 0.03f) : new Color(0.015f, 0.03f, 0.008f));
                material.EnableKeyword("_EMISSION");
            }

            materials[kind] = material;
            return material;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < 2; i++)
            {
                if (meshes[i] != null)
                {
                    Destroy(meshes[i]);
                }
            }
        }
    }
}
