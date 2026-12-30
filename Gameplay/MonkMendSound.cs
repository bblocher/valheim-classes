using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// A short cloth rip, then a grab of cloth, for Monk Mend. Heard by the caster and nearby players.
    /// </summary>
    internal static class MonkMendSound
    {
        private const string Rpc = "VC_MonkMendSound";
        private static ZRoutedRpc listening;
        private static AudioClip clip;

        /// <summary>True when the skill is Monk Mend and not another class's heal.</summary>
        /// <param name="skill">The skill being cast.</param>
        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "monk" && skill.Button == "mend" && skill.Op == "heal";
        }

        /// <summary>Registers the bandage sound RPC on the current network session.</summary>
        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, Vector3>(Rpc, OnRpc);
        }

        /// <summary>Plays the bandage sound at the caster for the caster and nearby players.</summary>
        /// <param name="player">The monk using Mend.</param>
        internal static void Play(Player player)
        {
            if (player == null)
            {
                return;
            }

            Register();
            Vector3 at = player.GetEyePoint();
            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, at);
                return;
            }

            PlayLocal(id, at, true);
        }

        private static void OnRpc(long sender, ZDOID id, Vector3 at)
        {
            PlayLocal(id, at, ClassAudio.IsLocalSender(sender));
        }

        private static void PlayLocal(ZDOID id, Vector3 at, bool local)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            if (clip == null)
            {
                clip = Load();
            }

            if (clip == null)
            {
                Debug.LogWarning("Valheim Classes could not load the Monk Mend bandage sound.");
                return;
            }

            GameObject root = new GameObject("vc_mend_bandage");
            root.transform.position = at;
            GameObject caster = ZNetScene.instance != null && !id.IsNone() ? ZNetScene.instance.FindInstance(id) : null;
            if (caster != null)
            {
                root.transform.SetParent(caster.transform, true);
            }

            AudioSource source = root.AddComponent<AudioSource>();
            source.clip = clip;
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 5f;
            source.maxDistance = 32f;
            ClassAudio.RouteSfxMixer(source);
            ClassAudio.Apply(source, 0.9f, local);
            source.Play();
            UnityEngine.Object.Destroy(root, clip.length + 0.25f);
        }

        private static AudioClip Load()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ValheimClasses.Catalog.mend_bandage.wav"))
            {
                if (stream == null)
                {
                    return null;
                }

                byte[] bytes;
                using (MemoryStream copy = new MemoryStream())
                {
                    stream.CopyTo(copy);
                    bytes = copy.ToArray();
                }

                if (bytes.Length < 44)
                {
                    return null;
                }

                int format = 0;
                int channels = 0;
                int rate = 0;
                int bits = 0;
                int data = -1;
                int dataBytes = 0;
                int offset = 12;
                while (offset + 8 <= bytes.Length)
                {
                    int size = bytes[offset + 4]
                        | (bytes[offset + 5] << 8)
                        | (bytes[offset + 6] << 16)
                        | (bytes[offset + 7] << 24);
                    if (size < 0)
                    {
                        break;
                    }

                    bool fmt = bytes[offset] == (byte)'f'
                        && bytes[offset + 1] == (byte)'m'
                        && bytes[offset + 2] == (byte)'t'
                        && bytes[offset + 3] == (byte)' ';
                    bool pcm = bytes[offset] == (byte)'d'
                        && bytes[offset + 1] == (byte)'a'
                        && bytes[offset + 2] == (byte)'t'
                        && bytes[offset + 3] == (byte)'a';
                    if (fmt && offset + 24 <= bytes.Length)
                    {
                        format = bytes[offset + 8] | (bytes[offset + 9] << 8);
                        channels = bytes[offset + 10] | (bytes[offset + 11] << 8);
                        rate = bytes[offset + 12]
                            | (bytes[offset + 13] << 8)
                            | (bytes[offset + 14] << 16)
                            | (bytes[offset + 15] << 24);
                        bits = bytes[offset + 22] | (bytes[offset + 23] << 8);
                    }

                    if (pcm)
                    {
                        data = offset + 8;
                        dataBytes = size;
                    }

                    offset += 8 + size;
                    if ((size & 1) == 1)
                    {
                        offset++;
                    }
                }

                if (data < 0 || format != 1 || channels != 1 || bits != 16 || rate <= 0)
                {
                    return null;
                }

                int count = dataBytes / 2;
                if (count < 1 || data + (count * 2) > bytes.Length)
                {
                    return null;
                }

                float[] samples = new float[count];
                for (int i = 0; i < count; i++)
                {
                    int at = data + (i * 2);
                    short sample = (short)(bytes[at] | (bytes[at + 1] << 8));
                    samples[i] = sample / 32768f;
                }

                return GroveCastVfx.Clip("vc_mend_bandage", samples, rate);
            }
        }
    }
}
