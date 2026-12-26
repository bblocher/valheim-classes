using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Makes the Snow Leopard move less stiffly: its head, ears, and chest move a little while it stands, walks, and runs.
    /// The motion is added after the game's animation each frame.
    /// </summary>
    public sealed class SnowLeopardLife : MonoBehaviour
    {
        private Transform head;
        private Transform earL;
        private Transform earR;
        private Transform chest;
        private float phase;

        private static Transform Find(Transform root, string name)
        {
            if (root.name == name)
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = Find(root.GetChild(i), name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private void Start()
        {
            head = Find(transform, "Head");
            earL = Find(transform, "L Ear");
            earR = Find(transform, "R Ear");
            chest = Find(transform, "Spine2");
            phase = Random.value * 10f;
        }

        private void LateUpdate()
        {
            float t = Time.time + phase;

            if (head != null)
            {
                float yaw = (Mathf.Sin(t * 0.45f) * 6f) + (Mathf.Sin(t * 0.17f) * 4f);
                float pitch = Mathf.Sin(t * 0.8f) * 2.5f;
                head.rotation = Quaternion.AngleAxis(yaw, transform.up) * Quaternion.AngleAxis(pitch, transform.right) * head.rotation;
            }

            if (earL != null)
            {
                earL.rotation = Quaternion.AngleAxis(Mathf.Sin(t * 2.3f) * 6f, transform.forward) * earL.rotation;
            }

            if (earR != null)
            {
                earR.rotation = Quaternion.AngleAxis(Mathf.Sin((t * 2.1f) + 1.7f) * -6f, transform.forward) * earR.rotation;
            }

            if (chest != null)
            {
                float breath = Mathf.Sin(t * 1.6f) * 1.2f;
                chest.rotation = Quaternion.AngleAxis(breath, transform.right) * chest.rotation;
            }
        }
    }

    // The snow leopard's long tail. Every bone's turn is set outright each frame, so nothing piles up between frames.
    internal sealed class LeopardTail : MonoBehaviour
    {
        private Transform frame;
        private Transform hips;
        private Quaternion hipsRest;
        private Transform[] joints;
        private Quaternion tilt = Quaternion.identity;
        private Vector3 last;
        private float pace;
        private float beat;

        /// <summary>Takes charge of the tail's bones.</summary>
        /// <param name="level">A still frame that turns with the whole animal.</param>
        /// <param name="pelvis">The hips the tail hangs from.</param>
        /// <param name="pelvisRest">How the hips are turned at rest.</param>
        /// <param name="bones">The tail's bones, base first.</param>
        public void Set(Transform level, Transform pelvis, Quaternion pelvisRest, Transform[] bones)
        {
            frame = level;
            hips = pelvis;
            hipsRest = pelvisRest;
            joints = bones;
            last = transform.position;
            beat = Random.value * 6f;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (joints == null || frame == null || hips == null || dt <= 0f)
            {
                return;
            }

            Vector3 moved = transform.position - last;
            moved.y = 0f;
            last = transform.position;
            pace = Mathf.Lerp(pace, Mathf.Clamp01(moved.magnitude / dt / 4f), 1f - Mathf.Exp(-2f * dt));
            // The beat is added up frame by frame, so a change of pace never makes the wave jump.
            beat = Mathf.Repeat(beat + (dt * (1.2f + (pace * 2.4f))), Mathf.PI * 4f);

            // The base takes only part of the hips' tipping, so the tail does not pitch up and down with every step.
            Quaternion tipped = Quaternion.Inverse(frame.rotation) * hips.rotation * Quaternion.Inverse(hipsRest);
            tilt = Quaternion.Slerp(tilt, Quaternion.Slerp(Quaternion.identity, tipped, 0.3f), 1f - Mathf.Exp(-8f * dt));
            for (int i = 0; i < joints.Length; i++)
            {
                float yaw = Mathf.Sin(beat - (i * 0.6f)) * (i == 0 ? 2f : 3f + (pace * 1.5f));
                float pitch = Mathf.Sin((beat * 0.5f) - (i * 0.5f)) * 1.2f;
                Quaternion sway = Quaternion.Euler(pitch, yaw, 0f);
                if (i == 0)
                {
                    joints[i].rotation = frame.rotation * tilt * sway;
                }
                else
                {
                    joints[i].localRotation = sway;
                }
            }
        }
    }

    // One head grafted onto the Primal Behemoth: its bones, and where each one rests.
    internal sealed class GraftedHead : MonoBehaviour
    {
        internal sealed class Joint
        {
            public int Slot;
            public Transform Bone;
            public Quaternion Rest;
            public Quaternion Parent;
            public Quaternion Easing = Quaternion.identity;
            public Quaternion Shown = Quaternion.identity;
        }

        internal readonly List<Joint> Joints = new List<Joint>();
        internal int Order;
        internal Quaternion Turn = Quaternion.identity;

        internal void Add(string donorBone, Transform bone, Quaternion parentRest)
        {
            // The Asksvin's first neck bone moves like the wolf's neck.
            int slot = System.Array.IndexOf(BehemothLife.Moving, donorBone == "Neck1" ? "Neck" : donorBone);
            if (slot >= 0)
            {
                Joints.Add(new Joint { Slot = slot, Bone = bone, Rest = bone.localRotation, Parent = parentRest });
            }
        }
    }

    /// <summary>
    /// Moves the Primal Behemoth's three heads with the wolf's own head animation, each a little behind the last so
    /// they are never in step, and fills the join where each head meets the body with a thick fur collar.
    /// </summary>
    public sealed class BehemothLife : MonoBehaviour
    {
        internal static readonly string[] Moving = { "Neck", "Head", "Jaw", "L Ear", "R Ear" };

        // Seconds behind for the wolf, snow leopard, and Asksvin heads, and the furthest each joint may turn from rest.
        private static readonly float[] Delay = { 0f, 0.6f, 1.3f };
        private static readonly float[] Limit = { 35f, 30f, 35f, 30f, 30f };
        private const float Kept = 2f;

        // The two side heads make smaller, slower moves than the middle one: how much of the wolf's turn they take,
        // how quickly they ease after it, and the fastest they may turn, in degrees a second.
        private const float SideShare = 0.6f;
        private const float SideEase = 4f;
        private const float SideSpeed = 35f;

        private struct Sample
        {
            public float Time;
            public Quaternion[] Turns;
        }

        private readonly List<Sample> history = new List<Sample>();
        private readonly Transform[] driven = new Transform[5];
        private readonly Quaternion[] drivenRest = new Quaternion[5];
        private Quaternion neckFrame = Quaternion.identity;
        private Quaternion headFrame = Quaternion.identity;
        private GraftedHead[] heads;
        private GameObject wolf;
        private Animator[] animators;
        private Vector3 last;
        private float speed;
        private float phase;

        private static Transform Find(Transform root, string name)
        {
            if (root.name == name)
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = Find(root.GetChild(i), name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private void Start()
        {
            phase = Random.value * 10f;
            last = transform.position;
            heads = GetComponentsInChildren<GraftedHead>(true);
            try
            {
                Collars();
                if (heads.Length > 0)
                {
                    Driver();
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Valheim Classes could not blend the Behemoth heads: " + e);
            }
        }

        // An unseen wolf with no scripts, body, or network record. Only its animator runs, and the heads copy it.
        private void Driver()
        {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Wolf") : null;
            if (prefab == null)
            {
                return;
            }

            GameObject hold = new GameObject("vc-head-hold");
            hold.SetActive(false);
            wolf = Instantiate(prefab, hold.transform);
            wolf.name = "vc-head-driver";
            ShapeBody.Strip(wolf);
            foreach (Renderer drawn in wolf.GetComponentsInChildren<Renderer>(true))
            {
                drawn.enabled = false;
            }

            foreach (LODGroup group in wolf.GetComponentsInChildren<LODGroup>(true))
            {
                group.enabled = false;
            }

            for (int i = 0; i < Moving.Length; i++)
            {
                driven[i] = Find(wolf.transform, Moving[i]);
                Transform rest = Find(prefab.transform, Moving[i]);
                if (driven[i] == null || rest == null)
                {
                    Destroy(hold);
                    wolf = null;
                    return;
                }

                drivenRest[i] = i == 0 ? Quaternion.Inverse(prefab.transform.rotation) * rest.rotation : rest.localRotation;
            }

            neckFrame = drivenRest[0];
            headFrame = neckFrame * drivenRest[1];
            wolf.transform.SetParent(null, false);
            wolf.transform.position = transform.position;
            Destroy(hold);
            animators = wolf.GetComponentsInChildren<Animator>(true);
            foreach (Animator anim in animators)
            {
                anim.applyRootMotion = false;
                anim.fireEvents = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
        }

        private void OnDestroy()
        {
            if (wolf != null)
            {
                Destroy(wolf);
            }
        }

        private void Update()
        {
            if (wolf == null)
            {
                return;
            }

            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 moved = transform.position - last;
            moved.y = 0f;
            last = transform.position;
            speed = Mathf.Lerp(speed, moved.magnitude / dt, 1f - Mathf.Exp(-4f * dt));
            wolf.transform.position = transform.position;
            foreach (Animator anim in animators)
            {
                if (anim == null || anim.runtimeAnimatorController == null)
                {
                    continue;
                }

                foreach (AnimatorControllerParameter parameter in anim.parameters)
                {
                    if (parameter.name == "forward_speed")
                    {
                        anim.SetFloat(parameter.nameHash, speed < 0.2f ? 0f : speed);
                    }
                    else if (parameter.name == "onGround")
                    {
                        anim.SetBool(parameter.nameHash, true);
                    }
                }
            }
        }

        private void Collars()
        {
            SkinnedMeshRenderer body = null;
            foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.name == "M")
                {
                    body = r;
                    break;
                }
            }

            Material fur = body != null ? body.sharedMaterial : null;
            // Thick, short collars where the wolf head and the two shoulder heads meet the body.
            Collar(Find(transform, "Neck"), new Vector3(0f, 1.72f, 0.92f), 0.42f, fur);
            Collar(Find(transform, "Chest"), new Vector3(-0.62f, 1.86f, 0.78f), 0.40f, fur);
            Collar(Find(transform, "Chest"), new Vector3(0.56f, 1.90f, 0.74f), 0.40f, fur);
        }

        private void Collar(Transform host, Vector3 worldish, float radius, Material fur)
        {
            if (host == null || fur == null)
            {
                return;
            }

            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Collider col = ball.GetComponent<Collider>();
            if (col != null)
            {
                DestroyImmediate(col);
            }

            ball.name = "vc_part-collar";
            ball.layer = gameObject.layer;
            ball.transform.SetParent(host, true);
            ball.transform.position = transform.TransformPoint(worldish);
            ball.transform.rotation = transform.rotation;
            Vector3 lossy = host.lossyScale;
            ball.transform.localScale = new Vector3(radius * 2f / Mathf.Max(0.01f, lossy.x), radius * 1.6f / Mathf.Max(0.01f, lossy.y), radius * 1.7f / Mathf.Max(0.01f, lossy.z));
            ball.GetComponent<MeshRenderer>().sharedMaterial = fur;
        }

        // How far the unseen wolf's neck, head, jaw, and ears have turned from rest this frame, in body space.
        private void Record()
        {
            Quaternion[] turns = new Quaternion[Moving.Length];
            for (int i = 0; i < Moving.Length; i++)
            {
                if (i == 0)
                {
                    turns[i] = Quaternion.Inverse(wolf.transform.rotation) * driven[i].rotation * Quaternion.Inverse(drivenRest[i]);
                    continue;
                }

                Quaternion frame = i == 1 ? neckFrame : headFrame;
                turns[i] = frame * (driven[i].localRotation * Quaternion.Inverse(drivenRest[i])) * Quaternion.Inverse(frame);
            }

            history.Add(new Sample { Time = Time.time, Turns = turns });
            while (history.Count > 1 && history[0].Time < Time.time - Kept)
            {
                history.RemoveAt(0);
            }
        }

        // The wolf's pose that long ago, blended between the two frames around that moment.
        private Quaternion[] Past(float seconds)
        {
            float when = Time.time - seconds;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                if (history[i].Time > when)
                {
                    continue;
                }

                if (i == history.Count - 1)
                {
                    return history[i].Turns;
                }

                float blend = Mathf.InverseLerp(history[i].Time, history[i + 1].Time, when);
                Quaternion[] between = new Quaternion[Moving.Length];
                for (int j = 0; j < between.Length; j++)
                {
                    between[j] = Quaternion.Slerp(history[i].Turns[j], history[i + 1].Turns[j], blend);
                }

                return between;
            }

            return history[0].Turns;
        }

        // Eases a side head after the wolf in two steps with a top speed, so no quick shake or change of pose snaps it.
        private static Quaternion Soften(GraftedHead.Joint joint, Quaternion wanted, float dt)
        {
            float ease = 1f - Mathf.Exp(-SideEase * dt);
            joint.Easing = Quaternion.Slerp(joint.Easing, Quaternion.Slerp(Quaternion.identity, wanted, SideShare), ease);
            joint.Shown = Quaternion.RotateTowards(joint.Shown, Quaternion.Slerp(joint.Shown, joint.Easing, ease), SideSpeed * dt);
            return joint.Shown;
        }

        // The head bones are never touched by an animator, so each frame sets them outright from their rest.
        private void LateUpdate()
        {
            if (wolf == null)
            {
                return;
            }

            Record();
            float t = Time.time + phase;
            for (int i = 0; i < heads.Length; i++)
            {
                GraftedHead head = heads[i];
                if (head == null)
                {
                    continue;
                }

                int order = Mathf.Clamp(head.Order, 0, Delay.Length - 1);
                Quaternion[] turns = Past(Delay[order]);
                // A slow glance of its own, so two heads never hold the same pose while the wolf stands still.
                Quaternion glance = Quaternion.AngleAxis(Mathf.Sin((t * (0.45f + (0.12f * order))) + (order * 2.1f)) * 8f, Vector3.up);
                for (int j = 0; j < head.Joints.Count; j++)
                {
                    GraftedHead.Joint joint = head.Joints[j];
                    Quaternion turn = Quaternion.RotateTowards(Quaternion.identity, turns[joint.Slot], Limit[joint.Slot]);
                    if (order > 0)
                    {
                        turn = Soften(joint, turn, Time.deltaTime);
                    }

                    turn = head.Turn * turn * Quaternion.Inverse(head.Turn);
                    if (joint.Slot == 0)
                    {
                        turn = glance * turn;
                    }

                    joint.Bone.localRotation = Quaternion.Inverse(joint.Parent) * turn * joint.Parent * joint.Rest;
                }
            }
        }
    }
}
