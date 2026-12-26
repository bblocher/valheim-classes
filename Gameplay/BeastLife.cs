using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Makes the Snow Leopard move less stiffly: its long tail sways in a wave along its segments,
    /// and its head, ears, and chest move a little while it stands, walks, and runs.
    /// The motion is added after the game's animation each frame.
    /// </summary>
    public sealed class SnowLeopardLife : MonoBehaviour
    {
        private readonly List<Transform> tail = new List<Transform>();
        private Transform head;
        private Transform earL;
        private Transform earR;
        private Transform chest;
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
            string[] names = { "Tail", "Tail1", "Tail2", "Tail3" };
            foreach (string n in names)
            {
                Transform t = Find(transform, n);
                if (t != null)
                {
                    tail.Add(t);
                }
            }

            head = Find(transform, "Head");
            earL = Find(transform, "L Ear");
            earR = Find(transform, "R Ear");
            chest = Find(transform, "Spine2");
            last = transform.position;
            phase = Random.value * 10f;
        }

        private void LateUpdate()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 moved = transform.position - last;
            moved.y = 0f;
            last = transform.position;
            speed = Mathf.Lerp(speed, moved.magnitude / dt, 1f - Mathf.Exp(-4f * dt));
            float t = Time.time + phase;
            float pace = Mathf.Clamp01(speed / 4f);
            float rate = 1.3f + (pace * 3.5f);
            float swing = 7f + (pace * 9f);

            for (int i = 0; i < tail.Count; i++)
            {
                float lag = i * 0.55f;
                float yaw = Mathf.Sin((t * rate) - lag) * swing * (0.45f + (0.25f * i));
                float pitch = Mathf.Sin((t * rate * 0.6f) - lag + 1.2f) * (3f + (pace * 3f)) + (i == 0 ? 0f : 2f);
                tail[i].rotation = Quaternion.AngleAxis(yaw, transform.up) * Quaternion.AngleAxis(pitch, transform.right) * tail[i].rotation;
            }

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

    /// <summary>
    /// Gives the Primal Behemoth's three heads small independent movements, and fills the join where each head
    /// meets the body with a thick fur collar so the heads sit into the shoulders instead of on skinny necks.
    /// </summary>
    public sealed class BehemothLife : MonoBehaviour
    {
        private readonly List<Transform> heads = new List<Transform>();
        private readonly List<Quaternion> rest = new List<Quaternion>();
        private float phase;

        private void Start()
        {
            phase = Random.value * 10f;
            Transform[] all = GetComponentsInChildren<Transform>(true);
            foreach (Transform t in all)
            {
                if (t.name == "vc_part-Head" || t.name == "vc_part-Neck" || t.name == "vc_part-Neck1")
                {
                    heads.Add(t);
                }
            }

            try
            {
                Collars();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Valheim Classes could not blend the Behemoth heads: " + e);
            }
        }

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
                Destroy(col);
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

        private void LateUpdate()
        {
            float t = Time.time + phase;
            for (int i = 0; i < heads.Count; i++)
            {
                Transform h = heads[i];
                if (h == null)
                {
                    continue;
                }

                float offset = i * 1.9f;
                float yaw = (Mathf.Sin((t * 0.55f) + offset) * 9f) + (Mathf.Sin((t * 0.23f) + offset) * 5f);
                float pitch = Mathf.Sin((t * 0.9f) + offset) * 4f;
                float roll = Mathf.Sin((t * 0.4f) + offset) * 2.5f;
                h.rotation = Quaternion.AngleAxis(yaw, transform.up) * Quaternion.AngleAxis(pitch, transform.right) * Quaternion.AngleAxis(roll, transform.forward) * h.rotation;
            }
        }
    }
}
