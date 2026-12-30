using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.Rendering;

namespace ValheimClasses.Gameplay
{
    // One open portal, on every client: the blue arch, its hum, and the step-through for the local player.
    internal sealed class SpirePortalBody : MonoBehaviour
    {
        internal static void CollectDownedTimer(System.Collections.Generic.Dictionary<string, float> timers)
        {
            if (nextTeleport > 0f)
            {
                timers["@portal"] = nextTeleport;
            }
        }

        internal static void WriteDownedTimer(float value)
        {
            nextTeleport = value;
        }

        private const float HalfWidth = 1.2f;
        private const float HalfHeight = 1.6f;
        private const float HalfDepth = 0.6f;
        private const float ArmSeconds = 0.75f;
        private const float PlayerCooldown = 10f;
        private const int RingPoints = 49;
        private const int Arms = 5;
        private const int ArmPoints = 20;
        private const int Motes = 28;

        private static float nextTeleport;
        private static Texture2D swirl;
        private static AudioClip hum;

        private readonly List<Material> owned = new List<Material>();
        private readonly List<LineRenderer> arms = new List<LineRenderer>();
        private readonly List<Transform> motes = new List<Transform>();
        private Transform shape;
        private Transform disc;
        private Light glow;
        private AudioSource sound;
        private ZNetView view;
        private float born;
        private float size;

        private void Start()
        {
            view = GetComponent<ZNetView>();
            born = Time.time;
            if (view != null && view.IsValid() && !GUIManager.IsHeadless())
            {
                Build();
            }
        }

        private void Update()
        {
            if (view == null || !view.IsValid())
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            long left = zdo.GetLong(SpirePortal.EndKey, 0L) - SpirePortal.Now();
            // A caster who disconnects leaves the portal behind, so whoever owns it clears it once it has run out.
            if (left < -2000L && view.IsOwner() && ZNetScene.instance != null)
            {
                ZNetScene.instance.Destroy(gameObject);
                return;
            }

            bool open = left > 0L;
            size = Mathf.MoveTowards(size, open ? 1f : 0f, Time.deltaTime * 2.5f);
            Animate();
            if (open && Time.time - born >= ArmSeconds)
            {
                StepThrough(zdo);
            }
        }

        private void StepThrough(ZDO zdo)
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.IsDead() || player.IsTeleporting() || Time.time < nextTeleport)
            {
                return;
            }

            Vector3 local = transform.InverseTransformPoint(player.transform.position);
            if (Mathf.Abs(local.x) > HalfWidth || Mathf.Abs(local.z) > HalfDepth || local.y < -1.5f || local.y > 2.5f)
            {
                return;
            }

            Vector3 target = zdo.GetVec3(SpirePortal.DestinationKey, Vector3.zero);
            if (target == Vector3.zero)
            {
                return;
            }

