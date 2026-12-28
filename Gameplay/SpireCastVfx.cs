using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Blue arcane motes, crackling blue-white arcs, and a soft blue glow on both hands while a wizard casts Spire Portal.
    /// The caster's client marks the cast on its own player, so every client nearby can show the effect.
    /// </summary>
    internal static class SpireCastVfx
    {
        private const string CastKey = "vc_spire_cast";
        private const int ArcsPerHand = 3;
        private const int ArcPoints = 7;
        private const float ArcSeconds = 0.06f;

        private sealed class Hands
        {
            public GameObject Root;
            public ParticleSystem Motes;
            public ParticleSystem Sparks;
            public readonly LineRenderer[] Arcs = new LineRenderer[ArcsPerHand * 2];
            public readonly Light[] Lights = new Light[2];
            public readonly Transform[] Bones = new Transform[2];
            public readonly float[] NextArc = new float[ArcsPerHand * 2];
            public float MoteCarry;
            public float SparkCarry;
            public float Age;
            public AudioSource Sound;
        }

        private static readonly Dictionary<int, Hands> shown = new Dictionary<int, Hands>();
        private static readonly List<int> gone = new List<int>();
        private static Material lineMaterial;

        /// <summary>
        /// Marks the local wizard's Spire Portal cast for other clients and keeps each casting wizard's hand effects in step.
        /// Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            Player local = Player.m_localPlayer;
            if (local != null)
            {
                ZNetView view = local.GetComponent<ZNetView>();
                if (view != null && view.IsValid() && view.IsOwner())
                {
                    bool casting = SkillCast.CastingArcaneTravel(local) && !local.IsDead();
                    ZDO zdo = view.GetZDO();
                    if (zdo != null && zdo.GetBool(CastKey, false) != casting)
                    {
                        zdo.Set(CastKey, casting);
                    }
                }
            }

            gone.Clear();
            foreach (KeyValuePair<int, Hands> pair in shown)
            {
                gone.Add(pair.Key);
            }

            if (Player.m_localPlayer != null || ZNet.instance != null)
            {
                List<Player> players = Player.GetAllPlayers();
                for (int i = 0; i < players.Count; i++)
                {
                    Player player = players[i];
                    if (player == null || !IsCasting(player))
                    {
                        continue;
                    }

                    int key = player.GetInstanceID();
                    Hands hands;
                    if (!shown.TryGetValue(key, out hands) || hands.Root == null)
                    {
                        hands = Build(player);
                        shown[key] = hands;
                    }

                    gone.Remove(key);
                    Update(player, hands);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                Hands hands = shown[gone[i]];
                if (hands.Root != null)
                {
                    Object.Destroy(hands.Root);
                }

                shown.Remove(gone[i]);
            }
        }

        private static bool IsCasting(Player player)
        {
            if (player.IsDead())
            {
                return false;
            }

            if (player == Player.m_localPlayer)
            {
                return SkillCast.CastingArcaneTravel(player);
            }

            ZNetView view = player.GetComponent<ZNetView>();
            return view != null && view.IsValid() && view.GetZDO() != null && view.GetZDO().GetBool(CastKey, false);
        }

        private static Hands Build(Player player)
        {
            Hands hands = new Hands();
            hands.Root = new GameObject("vc_spire_cast_hands");
            hands.Motes = StormArt.Particles(hands.Root.transform, "motes", 400, -0.04f);
            hands.Sparks = StormArt.Particles(hands.Root.transform, "sparks", 400, 0.6f);

            if (lineMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    lineMaterial = new Material(shader);
                }
            }

            for (int i = 0; i < hands.Arcs.Length; i++)
            {
                GameObject go = new GameObject("arc");
                go.transform.SetParent(hands.Root.transform, false);
                LineRenderer line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = ArcPoints;
                line.sharedMaterial = lineMaterial;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.numCapVertices = 2;
                hands.Arcs[i] = line;
            }

            for (int side = 0; side < 2; side++)
            {
                GameObject go = new GameObject("glow");
                go.transform.SetParent(hands.Root.transform, false);
                Light light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(0.35f, 0.65f, 1f);
                light.range = 2.6f;
                light.intensity = 1.1f;
                light.shadows = LightShadows.None;
                hands.Lights[side] = light;
            }

            Animator animator = player.GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                hands.Bones[0] = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                hands.Bones[1] = animator.GetBoneTransform(HumanBodyBones.RightHand);
            }

            AudioSource source = hands.Root.AddComponent<AudioSource>();
            source.clip = WizardSounds.CastLoop(WizardCastVfx.KindArcane);
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 6f;
            source.maxDistance = 28f;
            State.ClassAudio.Apply(source, 0.52f, State.ClassAudio.IsLocalPlayer(player));
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            source.Play();
            hands.Sound = source;
            return hands;
        }

        // The hand bone when the model has one, otherwise a spot in front of the chest on that side.
        private static Vector3 HandPoint(Player player, Hands hands, int side)
        {
            if (hands.Bones[side] != null)
            {
                return hands.Bones[side].position;
            }

            Transform body = player.transform;
            return body.position + (Vector3.up * 1.25f) + (body.forward * 0.4f) + (body.right * (side == 0 ? -0.28f : 0.28f));
        }

        private static void Update(Player player, Hands hands)
        {
            float dt = Time.deltaTime;
            hands.Age += dt;
            hands.Root.transform.position = player.transform.position;
            if (hands.Sound != null)
            {
                hands.Sound.pitch = 0.95f + (0.25f * Mathf.Clamp01(hands.Age / 3.5f));
            }
            Vector3 left = HandPoint(player, hands, 0);
            Vector3 right = HandPoint(player, hands, 1);

            for (int side = 0; side < 2; side++)
            {
                Vector3 at = side == 0 ? left : right;
                hands.Lights[side].transform.position = at;
                hands.Lights[side].intensity = 1f + (Mathf.PerlinNoise(Time.time * 9f, side * 3.7f) * 0.6f);
            }

            // Soft blue motes drift up and outward from each palm.
            hands.MoteCarry += dt * 36f;
            while (hands.MoteCarry >= 1f)
            {
                hands.MoteCarry -= 1f;
                Vector3 at = Random.value < 0.5f ? left : right;
                Vector3 velocity = (Random.insideUnitSphere * 0.25f) + (Vector3.up * Random.Range(0.25f, 0.6f));
                Color color = Color.Lerp(new Color(0.25f, 0.55f, 1f, 0.85f), new Color(0.6f, 0.85f, 1f, 0.9f), Random.value);
                StormArt.Emit(hands.Motes, at + (Random.insideUnitSphere * 0.05f), velocity, Random.Range(0.05f, 0.11f), Random.Range(0.7f, 1.3f), color);
            }

            // Small bright sparks jump off the hands.
            hands.SparkCarry += dt * 22f;
            while (hands.SparkCarry >= 1f)
            {
                hands.SparkCarry -= 1f;
                Vector3 at = Random.value < 0.5f ? left : right;
                StormArt.Emit(hands.Sparks, at, Random.onUnitSphere * Random.Range(0.8f, 1.8f), Random.Range(0.025f, 0.05f), Random.Range(0.12f, 0.3f), new Color(0.8f, 0.92f, 1f, 1f));
            }

            for (int i = 0; i < hands.Arcs.Length; i++)
            {
                LineRenderer line = hands.Arcs[i];
                if (line == null)
                {
                    continue;
                }

                if (Time.time < hands.NextArc[i])
                {
                    continue;
                }

                hands.NextArc[i] = Time.time + ArcSeconds + (Random.value * ArcSeconds);
                int side = i / ArcsPerHand;
                Vector3 from = side == 0 ? left : right;
                Vector3 to;
                // One arc on each hand sometimes leaps across to the other hand.
                if (i % ArcsPerHand == 0 && Random.value < 0.45f)
                {
                    to = side == 0 ? right : left;
                }
                else
                {
                    to = from + (Random.onUnitSphere * Random.Range(0.18f, 0.45f));
                }

                bool lit = Random.value < 0.8f;
                line.enabled = lit;
                if (!lit)
                {
                    continue;
                }

                float span = Vector3.Distance(from, to);
                float width = Random.value < 0.3f ? 0.035f : 0.02f;
                line.startWidth = width;
                line.endWidth = width * 0.6f;
                Color core = Random.value < 0.5f ? new Color(0.85f, 0.95f, 1f, 1f) : new Color(0.45f, 0.75f, 1f, 0.95f);
                line.startColor = core;
                line.endColor = new Color(core.r, core.g, core.b, 0.6f);
                Vector3 direction = span > 0.001f ? (to - from) / span : Vector3.up;
                Vector3 a = Vector3.Cross(direction, Mathf.Abs(direction.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                Vector3 b = Vector3.Cross(direction, a).normalized;
                float jitter = Mathf.Clamp(span * 0.18f, 0.03f, 0.12f);
                for (int p = 0; p < ArcPoints; p++)
                {
                    float t = p / (float)(ArcPoints - 1);
                    Vector3 point = Vector3.Lerp(from, to, t);
                    if (p > 0 && p < ArcPoints - 1)
                    {
                        point += ((a * Random.Range(-1f, 1f)) + (b * Random.Range(-1f, 1f))) * jitter;
                    }

                    line.SetPosition(p, point);
                }
            }
        }
    }
}
