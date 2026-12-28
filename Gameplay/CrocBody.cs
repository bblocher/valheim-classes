using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.UI;
using Object = UnityEngine.Object;

namespace ValheimClasses.Gameplay
{
    // The Beastlord's crocodile. A Valheim Neck does the walking, swimming, and biting underneath, unseen;
    // what is seen is our own skinned crocodile, posed every frame from CrocPose.
    internal sealed class CrocBody : MonoBehaviour
    {
        internal const string BitesKey = "vc_croc_bites";
        private const string DieRpc = "VC_CrocDie";
        private const float StrideLength = 1.15f;

        private static Mesh mesh;
        private static Material material;
        private static Vector3[] rest;
        private static int[] parents;
        private static bool failed;

        private readonly float[] turn = new float[CrocPose.Bones.Length * 3];
        private readonly float[] shift = new float[3];
        private Transform holder;
        private Transform[] bones;
        private Character character;
        private ZNetView view;
        private AudioSource voice;
        private Vector3 last;
        private float speed;
        private float stride;
        private float move;
        private float swim;
        private float pitch;
        private float lift;
        private float clock;
        private float chomp = -1f;
        private float roll = -1f;
        private float spray;
        private float growl;
        private int bites = -1;
        private bool snapped;
        private bool holding;
        private bool again;

        /// <summary>
        /// Hides the creature's own body and gives it the crocodile's.
        /// </summary>
        /// <param name="go">The creature or its running picture.</param>
        /// <param name="prefab">Its Neck prefab, whose skin shader the crocodile borrows.</param>
        internal static void Dress(GameObject go, GameObject prefab)
        {
            if (go.GetComponent<CrocBody>() != null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || !Load(prefab))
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

            go.AddComponent<CrocBody>().Build();
        }

        private void Build()
        {
            holder = new GameObject("vc_croc").transform;
            holder.SetParent(transform, false);
            Vector3 scale = transform.lossyScale;
            holder.localScale = new Vector3(1f / Mathf.Max(0.01f, scale.x), 1f / Mathf.Max(0.01f, scale.y), 1f / Mathf.Max(0.01f, scale.z));
            bones = new Transform[rest.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                bones[i] = new GameObject("vc_croc_" + CrocPose.Bones[i]).transform;
                bones[i].SetParent(parents[i] < 0 ? holder : bones[parents[i]], false);
                bones[i].localPosition = parents[i] < 0 ? rest[i] : rest[i] - rest[parents[i]];
            }

            GameObject skin = new GameObject("vc_croc_skin");
            skin.layer = gameObject.layer;
            skin.transform.SetParent(holder, false);
            SkinnedMeshRenderer renderer = skin.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = bones;
            renderer.rootBone = bones[0];
            renderer.sharedMaterial = material;
            renderer.localBounds = new Bounds(new Vector3(0f, 0.5f, -0.25f), new Vector3(5f, 3f, 7f));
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
            clock = UnityEngine.Random.value * 20f;
            growl = UnityEngine.Random.Range(8f, 25f);
        }

        /// <summary>Tells every client the crocodile has died, so each leaves a body behind.</summary>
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

            Voice(CrocSounds.Growl(), 0.9f, 0.75f);
            holder.SetParent(null, true);
            holder.gameObject.AddComponent<CrocCorpse>().Set(bones);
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
            bool swimming = character != null && character.IsSwimming();
            move = Mathf.MoveTowards(move, Mathf.Clamp01(speed / 1.2f), dt * 4f);
            swim = Mathf.MoveTowards(swim, swimming ? 1f : 0f, dt * 2.5f);
            stride += Mathf.Min(step, 9f * dt) / StrideLength * Mathf.PI;
            clock += dt;
            ReadBites();

            if (chomp >= 0f)
            {
                chomp += dt;
                if (!snapped && chomp >= 0.24f)
                {
                    snapped = true;
                    Voice(CrocSounds.Snap(), 0.9f, UnityEngine.Random.Range(0.9f, 1.1f));
                    Spray(1.9f, 6);
                }

                if (chomp >= CrocPose.ChompSeconds)
                {
                    chomp = -1f;
                }
            }

