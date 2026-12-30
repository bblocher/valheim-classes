using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    // Visuals and melodies for Bard songs. Every machine builds these from the songs published on each bard.
    internal static class BardFx
    {
        private const float Volume = 0.3f;
        private const float EchoVolume = 0.16f;
        private const float EchoEvery = 16f;
        private const int MaxAllies = 8;

        private sealed class Playing
        {
            public string Key;
            public float NextEcho;
        }

        private static readonly Dictionary<string, BardAura> auras = new Dictionary<string, BardAura>();
        private static readonly Dictionary<string, Playing> playing = new Dictionary<string, Playing>();
        private static readonly HashSet<string> seen = new HashSet<string>();
        private static readonly List<string> drop = new List<string>();
        private static readonly Dictionary<string, Task<float[]>> renders = new Dictionary<string, Task<float[]>>();
        private static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private static Material noteMaterial;
        private static Material bubbleMaterial;
        private static Material chevronMaterial;
        private static int warmed;

        private static bool Visible
        {
            get { return Player.m_localPlayer != null && (ZNet.instance == null || !ZNet.instance.IsDedicated()); }
        }

        internal static void Sync()
        {
            BardLayers.Sync(Visible);
            if (!Visible)
            {
                return;
            }

            bool layered = BardLayers.Enabled;
            if (!layered)
            {
                Warm();
            }
            seen.Clear();
            List<BardKit.Heard> all = BardKit.All;
            List<Player> players = GameRefs.Players;
            for (int i = 0; i < all.Count; i++)
            {
                BardKit.Heard h = all[i];
                if (h.Bard == null)
                {
                    continue;
                }

                string id = h.Song.Button;
                string slot = h.Bard.GetInstanceID() + ":" + id;
                seen.Add(slot);
                if (!layered)
                {
                    Music(slot, h);
                }
                Keep(slot, h.Bard, id, 1f);
                if (BardKit.OnFoes(id))
                {
                    continue;
                }

                int shown = 0;
                for (int j = 0; j < players.Count && shown < MaxAllies; j++)
                {
                    Player ally = players[j];
                    if (ally == null || ally == h.Bard || ally.IsDead() || !BardKit.Covers(h, ally))
                    {
                        continue;
                    }

                    string key = "ally" + ally.GetInstanceID() + ":" + id;
                    if (seen.Add(key))
                    {
                        Keep(key, ally, id, 0.5f);
                        shown++;
                    }
                }
            }

            drop.Clear();
            foreach (KeyValuePair<string, BardAura> pair in auras)
            {
                if (!seen.Contains(pair.Key))
                {
                    drop.Add(pair.Key);
                }
            }

            for (int i = 0; i < drop.Count; i++)
            {
                if (auras[drop[i]] != null)
                {
                    auras[drop[i]].Ending = true;
                }

                auras.Remove(drop[i]);
            }

            drop.Clear();
            foreach (string key in playing.Keys)
            {
                if (!seen.Contains(key))
                {
                    drop.Add(key);
                }
            }

            for (int i = 0; i < drop.Count; i++)
            {
                playing.Remove(drop[i]);
            }
        }

        private static void Keep(string key, Player who, string id, float strength)
        {
            BardAura aura;
            if (auras.TryGetValue(key, out aura) && aura != null)
            {
                return;
            }

            auras[key] = BardAura.Make(who, id, strength, System.Array.IndexOf(BardKit.Songs, id));
        }

        internal static void CalmMark(Character foe, BardCalm calm)
        {
            if (Visible)
            {
                BardAura.Make(foe, BardKit.Calm, 0.6f, 0).Calm = calm;
            }
        }

        // ---- Music ----

        private static void Warm()
        {
            // Render one melody at a time off the main thread for anyone near a bard.
            if (warmed >= BardKit.Songs.Length)
            {
                return;
            }

            if (warmed == 0)
            {
                bool any = false;
                List<Player> players = GameRefs.Players;
                for (int i = 0; i < players.Count; i++)
                {
                    any |= players[i] != null && ClassSave.GetClassId(players[i]) == "bard";
                }

                if (!any)
                {
                    return;
                }
            }
            else if (!Render(BardKit.Songs[warmed - 1]).IsCompleted)
            {
                return;
            }

            Render(BardKit.Songs[warmed++]);
        }

        private static Task<float[]> Render(string id)
        {
            Task<float[]> task;
            if (!renders.TryGetValue(id, out task))
            {
                task = Task.Run(() => BardMelody.Render(id));
                renders[id] = task;
            }

            return task;
        }

        private static AudioClip Clip(string id)
        {
            AudioClip clip;
            if (clips.TryGetValue(id, out clip) && clip != null)
            {
                return clip;
            }

            Task<float[]> task = Render(id);
            if (!task.IsCompleted || task.IsFaulted || task.Result == null)
            {
                return null;
            }

            clip = GroveCastVfx.Clip("vc_bard_" + id, task.Result, BardMelody.Rate);
            clips[id] = clip;
            return clip;
        }

        private static void Music(string slot, BardKit.Heard h)
        {
            Playing p;
            playing.TryGetValue(slot, out p);
            bool fresh = p == null || p.Key != h.Key;
            if (!fresh && Time.time < p.NextEcho)
            {
                return;
            }

            AudioClip clip = Clip(h.Song.Button);
            if (clip == null)
            {
                return;
            }

            if (p == null)
            {
                p = new Playing();
                playing[slot] = p;
            }

            p.Key = h.Key;
            float left = BardKit.Left(h);
            p.NextEcho = left < EchoEvery + 5f ? float.MaxValue : Time.time + EchoEvery;
            // Walking into range of a song that began a while ago stays quiet.
            if (fresh && h.Bard != Player.m_localPlayer && left < SkillMath.SongBaseSeconds - 6f)
            {
                return;
            }

            bool local = ClassAudio.IsLocalPlayer(h.Bard);
            if (ClassAudio.ScaleFor(local) <= 0.0001f)
            {
                return;
            }

            GameObject go = new GameObject("vc-bard-melody");
            go.transform.position = h.Bard.transform.position + (Vector3.up * 1.4f);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 6f;
            source.maxDistance = 30f;
            ClassAudio.ApplyBardMusic(source, fresh ? Volume : EchoVolume, local);
            ClassAudio.RouteSfxMixer(source);
            source.Play();
            UnityEngine.Object.Destroy(go, clip.length + 0.25f);
        }

        // ---- Art ----

        internal static Material Notes()
        {
            if (noteMaterial == null)
            {
                noteMaterial = Paint(delegate (float x, float y)
                {
                    // An eighth note: tilted head, stem, and flag.
                    float hx = (x - 0.38f) / 0.2f, hy = (y - 0.24f) / 0.15f;
                    float head = Mathf.Clamp01((1f - Mathf.Sqrt((hx * hx) + (hy * hy))) * 6f);
                    float stem = y > 0.24f && y < 0.9f ? Mathf.Clamp01(1f - (Mathf.Abs(x - 0.55f) / 0.05f)) * 2f : 0f;
                    float along = (x - 0.55f) / 0.28f;
                    float flag = along >= 0f && along <= 1f ? Mathf.Clamp01(1f - (Mathf.Abs(y - (0.86f - (0.28f * along * along))) / 0.07f)) * 2f : 0f;
                    return Mathf.Clamp01(Mathf.Max(head, Mathf.Max(stem, flag)));
                });
            }

            return noteMaterial;
        }

        internal static Material Chevron()
        {
            if (chevronMaterial == null)
            {
                chevronMaterial = Paint(delegate (float x, float y)
                {
                    // An upward chevron, like a load being lifted.
                    float dx = Mathf.Abs(x - 0.5f);
                    float edge = Mathf.Abs(y - (0.72f - dx));
                    return dx > 0.4f ? 0f : Mathf.Clamp01((0.13f - edge) * 14f) * Mathf.Clamp01((0.4f - dx) * 20f);
                });
            }

            return chevronMaterial;
        }

        internal static Material Bubble()
        {
            if (bubbleMaterial == null)
            {
                bubbleMaterial = Paint(delegate (float x, float y)
                {
                    float r = Mathf.Sqrt(((x - 0.5f) * (x - 0.5f)) + ((y - 0.5f) * (y - 0.5f))) * 2f;
                    return Mathf.Clamp01(1f - (Mathf.Abs(r - 0.78f) / 0.14f)) + (r < 0.78f ? 0.12f : 0f);
                });
            }

            return bubbleMaterial;
        }

        private static Material Paint(System.Func<float, float, float> alpha)
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha((x + 0.5f) / size, (y + 0.5f) / size))));
                }
            }

            tex.Apply();
            return NecroVfx.Skin(tex, 3000);
        }
    }

    internal sealed class BardAura : MonoBehaviour
    {
        internal bool Ending;
        internal BardCalm Calm;
        private Character who;
        private string id;
        private float strength;
        private float radius;
        private float age;
        private float fade;
        private float owed;
        private float noteOwed;
        private int count;
        private Color a;
        private Color b;
        private ParticleSystem motes;
        private ParticleSystem notes;
        private LineRenderer ring;
        private readonly Vector3[] points = new Vector3[72];

        internal static BardAura Make(Character who, string id, float strength, int layer)
        {
            GameObject go = new GameObject("vc-bard-" + id);
            go.transform.position = who.transform.position;
            BardAura aura = go.AddComponent<BardAura>();
            aura.who = who;
            aura.id = id;
            aura.strength = strength;
            aura.radius = 0.75f + (0.07f * (layer % 5));
            aura.Colors();
            aura.motes = StormArt.Particles(go.transform, "motes", 80, 0f);
            aura.notes = StormArt.Particles(go.transform, "notes", 16, 0f);
            aura.notes.GetComponent<ParticleSystemRenderer>().sharedMaterial = BardFx.Notes();
            if (id == BardKit.Swim)
            {
                aura.motes.GetComponent<ParticleSystemRenderer>().sharedMaterial = BardFx.Bubble();
            }

            if (id == BardKit.Carry)
            {
                aura.motes.GetComponent<ParticleSystemRenderer>().sharedMaterial = BardFx.Chevron();
            }

            aura.ring = NecroVfx.Line(go.transform, StormArt.Plain());
            aura.ring.useWorldSpace = false;
            aura.ring.loop = true;
            aura.ring.positionCount = aura.points.Length;
            aura.ring.widthMultiplier = 0.035f;
            aura.ring.startColor = aura.ring.endColor = Color.clear;
            return aura;
        }

        private void Colors()
        {
            switch (id)
            {
                case BardKit.Speed: a = new Color(1f, 0.85f, 0.35f); b = new Color(1f, 0.97f, 0.75f); break;
                case BardKit.Stamina: a = new Color(1f, 0.55f, 0.2f); b = new Color(1f, 0.75f, 0.35f); break;
                case BardKit.Heal: a = new Color(0.45f, 1f, 0.55f); b = new Color(0.8f, 1f, 0.8f); break;
                case BardKit.Swim: a = new Color(0.25f, 0.85f, 0.85f); b = new Color(0.6f, 0.95f, 1f); break;
                case BardKit.Calm: a = new Color(0.75f, 0.6f, 1f); b = new Color(0.92f, 0.85f, 1f); break;
                case BardKit.Eitr: a = new Color(0.3f, 0.5f, 1f); b = new Color(0.65f, 0.8f, 1f); break;
                case BardKit.Glide: a = new Color(0.9f, 0.97f, 1f); b = new Color(0.65f, 0.85f, 1f); break;
                case BardKit.Work: a = new Color(0.95f, 0.62f, 0.22f); b = new Color(1f, 0.82f, 0.5f); break;
                case BardKit.Carry: a = new Color(1f, 0.5f, 0.5f); b = new Color(1f, 0.78f, 0.7f); break;
                case BardKit.Haste: a = new Color(1f, 0.3f, 0.8f); b = new Color(1f, 0.7f, 0.95f); break;
                default: a = new Color(1f, 0.2f, 0.25f); b = new Color(0.7f, 0.1f, 0.3f); break;
            }
        }

        private Color Tint(Color c, float alpha)
        {
            c.a = alpha * fade * Mathf.Lerp(0.6f, 1f, strength);
            return c;
        }

        private static Vector3 Around(float angle, float r, float y)
        {
            return new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r);
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (who == null || who.IsDead() || (Calm != null && Time.time >= Calm.Until))
            {
                Ending = true;
            }

            fade = Mathf.MoveTowards(fade, Ending ? 0f : 1f, dt / 0.8f);
            if (Ending && fade <= 0f)
            {
                gone += dt;
                if (gone > 1.5f || motes.particleCount + notes.particleCount == 0)
                {
                    Destroy(gameObject);
                    return;
                }
            }

            if (who != null)
            {
                transform.position = who.transform.position;
            }

            DrawRing();
            if (Ending)
            {
                return;
            }

            owed += dt * Rate() * strength;
            while (owed >= 1f)
            {
                owed -= 1f;
                Mote(count++);
            }

            noteOwed += dt * 1.6f * strength;
            if (noteOwed >= 1f)
            {
                noteOwed = 0f;
                float angle = Random.value * Mathf.PI * 2f;
                float top = Calm != null ? who.GetHeight() : 1.3f;
                bool down = id == BardKit.Calm;
                StormArt.Emit(notes, transform.position + Around(angle, radius, top + (down ? 0.8f : 0f)),
                    new Vector3(0f, down ? -0.3f : 0.45f, 0f), 0.26f, 1.8f, Tint(b, 0.75f));
            }
        }

        private float gone;

        private float Rate()
        {
            switch (id)
            {
                case BardKit.Speed: return 16f;
                case BardKit.Haste: return 2.5f;
                case BardKit.Calm: return 6f;
                case BardKit.Dirge: return 14f;
                case BardKit.Work: return 2f;
                case BardKit.Carry: return 3f;
                default: return 10f;
            }
        }

        private void Mote(int n)
        {
            Vector3 at = transform.position;
            float angle = Random.value * Mathf.PI * 2f;
            Color c = Tint(Color.Lerp(a, b, Random.value), 0.7f);
            Vector3 out1 = Around(angle, 1f, 0f);
            Vector3 side = new Vector3(-out1.z, 0f, out1.x);
            switch (id)
            {
                case BardKit.Speed: // streaks trailing behind the feet
                    StormArt.Emit(motes, at + Around(angle, 0.45f, Random.Range(0.1f, 0.9f)), (-who.transform.forward * 1.6f) + (Vector3.up * 0.1f), 0.12f, 0.7f, c);
                    break;
                case BardKit.Stamina: // embers hopping up on the beat
                    StormArt.Emit(motes, at + Around(angle, radius, 0.15f), (Vector3.up * Random.Range(0.9f, 1.5f)) + (side * 0.3f), 0.11f, 0.8f, c);
                    break;
                case BardKit.Heal: // two slow spirals
                    angle = (age * 2.2f) + ((n % 2) * Mathf.PI);
                    StormArt.Emit(motes, at + Around(angle, 0.6f, 0.2f + Mathf.Repeat(age * 0.7f, 1.6f)), Vector3.up * 0.2f, 0.16f, 1.3f, c);
                    break;
                case BardKit.Swim: // rising bubbles
                    StormArt.Emit(motes, at + Around(angle, Random.Range(0.3f, 0.8f), 0.6f), Vector3.up * Random.Range(0.4f, 0.8f), Random.Range(0.08f, 0.16f), 1.5f, c);
                    break;
                case BardKit.Work: // each beat strikes a small spray of sparks and a puff of dust, stepping around the body
                    angle = n * 2.4f;
                    out1 = Around(angle, 1f, 0f);
                    side = new Vector3(-out1.z, 0f, out1.x);
                    Vector3 strike = at + Around(angle, radius, 0.35f);
                    int sparks = strength < 1f ? 3 : 5;
                    for (int i = 0; i < sparks; i++)
                    {
                        Vector3 fly = (out1 * Random.Range(0.4f, 1f)) + (side * Random.Range(-0.8f, 0.8f)) + (Vector3.up * Random.Range(0.5f, 1.3f));
                        StormArt.Emit(motes, strike, fly, 0.07f, 0.45f, Tint(b, 0.8f));
                    }

                    StormArt.Emit(motes, strike, (out1 * 0.2f) + (Vector3.up * 0.15f), 0.45f, 1.2f, Tint(a, 0.2f));
                    break;
                case BardKit.Carry: // chevrons lifting in turn on either side of the shoulders
                    side = who.transform.right * (n % 2 == 0 ? 1f : -1f);
                    StormArt.Emit(motes, at + (side * radius) + (who.transform.forward * Random.Range(-0.3f, 0.3f)) + (Vector3.up * 0.5f), Vector3.up * 0.7f, 0.3f, 1.4f, c);
                    break;
                case BardKit.Calm: // motes drifting down from above
                    StormArt.Emit(motes, at + Around(angle, Random.Range(0.2f, 0.9f), who.GetHeight() + 0.8f), Vector3.down * 0.35f, 0.13f, 2.2f, c);
                    break;
                case BardKit.Eitr: // sparks drawn inward to the chest
                    Vector3 from = Around(angle, 1.3f, Random.Range(0.5f, 2f));
                    StormArt.Emit(motes, at + from, (new Vector3(0f, 1.2f, 0f) - from) * 0.9f, 0.1f, 1f, c);
                    break;
                case BardKit.Glide: // a wide swirl under the feet
                    StormArt.Emit(motes, at + Around(angle, 0.9f, 0.05f), (side * 1.4f) + (Vector3.up * 0.35f), 0.18f, 1.1f, c);
                    break;
                case BardKit.Haste: // quick crossing slashes in front of the body, alternating sides
                    Vector3 fwd = who.transform.forward;
                    Vector3 across = who.transform.right * (n % 2 == 0 ? 1f : -1f);
                    Vector3 mid = at + (fwd * 0.55f) + (Vector3.up * 1.15f);
                    int dots = strength < 1f ? 4 : 7;
                    for (int i = 0; i < dots; i++)
                    {
                        float u = (i / (float)(dots - 1)) - 0.5f;
                        Vector3 p = mid + (across * (u * 1.1f)) + (Vector3.up * (u * 0.8f)) + (fwd * (0.2f - (u * u * 0.8f)));
                        StormArt.Emit(motes, p, ((across * 0.9f) + (Vector3.up * 0.6f)) * 1.2f, 0.1f, 0.25f + ((u + 0.5f) * 0.2f), Tint(Color.Lerp(a, b, u + 0.5f), 0.85f));
                    }

                    break;
                default: // sharp bursts outward
                    StormArt.Emit(motes, at + Around(angle, 0.5f, 1.1f), out1 * 3f, 0.12f, 0.6f, c);
                    break;
            }
        }

        private void DrawRing()
        {
            float r = radius;
            float y = 0.12f;
            float alpha = 0.35f;
            float waves = 0f, depth = 0f, lift = 0f, spin = 1f;
            switch (id)
            {
                case BardKit.Speed: waves = 3f; depth = 0.08f; spin = 5f; break;
                case BardKit.Stamina: r += 0.12f * Mathf.Abs(Mathf.Sin(age * 5.2f)); break;
                case BardKit.Heal: waves = 2f; lift = 0.12f; y = 0.3f; break;
                case BardKit.Swim: waves = 6f; lift = 0.08f; y = 0.5f; spin = 2f; break;
                case BardKit.Calm: r = 0.4f; y = (who != null ? who.GetHeight() : 1.8f) + 0.3f; waves = 1f; lift = 0.1f; break;
                case BardKit.Eitr: waves = 5f; depth = 0.18f; spin = -0.8f; break;
                case BardKit.Glide: r = 1.1f; waves = 4f; lift = 0.06f; spin = 3f; alpha = 0.25f; break;
                case BardKit.Haste: // a tilted blade-like ring whirling at the waist
                    y = 1f; r = radius + 0.1f; waves = 1f; lift = 0.35f; spin = 9f; alpha = 0.4f;
                    break;
                case BardKit.Carry: // a slowly turning square that rises and fades
                    float rise = Mathf.Repeat(age, 2.4f) / 2.4f;
                    y = Mathf.Lerp(0.1f, 1.5f, rise);
                    r *= Mathf.Lerp(1.15f, 0.85f, rise);
                    alpha = 0.35f * Mathf.Sin(rise * Mathf.PI);
                    break;
                case BardKit.Work: // a low octagon that thumps on the beat
                    float thump = Mathf.Exp(-6f * Mathf.Repeat(age, 0.5f));
                    r += 0.1f * thump;
                    alpha = 0.15f + (0.2f * thump);
                    y = 0.08f;
                    break;
                default:
                    float t = Mathf.Repeat(age, BardKit.DirgeEvery) / 1.2f;
                    r = Mathf.Lerp(0.6f, 5f, Mathf.Clamp01(t));
                    alpha = 0.5f * (1f - Mathf.Clamp01(t));
                    waves = 12f; depth = 0.25f; y = 0.6f;
                    break;
            }

            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / points.Length;
                float w = Mathf.Sin((angle * waves) + (age * spin));
                if (id == BardKit.Dirge)
                {
                    w = (i % 2 == 0) ? 1f : -1f;
                }

                float edge = r + (w * depth);
                if (id == BardKit.Work)
                {
                    float facet = Mathf.PI / 4f;
                    edge = r * Mathf.Cos(facet * 0.5f) / Mathf.Cos(Mathf.Repeat(angle, facet) - (facet * 0.5f));
                }

                if (id == BardKit.Carry)
                {
                    float facet = Mathf.PI / 2f;
                    edge = r * 1.2f * Mathf.Cos(facet * 0.5f) / Mathf.Cos(Mathf.Repeat(angle + (age * 0.6f), facet) - (facet * 0.5f));
                }

                points[i] = Around(angle, edge, y + (w * lift));
            }

            ring.SetPositions(points);
            ring.startColor = ring.endColor = Tint(a, alpha);
        }
    }
}
