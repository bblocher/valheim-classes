using System;
using BepInEx.Configuration;
using UnityEngine;

namespace ValheimClasses.State
{
    /// <summary>
    /// Persistent volume settings (0% to 200%) for class ability sound effects, split between
    /// the local player's own abilities and other players' abilities.
    /// </summary>
    public static class ClassAudio
    {
        /// <summary>Minimum allowed volume percentage.</summary>
        public const int MinPercent = 0;

        /// <summary>Maximum allowed volume percentage.</summary>
        public const int MaxPercent = 200;

        /// <summary>Default volume percentage.</summary>
        public const int DefaultPercent = 100;

        private static ConfigEntry<int> selfEntry;
        private static ConfigEntry<int> othersEntry;
        private static ConfigEntry<float> bardEntry;
        private static float bardVolume = 1f;
        private static int selfPercent = DefaultPercent;
        private static int othersPercent = DefaultPercent;

        /// <summary>Raised whenever either class SFX volume slider changes.</summary>
        public static event Action Changed;

        /// <summary>
        /// Binds the persistent BepInEx configuration entries for class ability SFX volume.
        /// </summary>
        /// <param name="config">The plugin's BepInEx configuration file.</param>
        public static void Bind(ConfigFile config)
        {
            if (config == null)
            {
                return;
            }

            selfEntry = config.Bind(
                "Audio",
                "SelfSfxVolumePercent",
                DefaultPercent,
                new ConfigDescription(
                    "Volume percentage (0-200) for your own class ability sound effects.",
                    new AcceptableValueRange<int>(MinPercent, MaxPercent)));

            othersEntry = config.Bind(
                "Audio",
                "OthersSfxVolumePercent",
                DefaultPercent,
                new ConfigDescription(
                    "Volume percentage (0-200) for other players' class ability sound effects.",
                    new AcceptableValueRange<int>(MinPercent, MaxPercent)));

            bardEntry = config.Bind(
                "Bard",
                "MusicVolume",
                1f,
                new ConfigDescription(
                    "Volume (0-1) of Bard music you hear, from your own songs and other Bards'. It applies on top of the class SFX volumes.",
                    new AcceptableValueRange<float>(0f, 1f)));
            bardVolume = Mathf.Clamp01(bardEntry.Value);
            bardEntry.SettingChanged += (sender, args) => NotifyChanged();

            selfPercent = Clamp(selfEntry.Value);
            othersPercent = Clamp(othersEntry.Value);
        }

        /// <summary>
        /// Volume percentage (0 to 200) for the local player's own class ability SFX.
        /// </summary>
        public static int SelfVolumePercent
        {
            get
            {
                return selfEntry != null ? Clamp(selfEntry.Value) : selfPercent;
            }
            set
            {
                int clamped = Clamp(value);
                bool changed = clamped != SelfVolumePercent;
                selfPercent = clamped;
                if (selfEntry != null && selfEntry.Value != clamped)
                {
                    selfEntry.Value = clamped;
                }

                if (changed)
                {
                    NotifyChanged();
                }
            }
        }

        /// <summary>
        /// Volume percentage (0 to 200) for other players' class ability SFX.
        /// </summary>
        public static int OthersVolumePercent
        {
            get
            {
                return othersEntry != null ? Clamp(othersEntry.Value) : othersPercent;
            }
            set
            {
                int clamped = Clamp(value);
                bool changed = clamped != OthersVolumePercent;
                othersPercent = clamped;
                if (othersEntry != null && othersEntry.Value != clamped)
                {
                    othersEntry.Value = clamped;
                }

                if (changed)
                {
                    NotifyChanged();
                }
            }
        }