            if (roll >= 0f)
            {
                roll += dt;
                spray -= dt;
                if (spray <= 0f && roll < CrocPose.RollSeconds - 0.1f)
                {
                    spray = 0.07f;
                    Spray(UnityEngine.Random.Range(-1.3f, 1.8f), 9);
                }

                if (roll >= CrocPose.RollSeconds)
                {
                    if (again)
                    {
                        // The end of one roll is the start of the next, so a second one follows without a jump.
                        again = false;
                        roll -= CrocPose.RollSeconds;
                    }
                    else
                    {
                        roll = -1f;
                        holding = false;
                    }
                }
            }

            growl -= dt;
            if (growl <= 0f)
            {
                growl = UnityEngine.Random.Range(14f, 32f);
                Voice(CrocSounds.Growl(), 0.35f, UnityEngine.Random.Range(0.85f, 1.1f));
            }

            Lie(dt);
            CrocPose.Pose(clock, stride, move, swim, chomp, roll, turn, shift);
            if (holding)
            {
                // The jaws stay parted around what they have caught.
                turn[5 * 3] = Mathf.Max(turn[5 * 3], 16f);
            }
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localRotation = Quaternion.Euler(turn[i * 3], turn[(i * 3) + 1], turn[(i * 3) + 2]);
            }

