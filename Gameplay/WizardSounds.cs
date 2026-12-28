using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Procedural organic, elemental casting loops, concentration loops, and release/impact sounds for Wizard spells.
    /// Synthesized from filtered pink/brown noise, state-variable resonant bands, and multi-millisecond physical grain bursts
    /// rather than raw electronic oscillators.
    /// </summary>
    internal static class WizardSounds
    {
        private const int Rate = 22050;
        private static readonly Dictionary<int, AudioClip> castLoops = new Dictionary<int, AudioClip>();
        private static readonly Dictionary<string, AudioClip> concLoops = new Dictionary<string, AudioClip>();
        private static readonly Dictionary<string, AudioClip> oneShots = new Dictionary<string, AudioClip>();

        /// <summary>
        /// Simple 2-pole Chamberlin state-variable filter for organic lowpass, bandpass, and highpass noise sculpting.
        /// </summary>
        private struct Svf
        {
            private float low;
            private float band;

            internal void Step(float input, float cutoffHz, float q, out float lp, out float bp, out float hp)
            {
                float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Clamp(cutoffHz, 24f, Rate * 0.42f) / Rate);
                float damp = 1f / Mathf.Max(0.5f, q);
                low += f * band;
                hp = input - low - (damp * band);
                band += f * hp;
                lp = low;
                bp = band;
            }
        }

        /// <summary>
        /// Voss-McCartney style 3-pole pink noise generator for natural acoustic spectrum.
        /// </summary>
        private struct PinkNoise
        {
            private float b0;
            private float b1;
            private float b2;

            internal float Next(System.Random rng)
            {
                float white = ((float)rng.NextDouble() * 2f) - 1f;
                b0 = (0.997f * b0) + (white * 0.029f);
                b1 = (0.985f * b1) + (white * 0.032f);
                b2 = (0.950f * b2) + (white * 0.048f);
                return (b0 + b1 + b2 + (white * 0.184f)) * 1.45f;
            }
        }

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
        /// Dramatic elemental launch sound when Elemental Triad hurls its projection.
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
        /// Organic four-element tempest release blast for Fourfold Cataclysm.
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
            float seconds = 1.55f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            PinkNoise pink = new PinkNoise();
            Svf lowRumble = new Svf();
            Svf flameWhoosh = new Svf();
            Svf frostGust = new Svf();

            // Layer natural seismic rumble + roaring flame rush + icy wind blast
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 1.9f);
                float p = pink.Next(rng);
                float w = ((float)rng.NextDouble() * 2f) - 1f;

                float lp, bp, hp;
                lowRumble.Step(p, 95f - (35f * Mathf.Clamp01(t)), 1.1f, out lp, out bp, out hp);
                float fLp, fBp, fHp;
                flameWhoosh.Step(p, 480f * Mathf.Exp(-t * 0.9f) + 140f, 1.3f, out fLp, out fBp, out fHp);
                float wLp, wBp, wHp;
                frostGust.Step(w, 1650f - (550f * Mathf.Clamp01(t * 0.8f)), 2.2f, out wLp, out wBp, out wHp);

                data[i] = ((lp * 1.45f) + (fBp * 0.72f) + (wBp * 0.34f)) * env;
            }

            // Add sharp irregular thunder snaps & ember crackles
            AddBurstGrains(data, rng, 18, 0.01f, 0.95f, 0.008f, 0.030f, 1800f, 3600f, 1.6f, 0.52f);
            AddBurstGrains(data, rng, 10, 0.02f, 0.60f, 0.015f, 0.055f, 180f, 420f, 1.2f, 0.45f);
            SoftClip(data, 0.94f);

            clip = GroveCastVfx.Clip("vc_wiz_fourfold_rel", data, Rate);
            oneShots["fourfold_rel"] = clip;
            return clip;
        }

        /// <summary>
        /// Colossal organic four-element detonation sound when Fourfold Cataclysm strikes its target.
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
            float seconds = 1.95f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            PinkNoise pink = new PinkNoise();
            Svf subThunder = new Svf();
            Svf fireRoar = new Svf();
            Svf iceShatter = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-t * 1.45f);
                float p = pink.Next(rng);
                float w = ((float)rng.NextDouble() * 2f) - 1f;

                float lp, bp, hp;
                subThunder.Step(p, 78f, 1.15f, out lp, out bp, out hp);
                float fLp, fBp, fHp;
                fireRoar.Step(p, 360f * Mathf.Exp(-t * 0.7f) + 120f, 1.1f, out fLp, out fBp, out fHp);
                float iLp, iBp, iHp;
                iceShatter.Step(w, 2600f, 1.8f, out iLp, out iBp, out iHp);

                float iceEnv = Mathf.Exp(-t * 5.2f);
                data[i] = ((lp * 1.75f) + (fBp * 0.85f) + (iHp * 0.28f * iceEnv)) * env;
            }

            // Thunder crack + rockfall debris + ice crackle
            AddBurstGrains(data, rng, 16, 0.0f, 0.35f, 0.012f, 0.045f, 1200f, 3400f, 1.5f, 0.58f);
            AddBurstGrains(data, rng, 20, 0.04f, 1.35f, 0.025f, 0.090f, 110f, 380f, 1.2f, 0.42f);
            SoftClip(data, 0.95f);

            clip = GroveCastVfx.Clip("vc_wiz_fourfold_imp", data, Rate);
            oneShots["fourfold_imp"] = clip;
            return clip;
        }

        /// <summary>
        /// Organic gravelly stone-launch sound for Wizard earth spells (Stone Strike, Earthen Grasp, Avalanche).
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
            float seconds = 0.62f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            PinkNoise pink = new PinkNoise();
            Svf thudSvf = new Svf();
            Svf grindSvf = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t * 4.4f);
                float p = pink.Next(rng);

                float lp, bp, hp;
                thudSvf.Step(p, 105f, 1.2f, out lp, out bp, out hp);
                float gLp, gBp, gHp;
                grindSvf.Step(p, 420f + (160f * Mathf.Exp(-t * 6f)), 1.5f, out gLp, out gBp, out gHp);
                data[i] = ((lp * 1.35f) + (gBp * 0.72f)) * env;
            }

            // Sharp clattering stone/pebble impacts
            AddBurstGrains(data, rng, 12, 0.01f, 0.45f, 0.008f, 0.032f, 650f, 1700f, 2.2f, 0.42f);
            SoftClip(data, 0.90f);

            clip = GroveCastVfx.Clip("vc_wiz_earth_rel", data, Rate);
            oneShots["earth_rel"] = clip;
            return clip;
        }

        /// <summary>
        /// Eerie organic hollow wind gust and dry bone-like rattle for Hex.
        /// </summary>
        /// <returns>The release clip.</returns>
        internal static AudioClip HexRelease()
        {
            AudioClip clip;
            if (oneShots.TryGetValue("hex_rel", out clip) && clip != null)
            {
                return clip;
            }

            System.Random rng = new System.Random(2175);
            float seconds = 0.78f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            PinkNoise pink = new PinkNoise();
            Svf hollow1 = new Svf();
            Svf hollow2 = new Svf();
            Svf airBed = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.045f) * Mathf.Exp(-t * 3.1f);
                float p = pink.Next(rng);

                // Downward-drifting hollow cavern wind formants (organic breathy curse, not a sine sweep)
                float f1 = 560f * Mathf.Exp(-t * 0.95f) + 190f;
                float f2 = 980f * Mathf.Exp(-t * 1.15f) + 340f;
                float l1, b1, h1;
                hollow1.Step(p, f1, 4.5f, out l1, out b1, out h1);
                float l2, b2, h2;
                hollow2.Step(p, f2, 5.2f, out l2, out b2, out h2);
                float al, ab, ah;
                airBed.Step(p, 260f, 1.0f, out al, out ab, out ah);

                data[i] = ((b1 * 0.42f) + (b2 * 0.24f) + (al * 0.55f)) * env;
            }

            // Dry wood/bone rattle clicks
            AddBurstGrains(data, rng, 7, 0.02f, 0.36f, 0.006f, 0.018f, 1100f, 2200f, 3.2f, 0.34f);
            SoftClip(data, 0.88f);

            clip = GroveCastVfx.Clip("vc_wiz_hex_rel", data, Rate);
            oneShots["hex_rel"] = clip;
            return clip;
        }

        /// <summary>
        /// Crisp physical air-displacement whoosh and vacuum snap for Blink.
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
            float seconds = 0.42f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            PinkNoise pink = new PinkNoise();
            Svf pressure = new Svf();
            Svf rush = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.010f) * Mathf.Exp(-t * 7.2f);
                float p = pink.Next(rng);

                // Fast displaced-air pressure thump + rushing wind sweep
                float lp, bp, hp;
                pressure.Step(p, 130f, 1.2f, out lp, out bp, out hp);
                float rLp, rBp, rHp;
                float rushFreq = 450f + (1800f * Mathf.Clamp01(t / 0.14f) * Mathf.Exp(-t * 4.5f));
                rush.Step(p, rushFreq, 2.0f, out rLp, out rBp, out rHp);

                data[i] = ((lp * 1.15f * Mathf.Exp(-t * 9f)) + (rBp * 0.78f)) * env;
            }

            // Crisp air snap at arrival
            AddBurstGrains(data, rng, 3, 0.0f, 0.05f, 0.006f, 0.016f, 1800f, 3200f, 1.8f, 0.42f);
            SoftClip(data, 0.88f);

            clip = GroveCastVfx.Clip("vc_wiz_blink_rel", data, Rate);
            oneShots["blink_rel"] = clip;
            return clip;
        }

        /// <summary>
        /// Swirling wind vortex and resonant bronze temple-bell decay for Evacuate.
        /// </summary>
        /// <returns>The release clip.</returns>
        internal static AudioClip EvacuateRelease()
        {
            AudioClip clip;
            if (oneShots.TryGetValue("evac_rel", out clip) && clip != null)
            {
                return clip;
            }

            System.Random rng = new System.Random(2179);
            float seconds = 1.15f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            PinkNoise pink = new PinkNoise();
            Svf vortex = new Svf();

            // Natural bronze/crystal bell partials (slightly inharmonic ratios with staggered physical decay)
            float[] bellFreqs = { 293.66f, 589.5f, 882.2f, 1318.5f };
            float[] bellAmps = { 0.24f, 0.15f, 0.09f, 0.05f };
            float[] bellDecays = { 2.1f, 3.2f, 4.6f, 6.4f };

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float p = pink.Next(rng);
                float windEnv = Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 2.2f);
                float lp, bp, hp;
                vortex.Step(p, 380f + (520f * Mathf.Clamp01(t * 1.4f)), 2.4f, out lp, out bp, out hp);

                float bellStrike = Mathf.Clamp01(t / 0.008f);
                float bell = 0f;
                for (int b = 0; b < bellFreqs.Length; b++)
                {
                    bell += Mathf.Sin(Mathf.PI * 2f * bellFreqs[b] * t) * bellAmps[b] * Mathf.Exp(-t * bellDecays[b]);
                }

                data[i] = (bp * 0.58f * windEnv) + (lp * 0.45f * windEnv) + (bell * bellStrike);
            }

            SoftClip(data, 0.88f);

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
        internal static void Play(AudioClip clip, Vector3 at, float volume, float maxDistance = 35f, bool isLocalPlayer = true)
        {
            if (clip == null || State.ClassAudio.ScaleFor(isLocalPlayer) <= 0.0001f)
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
            State.ClassAudio.Apply(source, volume, isLocalPlayer);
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
            float seconds = 3.6f;
            int n = Mathf.RoundToInt(Rate * seconds);
            int fade = Mathf.RoundToInt(Rate * 0.40f);
            float[] raw = new float[n + fade];
            int seed = element == "fire" ? 8101 : element == "frost" ? 8102 : element == "lightning" ? 8103 : 8104;
            System.Random rng = new System.Random(seed);
            PinkNoise pink = new PinkNoise();
            Svf f1 = new Svf();
            Svf f2 = new Svf();
            float drift = 0f;
            float drift2 = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float p = pink.Next(rng);
                float w = ((float)rng.NextDouble() * 2f) - 1f;
                drift += ((((float)rng.NextDouble() * 2f) - 1f) - drift) * 0.0007f;
                drift2 += ((((float)rng.NextDouble() * 2f) - 1f) - drift2) * 0.0018f;
                float l1, b1, h1, l2, b2, h2;

                if (element == "fire")
                {
                    // Immolation: roaring turbulent flame stream (warm low-mid roar + flickering mid air rush)
                    f1.Step(p, 160f + (drift * 90f), 1.0f, out l1, out b1, out h1);
                    f2.Step(p, 480f + (drift2 * 220f), 1.3f, out l2, out b2, out h2);
                    float flicker = 0.80f + (0.35f * Mathf.Clamp(drift2 * 2.5f, -0.5f, 0.6f));
                    raw[i] = ((l1 * 0.95f) + (b2 * 0.42f)) * flicker;
                }
                else if (element == "frost")
                {
                    // Ray of Frost: crisp sweeping arctic wind stream + icy air hiss
                    f1.Step(p, 680f + (drift * 420f), 2.8f, out l1, out b1, out h1);
                    f2.Step(w, 2100f + (drift2 * 700f), 1.8f, out l2, out b2, out h2);
                    raw[i] = (b1 * 0.46f) + (b2 * 0.20f) + (l1 * 0.22f);
                }
                else if (element == "lightning")
                {
                    // Witch Bolt: natural thunderhead rumble bed + airy ionized wind hiss (no 110Hz AC hum)
                    f1.Step(p, 92f + (drift * 40f), 1.1f, out l1, out b1, out h1);
                    f2.Step(w, 1750f + (drift2 * 600f), 1.4f, out l2, out b2, out h2);
                    raw[i] = (l1 * 0.78f) + (b2 * 0.18f);
                }
                else
                {
                    // Earthen Grasp: deep seismic stone grinding + tumbling dirt/gravel bed (no 52Hz sine drone)
                    f1.Step(p, 88f + (drift * 32f), 1.2f, out l1, out b1, out h1);
                    f2.Step(p, 340f + (drift2 * 140f), 1.6f, out l2, out b2, out h2);
                    raw[i] = (l1 * 1.10f) + (b2 * 0.48f);
                }
            }

            float totalSec = raw.Length / (float)Rate;
            if (element == "fire")
            {
                // Dry wood/ember crackles and pops
                AddBurstGrains(raw, rng, 48, 0.02f, totalSec - 0.05f, 0.004f, 0.016f, 1600f, 4200f, 1.8f, 0.36f);
            }
            else if (element == "frost")
            {
                // Delicate crystalline ice creaks and frost crackles
                AddIceCreakGrains(raw, rng, 28, 0.04f, totalSec - 0.08f, 0.24f);
            }
            else if (element == "lightning")
            {
                // Irregular jagged static arc snaps and double-cracks
                AddBurstGrains(raw, rng, 54, 0.02f, totalSec - 0.05f, 0.005f, 0.022f, 1500f, 4400f, 1.5f, 0.48f);
                AddBurstGrains(raw, rng, 12, 0.05f, totalSec - 0.12f, 0.040f, 0.120f, 75f, 180f, 1.1f, 0.42f);
            }
            else
            {
                // Clattering pebbles and shifting stone scrapes
                AddBurstGrains(raw, rng, 42, 0.02f, totalSec - 0.08f, 0.012f, 0.048f, 420f, 1450f, 2.0f, 0.34f);
            }

            SoftClip(raw, 0.88f);
            return CrossfadeLoop("vc_wiz_beam_" + element, raw, n, fade);
        }

        private static AudioClip BuildStormLoop(string kind)
        {
            float seconds = 4.2f;
            int n = Mathf.RoundToInt(Rate * seconds);
            int fade = Mathf.RoundToInt(Rate * 0.48f);
            float[] raw = new float[n + fade];
            int seed = kind == "avalanche" ? 8201 : kind == "blizzard" ? 8202 : kind == "lightningstorm" ? 8203 : 8204;
            System.Random rng = new System.Random(seed);
            PinkNoise pink = new PinkNoise();
            Svf f1 = new Svf();
            Svf f2 = new Svf();
            float drift = 0f;
            float drift2 = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float p = pink.Next(rng);
                float w = ((float)rng.NextDouble() * 2f) - 1f;
                drift += ((((float)rng.NextDouble() * 2f) - 1f) - drift) * 0.0005f;
                drift2 += ((((float)rng.NextDouble() * 2f) - 1f) - drift2) * 0.0012f;
                float l1, b1, h1, l2, b2, h2;

                if (kind == "avalanche")
                {
                    // Avalanche: deep seismic landslide rumble + grinding rock torrent
                    f1.Step(p, 76f + (drift * 28f), 1.15f, out l1, out b1, out h1);
                    f2.Step(p, 290f + (drift2 * 130f), 1.4f, out l2, out b2, out h2);
                    raw[i] = (l1 * 1.25f) + (b2 * 0.52f);
                }
                else if (kind == "blizzard")
                {
                    // Blizzard: howling winter gale (sweeping resonant wind bands, zero pure sine whistle)
                    f1.Step(p, 420f + (drift * 280f), 3.4f, out l1, out b1, out h1);
                    f2.Step(w, 1350f + (drift2 * 560f), 2.1f, out l2, out b2, out h2);
                    raw[i] = (b1 * 0.48f) + (b2 * 0.28f) + (l1 * 0.42f);
                }
                else if (kind == "lightningstorm")
                {
                    // Lightning Storm: brooding storm wind + deep distant rolling thunder
                    f1.Step(p, 72f + (drift * 26f), 1.1f, out l1, out b1, out h1);
                    f2.Step(p, 520f + (drift2 * 260f), 2.0f, out l2, out b2, out h2);
                    raw[i] = (l1 * 1.05f) + (b2 * 0.34f);
                }
                else
                {
                    // Meteor Storm: roaring wildfire tempest + heavy atmospheric heat rush
                    f1.Step(p, 120f + (drift * 55f), 1.05f, out l1, out b1, out h1);
                    f2.Step(p, 420f + (drift2 * 190f), 1.3f, out l2, out b2, out h2);
                    raw[i] = (l1 * 1.15f) + (b2 * 0.46f);
                }
            }

            float totalSec = raw.Length / (float)Rate;
            if (kind == "avalanche")
            {
                AddBurstGrains(raw, rng, 56, 0.02f, totalSec - 0.10f, 0.015f, 0.065f, 260f, 1300f, 1.8f, 0.40f);
            }
            else if (kind == "blizzard")
            {
                AddIceCreakGrains(raw, rng, 24, 0.05f, totalSec - 0.10f, 0.20f);
            }
            else if (kind == "lightningstorm")
            {
                // Rolling thunder swells + occasional crisp static discharges
                AddBurstGrains(raw, rng, 10, 0.05f, totalSec - 0.30f, 0.120f, 0.360f, 55f, 150f, 1.1f, 0.56f);
                AddBurstGrains(raw, rng, 34, 0.04f, totalSec - 0.08f, 0.005f, 0.024f, 1600f, 4200f, 1.5f, 0.38f);
            }
            else
            {
                // Crackling firestorm embers + low flame surges
                AddBurstGrains(raw, rng, 52, 0.02f, totalSec - 0.06f, 0.004f, 0.018f, 1500f, 4000f, 1.7f, 0.38f);
                AddBurstGrains(raw, rng, 14, 0.05f, totalSec - 0.20f, 0.060f, 0.180f, 95f, 260f, 1.1f, 0.42f);
            }

            SoftClip(raw, 0.88f);
            return CrossfadeLoop("vc_wiz_storm_" + kind, raw, n, fade);
        }

        // Seamless 2.8-second equal-power crossfaded loop for Wizard spell cast wind-ups.
        private static AudioClip BuildLoop(int kind)
        {
            float seconds = 2.8f;
            int n = Mathf.RoundToInt(Rate * seconds);
            int fade = Mathf.RoundToInt(Rate * 0.32f);
            float[] raw = new float[n + fade];
            System.Random rng = new System.Random(7000 + kind * 97);
            PinkNoise pink = new PinkNoise();
            Svf f1 = new Svf();
            Svf f2 = new Svf();
            float drift = 0f;
            float drift2 = 0f;

            bool isFire = kind == 1 || kind == 11;
            bool isFrost = kind == 2 || kind == 12;
            bool isLightning = kind == 3 || kind == 13;
            bool isEarth = kind == 4;
            bool isFourfold = kind == 20;
            bool isBig = kind >= 11;

            for (int i = 0; i < raw.Length; i++)
            {
                float p = pink.Next(rng);
                float w = ((float)rng.NextDouble() * 2f) - 1f;
                drift += ((((float)rng.NextDouble() * 2f) - 1f) - drift) * 0.0008f;
                drift2 += ((((float)rng.NextDouble() * 2f) - 1f) - drift2) * 0.0020f;
                float l1, b1, h1, l2, b2, h2;

                if (isFire)
                {
                    // Warm turbulent campfire/torch roar
                    f1.Step(p, 150f + (drift * 75f), 1.0f, out l1, out b1, out h1);
                    f2.Step(p, 440f + (drift2 * 180f), 1.3f, out l2, out b2, out h2);
                    float flicker = 0.82f + (0.30f * Mathf.Clamp(drift2 * 2.5f, -0.5f, 0.5f));
                    raw[i] = ((l1 * 0.92f) + (b2 * 0.38f)) * flicker;
                }
                else if (isFrost)
                {
                    // Crisp winter wind gusting across ice
                    f1.Step(p, 580f + (drift * 360f), 3.0f, out l1, out b1, out h1);
                    f2.Step(w, 1850f + (drift2 * 640f), 2.0f, out l2, out b2, out h2);
                    raw[i] = (b1 * 0.44f) + (b2 * 0.22f) + (l1 * 0.24f);
                }
                else if (isLightning)
                {
                    // Charged storm-air rumble + crisp high air hiss (zero 120Hz buzz)
                    f1.Step(p, 84f + (drift * 35f), 1.15f, out l1, out b1, out h1);
                    f2.Step(w, 1950f + (drift2 * 650f), 1.5f, out l2, out b2, out h2);
                    raw[i] = (l1 * 0.82f) + (b2 * 0.16f);
                }
                else if (isEarth)
                {
                    // Deep gravelly stone grind + low earth rumble (zero 56Hz sine drone)
                    f1.Step(p, 82f + (drift * 28f), 1.2f, out l1, out b1, out h1);
                    f2.Step(p, 320f + (drift2 * 130f), 1.5f, out l2, out b2, out h2);
                    raw[i] = (l1 * 1.05f) + (b2 * 0.46f);
                }
                else if (isFourfold)
                {
                    // Layered natural tempest: fire roar + winter wind + seismic thunder bed
                    f1.Step(p, 110f + (drift * 55f), 1.1f, out l1, out b1, out h1);
                    f2.Step(p, 640f + (drift2 * 320f), 2.2f, out l2, out b2, out h2);
                    raw[i] = (l1 * 1.05f) + (b2 * 0.42f);
                }
                else
                {
                    // Arcane / Utility / Spire: natural swirling airy vortex (zero electronic chord)
                    f1.Step(p, 340f + (drift * 190f), 2.8f, out l1, out b1, out h1);
                    f2.Step(p, 880f + (drift2 * 320f), 3.4f, out l2, out b2, out h2);
                    raw[i] = (b1 * 0.36f) + (b2 * 0.20f) + (l1 * 0.26f);
                }
            }

            float totalSec = raw.Length / (float)Rate;
            if (isFire)
            {
                AddBurstGrains(raw, rng, isBig ? 46 : 32, 0.02f, totalSec - 0.05f, 0.004f, 0.016f, 1500f, 4100f, 1.8f, isBig ? 0.44f : 0.34f);
            }
            else if (isFrost)
            {
                AddIceCreakGrains(raw, rng, isBig ? 28 : 18, 0.03f, totalSec - 0.06f, isBig ? 0.28f : 0.22f);
            }
            else if (isLightning)
            {
                AddBurstGrains(raw, rng, isBig ? 52 : 34, 0.02f, totalSec - 0.05f, 0.004f, 0.020f, 1600f, 4500f, 1.5f, isBig ? 0.52f : 0.42f);
                AddBurstGrains(raw, rng, 8, 0.05f, totalSec - 0.14f, 0.045f, 0.130f, 65f, 160f, 1.1f, 0.42f);
            }
            else if (isEarth)
            {
                AddBurstGrains(raw, rng, 34, 0.02f, totalSec - 0.08f, 0.012f, 0.045f, 380f, 1400f, 2.0f, 0.34f);
            }
            else if (isFourfold)
            {
                AddBurstGrains(raw, rng, 32, 0.02f, totalSec - 0.06f, 0.005f, 0.022f, 1500f, 4200f, 1.6f, 0.44f);
                AddIceCreakGrains(raw, rng, 14, 0.04f, totalSec - 0.08f, 0.20f);
                AddBurstGrains(raw, rng, 16, 0.04f, totalSec - 0.10f, 0.018f, 0.055f, 240f, 900f, 1.6f, 0.36f);
            }
            else
            {
                // Soft organic distant wind-chime / singing-bowl resonant plucks
                AddChimeGrains(raw, rng, 7, 0.10f, totalSec - 0.35f, 0.16f);
            }

            SoftClip(raw, 0.90f);
            return CrossfadeLoop("vc_wiz_loop_" + kind, raw, n, fade);
        }

        private static AudioClip BuildTriadRelease(string element)
        {
            System.Random rng = new System.Random(element == "fire" ? 3101 : element == "frost" ? 3102 : 3103);
            float seconds = 1.10f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            PinkNoise pink = new PinkNoise();
            Svf f1 = new Svf();
            Svf f2 = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.018f) * Mathf.Exp(-t * 2.4f);
                float p = pink.Next(rng);
                float w = ((float)rng.NextDouble() * 2f) - 1f;
                float l1, b1, h1, l2, b2, h2;

                if (element == "fire")
                {
                    f1.Step(p, 155f, 1.05f, out l1, out b1, out h1);
                    f2.Step(p, 520f * Mathf.Exp(-t * 1.1f) + 160f, 1.3f, out l2, out b2, out h2);
                    data[i] = ((l1 * 1.30f) + (b2 * 0.72f)) * env;
                }
                else if (element == "frost")
                {
                    f1.Step(p, 520f + (480f * Mathf.Exp(-t * 1.6f)), 2.6f, out l1, out b1, out h1);
                    f2.Step(w, 2400f, 1.9f, out l2, out b2, out h2);
                    data[i] = ((b1 * 0.65f) + (b2 * 0.34f) + (l1 * 0.35f)) * env;
                }
                else
                {
                    f1.Step(p, 85f, 1.1f, out l1, out b1, out h1);
                    f2.Step(w, 2100f * Mathf.Exp(-t * 1.4f) + 650f, 1.4f, out l2, out b2, out h2);
                    data[i] = ((l1 * 1.25f) + (b2 * 0.42f)) * env;
                }
            }

            if (element == "fire")
            {
                AddBurstGrains(data, rng, 18, 0.01f, 0.75f, 0.005f, 0.020f, 1500f, 3800f, 1.7f, 0.44f);
            }
            else if (element == "frost")
            {
                AddIceCreakGrains(data, rng, 14, 0.01f, 0.65f, 0.34f);
            }
            else
            {
                AddBurstGrains(data, rng, 16, 0.0f, 0.55f, 0.006f, 0.026f, 1600f, 4400f, 1.5f, 0.58f);
            }

            SoftClip(data, 0.94f);
            return GroveCastVfx.Clip("vc_wiz_triad_rel_" + element, data, Rate);
        }

        private static AudioClip BuildTriadImpact(string element)
        {
            System.Random rng = new System.Random(element == "fire" ? 3201 : element == "frost" ? 3202 : 3203);
            float seconds = 1.35f;
            int n = Mathf.RoundToInt(Rate * seconds);
            float[] data = new float[n];
            PinkNoise pink = new PinkNoise();
            Svf low = new Svf();
            Svf mid = new Svf();

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-t * 1.95f);
                float p = pink.Next(rng);
                float w = ((float)rng.NextDouble() * 2f) - 1f;
                float l1, b1, h1, l2, b2, h2;

                low.Step(p, 82f, 1.15f, out l1, out b1, out h1);
                if (element == "frost")
                {
                    mid.Step(w, 2200f * Mathf.Exp(-t * 1.8f) + 600f, 2.0f, out l2, out b2, out h2);
                    data[i] = ((l1 * 1.25f) + (b2 * 0.55f)) * env;
                }
                else if (element == "lightning")
                {
                    mid.Step(p, 380f, 1.2f, out l2, out b2, out h2);
                    data[i] = ((l1 * 1.65f) + (b2 * 0.52f)) * env;
                }
                else
                {
                    mid.Step(p, 360f * Mathf.Exp(-t * 0.9f) + 120f, 1.1f, out l2, out b2, out h2);
                    data[i] = ((l1 * 1.50f) + (b2 * 0.72f)) * env;
                }
            }

            if (element == "frost")
            {
                AddIceCreakGrains(data, rng, 18, 0.0f, 0.65f, 0.42f);
                AddBurstGrains(data, rng, 10, 0.0f, 0.30f, 0.008f, 0.025f, 2200f, 4600f, 1.8f, 0.44f);
            }
            else if (element == "lightning")
            {
                AddBurstGrains(data, rng, 16, 0.0f, 0.45f, 0.008f, 0.032f, 1400f, 4200f, 1.4f, 0.60f);
            }
            else
            {
                AddBurstGrains(data, rng, 20, 0.02f, 0.95f, 0.006f, 0.024f, 1400f, 3600f, 1.6f, 0.44f);
            }

            SoftClip(data, 0.95f);
            return GroveCastVfx.Clip("vc_wiz_triad_imp_" + element, data, Rate);
        }

        // Adds short multi-millisecond filtered noise bursts (ember pops, static snaps, pebble clatter, thunder cracks).
        private static void AddBurstGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float minDur, float maxDur, float minFreq, float maxFreq, float q, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = minDur + ((float)rng.NextDouble() * (maxDur - minDur));
                float freq = minFreq + ((float)rng.NextDouble() * (maxFreq - minFreq));
                float amp = gain * (0.45f + (0.55f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(8, Mathf.RoundToInt(durSec * Rate));
                Svf svf = new Svf();

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float env = Mathf.Clamp01(u * 8f) * Mathf.Exp(-u * 4.5f);
                    float w = ((float)rng.NextDouble() * 2f) - 1f;
                    float lp, bp, hp;
                    svf.Step(w, freq, q, out lp, out bp, out hp);
                    buffer[start + i] += bp * env * amp;
                }
            }
        }

        // Adds delicate crystalline ice-creak and frost-crackle grains (briefly struck damped resonances + crisp high snap).
        private static void AddIceCreakGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = 0.025f + ((float)rng.NextDouble() * 0.065f);
                float baseFreq = 1900f + ((float)rng.NextDouble() * 2400f);
                float amp = gain * (0.4f + (0.6f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(16, Mathf.RoundToInt(durSec * Rate));
                Svf svf = new Svf();

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float t = i / (float)Rate;
                    float env = Mathf.Clamp01(u * 14f) * Mathf.Exp(-u * 6.2f);
                    float w = ((float)rng.NextDouble() * 2f) - 1f;
                    float lp, bp, hp;
                    svf.Step(w, baseFreq, 6.0f, out lp, out bp, out hp);
                    // Tiny damped crystalline overtone mixed with filtered ice crunch
                    float crystal = Mathf.Sin(Mathf.PI * 2f * baseFreq * t) * 0.25f * Mathf.Exp(-u * 7.5f);
                    buffer[start + i] += ((bp * 0.85f) + crystal) * env * amp;
                }
            }
        }

        // Adds soft natural wind-chime / singing-bowl resonant decays for arcane casts.
        private static void AddChimeGrains(float[] buffer, System.Random rng, int count, float minTime, float maxTime, float gain)
        {
            if (maxTime <= minTime || buffer.Length == 0)
            {
                return;
            }

            float[] notes = { 392f, 440f, 523.25f, 587.33f, 659.25f, 783.99f };
            for (int g = 0; g < count; g++)
            {
                float startSec = minTime + ((float)rng.NextDouble() * (maxTime - minTime));
                float durSec = 0.28f + ((float)rng.NextDouble() * 0.35f);
                float freq = notes[rng.Next(notes.Length)] * (0.992f + ((float)rng.NextDouble() * 0.016f));
                float amp = gain * (0.5f + (0.5f * (float)rng.NextDouble()));
                int start = Mathf.Clamp(Mathf.RoundToInt(startSec * Rate), 0, buffer.Length - 1);
                int len = Mathf.Max(32, Mathf.RoundToInt(durSec * Rate));

                for (int i = 0; i < len && start + i < buffer.Length; i++)
                {
                    float u = i / (float)len;
                    float t = i / (float)Rate;
                    float env = Mathf.Clamp01(u * 10f) * Mathf.Exp(-u * 4.2f);
                    float tone = (Mathf.Sin(Mathf.PI * 2f * freq * t) * 0.72f)
                        + (Mathf.Sin(Mathf.PI * 2f * freq * 2.71f * t) * 0.22f * Mathf.Exp(-u * 3f));
                    buffer[start + i] += tone * env * amp;
                }
            }
        }

        // Gentle tanh-like saturation so organic transients stay warm and never harshly clip.
        private static void SoftClip(float[] data, float ceiling)
        {
            for (int i = 0; i < data.Length; i++)
            {
                float x = data[i];
                float shaped = (float)System.Math.Tanh(x * 1.15);
                data[i] = Mathf.Clamp(shaped * ceiling, -ceiling, ceiling);
            }
        }

        // Equal-power cosine/sine crossfade so looping clips never dip or click at the loop point.
        private static AudioClip CrossfadeLoop(string name, float[] raw, int n, int fade)
        {
            float[] loop = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (i < fade)
                {
                    float phase = (i / (float)fade) * (Mathf.PI * 0.5f);
                    loop[i] = (raw[n + i] * Mathf.Cos(phase)) + (raw[i] * Mathf.Sin(phase));
                }
                else
                {
                    loop[i] = raw[i];
                }
            }

            return GroveCastVfx.Clip(name, loop, Rate);
        }
    }
}