        /// <summary>
        /// Volume (0 to 1) of all Bard music heard on this client, from any Bard. Other sounds ignore it.
        /// </summary>
        public static float BardMusicVolume
        {
            get
            {
                return Mathf.Clamp01(bardEntry != null ? bardEntry.Value : bardVolume);
            }
            set
            {
                float clamped = Mathf.Clamp01(value);
                bardVolume = clamped;
                if (bardEntry == null)
                {
                    NotifyChanged();
                }
                else if (bardEntry.Value != clamped)
                {
                    bardEntry.Value = clamped;
                }
            }
        }

        /// <summary>
        /// Applies the Bard music volume and the Self or Others class SFX volume to an AudioSource,
        /// and keeps that source in step while either setting changes.
        /// </summary>
        /// <param name="source">The AudioSource playing Bard music.</param>
        /// <param name="baseVolume">The music's unscaled baseline volume.</param>
        /// <param name="isLocalPlayer">True when the music comes from the local player's own song.</param>
        public static void ApplyBardMusic(AudioSource source, float baseVolume, bool isLocalPlayer)
        {
            if (source == null)
            {
                return;
            }

            ClassAudioChannel channel = source.GetComponent<ClassAudioChannel>();
            if (channel == null)
            {
                channel = source.gameObject.AddComponent<ClassAudioChannel>();
            }

            channel.BardMusic = true;
            channel.Configure(source, Mathf.Max(0f, baseVolume), isLocalPlayer);
            channel.RefreshNow();
        }

        /// <summary>Linear volume multiplier (0.0 to 2.0) for the local player's own class ability SFX.</summary>
        public static float SelfScale
        {
            get { return SelfVolumePercent / 100f; }
        }

        /// <summary>Linear volume multiplier (0.0 to 2.0) for other players' class ability SFX.</summary>
        public static float OthersScale
        {
            get { return OthersVolumePercent / 100f; }
        }

        /// <summary>
        /// Returns the linear volume scale for a sound based on whether it belongs to the local player.
        /// </summary>
        /// <param name="isLocalPlayer">True when the sound is from the local player's own ability.</param>
        /// <returns>Multiplier from 0.0 to 2.0.</returns>
        public static float ScaleFor(bool isLocalPlayer)
        {
            return isLocalPlayer ? SelfScale : OthersScale;
        }

        /// <summary>
        /// Returns the linear volume scale for a sound caused by the given player.
        /// </summary>
        /// <param name="caster">The player who cast or owns the ability, or null when unknown.</param>
        /// <returns>Multiplier from 0.0 to 2.0.</returns>
        public static float ScaleFor(Player caster)
        {
            return ScaleFor(IsLocalPlayer(caster));
        }

        /// <summary>
        /// Returns the linear volume scale for a sound owned by the given player id.
        /// </summary>
        /// <param name="playerId">The player's GetPlayerID value.</param>
        /// <returns>Multiplier from 0.0 to 2.0.</returns>
        public static float ScaleForPlayerId(long playerId)
        {
            return ScaleFor(IsLocalPlayerId(playerId));
        }

        /// <summary>
        /// Returns the linear volume scale for a routed RPC sound based on its ZNet sender peer id.
        /// </summary>
        /// <param name="sender">The RPC sender peer id.</param>
        /// <returns>Multiplier from 0.0 to 2.0.</returns>
        public static float ScaleForSender(long sender)
        {
            return ScaleFor(IsLocalSender(sender));
        }

        /// <summary>
        /// True when the given player is the local player on this client.
        /// </summary>
        /// <param name="caster">The player to test.</param>
        /// <returns>True if caster is Player.m_localPlayer.</returns>
        public static bool IsLocalPlayer(Player caster)
        {
            return caster != null && Player.m_localPlayer != null && caster == Player.m_localPlayer;
        }

        /// <summary>
        /// True when the given player id matches the local player on this client.
        /// </summary>
        /// <param name="playerId">The player's GetPlayerID value.</param>
        /// <returns>True if playerId matches Player.m_localPlayer.</returns>
        public static bool IsLocalPlayerId(long playerId)
        {
            return playerId != 0L && Player.m_localPlayer != null && Player.m_localPlayer.GetPlayerID() == playerId;
        }