            bones[1].localPosition = rest[1] + new Vector3(shift[0], shift[1], shift[2]);
        }

        // A long body follows the slope: the ground is felt under the chest and under the hips.
        private void Lie(float dt)
        {
            float wantPitch = 0f;
            float wantLift = 0f;
            if (swim < 0.5f && (character == null || character.IsOnGround()))
            {
                Vector3 ahead = transform.forward;
                ahead.y = 0f;
                ahead.Normalize();
                Vector3 at = transform.position;
                float front = Ground(at + (ahead * 1.1f), at.y);
                float back = Ground(at - (ahead * 1.1f), at.y);
                wantPitch = Mathf.Clamp(-Mathf.Atan2(front - back, 2.2f) * Mathf.Rad2Deg, -30f, 30f);
                wantLift = Mathf.Clamp(((front + back) * 0.5f) - at.y, -0.25f, 0.35f);
            }

            float ease = 1f - Mathf.Exp(-8f * dt);
            pitch = Mathf.Lerp(pitch, wantPitch, ease);
            lift = Mathf.Lerp(lift, wantLift, ease);
            Vector3 flat = transform.forward;
            flat.y = 0f;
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

        // Whoever runs the creature counts its bites on the network record, so everyone sees the same third bite roll.
        private void ReadBites()
        {
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            if (zdo == null)
            {
                return;
            }

            int now = zdo.GetInt(BitesKey, 0);
            if (bites >= 0 && now > bites)
            {
                if (now % 3 == 0)
                {
                    roll = 0f;
                    again = false;
                    chomp = -1f;
                    spray = 0f;
                    Voice(CrocSounds.Thrash(), 1f, UnityEngine.Random.Range(0.92f, 1.06f));
                }
                else if (!holding)
                {
                    chomp = 0f;
                    roll = -1f;
                    snapped = false;
                }
            }

            bites = now;
        }

        /// <summary>True while the crocodile is rolling with a kill in its jaws.</summary>
        internal bool Holding
        {
            get { return holding && holder != null; }
        }

        /// <summary>The middle of the jaws, and how the head is turned.</summary>
        /// <param name="turned">The head's rotation.</param>
        /// <returns>The point between the jaws.</returns>
        internal Vector3 Mouth(out Quaternion turned)
        {
            turned = bones[4].rotation;
            return bones[4].TransformPoint(new Vector3(0f, -0.04f, 0.732f));
        }

        /// <summary>Closes on a kill. When the roll is nearly over, one more follows so the kill is seen going round.</summary>
        /// <returns>False when this crocodile can no longer hold anything.</returns>
        internal bool Seize()
        {
            if (holder == null)
            {
                return false;
            }

            holding = true;
            chomp = -1f;
            if (roll < 0f)
            {
                roll = 0f;
                spray = 0f;
                Voice(CrocSounds.Thrash(), 1f, UnityEngine.Random.Range(0.92f, 1.06f));
            }
            else
            {
                again = CrocPose.RollSeconds - roll < 0.6f;
            }

            return true;
        }

        // Dust on dry ground, spray in water.
        private void Spray(float along, int count)
        {
            Vector3 at = holder.position + (holder.forward * along) + (holder.right * UnityEngine.Random.Range(-0.5f, 0.5f)) + (Vector3.up * 0.15f);
            bool wet = swim > 0.5f || (character != null && character.InWater());
            Color color = wet ? new Color(0.75f, 0.86f, 0.95f, 0.85f) : new Color(0.55f, 0.45f, 0.32f, 0.7f);
            Puff.Burst(at, color, count, wet ? 0.14f : 0.3f, wet ? 0.3f : 1.8f, 2.2f, wet ? 2.4f : 0.9f, wet ? 8f : 1.2f, 0.7f);
        }

        private void Voice(AudioClip clip, float volume, float tone)
        {
            if (voice == null)
            {
                voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.dopplerLevel = 0f;
                voice.spatialBlend = 1f;
                voice.minDistance = 4f;
                voice.maxDistance = 32f;
                voice.rolloffMode = AudioRolloffMode.Linear;
                if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
                {
                    UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                    if (groups != null && groups.Length > 0)
                    {
                        voice.outputAudioMixerGroup = groups[0];
                    }
                }
            }

            voice.pitch = tone;
            State.ClassAudio.PlayOneShot(voice, clip, volume, State.ClassAudio.IsLocalPlayer(PetService.Owner(character) ?? GetComponentInParent<Player>()));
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
                // The Neck wears lily pads too; the crocodile borrows from its skin.
                if (source == null || skins[i].name == "Body")
                {
                    source = skins[i];
                }
            }

            byte[] data = Resource("croc_model.bin");
            byte[] hide = Resource("croc_skin.png");
            byte[] bumps = Resource("croc_normal.png");
            if (failed || source == null || data == null || hide == null || bumps == null)
            {
                return false;
            }

            Texture2D skin = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            Texture2D normal = new Texture2D(2, 2, TextureFormat.RGBA32, true, true);
            if (!SkillIcons.TryLoadImage(skin, hide) || !SkillIcons.TryLoadImage(normal, bumps))
            {
                failed = true;
                return false;
            }

            using (BinaryReader reader = new BinaryReader(new MemoryStream(data)))
            {
                reader.ReadBytes(4);
                int joints = reader.ReadInt32();
                if (joints != CrocPose.Bones.Length)
                {
                    failed = true;
                    return false;
                }

                rest = new Vector3[joints];
                parents = new int[joints];
                for (int i = 0; i < joints; i++)
                {
                    reader.ReadBytes(reader.ReadByte());
                    parents[i] = reader.ReadInt32();
                    rest[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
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
                    int first = reader.ReadByte();
                    int second = reader.ReadByte();
                    float weight = reader.ReadSingle();
                    weights[i].boneIndex0 = first;
                    weights[i].weight0 = weight;
                    weights[i].boneIndex1 = second;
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
                mesh.name = "vc_crocodile";
                mesh.vertices = points;
                mesh.normals = normals;
                mesh.uv = uv;
                mesh.boneWeights = weights;
                mesh.triangles = triangles;
                mesh.bindposes = binds;
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
            }

            // The Neck's own creature shader, so the crocodile takes light, rain, and fog like everything around it.
            material = new Material(source.sharedMaterial);
            material.name = "vc_crocodile";
            material.mainTexture = skin;
            material.color = Color.white;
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
                material.SetFloat("_Glossiness", 0.25f);
            }

            if (material.HasProperty("_MetallicGlossMap"))
            {
                material.SetTexture("_MetallicGlossMap", null);
            }

            return true;
        }
    }

    // What is left when a crocodile dies: it rolls onto its back, lies there, and sinks into the ground.
    internal sealed class CrocCorpse : MonoBehaviour
    {
        private Transform[] bones;
        private Quaternion start;
        private float age;

        /// <summary>Takes over the dead crocodile's bones.</summary>
        /// <param name="joints">The bones.</param>
        public void Set(Transform[] joints)
        {
            bones = joints;
            start = bones[1].localRotation;
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (bones == null || age > 6f)
            {
                Destroy(gameObject);
                return;
            }

            float over = Mathf.SmoothStep(0f, 1f, age / 0.7f);
            bones[1].localRotation = Quaternion.Slerp(start, Quaternion.Euler(0f, 0f, 180f), over);
            if (age > 4f)
            {
                transform.position += Vector3.down * (0.4f * Time.deltaTime);
            }
        }
    }

    // Every bite the crocodile starts is counted by the machine running it.
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
    internal static class CrocBitePatch
    {
        /// <summary>Counts a crocodile's bite on its network record.</summary>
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
            if (zdo != null && zdo.GetString(BeastForm.Key, string.Empty) == BeastForm.Crocodile)
            {
                zdo.Set(CrocBody.BitesKey, zdo.GetInt(CrocBody.BitesKey, 0) + 1);
            }
        }
    }

    // The crocodile leaves its own body, not a Neck's.
    [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
    internal static class CrocDeathPatch
    {
        /// <summary>Sends the death to every client before the creature is removed.</summary>
        /// <param name="__instance">The creature dying.</param>
        public static void Prefix(Character __instance)
        {
            CrocBody body = __instance != null ? __instance.GetComponent<CrocBody>() : null;
            if (body != null)
            {
                body.Die();
            }
        }
    }

    // The crocodile's sounds, made from noise and low tones.
    internal static class CrocSounds
    {
        private const int Rate = 22050;
        private static AudioClip snap;
        private static AudioClip thrash;
        private static AudioClip growl;

        internal static AudioClip Snap()
        {
            if (snap == null)
            {
                System.Random random = new System.Random(17);
                snap = Make("vc_croc_snap", 0.3f, t =>
                {
                    float noise = ((float)random.NextDouble() * 2f) - 1f;
                    float clack = noise * Mathf.Exp(-t * 55f);
                    float jaw = Mathf.Sin(Mathf.PI * 2f * 150f * t) * Mathf.Exp(-t * 22f);
                    float second = t > 0.05f ? noise * 0.5f * Mathf.Exp(-(t - 0.05f) * 70f) : 0f;
                    return (clack * 0.8f) + (jaw * 0.6f) + second;
                });
            }

            return snap;
        }

        // Crunching bites over a churning rush, for the death roll.
        internal static AudioClip Thrash()
        {
            if (thrash == null)
            {
                System.Random random = new System.Random(29);
                float smooth = 0f;
                thrash = Make("vc_croc_thrash", 1f, t =>
                {
                    float noise = ((float)random.NextDouble() * 2f) - 1f;
                    smooth += (noise - smooth) * 0.12f;
                    float churn = smooth * (0.6f + (0.4f * Mathf.Sin(Mathf.PI * 2f * 5f * t))) * 1.8f;
                    float beat = Mathf.Repeat(t, 0.19f);
                    float crunch = t < 0.6f ? noise * Mathf.Exp(-beat * 45f) * 0.7f : 0f;
                    float thud = Mathf.Sin(Mathf.PI * 2f * 62f * t) * Mathf.Exp(-beat * 18f) * 0.55f;
                    float fade = Mathf.Clamp01((1f - t) / 0.3f);
                    return (churn + crunch + thud) * fade;
                });
            }

            return thrash;
        }

        // A deep, pulsing rumble in the throat.
        internal static AudioClip Growl()
        {
            if (growl == null)
            {
                System.Random random = new System.Random(41);
                float smooth = 0f;
                growl = Make("vc_croc_growl", 1.5f, t =>
                {
                    float noise = ((float)random.NextDouble() * 2f) - 1f;
                    smooth += (noise - smooth) * 0.07f;
                    float pulse = Mathf.Pow(0.5f + (0.5f * Mathf.Sin(Mathf.PI * 2f * 19f * t)), 3f);
                    float tone = Mathf.Sin(Mathf.PI * 2f * 46f * t) + (0.5f * Mathf.Sin(Mathf.PI * 2f * 92f * t));
                    float swell = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 1.5f));
                    return ((tone * 0.45f) + (smooth * 2f)) * pulse * swell;
                });
            }

            return growl;
        }

        private static AudioClip Make(string name, float seconds, Func<float, float> wave)
        {
            float[] data = new float[Mathf.RoundToInt(Rate * seconds)];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = Mathf.Clamp(wave(i / (float)Rate), -0.9f, 0.9f);
            }

            int next = 0;
            return AudioClip.Create(name, data.Length, 1, Rate, false, delegate (float[] buffer)
            {
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = data[next % data.Length];
                    next++;
                }
            });
        }
    }
}
