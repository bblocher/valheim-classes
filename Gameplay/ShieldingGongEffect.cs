using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Plays the Shielding Gong animation (weapon striking shield, or two shields clapping together
    /// with Turtle King) and the range-limited metallic gong WAV, synced to all clients.
    /// </summary>
    public class ShieldingGongEffect : MonoBehaviour
    {
        private const string Rpc = "VC_ShieldingGong";
        private const float TotalDuration = 0.52f;
        private const float WindupEnd = 0.14f;
        private const float ImpactTime = 0.24f;

        private static ZRoutedRpc listening;
        private static AudioClip gongClip;

        private Player player;
        private Animator anim;
        private Transform chest;
        private Transform leftUpper;
        private Transform leftLower;
        private Transform leftHand;
        private Transform rightUpper;
        private Transform rightLower;
        private Transform rightHand;

        private float elapsed;
        private bool active;
        private bool dualShields;
        private bool sparked;

        private bool captured;
        private Quaternion savedChestRot;
        private Quaternion savedLeftUpperRot;
        private Quaternion savedLeftLowerRot;
        private Quaternion savedRightUpperRot;
        private Quaternion savedRightLowerRot;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, float, bool>(Rpc, OnRpc);
        }

        internal static void Play(Player player, float range)
        {
            if (player == null)
            {
                return;
            }

            bool dual = TurtleKing.DualShielding(player);
            Register();
            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, range, dual);
                return;
            }

            PlayLocal(player, range, dual, true);
        }

        private static void OnRpc(long sender, ZDOID id, float range, bool dual)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Player target = go != null ? go.GetComponent<Player>() : null;
            if (target != null)
            {
                PlayLocal(target, range, dual, ClassAudio.IsLocalSender(sender));
            }
        }

        internal static bool IsPlaying(Player player)
        {
            ShieldingGongEffect effect = player != null ? player.GetComponent<ShieldingGongEffect>() : null;
            return effect != null && effect.active;
        }

        private static void PlayLocal(Player target, float range, bool dual, bool local)
        {
            if (target == null || target.IsDead())
            {
                return;
            }

            PlaySound(target, range, local);

            ShieldingGongEffect fx = target.GetComponent<ShieldingGongEffect>();
            if (fx == null)
            {
                fx = target.gameObject.AddComponent<ShieldingGongEffect>();
            }

            fx.Begin(target, dual);
        }

        private static void PlaySound(Player target, float range, bool local)
        {
            if (gongClip == null)
            {
                gongClip = LoadWav("ValheimClasses.Catalog.shielding_gong.wav");
            }

            if (gongClip == null)
            {
                Debug.LogWarning("Valheim Classes could not load the Shielding Gong sound.");
                return;
            }

            float clampedRange = Mathf.Clamp(range, 3f, 20f);
            GameObject root = new GameObject("vc_shielding_gong_sfx");
            root.transform.position = target.GetCenterPoint();
            root.transform.SetParent(target.transform, true);

            AudioSource source = root.AddComponent<AudioSource>();
            source.clip = gongClip;
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Max(0.75f, clampedRange * 0.25f);
            source.maxDistance = clampedRange;
            ClassAudio.RouteSfxMixer(source);
            ClassAudio.Apply(source, 0.95f, local);
            source.Play();
            UnityEngine.Object.Destroy(root, gongClip.length + 0.3f);
        }

        private static AudioClip LoadWav(string resourceName)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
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

                int channels = BitConverter.ToInt16(bytes, 22);
                int sampleRate = BitConverter.ToInt32(bytes, 24);
                int bitsPerSample = BitConverter.ToInt16(bytes, 34);
                if (channels <= 0 || sampleRate <= 0 || bitsPerSample != 16)
                {
                    return null;
                }

                int pos = 12;
                int dataOffset = -1;
                int dataSize = 0;
                while (pos + 8 <= bytes.Length)
                {
                    string chunk = System.Text.Encoding.ASCII.GetString(bytes, pos, 4);
                    int size = BitConverter.ToInt32(bytes, pos + 4);
                    if (chunk == "data")
                    {
                        dataOffset = pos + 8;
                        dataSize = Math.Min(size, bytes.Length - dataOffset);
                        break;
                    }

                    pos += 8 + size + (size & 1);
                }

                if (dataOffset < 0 || dataSize <= 0)
                {
                    return null;
                }

                int sampleCount = dataSize / 2;
                float[] samples = new float[sampleCount];
                for (int i = 0; i < sampleCount; i++)
                {
                    samples[i] = BitConverter.ToInt16(bytes, dataOffset + (i * 2)) / 32768f;
                }

                return GroveCastVfx.Clip("vc_shielding_gong", samples, sampleRate);
            }
        }

        private void Begin(Player target, bool dual)
        {
            player = target;
            anim = target.GetComponentInChildren<Animator>();
            if (anim == null)
            {
                return;
            }

            chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            leftUpper = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftLower = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            rightUpper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightLower = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHand = anim.GetBoneTransform(HumanBodyBones.RightHand);

            dualShields = dual;
            elapsed = 0f;
            sparked = false;
            active = true;
            captured = false;
        }

        private void Update()
        {
            if (!active)
            {
                return;
            }

            if (player == null || player.IsDead())
            {
                Restore();
                active = false;
                return;
            }

            elapsed += Time.deltaTime;
            if (!sparked && elapsed >= ImpactTime)
            {
                sparked = true;
                Vector3 impact = player.GetCenterPoint() + (player.transform.forward * 0.55f) + (Vector3.up * 0.25f);
                EffectVisuals.Flash(impact, "gold", 2.2f);
            }

            if (elapsed >= TotalDuration)
            {
                Restore();
                active = false;
            }
        }

        private void LateUpdate()
        {
            if (!active || player == null || anim == null)
            {
                return;
            }

            if (captured)
            {
                Restore();
            }

            Capture();

            float strike = StrikeCurve(elapsed);
            Vector3 fwd = player.transform.forward;
            Vector3 right = player.transform.right;
            Vector3 up = Vector3.up;
            Vector3 center = (chest != null ? chest.position : player.GetCenterPoint()) + (fwd * 0.52f) + (up * 0.08f);

            if (dualShields)
            {
                // Wind up outward, then clap both shields together in front of the chest.
                float sep = Mathf.Lerp(0.55f, 0.06f, Mathf.Clamp01((strike + 0.35f) / 1.35f));
                if (leftUpper != null && leftLower != null && leftHand != null)
                {
                    SolveArm(leftUpper, leftLower, leftHand, center - (right * sep), -right * 0.6f - up * 0.3f);
                }

                if (rightUpper != null && rightLower != null && rightHand != null)
                {
                    SolveArm(rightUpper, rightLower, rightHand, center + (right * sep), right * 0.6f - up * 0.3f);
                }
            }
            else
            {
                // Raise left shield across the chest and strike it with the right-hand weapon.
                Vector3 shieldSpot = center - (right * 0.08f);
                if (leftUpper != null && leftLower != null && leftHand != null)
                {
                    SolveArm(leftUpper, leftLower, leftHand, shieldSpot, -right * 0.5f - up * 0.35f);
                }

                if (rightUpper != null && rightLower != null && rightHand != null)
                {
                    Vector3 windSpot = center + (right * 0.58f) + (up * 0.24f) - (fwd * 0.12f);
                    Vector3 hitSpot = shieldSpot + (right * 0.07f);
                    float u = Mathf.Clamp01((strike + 0.35f) / 1.35f);
                    SolveArm(rightUpper, rightLower, rightHand, Vector3.Lerp(windSpot, hitSpot, u), right * 0.55f - up * 0.25f);
                }
            }
        }

        private static float StrikeCurve(float t)
        {
            if (t < WindupEnd)
            {
                return -0.35f * Mathf.Sin((t / WindupEnd) * Mathf.PI * 0.5f);
            }

            if (t < ImpactTime)
            {
                float u = (t - WindupEnd) / (ImpactTime - WindupEnd);
                return Mathf.Lerp(-0.35f, 1f, u * u);
            }

            float v = Mathf.Clamp01((t - ImpactTime) / (TotalDuration - ImpactTime));
            return 1f - Mathf.Sin(v * Mathf.PI * 0.5f);
        }

        private static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 elbowBias)
        {
            Vector3 p0 = upper.position;
            Vector3 p1 = lower.position;
            Vector3 p2 = hand.position;
            float len1 = Vector3.Distance(p0, p1);
            float len2 = Vector3.Distance(p1, p2);
            if (len1 < 0.01f || len2 < 0.01f)
            {
                return;
            }

            Vector3 toTarget = target - p0;
            float dist = toTarget.magnitude;
            if (dist < 0.001f)
            {
                return;
            }

            float clamped = Mathf.Clamp(dist, Mathf.Abs(len1 - len2) + 0.01f, (len1 + len2) * 0.995f);
            Vector3 dir = toTarget / dist;
            float cosAngle = Mathf.Clamp(((len1 * len1) + (clamped * clamped) - (len2 * len2)) / (2f * len1 * clamped), -1f, 1f);
            float angle = Mathf.Acos(cosAngle);
            Vector3 bendPlane = Vector3.Cross(dir, elbowBias);
            if (bendPlane.sqrMagnitude < 0.0001f)
            {
                bendPlane = Vector3.Cross(dir, Vector3.up);
            }

            bendPlane.Normalize();
            Vector3 desiredElbow = p0 + (Quaternion.AngleAxis(angle * Mathf.Rad2Deg, bendPlane) * dir) * len1;
            Vector3 curUpper = p1 - p0;
            if (curUpper.sqrMagnitude > 0.0001f)
            {
                upper.rotation = Quaternion.FromToRotation(curUpper.normalized, (desiredElbow - p0).normalized) * upper.rotation;
            }

            Vector3 newLowerPos = lower.position;
            Vector3 curLower = hand.position - newLowerPos;
            Vector3 wantLower = target - newLowerPos;
            if (curLower.sqrMagnitude > 0.0001f && wantLower.sqrMagnitude > 0.0001f)
            {
                lower.rotation = Quaternion.FromToRotation(curLower.normalized, wantLower.normalized) * lower.rotation;
            }
        }

        private void Capture()
        {
            if (chest != null) savedChestRot = chest.rotation;
            if (leftUpper != null) savedLeftUpperRot = leftUpper.rotation;
            if (leftLower != null) savedLeftLowerRot = leftLower.rotation;
            if (rightUpper != null) savedRightUpperRot = rightUpper.rotation;
            if (rightLower != null) savedRightLowerRot = rightLower.rotation;
            captured = true;
        }

        private void Restore()
        {
            if (!captured)
            {
                return;
            }

            if (chest != null) chest.rotation = savedChestRot;
            if (leftUpper != null) leftUpper.rotation = savedLeftUpperRot;
            if (leftLower != null) leftLower.rotation = savedLeftLowerRot;
            if (rightUpper != null) rightUpper.rotation = savedRightUpperRot;
            if (rightLower != null) rightLower.rotation = savedRightLowerRot;
            captured = false;
        }

        private void OnDisable()
        {
            Restore();
            active = false;
        }
    }
}