        /// <summary>
        /// True when the given ZRoutedRpc sender peer id is this client.
        /// </summary>
        /// <param name="sender">The RPC sender peer id.</param>
        /// <returns>True when the RPC originated on this client.</returns>
        public static bool IsLocalSender(long sender)
        {
            return ZNet.instance == null || sender == ZNet.GetUID();
        }

        /// <summary>
        /// True when the given ZNetView is owned by this client.
        /// </summary>
        /// <param name="view">The view to check.</param>
        /// <returns>True when the view is valid and locally owned.</returns>
        public static bool IsLocalOwner(ZNetView view)
        {
            return view != null && view.IsValid() && view.IsOwner();
        }

        /// <summary>
        /// Applies the Self or Others class SFX volume multiplier (0% to 200%) to an AudioSource.
        /// Volumes above 100% are boosted smoothly via a DSP gain stage on the same GameObject.
        /// </summary>
        /// <param name="source">The AudioSource to adjust.</param>
        /// <param name="baseVolume">The sound's unscaled baseline volume (typically 0.0 to 1.0).</param>
        /// <param name="isLocalPlayer">True when the sound belongs to the local player.</param>
        public static void Apply(AudioSource source, float baseVolume, bool isLocalPlayer)
        {
            if (source == null)
            {
                return;
            }

            ClassAudioChannel channel = source.GetComponent<ClassAudioChannel>();
            if (channel == null)
            {
                channel = source.gameObject.AddComponent<ClassAudioChannel>();
            }

            ZSFX sfx = source.GetComponent<ZSFX>();
            if (sfx != null)
            {
                // The game's ZSFX rewrites AudioSource.volume from its own m_vol every frame, so the slider
                // goes through ZSFX's volume modifier instead. baseVolume is relative to the source's own volume.
                float current = channel.Configured ? channel.BaseVolume : source.volume;
                float relative = current > 0.0001f ? Mathf.Max(0f, baseVolume) / current : Mathf.Max(0f, baseVolume);
                channel.ConfigureZsfx(source, sfx, current, relative, isLocalPlayer);
                channel.RefreshNow();
                return;
            }

            channel.Configure(source, Mathf.Max(0f, baseVolume), isLocalPlayer);
            ApplyScaled(source, Mathf.Max(0f, baseVolume) * ScaleFor(isLocalPlayer));
        }

        /// <summary>
        /// Plays a one-shot clip on an AudioSource scaled by the Self or Others class SFX volume (0% to 200%).
        /// Returns without playing when the effective volume is 0%.
        /// </summary>
        /// <param name="source">The AudioSource that plays the clip.</param>
        /// <param name="clip">The clip to play.</param>
        /// <param name="baseVolume">The sound's unscaled baseline volume.</param>
        /// <param name="isLocalPlayer">True when the sound belongs to the local player.</param>
        public static void PlayOneShot(AudioSource source, AudioClip clip, float baseVolume, bool isLocalPlayer)
        {
            if (source == null || clip == null)
            {
                return;
            }

            float desired = Mathf.Max(0f, baseVolume) * ScaleFor(isLocalPlayer);
            if (desired <= 0.0001f)
            {
                return;
            }

            source.volume = 1f;
            if (desired <= 1f)
            {
                SetGain(source, 1f);
                source.PlayOneShot(clip, desired);
            }
            else
            {
                SetGain(source, Mathf.Min(desired, 2.5f));
                source.PlayOneShot(clip, 1f);
            }
        }

