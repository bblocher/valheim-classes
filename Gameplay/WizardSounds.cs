using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Procedural casting loops and elemental release/impact sounds for Wizard spells.
    /// </summary>
    internal static class WizardSounds
    {
        private const int Rate = 22050;
        private static readonly Dictionary<int, AudioClip> castLoops = new Dictionary<int, AudioClip>();
        private static readonly Dictionary<string, AudioClip> concLoops = new Dictionary<string, AudioClip>();
        private static readonly Dictionary<string, AudioClip> oneShots = new Dictionary<string, AudioClip>();

        /// <summary>
        /// Seamless looping cast wind-up sound for a Wizard cast kind.
        /// </summary>
        /// <param name="kind">Wizard cast kind id (1 fire, 2 frost, 3 lightning, 4 earth, 5 arcane, 11-13 triad, 20 fourfold).</param>
        /// <returns>The looping clip.</returns>
        internal static AudioClip CastLoop(int kind)
        {
            AudioClip clip;
            if (castLoops.TryGetValue(kind, out clip) && clip != null)
            {
                return clip;
            }

            clip = BuildLoop(kind);
            castLoops[kind] = clip;
            return clip;
        }

        /// <summary>
        /// Dramatic launch sound when Elemental Triad hurls its projection.
        /// </summary>
        /// <param name="element">Rolled element: fire, frost, or lightning.</param>
        /// <returns>The release clip.</returns>
        internal static AudioClip TriadRelease(string element)
        {
            string key = "triad_rel_" + (element ?? "fire");
            AudioClip clip;
            if (oneShots.TryGetValue(key, out clip) && clip != null)
            {
                return clip;
            }

            clip = BuildTriadRelease(element ?? "fire");
            oneShots[key] = clip;
            return clip;
        }

        /// <summary>
        /// Heavy elemental impact eruption when Elemental Triad lands.
        /// </summary>
        /// <param name="element">Rolled element: fire, frost, or lightning.</param>
        /// <returns>The impact clip.</returns>
        internal static AudioClip TriadImpact(string element)
        {
            string key = "triad_imp_" + (element ?? "fire");
            AudioClip clip;
            if (oneShots.TryGetValue(key, out clip) && clip != null)
            {
                return clip;
            }

            clip = BuildTriadImpact(element ?? "fire");
            oneShots[key] = clip;
            return clip;
        }

        /// <summary>
        /// Thunderous combined four-element release blast for Fourfold Cataclysm.
        /// </summary>
        /// <returns>The release clip.</returns>
        internal static AudioClip FourfoldRelease()
        {
            AudioClip clip;
            if (oneShots.TryGetValue("fourfold_rel", out clip) && clip != null)
            {
                return clip;
            }

            System.Random rng = new System.Random(4041);
            float seconds = 1.45f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.025f) * Mathf.Exp(-t * 2.1f);
                float noise = ((float)rng.NextDouble() * 2f) - 1f;
                lp += (noise - lp) * 0.14f;
                // Deep seismic thump + sweeping fire whoosh + crackling lightning + crystalline chime
                float sub = Mathf.Sin(Mathf.PI * 2f * ((95f * t) - (28f * t * t))) * Mathf.Exp(-t * 4.2f) * 0.65f;
                float whoosh = lp * 0.65f * Mathf.Clamp01(t / 0.08f);
                float crackle = (rng.NextDouble() < 0.06 ? noise * 0.75f : 0f) * Mathf.Exp(-t * 3.5f);
                float chime = (Mathf.Sin(Mathf.PI * 2f * 880f * t) + (0.6f * Mathf.Sin(Mathf.PI * 2f * 1320f * t))) * 0.16f * Mathf.Exp(-t * 4.8f);
                data[i] = Mathf.Clamp((sub + whoosh + crackle + chime) * env * 1.15f, -0.95f, 0.95f);
            }

            clip = GroveCastVfx.Clip("vc_wiz_fourfold_rel", data, Rate);
            oneShots["fourfold_rel"] = clip;
            return clip;
        }

        /// <summary>
        /// Colossal four-element detonation sound when Fourfold Cataclysm strikes its target.
        /// </summary>
        /// <returns>The detonation clip.</returns>
        internal static AudioClip FourfoldImpact()
        {
            AudioClip clip;
            if (oneShots.TryGetValue("fourfold_imp", out clip) && clip != null)
            {
                return clip;
            }

            System.Random rng = new System.Random(4042);
            float seconds = 1.9f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t * 1.65f);
                float noise = ((float)rng.NextDouble() * 2f) - 1f;
                lp += (noise - lp) * 0.09f;
                float boom = Mathf.Sin(Mathf.PI * 2f * ((62f * t) - (14f * t * t))) * Mathf.Exp(-t * 2.8f) * 0.75f;
                float roar = lp * 0.85f;
                float thunder = (rng.NextDouble() < 0.045 ? noise * 0.8f : 0f) * Mathf.Exp(-t * 2.2f);
                float shatter = Mathf.Sin(Mathf.PI * 2f * (1480f + (320f * Mathf.Sin(t * 42f))) * t) * 0.14f * Mathf.Exp(-t * 5.5f);
                data[i] = Mathf.Clamp((boom + roar + thunder + shatter) * env * 1.2f, -0.95f, 0.95f);
            }

            clip = GroveCastVfx.Clip("vc_wiz_fourfold_imp", data, Rate);
            oneShots["fourfold_imp"] = clip;
            return clip;
        }

        /// <summary>
        /// Resonant stone-launch sound for Wizard earth spells (Stone Strike, Earthen Grasp, Avalanche).
        /// </summary>
        /// <returns>The release clip.</returns>
        internal static AudioClip EarthRelease()
        {
            AudioClip clip;
            if (oneShots.TryGetValue("earth_rel", out clip) && clip != null)
            {
                return clip;
            }

            System.Random rng = new System.Random(2171);
            float seconds = 0.55f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.02f) * Mathf.Exp(-t * 5.2f);
                float noise = ((float)rng.NextDouble() * 2f) - 1f;
                lp += (noise - lp) * 0.12f;
                float thump = Mathf.Sin(Mathf.PI * 2f * ((115f * t) - (40f * t * t))) * 0.55f;
                float grit = lp * 0.65f;
                data[i] = Mathf.Clamp((thump + grit) * env, -0.9f, 0.9f);
            }

            clip = GroveCastVfx.Clip("vc_wiz_earth_rel", data, Rate);
            oneShots["earth_rel"] = clip;
            return clip;
        }

        /// <summary>
        /// Eerie arcane resonance for Hex.
        /// </summary>
        /// <returns>The release clip.</returns>
        internal static AudioClip HexRelease()
        {
            AudioClip clip;
            if (oneShots.TryGetValue("hex_rel", out clip) && clip != null)
            {
                return clip;
            }

            float seconds = 0.7f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 3.8f);
                float sweep = Mathf.Sin(Mathf.PI * 2f * ((520f * t) - (160f * t * t)));
                float tritone = Mathf.Sin(Mathf.PI * 2f * ((735f * t) - (210f * t * t))) * 0.55f;
                float sub = Mathf.Sin(Mathf.PI * 2f * 130f * t) * 0.3f;
                data[i] = Mathf.Clamp((sweep * 0.42f + tritone * 0.32f + sub) * env, -0.9f, 0.9f);
            }

            clip = GroveCastVfx.Clip("vc_wiz_hex_rel", data, Rate);
            oneShots["hex_rel"] = clip;
            return clip;
        }

        /// <summary>
        /// Crisp arcane spatial snap/whoosh for Blink.
        /// </summary>
        /// <returns>The release clip.</returns>
        internal static AudioClip BlinkRelease()
        {
            AudioClip clip;
            if (oneShots.TryGetValue("blink_rel", out clip) && clip != null)
            {
                return clip;
            }

            System.Random rng = new System.Random(2172);
            float seconds = 0.38f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-t * 8.5f);
                float noise = ((float)rng.NextDouble() * 2f) - 1f;
                float zip = Mathf.Sin(Mathf.PI * 2f * ((320f * t) + (1400f * t * t))) * 0.45f;
                float shimmer = Mathf.Sin(Mathf.PI * 2f * 1180f * t) * 0.25f;
                data[i] = Mathf.Clamp((zip + shimmer + (noise * 0.25f)) * env, -0.9f, 0.9f);
            }

            clip = GroveCastVfx.Clip("vc_wiz_blink_rel", data, Rate);
            oneShots["blink_rel"] = clip;
            return clip;
        }

        /// <summary>
        /// Bright shimmering arcane recall chord for Evacuate.
        /// </summary>
        /// <returns>The release clip.</returns>
        internal static AudioClip EvacuateRelease()
        {
            AudioClip clip;
            if (oneShots.TryGetValue("evac_rel", out clip) && clip != null)
            {
                return clip;
            }

            float seconds = 0.95f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.025f) * Mathf.Exp(-t * 2.8f);
                float chord = (Mathf.Sin(Mathf.PI * 2f * 440f * t)
                    + (0.75f * Mathf.Sin(Mathf.PI * 2f * 660f * t))
                    + (0.55f * Mathf.Sin(Mathf.PI * 2f * 880f * t))
                    + (0.35f * Mathf.Sin(Mathf.PI * 2f * 1320f * t))) * 0.24f;
                float rise = Mathf.Sin(Mathf.PI * 2f * ((220f * t) + (420f * t * t))) * 0.28f;
                data[i] = Mathf.Clamp((chord + rise) * env, -0.9f, 0.9f);
            }

            clip = GroveCastVfx.Clip("vc_wiz_evac_rel", data, Rate);
            oneShots["evac_rel"] = clip;
            return clip;
        }

        /// <summary>
        /// Plays a one-shot clip in the world with longer range for big spells.
        /// </summary>
        /// <param name="clip">The clip to play.</param>
        /// <param name="at">World position.</param>
        /// <param name="volume">Volume up to 1.</param>
        /// <param name="maxDistance">Maximum audible distance in meters.</param>
        internal static void Play(AudioClip clip, Vector3 at, float volume, float maxDistance = 35f)
        {
            if (clip == null)
            {
                return;
            }

            GameObject go = new GameObject("vc_wiz_sound");
            go.transform.position = at;
            AudioSource source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 6f;
            source.maxDistance = maxDistance;
            source.volume = Mathf.Clamp01(volume);
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            source.Play();
            Object.Destroy(go, clip.length + 0.25f);
        }

        /// <summary>
        /// Seamless looping SFX for sustained Wizard concentration beams (Earthen Grasp, Ray of Frost, Witch Bolt, Immolation).
        /// </summary>
        /// <param name="element">Beam element: fire, frost, lightning, or blunt/earth.</param>
        /// <returns>The looping clip.</returns>
        internal static AudioClip BeamLoop(string element)
        {
            string key = "beam_" + (element ?? "blunt");
            AudioClip clip;
            if (concLoops.TryGetValue(key, out clip) && clip != null)
            {
                return clip;
            }

            clip = BuildBeamLoop(element ?? "blunt");
            concLoops[key] = clip;
            return clip;
        }

        /// <summary>
        /// Seamless looping SFX for sustained Wizard concentration storms (Avalanche, Blizzard, Lightning Storm, Meteor Storm).
        /// </summary>
        /// <param name="kind">Storm kind: avalanche, blizzard, lightningstorm, or meteor.</param>
        /// <returns>The looping clip.</returns>
        internal static AudioClip StormLoop(string kind)
        {
            string key = "storm_" + (kind ?? "meteor");
            AudioClip clip;
            if (concLoops.TryGetValue(key, out clip) && clip != null)
            {
                return clip;
            }

            clip = BuildStormLoop(kind ?? "meteor");
            concLoops[key] = clip;
            return clip;
        }

        /// <summary>
        /// Attaches a 3D spatialized looping AudioSource to a concentration visual, starting at volume 0 for smooth fade-in.
        /// </summary>
        /// <param name="parent">Parent transform for the audio object.</param>
        /// <param name="name">GameObject name.</param>
        /// <param name="clip">Looping audio clip.</param>
        /// <param name="minDistance">Full-volume inner radius in meters.</param>
        /// <param name="maxDistance">Maximum audible distance in meters.</param>
        /// <returns>The playing looping AudioSource, or null if clip or parent is missing.</returns>
        internal static AudioSource AttachLoop(Transform parent, string name, AudioClip clip, float minDistance, float maxDistance)
        {
            if (parent == null || clip == null)
            {
                return null;
            }

            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.volume = 0f;
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            source.Play();
            return source;
        }

        /// <summary>
        /// Detaches a looping concentration AudioSource from its dying visual and fades it cleanly to silence before destroying it.
        /// </summary>
        /// <param name="source">The looping AudioSource to fade out.</param>
        /// <param name="seconds">Fade-out duration in seconds.</param>
        internal static void FadeOutAndDestroy(AudioSource source, float seconds)
        {
            if (source == null || source.gameObject == null)
            {
                return;
            }

            if (seconds <= 0.01f || source.volume <= 0.005f || !source.isPlaying)
            {
                source.Stop();
                Object.Destroy(source.gameObject);
                return;
            }

            GameObject go = source.gameObject;
            go.transform.SetParent(null, true);
            LoopFadeOut fade = go.AddComponent<LoopFadeOut>();
            fade.Begin(source, seconds);
        }

        private sealed class LoopFadeOut : MonoBehaviour
        {
            private AudioSource source;
            private float startVolume;
            private float duration;
            private float elapsed;

            internal void Begin(AudioSource target, float seconds)
            {
                source = target;
                startVolume = target != null ? target.volume : 0f;
                duration = Mathf.Max(0.05f, seconds);
                elapsed = 0f;
            }

            private void Update()
            {
                if (source == null)
                {
                    Destroy(gameObject);
                    return;
                }

                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                source.volume = startVolume * (1f - t);
                if (t >= 1f)
                {
                    source.Stop();
                    Destroy(gameObject);
                }
            }
        }

        private static AudioClip BuildBeamLoop(string element)
        {
            float seconds = 3.5f;
            int n = Mathf.RoundToInt(Rate * seconds);
            int fade = Mathf.RoundToInt(Rate * 0.35f);
            float[] raw = new float[n + fade];
            int seed = element == "fire" ? 8101 : element == "frost" ? 8102 : element == "lightning" ? 8103 : 8104;
            System.Random rng = new System.Random(seed);
            float lp = 0f;
            float bp = 0f;
            float lp2 = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float noise = ((float)rng.NextDouble() * 2f) - 1f;
                lp += (noise - lp) * 0.055f;
                bp += (noise - bp) * 0.19f;
                lp2 += (noise - lp2) * 0.02f;
                float sample;

                if (element == "fire")
                {
                    // Immolation: warm sustained flame stream + soft crackling embers
                    float roar = lp * 0.58f * (0.82f + (0.18f * Mathf.Sin(Mathf.PI * 2f * 1.8f * t)));
                    float flameBody = lp2 * 0.35f;
                    float crackle = rng.NextDouble() < 0.008 ? (noise * 0.42f) : 0f;
                    sample = roar + flameBody + crackle;
                }
                else if (element == "frost")
                {
                    // Ray of Frost: crisp arctic wind stream + delicate shimmering frost harmonics
                    float chillWind = (bp - lp) * 0.48f * (0.78f + (0.22f * Mathf.Sin(Mathf.PI * 2f * 1.2f * t)));
                    float shimmer = (Mathf.Sin(Mathf.PI * 2f * 440f * t) * 0.09f)
                        + (Mathf.Sin(Mathf.PI * 2f * 660f * t) * 0.07f * (0.7f + (0.3f * Mathf.Sin(Mathf.PI * 2f * 2.1f * t))))
                        + (Mathf.Sin(Mathf.PI * 2f * 990f * t) * 0.035f);
                    sample = chillWind + shimmer;
                }
                else if (element == "lightning")
                {
                    // Witch Bolt: steady electric plasma hum + intermittent crackling arcs
                    float hum = (Mathf.Sin(Mathf.PI * 2f * 110f * t) * 0.22f)
                        + (Mathf.Sin(Mathf.PI * 2f * 220f * t) * 0.11f)
                        + (Mathf.Sin(Mathf.PI * 2f * 330f * t) * 0.05f);
                    float arc = rng.NextDouble() < 0.014 ? (noise * 0.52f) : ((bp - lp) * 0.18f);
                    sample = hum + arc;
                }
                else
                {
                    // Earthen Grasp: deep grinding stone stream + tumbling gravel bed
                    float rumble = (Mathf.Sin(Mathf.PI * 2f * 52f * t) * 0.28f)
                        + (Mathf.Sin(Mathf.PI * 2f * 78f * t) * 0.14f);
                    float gravel = lp * 0.48f * (0.75f + (0.25f * Mathf.Sin(Mathf.PI * 2f * 2.3f * t)));
                    float grit = rng.NextDouble() < 0.006 ? ((bp - lp) * 0.45f) : 0f;
                    sample = rumble + gravel + grit;
                }

                raw[i] = Mathf.Clamp(sample, -0.88f, 0.88f);
            }

            return CrossfadeLoop("vc_wiz_beam_" + element, raw, n, fade);
        }

        private static AudioClip BuildStormLoop(string kind)
        {
            float seconds = 4.0f;
            int n = Mathf.RoundToInt(Rate * seconds);
            int fade = Mathf.RoundToInt(Rate * 0.45f);
            float[] raw = new float[n + fade];
            int seed = kind == "avalanche" ? 8201 : kind == "blizzard" ? 8202 : kind == "lightningstorm" ? 8203 : 8204;
            System.Random rng = new System.Random(seed);
            float lp = 0f;
            float bp = 0f;
            float subLp = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float noise = ((float)rng.NextDouble() * 2f) - 1f;
                lp += (noise - lp) * 0.045f;
                bp += (noise - bp) * 0.16f;
                subLp += (noise - subLp) * 0.015f;
                float sample;

                if (kind == "avalanche")
                {
                    // Avalanche: continuous rocky landslide rumble + cascading gravel
                    float quake = (Mathf.Sin(Mathf.PI * 2f * 46f * t) * 0.28f) + (subLp * 0.65f);
                    float slide = lp * 0.52f * (0.8f + (0.2f * Mathf.Sin(Mathf.PI * 2f * 1.3f * t)));
                    float clatter = rng.NextDouble() < 0.007 ? (bp * 0.5f) : 0f;
                    sample = quake + slide + clatter;
                }
                else if (kind == "blizzard")
                {
                    // Blizzard: howling winter gale + icy sleet rush
                    float howl = (bp - lp) * 0.6f * (0.72f + (0.28f * Mathf.Sin(Mathf.PI * 2f * 0.75f * t)));
                    float gale = lp * 0.45f * (0.8f + (0.2f * Mathf.Sin(Mathf.PI * 2f * 1.15f * t)));
                    float whistle = Mathf.Sin(Mathf.PI * 2f * (310f + (55f * Mathf.Sin(Mathf.PI * 2f * 0.5f * t))) * t) * 0.08f;
                    sample = howl + gale + whistle;
                }
                else if (kind == "lightningstorm")
                {
                    // Lightning Storm: brooding thunderhead wind + rolling thunder bed + charged static
                    float thunder = (subLp * 0.65f) + (Mathf.Sin(Mathf.PI * 2f * 58f * t) * 0.18f);
                    float wind = (bp - lp) * 0.35f * (0.78f + (0.22f * Mathf.Sin(Mathf.PI * 2f * 0.9f * t)));
                    float staticPop = rng.NextDouble() < 0.01 ? (noise * 0.38f) : 0f;
                    sample = thunder + wind + staticPop;
                }
                else
                {
                    // Meteor Storm: roaring fiery tempest + searing atmospheric rush
                    float inferno = (lp * 0.62f * (0.82f + (0.18f * Mathf.Sin(Mathf.PI * 2f * 1.5f * t)))) + (subLp * 0.45f);
                    float rush = (bp - lp) * 0.3f;
                    float embers = rng.NextDouble() < 0.008 ? (noise * 0.38f) : 0f;
                    sample = inferno + rush + embers;
                }

                raw[i] = Mathf.Clamp(sample, -0.88f, 0.88f);
            }

            return CrossfadeLoop("vc_wiz_storm_" + kind, raw, n, fade);
        }

        private static AudioClip CrossfadeLoop(string name, float[] raw, int n, int fade)
        {
            float[] loop = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (i < fade)
                {
                    float w = i / (float)fade;
                    loop[i] = Mathf.Lerp(raw[n + i], raw[i], w);
                }
                else
                {
                    loop[i] = raw[i];
                }
            }

            return GroveCastVfx.Clip(name, loop, Rate);
        }

        // Seamless 2.5-second crossfaded loop so any cast length (0.5s to 10s) loops cleanly with zero clicks.
        private static AudioClip BuildLoop(int kind)
        {
            float seconds = 2.5f;
            int n = Mathf.RoundToInt(Rate * seconds);
            int fade = Mathf.RoundToInt(Rate * 0.25f);
            float[] raw = new float[n + fade];
            System.Random rng = new System.Random(7000 + kind * 97);
            float lp = 0f;
            float bp = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float noise = ((float)rng.NextDouble() * 2f) - 1f;
                lp += (noise - lp) * 0.08f;
                bp += (noise - bp) * 0.22f;
                float sample = 0f;

                if (kind == 1 || kind == 11)
                {
                    // Fire: roaring ember bed + crackling pops
                    float roar = lp * 0.65f * (0.8f + (0.2f * Mathf.Sin(Mathf.PI * 2f * 2.4f * t)));
                    float hum = Mathf.Sin(Mathf.PI * 2f * 92f * t) * 0.22f;
                    float pop = rng.NextDouble() < (kind == 11 ? 0.018 : 0.01) ? (noise * 0.6f) : 0f;
                    sample = roar + hum + pop;
                }
                else if (kind == 2 || kind == 12)
                {
                    // Frost: icy whistling wind + shimmering crystal harmonics
                    float wind = (bp - lp) * 0.55f * (0.75f + (0.25f * Mathf.Sin(Mathf.PI * 2f * 1.6f * t)));
                    float crystal = (Mathf.Sin(Mathf.PI * 2f * 528f * t) * 0.14f)
                        + (Mathf.Sin(Mathf.PI * 2f * 792f * t) * 0.1f)
                        + (Mathf.Sin(Mathf.PI * 2f * 1056f * t) * (kind == 12 ? 0.1f : 0.05f));
                    sample = wind + crystal;
                }
                else if (kind == 3 || kind == 13)
                {
                    // Lightning: electric buzz hum + jagged arc crackles
                    float hum = (Mathf.Sin(Mathf.PI * 2f * 120f * t) * 0.26f)
                        + (Mathf.Sin(Mathf.PI * 2f * 240f * t) * 0.16f)
                        + (Mathf.Sin(Mathf.PI * 2f * 360f * t) * 0.08f);
                    float zap = rng.NextDouble() < (kind == 13 ? 0.03 : 0.016) ? (noise * 0.72f) : (bp * 0.15f);
                    sample = hum + zap;
                }
                else if (kind == 4)
                {
                    // Earth: deep stone rumble + grinding rock grit
                    float rumble = (Mathf.Sin(Mathf.PI * 2f * 56f * t) * 0.36f)
                        + (Mathf.Sin(Mathf.PI * 2f * 84f * t) * 0.18f);
                    float grind = lp * 0.52f * (0.7f + (0.3f * Mathf.Sin(Mathf.PI * 2f * 3.2f * t)));
                    sample = rumble + grind;
                }
                else if (kind == 20)
                {
                    // Fourfold Cataclysm: all four elements surging together
                    float earth = Mathf.Sin(Mathf.PI * 2f * 58f * t) * 0.34f;
                    float fire = lp * 0.55f * (0.8f + (0.2f * Mathf.Sin(Mathf.PI * 2f * 2.8f * t)));
                    float frost = (Mathf.Sin(Mathf.PI * 2f * 528f * t) * 0.12f) + (Mathf.Sin(Mathf.PI * 2f * 792f * t) * 0.09f);
                    float bolt = (Mathf.Sin(Mathf.PI * 2f * 120f * t) * 0.2f) + (rng.NextDouble() < 0.025 ? noise * 0.65f : 0f);
                    sample = earth + fire + frost + bolt;
                }
                else
                {
                    // Arcane (Hex, Spire Portal, Recall): ethereal resonant chord + soft shimmer
                    float chord = (Mathf.Sin(Mathf.PI * 2f * 220f * t) * 0.22f)
                        + (Mathf.Sin(Mathf.PI * 2f * 330f * t) * 0.16f)
                        + (Mathf.Sin(Mathf.PI * 2f * 440f * t) * 0.1f)
                        + (Mathf.Sin(Mathf.PI * 2f * 660f * t) * 0.06f * (0.6f + 0.4f * Mathf.Sin(Mathf.PI * 2f * 2.4f * t)));
                    sample = chord + ((bp - lp) * 0.12f);
                }

                raw[i] = Mathf.Clamp(sample, -0.92f, 0.92f);
            }

            // Crossfade the tail over the head for a seamless loop.
            float[] loop = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (i < fade)
                {
                    float w = i / (float)fade;
                    loop[i] = Mathf.Lerp(raw[n + i], raw[i], w);
                }
                else
                {
                    loop[i] = raw[i];
                }
            }

            return GroveCastVfx.Clip("vc_wiz_loop_" + kind, loop, Rate);
        }

        private static AudioClip BuildTriadRelease(string element)
        {
            System.Random rng = new System.Random(element == "fire" ? 3101 : element == "frost" ? 3102 : 3103);
            float seconds = 1.05f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.02f) * Mathf.Exp(-t * 2.6f);
                float noise = ((float)rng.NextDouble() * 2f) - 1f;
                lp += (noise - lp) * 0.14f;
                float s = 0f;
                if (element == "fire")
                {
                    s = (lp * 0.85f) + (Mathf.Sin(Mathf.PI * 2f * ((110f * t) - (30f * t * t))) * 0.55f);
                }
                else if (element == "frost")
                {
                    float chime = Mathf.Sin(Mathf.PI * 2f * 920f * t) * 0.28f + Mathf.Sin(Mathf.PI * 2f * 1380f * t) * 0.2f;
                    s = ((noise - lp) * 0.45f) + chime + (Mathf.Sin(Mathf.PI * 2f * 140f * t) * 0.35f);
                }
                else
                {
                    float crack = rng.NextDouble() < 0.08 ? noise * 0.9f : noise * 0.3f;
                    s = crack + (Mathf.Sin(Mathf.PI * 2f * ((260f * t) - (90f * t * t))) * 0.48f);
                }

                data[i] = Mathf.Clamp(s * env * 1.1f, -0.95f, 0.95f);
            }

            return GroveCastVfx.Clip("vc_wiz_triad_rel_" + element, data, Rate);
        }

        private static AudioClip BuildTriadImpact(string element)
        {
            System.Random rng = new System.Random(element == "fire" ? 3201 : element == "frost" ? 3202 : 3203);
            float seconds = 1.25f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t * 2.1f);
                float noise = ((float)rng.NextDouble() * 2f) - 1f;
                lp += (noise - lp) * 0.1f;
                float boom = Mathf.Sin(Mathf.PI * 2f * ((75f * t) - (18f * t * t))) * Mathf.Exp(-t * 3.2f) * 0.65f;
                float detail = element == "frost"
                    ? (Mathf.Sin(Mathf.PI * 2f * 1560f * t) * 0.25f * Mathf.Exp(-t * 5f)) + ((noise - lp) * 0.45f)
                    : element == "lightning"
                        ? (rng.NextDouble() < 0.06 ? noise * 0.85f : lp * 0.55f)
                        : (lp * 0.85f);
                data[i] = Mathf.Clamp((boom + detail) * env * 1.15f, -0.95f, 0.95f);
            }

            return GroveCastVfx.Clip("vc_wiz_triad_imp_" + element, data, Rate);
        }
    }
}