            if (ArcaneTravel.Go(player, target, transform.rotation))
            {
                nextTeleport = Time.time + PlayerCooldown;
            }
        }

        private void Build()
        {
            Material glowing = WizardSpire.Glow();
            if (glowing == null)
            {
                return;
            }

            shape = new GameObject("shape").transform;
            shape.SetParent(transform, false);
            shape.localPosition = new Vector3(0f, HalfHeight, 0f);
            shape.localScale = Vector3.zero;

            // The disc turns inside an oval holder, so it swirls while the outline stays an arch.
            Transform oval = new GameObject("oval").transform;
            oval.SetParent(shape, false);
            oval.localScale = new Vector3(HalfWidth, HalfHeight, 1f);
            disc = MakeDisc(oval, glowing);

            Ring("ring", glowing, new Color(0.7f, 0.92f, 1f, 1f), 0.11f);
            Ring("halo", glowing, new Color(0.2f, 0.55f, 1f, 0.35f), 0.42f);
            for (int i = 0; i < Arms; i++)
            {
                LineRenderer line = Line("arm", glowing, ArmPoints);
                line.startColor = new Color(0.75f, 0.95f, 1f, 0.9f);
                line.endColor = new Color(0.2f, 0.5f, 1f, 0.1f);
                line.startWidth = 0.09f;
                line.endWidth = 0.02f;
                arms.Add(line);
            }

            Material spark = new Material(glowing);
            spark.color = new Color(0.55f, 0.85f, 1f, 0.9f);
            owned.Add(spark);
            for (int i = 0; i < Motes; i++)
            {
                GameObject mote = new GameObject("mote");
                mote.transform.SetParent(shape, false);
                mote.transform.localScale = Vector3.one * 0.07f;
                mote.AddComponent<MeshFilter>().sharedMesh = WizardSpire.Orb();
                MeshRenderer renderer = mote.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = spark;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                motes.Add(mote.transform);
            }

            glow = new GameObject("light").AddComponent<Light>();
            glow.transform.SetParent(shape, false);
            glow.type = LightType.Point;
            glow.color = new Color(0.3f, 0.65f, 1f);
            glow.range = 12f;
            glow.shadows = LightShadows.None;
            StartSound();
        }

        private Transform MakeDisc(Transform parent, Material glowing)
        {
            const int sides = 48;
            Vector3[] points = new Vector3[sides + 1];
            Vector2[] uv = new Vector2[sides + 1];
            Color[] colors = new Color[sides + 1];
            int[] triangles = new int[sides * 6];
            uv[0] = new Vector2(0.5f, 0.5f);
            colors[0] = Color.white;
            for (int i = 0; i < sides; i++)
            {
                float turn = i * Mathf.PI * 2f / sides;
                points[i + 1] = new Vector3(Mathf.Cos(turn), Mathf.Sin(turn), 0f);
                uv[i + 1] = new Vector2(0.5f + (Mathf.Cos(turn) * 0.5f), 0.5f + (Mathf.Sin(turn) * 0.5f));
                colors[i + 1] = Color.white;
                int next = ((i + 1) % sides) + 1;
                int t = i * 6;
                triangles[t] = 0;
                triangles[t + 1] = next;
                triangles[t + 2] = i + 1;
                triangles[t + 3] = 0;
                triangles[t + 4] = i + 1;
                triangles[t + 5] = next;
            }

            Mesh mesh = new Mesh();
            mesh.vertices = points;
            mesh.uv = uv;
            mesh.colors = colors;
            mesh.triangles = triangles;
            GameObject go = new GameObject("disc");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            Material material = new Material(glowing);
            material.mainTexture = Swirl();
            material.color = Color.white;
            owned.Add(material);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        private LineRenderer Line(string name, Material glowing, int count)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(shape, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = glowing;
            line.positionCount = count;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 2;
            return line;
        }

        private void Ring(string name, Material glowing, Color color, float width)
        {
            LineRenderer line = Line(name, glowing, RingPoints);
            line.startColor = color;
            line.endColor = color;
            line.startWidth = width;
            line.endWidth = width;
            for (int i = 0; i < RingPoints; i++)
            {
                float turn = i * Mathf.PI * 2f / (RingPoints - 1);
                line.SetPosition(i, new Vector3(Mathf.Cos(turn) * HalfWidth, Mathf.Sin(turn) * HalfHeight, 0f));
            }
        }

        private void Animate()
        {
            if (shape == null)
            {
                return;
            }

            float time = Time.time;
            shape.localScale = Vector3.one * size;
            disc.localRotation = Quaternion.Euler(0f, 0f, time * -70f);
            for (int a = 0; a < arms.Count; a++)
            {
                for (int p = 0; p < ArmPoints; p++)
                {
                    float t = p / (float)(ArmPoints - 1);
                    float turn = (a * Mathf.PI * 2f / Arms) + (time * 2.2f) + (t * 3.6f);
                    float reach = 1f - (t * 0.92f);
                    arms[a].SetPosition(p, new Vector3(Mathf.Cos(turn) * HalfWidth * reach, Mathf.Sin(turn) * HalfHeight * reach, Mathf.Sin((t * 9f) + (time * 5f)) * 0.06f));
                }
            }

            for (int i = 0; i < motes.Count; i++)
            {
                float seed = i * 2.39996f;
                float life = Mathf.Repeat((time * (0.35f + ((i % 5) * 0.07f))) + (i / (float)Motes), 1f);
                float turn = seed + (time * 1.3f);
                float reach = 1.3f - life;
                motes[i].localPosition = new Vector3(Mathf.Cos(turn) * HalfWidth * reach, Mathf.Sin(turn) * HalfHeight * reach, Mathf.Sin(seed + (time * 3f)) * 0.35f);
                motes[i].localScale = Vector3.one * (0.04f + (0.06f * Mathf.Sin(Mathf.PI * life)));
            }

            glow.intensity = (1.8f + (0.5f * Mathf.Sin(time * 6f))) * size;
            if (sound != null)
            {
                State.ClassAudio.Apply(sound, 0.45f * size, true);
            }
        }

        private void StartSound()
        {
            sound = gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.clip = Hum();
            sound.loop = true;
            sound.spatialBlend = 1f;
            sound.dopplerLevel = 0f;
            sound.rolloffMode = AudioRolloffMode.Linear;
            sound.minDistance = 2f;
            sound.maxDistance = 20f;
            sound.volume = 0f;
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    sound.outputAudioMixerGroup = groups[0];
                }
            }

            sound.Play();
        }

        // Two seconds of low drone with a slow shimmer. Every tone completes whole cycles, so it loops cleanly.
        private static AudioClip Hum()
        {
            if (hum != null)
            {
                return hum;
            }

            const int rate = 22050;
            float[] data = new float[rate * 2];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float wobble = 0.5f + (0.5f * Mathf.Sin(Mathf.PI * 2f * 3f * t));
                data[i] = (Mathf.Sin(Mathf.PI * 2f * 98f * t) * 0.28f)
                    + (Mathf.Sin(Mathf.PI * 2f * 147f * t) * 0.14f)
                    + (Mathf.Sin(Mathf.PI * 2f * 588f * t) * 0.05f * wobble)
                    + (Mathf.Sin(Mathf.PI * 2f * 881f * t) * 0.03f * (1f - wobble));
            }

            int next = 0;
            hum = AudioClip.Create("vc_spire_portal_hum", data.Length, 1, rate, false, delegate (float[] buffer)
            {
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = data[next % data.Length];
                    next++;
                }
            });
            return hum;
        }

        // Blue spiral that is solid toward the rim and bright along its arms.
        private static Texture2D Swirl()
        {
            if (swirl != null)
            {
                return swirl;
            }

            const int size = 128;
            swirl = new Texture2D(size, size, TextureFormat.RGBA32, false);
            swirl.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = ((x + 0.5f) / size * 2f) - 1f;
                    float dy = ((y + 0.5f) / size * 2f) - 1f;
                    float r = Mathf.Sqrt((dx * dx) + (dy * dy));
                    float band = 0.5f + (0.5f * Mathf.Sin((Mathf.Atan2(dy, dx) * 3f) + (r * 11f)));
                    float noise = Mathf.PerlinNoise(x * 0.09f, y * 0.09f);
                    Color color = Color.Lerp(new Color(0.03f, 0.12f, 0.5f), new Color(0.45f, 0.85f, 1f), (band * band * 0.8f) + (noise * 0.25f));
                    color.a = r >= 1f ? 0f : Mathf.Clamp01(0.6f + (0.35f * band)) * Mathf.Clamp01((1f - r) * 12f);
                    swirl.SetPixel(x, y, color);
                }
            }

            swirl.Apply();
            return swirl;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < owned.Count; i++)
            {
                Destroy(owned[i]);
            }
        }
    }
}