        /// <summary>
        /// Scales all AudioSources on EffectList-created GameObjects using the Self or Others class SFX volume.
        /// </summary>
        /// <param name="created">Objects returned by EffectList.Create.</param>
        /// <param name="volumeMultiplier">Additional baseline multiplier (usually 1.0).</param>
        /// <param name="isLocalPlayer">True when the effect belongs to the local player.</param>
        public static void ScaleCreated(GameObject[] created, float volumeMultiplier, bool isLocalPlayer)
        {
            if (created == null)
            {
                return;
            }

            for (int i = 0; i < created.Length; i++)
            {
                if (created[i] == null)
                {
                    continue;
                }

                ScaleSources(created[i], volumeMultiplier, isLocalPlayer);
            }
        }

        /// <summary>
        /// Scales every AudioSource on one effect object, and on its children, by the Self or Others class SFX volume.
        /// </summary>
        /// <param name="created">The effect object to scale.</param>
        /// <param name="volumeMultiplier">Additional baseline multiplier (usually 1.0).</param>
        /// <param name="isLocalPlayer">True when the effect belongs to the local player.</param>
        public static void ScaleSources(GameObject created, float volumeMultiplier, bool isLocalPlayer)
        {
            if (created == null)
            {
                return;
            }

            AudioSource[] sources = created.GetComponentsInChildren<AudioSource>(true);
            for (int s = 0; s < sources.Length; s++)
            {
                if (sources[s] != null)
                {
                    Apply(sources[s], sources[s].volume * volumeMultiplier, isLocalPlayer);
                }
            }
        }

        /// <summary>
        /// Creates an EffectList's effects and scales their sounds by the Self or Others class SFX volume.
        /// </summary>
        /// <param name="effects">The effect list to create.</param>
        /// <param name="point">World position.</param>
        /// <param name="rotation">World rotation.</param>
        /// <param name="parent">Parent transform, or null.</param>
        /// <param name="scale">Effect scale passed to EffectList.Create.</param>
        /// <param name="variant">Variant passed to EffectList.Create.</param>
        /// <param name="isLocalPlayer">True when the effect belongs to the local player.</param>
        /// <returns>The created objects, or null when the list is missing.</returns>
        public static GameObject[] CreateScaled(EffectList effects, Vector3 point, Quaternion rotation, Transform parent, float scale, int variant, bool isLocalPlayer)
        {
            if (effects == null)
            {
                return null;
            }

            GameObject[] made = effects.Create(point, rotation, parent, scale, variant, ZDOID.None);
            ScaleCreated(made, 1f, isLocalPlayer);
            return made;
        }

        /// <summary>
        /// Routes an AudioSource into Valheim's SFX mixer group when available.
        /// </summary>
        /// <param name="source">The AudioSource to route.</param>
        public static void RouteSfxMixer(AudioSource source)
        {
            if (source == null || AudioMan.instance == null || AudioMan.instance.m_masterMixer == null)
            {
                return;
            }

            UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
            if (groups != null && groups.Length > 0)
            {
                source.outputAudioMixerGroup = groups[0];
            }
        }

        internal static void ApplyScaled(AudioSource source, float desired)
        {
            if (source == null)
            {
                return;
            }

            if (desired <= 0.0001f)
            {
                source.volume = 0f;
                SetGain(source, 1f);
            }
            else if (desired <= 1f)
            {
                source.volume = desired;
                SetGain(source, 1f);
            }
            else
            {
                source.volume = 1f;
                SetGain(source, Mathf.Min(desired, 2.5f));
            }
        }

        internal static void SetGain(AudioSource source, float gain)
        {
            ClassAudioGain boost = source.GetComponent<ClassAudioGain>();
            if (gain <= 1.001f)
            {
                if (boost != null)
                {
                    boost.SetGain(1f);
                    boost.enabled = false;
                }

                return;
            }

            if (boost == null)
            {
                boost = source.gameObject.AddComponent<ClassAudioGain>();
            }

            boost.SetGain(gain);
            boost.enabled = true;
        }

        private static int Clamp(int value)
        {
            if (value < MinPercent)
            {
                return MinPercent;
            }

            if (value > MaxPercent)
            {
                return MaxPercent;
            }

            return value;
        }

