using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    // The Beastlord's snow leopard. A Valheim wolf does the walking and biting underneath, unseen;
    // what is seen is our own skinned snow leopard, posed every frame from LeopardPose.
    internal sealed class LeopardBody : MonoBehaviour
    {
        internal const string SwipesKey = "vc_cat_swipes";
        private const string DieRpc = "VC_LeopardDie";

        private static Mesh mesh;
        private static Material material;
        private static Vector3[] rest;
        private static float[] restNumbers;
        private static int[] parents;
        private static bool failed;

        private readonly float[] turn = new float[LeopardPose.Bones.Length * 3];
        private readonly float[] shift = new float[4];
        private SkinnedMeshRenderer hide;
        private Transform holder;
        private Transform[] bones;
        private Character character;
        private ZNetView view;
        private Vector3 last;
        private float speed;
        private float stride;
        private float move;
        private float run;
        private float pitch;
        private float lift;
        private float clock;
        private float swipe = -1f;
        private int side = 1;
        private int swipes = -1;

        /// <summary>
        /// Hides the creature's own body and gives it the snow leopard's.
        /// </summary>
        /// <param name="go">The creature or its running picture.</param>
        /// <param name="prefab">Its wolf prefab, whose skin shader the snow leopard borrows.</param>
        internal static void Dress(GameObject go, GameObject prefab)
        {
            if (go.GetComponent<LeopardBody>() != null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || !Load(prefab))
            {
                return;
            }

            Renderer[] own = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < own.Length; i++)
            {
                own[i].forceRenderingOff = true;
            }

            // Its hidden bite animation must keep running, because that is what lands the hit.
            Animator[] animators = go.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                animators[i].cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            go.AddComponent<LeopardBody>().Build();
        }

        private void Build()
        {
            holder = new GameObject("vc_leopard").transform;
            holder.SetParent(transform, false);
            Vector3 scale = transform.lossyScale;
            holder.localScale = new Vector3(1f / Mathf.Max(0.01f, scale.x), 1f / Mathf.Max(0.01f, scale.y), 1f / Mathf.Max(0.01f, scale.z));
            bones = new Transform[rest.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                bones[i] = new GameObject("vc_leopard_" + LeopardPose.Bones[i]).transform;
                bones[i].SetParent(parents[i] < 0 ? holder : bones[parents[i]], false);
                bones[i].localPosition = parents[i] < 0 ? rest[i] : rest[i] - rest[parents[i]];
            }

            GameObject skin = new GameObject("vc_leopard_skin");
            skin.layer = gameObject.layer;
            skin.transform.SetParent(holder, false);
            SkinnedMeshRenderer renderer = skin.AddComponent<SkinnedMeshRenderer>();
            hide = renderer;
            renderer.sharedMesh = mesh;
            renderer.bones = bones;
            renderer.rootBone = bones[0];
            renderer.sharedMaterial = material;
            renderer.localBounds = new Bounds(new Vector3(0f, 0.7f, -0.5f), new Vector3(3f, 3f, 5f));

            // Two leopards side by side do not blink and look about together.
            clock = Random.Range(0f, 600f);
        }

        private void Start()
        {
            character = GetComponent<Character>();
            view = GetComponent<ZNetView>();
            if (view != null && view.IsValid())
            {
                view.Register(DieRpc, OnDie);
            }

            last = transform.position;
            clock = Random.value * 20f;
            stride = Random.value;
        }

        /// <summary>Tells every client the snow leopard has died, so each leaves its body behind.</summary>
        internal void Die()
        {
            if (view != null && view.IsValid())
            {
                view.InvokeRPC(ZNetView.Everybody, DieRpc);
            }
        }

        private void OnDie(long sender)
        {
            if (holder == null)
            {
                return;
            }

            holder.SetParent(null, true);
            holder.gameObject.AddComponent<LeopardCorpse>().Set(bones);
            holder = null;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (holder == null || dt <= 0f)
            {
                return;
            }

            Vector3 moved = transform.position - last;
            moved.y = 0f;
            last = transform.position;
            float step = moved.magnitude;
            speed = Mathf.Lerp(speed, step / dt, 1f - Mathf.Exp(-10f * dt));
            move = Mathf.MoveTowards(move, Mathf.Clamp01(speed / 0.9f), dt * 4f);
            run = Mathf.MoveTowards(run, Mathf.InverseLerp(2.5f, 4.2f, speed), dt * 2.5f);
            stride = Mathf.Repeat(stride + (Mathf.Min(step, 14f * dt) / LeopardPose.Cycle(run)), 1f);
            clock += dt;
            ReadSwipes();
            if (swipe >= 0f)
            {
                swipe += dt;
                if (swipe >= LeopardPose.SwipeSeconds)
                {
                    swipe = -1f;
                }
            }

            Stand(dt);
            LeopardPose.Pose(restNumbers, clock, stride, move, run, swipe, side, turn, shift);
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localRotation = Quaternion.Euler(turn[i * 3], turn[(i * 3) + 1], turn[(i * 3) + 2]);
            }

            bones[1].localPosition = rest[1] + new Vector3(shift[0], shift[1], shift[2]);
            hide.SetBlendShapeWeight(0, shift[3] * 100f);
        }

        // Follows the slope under the shoulders and hips. A running picture also takes its own shake from its transform.
        private void Stand(float dt)
        {
            if (character == null)
            {
                holder.rotation = transform.rotation;
                holder.position = transform.position;
                return;
            }

            float wantPitch = 0f;
            float wantLift = 0f;
            Vector3 flat = transform.forward;
            flat.y = 0f;
            flat.Normalize();
            if (!character.IsSwimming() && character.IsOnGround())
            {
                Vector3 at = transform.position;
                float front = Ground(at + (flat * 0.45f), at.y);
                float back = Ground(at - (flat * 0.45f), at.y);
                wantPitch = Mathf.Clamp(-Mathf.Atan2(front - back, 0.9f) * Mathf.Rad2Deg, -28f, 28f);
                wantLift = Mathf.Clamp(((front + back) * 0.5f) - at.y, -0.2f, 0.25f);
            }

            float ease = 1f - Mathf.Exp(-8f * dt);
            pitch = Mathf.Lerp(pitch, wantPitch, ease);
            lift = Mathf.Lerp(lift, wantLift, ease);
            if (flat.sqrMagnitude > 0.001f)
            {
                holder.rotation = Quaternion.LookRotation(flat) * Quaternion.Euler(pitch, 0f, 0f);
            }

            holder.position = transform.position + (Vector3.up * lift);
        }

        private static float Ground(Vector3 at, float near)
        {
            RaycastHit hit;
            int mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");
            Vector3 top = new Vector3(at.x, near + 1f, at.z);
            return Physics.Raycast(top, Vector3.down, out hit, 2f, mask) ? hit.point.y : near;
        }

        // Whoever runs the creature counts its attacks on the network record, so everyone sees the same strike.
        private void ReadSwipes()
        {
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo == null)
            {
                return;
            }

            int now = zdo.GetInt(SwipesKey, 0);
            if (swipes >= 0 && now > swipes)
            {
                swipe = 0f;
                side = now % 2 == 0 ? -1 : 1;
            }

            swipes = now;
        }

        // Where each point of the ribs and shoulders goes on a full breath: out to the sides and up along the back.
        private static Vector3[] Breath(Vector3[] points)
        {
            Vector3[] swell = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 at = points[i];
                float along = (at.z - 0.1f) / 0.3f;
                float much = Mathf.Exp(-along * along) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.56f, at.y));
                swell[i] = new Vector3(at.x * 0.09f, Mathf.Max(0f, at.y - 0.62f) * 0.08f, 0f) * much;
            }

            return swell;
        }

        private static byte[] Resource(string name)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ValheimClasses.Catalog." + name))
            {
                if (stream == null)
                {
                    return null;
                }

                MemoryStream all = new MemoryStream();
                stream.CopyTo(all);
                return all.ToArray();
            }
        }

        // Reads the model and its two textures from inside the plugin, once.
        private static bool Load(GameObject prefab)
        {
            if (mesh != null && material != null)
            {
                return true;
            }

            SkinnedMeshRenderer source = null;
            SkinnedMeshRenderer[] skins = prefab != null ? prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true) : new SkinnedMeshRenderer[0];
            for (int i = 0; i < skins.Length; i++)
            {
                if (source == null || skins[i].name == "M")
                {
                    source = skins[i];
                }
            }

            byte[] data = Resource("leopard_model.bin");
            byte[] coat = Resource("leopard_skin.png");
            byte[] bumps = Resource("leopard_normal.png");
            if (failed || source == null || data == null || coat == null || bumps == null)
            {
                return false;
            }

            Texture2D skin = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            Texture2D normal = new Texture2D(2, 2, TextureFormat.RGBA32, true, true);
            if (!SkillIcons.TryLoadImage(skin, coat) || !SkillIcons.TryLoadImage(normal, bumps))
            {
                failed = true;
                return false;
            }

            using (BinaryReader reader = new BinaryReader(new MemoryStream(data)))
            {
                reader.ReadBytes(4);
                int joints = reader.ReadInt32();
                if (joints != LeopardPose.Bones.Length)
                {
                    failed = true;
                    return false;
                }

                rest = new Vector3[joints];
                restNumbers = new float[joints * 3];
                parents = new int[joints];
                for (int i = 0; i < joints; i++)
                {
                    reader.ReadBytes(reader.ReadByte());
                    parents[i] = reader.ReadInt32();
                    rest[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    restNumbers[i * 3] = rest[i].x;
                    restNumbers[(i * 3) + 1] = rest[i].y;
                    restNumbers[(i * 3) + 2] = rest[i].z;
                }

                int count = reader.ReadInt32();
                Vector3[] points = new Vector3[count];
                Vector3[] normals = new Vector3[count];
                Vector2[] uv = new Vector2[count];
                BoneWeight[] weights = new BoneWeight[count];
                for (int i = 0; i < count; i++)
                {
                    points[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                    int one = reader.ReadByte();
                    int two = reader.ReadByte();
                    float weight = reader.ReadSingle();
                    weights[i].boneIndex0 = one;
                    weights[i].weight0 = weight;
                    weights[i].boneIndex1 = two;
                    weights[i].weight1 = 1f - weight;
                }

                int[] triangles = new int[reader.ReadInt32() * 3];
                for (int i = 0; i < triangles.Length; i++)
                {
                    triangles[i] = reader.ReadInt32();
                }

                Matrix4x4[] binds = new Matrix4x4[joints];
                for (int i = 0; i < joints; i++)
                {
                    binds[i] = Matrix4x4.Translate(-rest[i]);
                }

                mesh = new Mesh();
                mesh.name = "vc_snow_leopard";
                mesh.vertices = points;
                mesh.normals = normals;
                mesh.uv = uv;
                mesh.boneWeights = weights;
                mesh.triangles = triangles;
                mesh.bindposes = binds;
                mesh.AddBlendShapeFrame("breathe", 100f, Breath(points), null, null);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
            }

            // The wolf's own creature shader, so the leopard takes light, rain, and fog like everything around it.
            material = new Material(source.sharedMaterial);
            material.name = "vc_snow_leopard";
            material.mainTexture = skin;
            if (material.HasProperty("_Color"))
            {
                material.color = Color.white;
            }

            if (material.HasProperty("_BumpMap"))
            {
                material.SetTexture("_BumpMap", normal);
                material.EnableKeyword("_NORMALMAP");
            }

            if (material.HasProperty("_EmissionMap"))
            {
                material.SetTexture("_EmissionMap", null);
            }

            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", Color.black);
            }

            if (material.HasProperty("_Glossiness"))
            {
                material.SetFloat("_Glossiness", 0.15f);
            }

            if (material.HasProperty("_MetallicGlossMap"))
            {
                material.SetTexture("_MetallicGlossMap", null);
            }

            return true;
        }
    }

    // What is left when a snow leopard dies: it falls onto its side, lies there, and sinks into the ground.
    internal sealed class LeopardCorpse : MonoBehaviour
    {
        private Transform[] bones;
        private Quaternion[] start;
        private Vector3 from;
        private float age;

        /// <summary>Takes over the dead snow leopard's bones.</summary>
        /// <param name="joints">The bones.</param>
        public void Set(Transform[] joints)
        {
            bones = joints;
            start = new Quaternion[joints.Length];
            for (int i = 0; i < joints.Length; i++)
            {
                start[i] = joints[i].localRotation;
            }

            from = joints[1].localPosition;
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (bones == null || age > 6f)
            {
                Destroy(gameObject);
                return;
            }

            float over = Mathf.SmoothStep(0f, 1f, age / 0.6f);
            bones[1].localRotation = Quaternion.Slerp(start[1], Quaternion.Euler(0f, 0f, 88f), over);
            bones[1].localPosition = Vector3.Lerp(from, new Vector3(from.x, 0.24f, from.z), over * over);
            for (int i = 2; i < bones.Length; i++)
            {
                // Everything goes slack, with the head and jaw dropping a little.
                float droop = i == 4 ? 14f : i == 6 ? 12f : 0f;
                if (i == LeopardPose.LidLeft || i == LeopardPose.LidRight)
                {
                    droop = LeopardPose.LidShut;
                }

                bones[i].localRotation = Quaternion.Slerp(start[i], Quaternion.Euler(droop, 0f, 0f), over);
            }

            if (age > 4f)
            {
                transform.position += Vector3.down * (0.35f * Time.deltaTime);
            }
        }
    }

    // Every attack the snow leopard starts is counted by the machine running it.
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
    internal static class LeopardSwipePatch
    {
        /// <summary>Counts a snow leopard's attack on its network record.</summary>
        /// <param name="__instance">The attacker.</param>
        /// <param name="__result">True when an attack began.</param>
        public static void Postfix(Humanoid __instance, bool __result)
        {
            if (!__result || __instance == null || __instance is Player)
            {
                return;
            }

            ZNetView view = __instance.GetComponent<ZNetView>();
            ZDO zdo = view != null && view.IsValid() && view.IsOwner() ? view.GetZDO() : null;
            if (zdo != null && zdo.GetString(BeastForm.Key, string.Empty) == BeastForm.Leopard)
            {
                zdo.Set(LeopardBody.SwipesKey, zdo.GetInt(LeopardBody.SwipesKey, 0) + 1);
            }
        }
    }

    // The snow leopard leaves its own body, not a wolf's.
    [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
    internal static class LeopardDeathPatch
    {
        /// <summary>Sends the death to every client before the creature is removed.</summary>
        /// <param name="__instance">The creature dying.</param>
        public static void Prefix(Character __instance)
        {
            LeopardBody body = __instance != null ? __instance.GetComponent<LeopardBody>() : null;
            if (body != null)
            {
                body.Die();
            }
        }
    }
}
