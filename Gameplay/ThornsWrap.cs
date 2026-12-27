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
        private ShapeBody form;
        private Transform formMesh;
        private Transform formRear;
        private Transform formFront;
        private Renderer formRenderer;
        private float formScale;
        private float formDrop;
        private int posedFrame = -1;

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
            // Posed again just before each frame is drawn, after every animation and body tweak has moved the bones.
            Camera.onPreCull += PoseForCamera;
        }

        private void PoseForCamera(Camera camera)
        {
            if (posedFrame == Time.frameCount)
            {
                return;
            }

            posedFrame = Time.frameCount;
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

            form = ShapeBody.On(target);
            formMesh = form != null ? form.FormMesh : null;
            formRear = null;
            formFront = null;
            formRenderer = null;
            onTorso = false;
            torsoShift = 0f;
            if (formMesh != null && ShapeForm())
            {
                return;
            }

            // A form's own mesh could not be measured: fall back to the collider, never the hidden body's bones.
            if (formMesh != null)
            {
                hips = null;
                chest = null;
                torsoChecked = false;
            }
            else if (!torsoChecked || hips == null)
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
                // from just above the waist up to the upper chest, hugging the body.
                float unit = Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(space.lossyScale.x), Mathf.Max(Mathf.Abs(space.lossyScale.y), Mathf.Abs(space.lossyScale.z))));
                float torso = Vector3.Distance(hips.position, chest.position) / unit;
                // Shorter or taller torsos scale the oval a little.
                // Never grow the oval past its base size: a player's hips-to-chest line is about 0.54 m, which used to push the fit to 1.25 and float the vines off the body.
                float fit = torso > 0.05f ? Mathf.Clamp(torso / TorsoLength, 0.8f, 1f) : 1f;
                float wide = TorsoHalfWidth * fit;
                float deep = TorsoHalfDepth * fit;
                // The layout spans 70% of its height, so size it to reach from just above the waist up to the upper chest, clear of the shoulders.
                float reach = torso > 0.05f ? torso : TorsoLength;
                float tall = reach * TorsoBand / 0.7f;
                // Vine thickness stays as it was before the wrap was pulled in: scaled from the earlier, wider oval.
                float girthBasis = TorsoGirthBasis * (torso > 0.05f ? Mathf.Clamp(torso / TorsoLength, 0.8f, 1.25f) : 1f);
                vines = ThornsGeometry.Briars(Vector3.zero, 1, wide, deep, tall, false, target.GetInstanceID(), girthBasis);
                torsoFrom = -tall * 0.36f;
                torsoTo = tall * 0.34f;
                // Just above the waist to the upper chest sits a little above the middle of the hips-to-upper-chest line.
                torsoShift = reach * TorsoBandDrop;
                return;
            }

            // Creatures without a humanoid spine: hug a tight share of the collider instead of its full width.
            float snug = radius * SnugShare;
            bool upright = direction == 1 && target is Player;
            if (target is Player)
            {
                snug = Mathf.Min(snug, TorsoHalfWidth);
            }

            if (!upright)
            {
                // Other creatures: shorten the wrap onto the middle of the body, clear of the shoulders, neck, and leg joints.
                height *= CreatureBand;
            }

            // Keep the vine thickness of the earlier, looser wrap.
            float loose = radius * LooseShare;
            if (target is Player)
            {
                loose = Mathf.Min(loose, TorsoGirthWidth);
            }

            vines = ThornsGeometry.Briars(center, direction, snug, snug * 0.86f, height, upright, target.GetInstanceID(), loose * 0.86f);
        }

        // The torso of one animal form, measured from the creature's mesh in the mesh's own units:
        // the bones at the rear and front of the trunk, half its width and depth, and how far its middle hangs below the spine.
        private struct Trunk
        {
            public readonly string Rear;
            public readonly string Front;
            public readonly float HalfWidth;
            public readonly float HalfDepth;
            public readonly float Drop;

            public Trunk(string rear, string front, float halfWidth, float halfDepth, float drop)
            {
                Rear = rear;
                Front = front;
                HalfWidth = halfWidth;
                HalfDepth = halfDepth;
                Drop = drop;
            }
        }

        private static readonly Dictionary<string, Trunk> trunks = new Dictionary<string, Trunk>
        {
            { "wolf", new Trunk("Pelvis", "Spine2", 0.2f, 0.26f, 0.07f) },
            { "bear", new Trunk("Hip", "Chest", 0.71f, 0.84f, 0.27f) },
            { "lox", new Trunk("Hip", "Spine2", 0.98f, 1.27f, 0.22f) },
            { "avatar", new Trunk("Pelvis", "Spine2", 0.52f, 0.62f, 0.25f) },
            { "drake", new Trunk("Spine1", "Neck1", 0.17f, 0.15f, 0.03f) }
        };

        // Fits the briars to the worn animal form: along its spine bones when it has them, otherwise around its drawn mesh.
        private bool ShapeForm()
        {
            formScale = Mathf.Abs(formMesh.lossyScale.x);
            shapeRadius = 0f;
            shapeHeight = 0f;
            Trunk trunk;
            if (trunks.TryGetValue(form.FormId, out trunk))
            {
                Transform[] bones = formMesh.GetComponentsInChildren<Transform>();
                for (int i = 0; i < bones.Length; i++)
                {
                    if (formRear == null && bones[i].name == trunk.Rear)
                    {
                        formRear = bones[i];
                    }

                    if (formFront == null && bones[i].name == trunk.Front)
                    {
                        formFront = bones[i];
                    }
                }

                if (formRear != null && formFront != null)
                {
                    float length = Vector3.Distance(formRear.position, formFront.position);
                    formDrop = trunk.Drop * formScale;
                    LayOut(trunk.HalfWidth * formScale * TrunkSnug, trunk.HalfDepth * formScale * TrunkSnug, length * TrunkBand);
                    // Sit the wrap on the midsection, shifted a little forward toward the chest and ribcage.
                    torsoShift = length * TrunkBandDrop;
                    return true;
                }

                formRear = null;
                formFront = null;
            }

            // The fish has no bones: wrap the middle of its mesh along its longest side.
            formRenderer = formMesh.GetComponentInChildren<Renderer>();
            Vector3 center;
            Vector3 along;
            Vector3 deep;
            float wide;
            if (!MeshFrame(out center, out along, out deep, out wide))
            {
                formRenderer = null;
                return false;
            }

            formDrop = 0f;
            LayOut(wide * TrunkSnug, deep.magnitude * TrunkSnug, along.magnitude * MeshBand);
            torsoShift = 0f;
            return true;
        }

        // Center, half-length, half-depth, and half-width of the form's first mesh, in world space.
        private bool MeshFrame(out Vector3 center, out Vector3 along, out Vector3 deep, out float wide)
        {
            center = Vector3.zero;
            along = Vector3.zero;
            deep = Vector3.zero;
            wide = 0f;
            if (formRenderer == null)
            {
                return false;
            }

            Bounds bounds;
            SkinnedMeshRenderer skin = formRenderer as SkinnedMeshRenderer;
            if (skin != null)
            {
                bounds = skin.localBounds;
            }
            else
            {
                MeshFilter filter = formRenderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                {
                    return false;
                }

                bounds = filter.sharedMesh.bounds;
            }

            Transform space = skin != null && skin.rootBone != null ? skin.rootBone : formRenderer.transform;
            center = space.TransformPoint(bounds.center);
            Vector3 x = space.TransformVector(new Vector3(bounds.extents.x, 0f, 0f));
            Vector3 y = space.TransformVector(new Vector3(0f, bounds.extents.y, 0f));
            Vector3 z = space.TransformVector(new Vector3(0f, 0f, bounds.extents.z));
            // Longest side is the body axis; of the other two, the more upright one is its depth.
            Vector3 one;
            Vector3 two;
            if (x.sqrMagnitude >= y.sqrMagnitude && x.sqrMagnitude >= z.sqrMagnitude)
            {
                along = x;
                one = y;
                two = z;
            }
            else if (y.sqrMagnitude >= z.sqrMagnitude)
            {
                along = y;
                one = x;
                two = z;
            }
            else
            {
                along = z;
                one = x;
                two = y;
            }

            bool firstUp = Mathf.Abs(one.normalized.y) >= Mathf.Abs(two.normalized.y);
            deep = firstUp ? one : two;
            wide = (firstUp ? two : one).magnitude;
            return along.sqrMagnitude > 0.0001f;
        }

        // Lays the briars out as an oval sleeve of this length, centered on the body axis.
        private void LayOut(float wide, float deep, float length)
        {
            torsoShift = 0f;
            // The layout spans 70% of its height.
            float tall = length / 0.7f;
            // Vine thickness follows the earlier, looser oval.
            vines = ThornsGeometry.Briars(Vector3.zero, 1, wide, deep, tall, false, target.GetInstanceID(), Mathf.Min(wide, deep) / TrunkSnug);
            torsoFrom = -tall * 0.36f;
            torsoTo = tall * 0.34f;
        }

        // Places the briars on the animal form's trunk for this frame.
        private bool FollowForm()
        {
            Vector3 middle;
            Vector3 up;
            Vector3 back;
            if (formRear != null && formFront != null)
            {
                up = (formFront.position - formRear.position).normalized;
                // The body's own right side never lines up with the spine, so it gives a steady top of the back.
                back = Vector3.Cross(up, formMesh.right);
                if (back.sqrMagnitude < 0.0001f)
                {
                    back = Vector3.ProjectOnPlane(formMesh.up, up);
                }

                back.Normalize();
                middle = Vector3.Lerp(formRear.position, formFront.position, 0.5f) - (back * formDrop);
            }
            else
            {
                Vector3 along;
                Vector3 deep;
                float wide;
                if (!MeshFrame(out middle, out along, out deep, out wide))
                {
                    return false;
                }

                up = along.normalized;
                back = Vector3.ProjectOnPlane(deep, up).normalized;
            }

            if (up.sqrMagnitude < 0.5f || back.sqrMagnitude < 0.5f)
            {
                return false;
            }

            Quaternion turn = Quaternion.LookRotation(back, up);
            transform.localScale = Vector3.one;
            transform.SetPositionAndRotation(middle - (up * (((torsoFrom + torsoTo) * 0.5f) + torsoShift)), turn);
            return true;
        }

        // True when the character has shifted into or out of a form, or the form has been resized.
        private bool FormChanged()
        {
            ShapeBody now = ShapeBody.On(target);
            if (!ReferenceEquals(now, form))
            {
                return true;
            }

            return formMesh != null && Mathf.Abs(Mathf.Abs(formMesh.lossyScale.x) - formScale) > formScale * 0.05f;
        }

        private const float SnugShare = 0.48f;
        private const float TorsoHalfWidth = 0.18f;
        private const float TorsoHalfDepth = 0.143f;
        // Earlier oval sizes, kept only so vine thickness does not shrink with the tighter wrap.
        private const float TorsoGirthBasis = 0.19f;
        private const float TorsoGirthWidth = 0.235f;
        private const float LooseShare = 0.6f;
        private const float TorsoLength = 0.32f;

        // Band lengths as a share of the body measure, and how far each band's middle sits below (humanoids) or behind (forms) the old middle.
        private const float TorsoBand = 0.62f;
        private const float TorsoBandDrop = -0.01f;
        private const float TrunkBand = 0.62f;
        private const float TrunkBandDrop = -0.03f;
        private const float MeshBand = 0.72f;
        private const float CreatureBand = 0.6f;
        // Animal forms and the mesh fallback pull their oval in by this share so the vines hug the coat.
        private const float TrunkSnug = 0.8f;
        private float torsoFrom;
        private float torsoTo;
        private float torsoShift;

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
            if (formMesh != null && (formRear != null || formRenderer != null) && FollowForm())
            {
                return;
            }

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
                        float middleAlong = ((torsoFrom + torsoTo) * 0.5f) + torsoShift;
                        float unit = Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(target.transform.lossyScale.x), Mathf.Max(Mathf.Abs(target.transform.lossyScale.y), Mathf.Abs(target.transform.lossyScale.z))));
                        transform.localScale = target.transform.lossyScale;
                        transform.SetPositionAndRotation(middle - (up * middleAlong * unit), turn);
                        return;
                    }
                }
            }

            transform.SetPositionAndRotation(lastPoint, lastTurn);
        }

        // LateUpdate, so the bones have already been animated for this frame.
        private void LateUpdate()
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

            if (target != null && FormChanged())
            {
                Shape();
            }

            nextShape -= dt;
            if (target != null && formMesh == null && nextShape <= 0f)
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
            Follow();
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
            Camera.onPreCull -= PoseForCamera;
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