        private static void NotifyChanged()
        {
            Action handler = Changed;
            if (handler != null)
            {
                handler();
            }
        }
    }

    /// <summary>
    /// Keeps an active AudioSource synchronized when the player adjusts the Settings volume sliders.
    /// </summary>
    internal sealed class ClassAudioChannel : MonoBehaviour
    {
        private AudioSource source;
        private float baseVolume;
        private bool isLocalPlayer;
        private bool subscribed;
        private ZSFX zsfx;
        private float zsfxBaseModifier = 1f;
        private float zsfxRelative = 1f;
        private bool configured;

        internal bool BardMusic;

        internal bool Configured
        {
            get { return configured; }
        }

        internal float BaseVolume
        {
            get { return baseVolume; }
        }

        internal void ConfigureZsfx(AudioSource target, ZSFX sfx, float volume, float relative, bool local)
        {
            if (zsfx == null)
            {
                zsfxBaseModifier = sfx.GetVolumeModifier();
            }

            zsfx = sfx;
            zsfxRelative = relative;
            source = target;
            baseVolume = volume;
            isLocalPlayer = local;
            configured = true;
            if (!subscribed)
            {
                ClassAudio.Changed += Refresh;
                subscribed = true;
            }
        }

        internal void RefreshNow()
        {
            Refresh();
        }

        internal void Configure(AudioSource target, float volume, bool local)
        {
            zsfx = null;
            configured = true;
            source = target;
            baseVolume = volume;
            isLocalPlayer = local;
            if (!subscribed)
            {
                ClassAudio.Changed += Refresh;
                subscribed = true;
            }
        }

        private void Refresh()
        {
            if (source == null)
            {
                return;
            }

            if (zsfx != null)
            {
                float desired = Mathf.Max(0f, zsfxBaseModifier * zsfxRelative * ClassAudio.ScaleFor(isLocalPlayer));
                if (desired <= 1f)
                {
                    zsfx.SetVolumeModifier(desired);
                    ClassAudio.SetGain(source, 1f);
                }
                else
                {
                    // Unity clamps AudioSource.volume at 1, so above 100% keep the modifier and boost in the DSP gain stage.
                    zsfx.SetVolumeModifier(Mathf.Max(0f, zsfxBaseModifier * zsfxRelative));
                    ClassAudio.SetGain(source, desired / Mathf.Max(0.0001f, zsfxBaseModifier * zsfxRelative));
                }

                if (desired <= 0.0001f)
                {
                    source.volume = 0f;
                }

                return;
            }

            ClassAudio.ApplyScaled(source, baseVolume * ClassAudio.ScaleFor(isLocalPlayer) * (BardMusic ? ClassAudio.BardMusicVolume : 1f));
        }

        private void OnDestroy()
        {
            if (subscribed)
            {
                ClassAudio.Changed -= Refresh;
                subscribed = false;
            }
        }
    }

    /// <summary>
    /// Smoothly amplifies an AudioSource beyond Unity's 1.0 volume cap (for 101% to 200% settings)
    /// using soft limiting on the audio thread so loud sounds stay clean without harsh clipping.
    /// </summary>
    internal sealed class ClassAudioGain : MonoBehaviour
    {
        private volatile float gain = 1f;

        internal void SetGain(float value)
        {
            gain = value < 1f ? 1f : (value > 2.5f ? 2.5f : value);
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            float g = gain;
            if (g <= 1.001f || data == null)
            {
                return;
            }

            for (int i = 0; i < data.Length; i++)
            {
                float s = data[i] * g;
                if (s > 0.9f)
                {
                    s = 0.9f + (0.1f * (float)Math.Tanh((s - 0.9f) * 10.0));
                }
                else if (s < -0.9f)
                {
                    s = -0.9f + (0.1f * (float)Math.Tanh((s + 0.9f) * 10.0));
                }

                data[i] = s;
            }
        }
    }
}
