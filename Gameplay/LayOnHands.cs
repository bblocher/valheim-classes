using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Paladin Lay on Hands heals 340 x Divinity / 100 x Paladin level / 80 + 10.
    /// The paladin reaches both hands forward while golden holy light glows on them, visible to every client.
    /// </summary>
    internal static class LayOnHands
    {
        private const string Rpc = "VC_LayOnHands";
        private static ZRoutedRpc listening;
        private static readonly Dictionary<int, LayOnHandsGlow> active = new Dictionary<int, LayOnHandsGlow>();

        internal static bool Is(Catalog.SkillDef skill)
        {
            return skill != null && skill.ClassId == "paladin" && skill.Button == "hands" && skill.Op == "heal";
        }

        /// <summary>
        /// Lay on Hands healing: 340 x Divinity skill level / 100 x Paladin class level / 80 + 10.
        /// </summary>
        /// <param name="player">The paladin casting Lay on Hands.</param>
        /// <returns>The healing amount.</returns>
        internal static float Healing(Player player)
        {
            float divinity = DivinitySkill.Level(player) / 100f;
            float level = player != null ? Mathf.Clamp(State.Progress.GetLevel(player), 0, 80) / 80f : 0f;
            return (340f * divinity * level) + 10f;
        }

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID>(Rpc, OnShow);
        }

        internal static void Cast(Player player)
        {
            // The hands are posed entirely by LayOnHandsGlow, without a weapon or staff attack clip.
            if (!player.IsSitting() && !player.IsAttached() && !player.IsRiding()
                && !player.IsSwimming() && !player.InDodge() && !player.InAttack() && !player.IsStaggering())
            {
                player.transform.rotation = player.GetLookYaw();
            }

            Register();
            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id);
                return;
            }

            Draw(player);
        }

        private static void OnShow(long sender, ZDOID id)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Player player = go != null ? go.GetComponent<Player>() : null;
            if (player != null)
            {
                Draw(player);
            }
        }

        private static void Draw(Player player)
        {
            if (player.IsDead())
            {
                return;
            }

            int key = player.GetInstanceID();
            LayOnHandsGlow previous;
            if (active.TryGetValue(key, out previous) && previous != null)
            {
                previous.End();
            }

            GameObject root = new GameObject("vc-lay-on-hands");
            LayOnHandsGlow glow = root.AddComponent<LayOnHandsGlow>();
            glow.Begin(player);
            active[key] = glow;
        }
    }

    /// <summary>
    /// Golden light and sparkles following both of a paladin's hands for 1.5 seconds.
    /// </summary>
        [DefaultExecutionOrder(1000)]
    internal sealed class LayOnHandsGlow : MonoBehaviour
    {
        private const float Seconds = 1.5f;
        private Player player;
        private Animator animator;
        private readonly Transform[] hands = new Transform[2];
        private readonly Light[] lights = new Light[2];
        private readonly ParticleSystem[] cores = new ParticleSystem[2];
        private readonly Transform[] arms = new Transform[4];
        private ParticleSystem sparks;
        private float age;
        private float carry;
        private bool ended;
        private bool posed;
        private readonly Quaternion[] bases = new Quaternion[4];
        private readonly Quaternion[] written = new Quaternion[4];

        internal void Begin(Player owner)
        {
            player = owner;
            animator = State.GameRefs.AnimatorOf(player);
            if (animator != null && animator.isHuman)
            {
                hands[0] = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                hands[1] = animator.GetBoneTransform(HumanBodyBones.RightHand);
                arms[0] = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                arms[1] = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                arms[2] = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                arms[3] = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            }

            sparks = StormArt.Particles(transform, "vc-holy-sparks", 120, -0.05f);
            for (int i = 0; i < 2; i++)
            {
                GameObject glow = new GameObject("vc-holy-hand");
                glow.transform.SetParent(transform, false);
                glow.transform.position = HandPoint(i);
                Light light = glow.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.86f, 0.38f);
                light.range = 3.2f;
                light.intensity = 2f;
                light.shadows = LightShadows.None;
                lights[i] = light;

                ParticleSystem core = StormArt.Particles(glow.transform, "vc-holy-core", 40, 0f);
                ParticleSystem.MainModule main = core.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = 0.3f;
                main.startSpeed = 0f;
                main.startSize = 0.42f;
                main.startColor = new Color(1f, 0.86f, 0.38f, 0.65f);
                ParticleSystem.EmissionModule emission = core.emission;
                emission.rateOverTime = 24f;
                core.Play(true);
                core.Emit(4);
                cores[i] = core;
            }
        }

        private Vector3 HandPoint(int side)
        {
            if (hands[side] != null)
            {
                Transform lower = arms[(side * 2) + 1];
                if (lower != null)
                {
                    Vector3 along = hands[side].position - lower.position;
                    if (along.sqrMagnitude > 0.0001f)
                    {
                        return hands[side].position + (along.normalized * 0.07f);
                    }
                }

                return hands[side].position;
            }

            Transform body = player.transform;
            return body.position + (Vector3.up * 1.25f) + (body.forward * 0.4f) + (body.right * (side == 0 ? -0.25f : 0.25f));
        }

        private void Update()
        {
            Restore();
            if (ended)
            {
                return;
            }

            if (player == null || player.IsDead() || age >= Seconds)
            {
                End();
                return;
            }
        }

        private void LateUpdate()
        {
            if (ended)
            {
                return;
            }

            age += Time.deltaTime;
            if (player == null || player.IsDead() || age >= Seconds)
            {
                End();
                return;
            }

            Restore();
            if (!player.InAttack() && !player.IsBlocking() && !player.InDodge() && !player.IsSitting()
                && !player.IsAttached() && !player.IsSwimming() && !player.IsStaggering())
            {
                // Both hands start apart in front of the chest and move straight forward at the same height.
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / 0.2f));
                float fall = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Seconds - age) / 0.35f));
                float weight = Mathf.Min(rise, fall);
                float advance = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age - 0.15f) / 0.7f));
                for (int i = 0; i < arms.Length; i++)
                {
                    if (arms[i] != null)
                    {
                        bases[i] = arms[i].localRotation;
                    }
                }

                Vector3 forward = player.transform.forward;
                forward.y = 0f;
                forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                for (int i = 0; i < 2; i++)
                {
                    float outward = i == 0 ? -1f : 1f;
                    PushForward(arms[i * 2], arms[(i * 2) + 1], hands[i], forward, right * outward, advance, weight);
                }

                for (int i = 0; i < arms.Length; i++)
                {
                    if (arms[i] != null)
                    {
                        written[i] = arms[i].localRotation;
                    }
                }

                posed = true;
            }

            float shimmer = 0.88f + (0.12f * Mathf.Sin(age * 9f));
            float fade = Mathf.Clamp01((Seconds - age) / 0.35f);
            carry += Time.deltaTime * 35f;
            int count = Mathf.FloorToInt(carry);
            carry -= count;
            for (int i = 0; i < 2; i++)
            {
                Vector3 at = HandPoint(i);
                lights[i].transform.position = at;
                lights[i].intensity = 2f * shimmer * fade;
                for (int n = 0; n < count; n++)
                {
                    Color color = Color.Lerp(new Color(1f, 0.82f, 0.25f, 1f), new Color(1f, 0.97f, 0.7f, 1f), Random.value);
                    Vector3 velocity = (Random.insideUnitSphere * 0.18f) + (Vector3.up * Random.Range(0.2f, 0.5f));
                    StormArt.Emit(sparks, at + (Random.insideUnitSphere * 0.06f), velocity, Random.Range(0.04f, 0.09f), Random.Range(0.3f, 0.65f), color);
                }
            }
        }

        private static void PushForward(Transform upper, Transform lower, Transform hand, Vector3 forward, Vector3 outward, float advance, float weight)
        {
            if (upper == null || lower == null || hand == null)
            {
                return;
            }

            Quaternion upperBase = upper.localRotation;
            Quaternion lowerBase = lower.localRotation;
            Vector3 a = upper.position;
            float lab = Vector3.Distance(a, lower.position);
            float lbc = Vector3.Distance(lower.position, hand.position);
            float reach = lab + lbc;
            if (lab < 0.001f || lbc < 0.001f || reach < 0.001f)
            {
                return;
            }

            // Only the forward distance changes as the hands extend. Each hand stays on its own side.
            Vector3 target = a + (forward * reach * Mathf.Lerp(0.30f, 0.94f, advance))
                + (outward * reach * 0.10f) - (Vector3.up * reach * 0.18f);
            Vector3 toTarget = target - a;
            float distance = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(lab - lbc) + 0.001f, reach * 0.999f);
            Vector3 dir = toTarget.normalized;
            Vector3 bend = (-Vector3.up * 0.8f) + (outward * 0.6f);
            bend = (bend - Vector3.Project(bend, dir)).normalized;
            float along = ((lab * lab) - (lbc * lbc) + (distance * distance)) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, (lab * lab) - (along * along)));
            Vector3 elbow = a + (dir * along) + (bend * height);

            upper.rotation = Quaternion.FromToRotation(lower.position - a, elbow - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, (a + (dir * distance)) - lower.position) * lower.rotation;
            upper.localRotation = Quaternion.Slerp(upperBase, upper.localRotation, weight);
            lower.localRotation = Quaternion.Slerp(lowerBase, lower.localRotation, weight);
        }

        private void Restore()
        {
            if (!posed)
            {
                return;
            }

            for (int i = 0; i < arms.Length; i++)
            {
                if (arms[i] != null && Mathf.Abs(Quaternion.Dot(arms[i].localRotation, written[i])) > 0.99999f)
                {
                    arms[i].localRotation = bases[i];
                }
            }

            posed = false;
        }

        private void OnDestroy()
        {
            Restore();
        }

        internal void End()
        {
            Restore();
            ended = true;
            Object.Destroy(gameObject);
        }

    }
}
