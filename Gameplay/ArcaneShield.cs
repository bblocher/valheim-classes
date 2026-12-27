using System.Collections.Generic;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Wizard Arcane Shield. A pool of absorb carried on a class status, drawn as a blue ward around the Wizard.
    /// The caster's client publishes the ward and each hit it takes, so nearby clients draw and hear it too.
    /// </summary>
    internal static class ArcaneShield
    {
        /// <summary>
        /// The status that holds the absorb pool.
        /// </summary>
        internal const string Status = "vc_arcane";

        private const string UpKey = "vc_arcane_up";
        private const string HitKey = "vc_arcane_hits";
        private const float Radius = 1.25f;

        private sealed class Show
        {
            public Player Player;
            public GameObject Root;
            public Material Skin;
            public ParticleSystem Motes;
            public readonly Transform[] Rings = new Transform[3];
            public Material Line;
            public int Hits;
            public float Flash;
            public float Carry;
        }

        private static readonly Dictionary<int, Show> shown = new Dictionary<int, Show>();
        private static readonly List<int> gone = new List<int>();
        private static int hits;
        private static AudioClip raise;
        private static AudioClip strike;
        private static AudioClip shatter;

        /// <summary>
        /// The damage a ward raised by this Wizard soaks: grows with level and Intelligence, less any armor penalty.
        /// </summary>
        /// <param name="player">The Wizard. Null gives the catalog number.</param>
        /// <param name="skill">The Arcane Shield row.</param>
        /// <returns>The absorb pool.</returns>
        internal static float Absorb(Player player, SkillDef skill)
        {
            if (player == null)
            {
                return skill.A;
            }

            return skill.A * SkillMath.Power(player) * SkillMath.Growth(player) * (1f + (Progress.AttributePoints(player, "int") * 0.003f));
        }

        /// <summary>
        /// Raises the ward on the local Wizard.
        /// </summary>
        /// <param name="player">The Wizard.</param>
        /// <param name="skill">The Arcane Shield row.</param>
        internal static void Raise(Player player, SkillDef skill)
        {
            float absorb = Absorb(player, skill);
            Statuses.Clear(player, Status);
            Statuses.FromSkill(player, Status, "shield", SkillMath.Lasting(player, skill), skill.A, skill, true, delegate (ClassStatus status)
            {
                status.Absorb = absorb;
            });
        }

        /// <summary>
        /// Notes a hit the local ward soaked.
        /// </summary>
        /// <param name="character">The warded character.</param>
        internal static void Struck(Character character)
        {
            if (character != null && character == Player.m_localPlayer)
            {
                hits++;
            }
        }

        /// <summary>
        /// Publishes the local ward and keeps every ward on this client in step. Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            Player local = Player.m_localPlayer;
            ZDO mine = Zdo(local);
            if (mine != null && local.GetComponent<ZNetView>().IsOwner())
            {
                ClassStatus ward = Statuses.Find(local, Status);
                bool up = !local.IsDead() && ward != null && ward.Absorb > 0f;
                if (mine.GetInt(HitKey, 0) != hits)
                {
                    mine.Set(HitKey, hits);
                }

                if (mine.GetBool(UpKey, false) != up)
                {
                    mine.Set(UpKey, up);
                }
            }

            gone.Clear();
            foreach (KeyValuePair<int, Show> pair in shown)
            {
                gone.Add(pair.Key);
            }

            if (local != null || ZNet.instance != null)
            {
                List<Player> players = Player.GetAllPlayers();
                for (int i = 0; i < players.Count; i++)
                {
                    Player player = players[i];
                    ZDO zdo = Zdo(player);
                    if (zdo == null || player.IsDead())
                    {
                        continue;
                    }

                    int key = player.GetInstanceID();
                    Show show;
                    bool has = shown.TryGetValue(key, out show) && show.Root != null;
                    int count = zdo.GetInt(HitKey, 0);
                    if (has && count != show.Hits)
                    {
                        show.Hits = count;
                        show.Flash = 1f;
                        Burst(show.Player.transform.position, 25, 3f);
                        Sound(show.Player.transform.position, Strike(), 0.8f);
                    }

                    if (!zdo.GetBool(UpKey, false))
                    {
                        continue;
                    }

                    if (!has)
                    {
                        show = Build(player);
                        show.Hits = count;
                        shown[key] = show;
                        Sound(player.transform.position, Rise(), 0.8f);
                    }

                    gone.Remove(key);
                    Draw(show);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                Show show = shown[gone[i]];
                // Spent or expired, the ward shatters. A death or a logout just removes it.
                if (show.Player != null && !show.Player.IsDead())
                {
                    Burst(show.Player.transform.position, 110, 5.5f);
                    Sound(show.Player.transform.position, Shatter(), 0.9f);
                }

                Drop(show);
                shown.Remove(gone[i]);
            }
        }

        private static ZDO Zdo(Player player)
        {
            ZNetView view = player != null ? player.GetComponent<ZNetView>() : null;
            return view != null && view.IsValid() ? view.GetZDO() : null;
        }

        // The bubble stands apart from the player, so systems that hide the body leave it alone.
        private static Show Build(Player player)
        {
            Show show = new Show();
            show.Player = player;
            show.Root = new GameObject("vc-arcane-shield");

            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(ball.GetComponent<Collider>());
            ball.transform.SetParent(show.Root.transform, false);
            ball.transform.localScale = new Vector3(Radius * 1.8f, Radius * 2.1f, Radius * 1.8f);
            Shader shader = Shader.Find("Sprites/Default");
            show.Skin = new Material(shader);
            show.Line = new Material(shader);
            MeshRenderer renderer = ball.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = show.Skin;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            for (int r = 0; r < show.Rings.Length; r++)
            {
                GameObject ring = new GameObject("ring");
                ring.transform.SetParent(show.Root.transform, false);
                LineRenderer line = ring.AddComponent<LineRenderer>();
                line.sharedMaterial = show.Line;
                line.useWorldSpace = false;
                line.loop = true;
                line.widthMultiplier = 0.025f;
                line.positionCount = 40;
                for (int i = 0; i < 40; i++)
                {
                    float a = i / 40f * Mathf.PI * 2f;
                    line.SetPosition(i, new Vector3(Mathf.Cos(a) * Radius, Mathf.Sin(a) * Radius * 1.1f, 0f));
                }

                show.Rings[r] = ring.transform;
            }

            show.Motes = StormArt.Particles(show.Root.transform, "motes", 120, 0f);
            return show;
        }

        private static void Draw(Show show)
        {
            float dt = Time.deltaTime;
            Vector3 heart = show.Player.transform.position + (Vector3.up * 1.05f);
            show.Root.transform.position = heart;
            show.Flash = Mathf.Max(0f, show.Flash - (dt * 3.5f));
            float shimmer = 0.5f + (0.5f * Mathf.Sin(Time.time * 3f));
            show.Skin.color = new Color(0.25f, 0.55f, 1f, 0.09f + (0.04f * shimmer) + (0.3f * show.Flash));
            Color edge = new Color(0.55f, 0.85f, 1f, 0.45f + (0.2f * shimmer) + (0.35f * show.Flash));
            show.Line.color = edge;
            for (int r = 0; r < show.Rings.Length; r++)
            {
                show.Rings[r].localRotation = Quaternion.Euler(r == 2 ? 90f : 0f, (Time.time * (35f + (r * 20f))) + (r * 90f), 0f);
            }

            show.Carry += dt * 14f;
            while (show.Carry >= 1f)
            {
                show.Carry -= 1f;
                Vector3 out_ = Random.onUnitSphere * Radius;
                StormArt.Emit(show.Motes, heart + out_, Vector3.up * 0.25f, Random.Range(0.04f, 0.09f), 0.8f, edge);
            }
        }

        private static void Drop(Show show)
        {
            if (show.Root != null)
            {
                Object.Destroy(show.Root);
            }

            Object.Destroy(show.Skin);
            Object.Destroy(show.Line);
        }

        private static void Burst(Vector3 feet, int count, float speed)
        {
            GameObject root = new GameObject("vc-arcane-burst");
            root.transform.position = feet;
            ParticleSystem shards = StormArt.Particles(root.transform, "shards", count, 0.4f);
            for (int i = 0; i < count; i++)
            {
                Vector3 way = Random.onUnitSphere;
                Color color = Color.Lerp(new Color(0.2f, 0.45f, 1f, 0.95f), new Color(0.75f, 0.95f, 1f, 0.95f), Random.value);
                StormArt.Emit(shards, feet + (Vector3.up * 1.05f) + (way * Radius), way * Random.Range(speed * 0.4f, speed), Random.Range(0.05f, 0.16f), Random.Range(0.25f, 0.7f), color);
            }

            Object.Destroy(root, 1.5f);
        }

        private static void Sound(Vector3 point, AudioClip clip, float volume)
        {
            GameObject root = new GameObject("vc-arcane-sound");
            root.transform.position = point + Vector3.up;
            WildSounds.Play(root, clip, volume, false);
            Object.Destroy(root, clip.length + 0.3f);
        }

        // A rising glassy swell.
        private static AudioClip Rise()
        {
            if (raise == null)
            {
                raise = Make("vc_arcane_raise", 0.9f, delegate (float t, System.Random random)
                {
                    float sweep = (330f * t) + (330f * t * t);
                    float swell = Mathf.Clamp01(t / 0.25f) * Mathf.Clamp01((0.9f - t) / 0.45f);
                    return (Sine(sweep) + (0.6f * Sine(sweep * 1.5f)) + (0.3f * Sine(sweep * 3.01f))) * 0.3f * swell;
                });
            }

            return raise;
        }

        // A short ringing knock on crystal.
        private static AudioClip Strike()
        {
            if (strike == null)
            {
                strike = Make("vc_arcane_hit", 0.4f, delegate (float t, System.Random random)
                {
                    float ring = (Sine(880f * t) + (0.6f * Sine(1397f * t)) + (0.35f * Sine(2349f * t))) * 0.35f * Mathf.Exp(-t * 11f);
                    float knock = (float)((random.NextDouble() * 2.0) - 1.0) * 0.4f * Mathf.Exp(-t * 60f);
                    return (ring + knock) * Mathf.Clamp01((0.4f - t) / 0.05f);
                });
            }

            return strike;
        }

        // Breaking glass falling away.
        private static AudioClip Shatter()
        {
            if (shatter == null)
            {
                float[] shards = { 1760f, 2217f, 2794f, 3322f, 4186f };
                shatter = Make("vc_arcane_shatter", 0.9f, delegate (float t, System.Random random)
                {
                    float sum = (float)((random.NextDouble() * 2.0) - 1.0) * 0.5f * Mathf.Exp(-t * 14f);
                    for (int i = 0; i < shards.Length; i++)
                    {
                        float after = t - (i * 0.055f);
                        if (after > 0f)
                        {
                            sum += Sine(shards[i] * after) * 0.18f * Mathf.Exp(-after * 9f);
                        }
                    }

                    sum += Sine((420f - (200f * t)) * t) * 0.25f * Mathf.Exp(-t * 4f);
                    return sum * Mathf.Clamp01((0.9f - t) / 0.1f);
                });
            }

            return shatter;
        }

        private static float Sine(float turns)
        {
            return Mathf.Sin(turns * Mathf.PI * 2f);
        }

        private static AudioClip Make(string name, float seconds, System.Func<float, System.Random, float> wave)
        {
            const int rate = 22050;
            float[] data = new float[(int)(rate * seconds)];
            System.Random random = new System.Random(24);
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = Mathf.Clamp(wave(i / (float)rate, random), -1f, 1f);
            }

            return GroveCastVfx.Clip(name, data, rate);
        }
    }
}
