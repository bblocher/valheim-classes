using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cleric Divine Intervention: lifts the cleric 1.35 m in a lifeless arched-back pose
    /// under a soft golden column of light, 7 seconds in all, restoring full health while
    /// invulnerable and unable to act, then drops them back to the ground. Synced by RPC.
    /// </summary>
    public class DivineInterventionEffect : MonoBehaviour
    {
        private const string Rpc = "VC_DivineIntervention";
        // Sequence: 1 s slumped on the ground, 0.45 s rise, 1 s held aloft, then the light shines down,
        // then the body stays lifted in the light before a 0.35 s drop. Total 7 s.
        private const float SlumpTime = 1f;
        private const float Duration = 7f;
        private const float LiftHeight = 1.35f;
        private const float RiseTime = 0.45f;
        private const float LightDelay = 1f;
        private const float LightStart = SlumpTime + RiseTime + LightDelay;
        private const float DropTime = 0.35f;

        private static ZRoutedRpc listening;
        private static readonly HashSet<int> activeIds = new HashSet<int>();

        private Player player;
        private Animator anim;
        private Transform hips;
        private Transform spine;
        private Transform chest;
        private Transform neck;
        private Transform head;
        private Transform leftUpperArm;
        private Transform leftLowerArm;
        private Transform rightUpperArm;
        private Transform rightLowerArm;
        private Transform leftUpperLeg;
        private Transform rightUpperLeg;

        private float elapsed;
        private bool active;
        private GameObject beamRoot;

        private bool captured;
        private Vector3 savedHipsPos;
        private Quaternion savedSpineRot;
        private Quaternion savedChestRot;
        private Quaternion savedNeckRot;
        private Quaternion savedHeadRot;
        private Quaternion savedLeftUpperArm;
        private Quaternion savedLeftLowerArm;
        private Quaternion savedRightUpperArm;
        private Quaternion savedRightLowerArm;
        private Quaternion savedLeftUpperLeg;
        private Quaternion savedRightUpperLeg;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID>(Rpc, OnRpc);
        }

        internal static bool IsActive(Character who)
        {
            return who != null && activeIds.Contains(who.GetInstanceID());
        }

        internal static void StartOn(Player player)
        {
            if (player == null)
            {
                return;
            }

            Register();
            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id);
                return;
            }

            BeginLocal(player);
        }

        private static void OnRpc(long sender, ZDOID id)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Player target = go != null ? go.GetComponent<Player>() : null;
            if (target != null)
            {
                BeginLocal(target);
            }
        }

        private static void BeginLocal(Player target)
        {
            if (target == null)
            {
                return;
            }

            DivineInterventionEffect fx = target.GetComponent<DivineInterventionEffect>();
            if (fx == null)
            {
                fx = target.gameObject.AddComponent<DivineInterventionEffect>();
            }

            fx.Begin(target);
        }

        private void Begin(Player target)
        {
            player = target;
            anim = target.GetComponentInChildren<Animator>();
            if (anim != null)
            {
                hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                spine = anim.GetBoneTransform(HumanBodyBones.Spine);
                chest = anim.GetBoneTransform(HumanBodyBones.Chest);
                neck = anim.GetBoneTransform(HumanBodyBones.Neck);
                head = anim.GetBoneTransform(HumanBodyBones.Head);
                leftUpperArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                leftLowerArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                rightUpperArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
                rightLowerArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
                leftUpperLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                rightUpperLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            }

            elapsed = 0f;
            active = true;
            captured = false;
            activeIds.Add(target.GetInstanceID());
            beamShown = false;
            DestroyBeam();
        }

        private bool beamShown;

        private void Update()
        {
            if (!active)
            {
                return;
            }

            if (player == null || player.IsDead())
            {
                Finish();
                return;
            }

            float dt = Time.deltaTime;
            elapsed += dt;

            // Smoothly restore full health over the 5-second intervention on the owning client.
            if (player == Player.m_localPlayer)
            {
                float maxHp = player.GetMaxHealth();
                float perSec = maxHp / Duration;
                player.Heal(perSec * dt, false);
            }

            if (!beamShown && elapsed >= LightStart)
            {
                beamShown = true;
                SpawnLightBeam(player);
            }

            if (beamRoot != null)
            {
                beamRoot.transform.position = player.transform.position;
            }

            if (elapsed >= Duration)
            {
                if (player == Player.m_localPlayer)
                {
                    float missing = player.GetMaxHealth() - player.GetHealth();
                    if (missing > 0.1f)
                    {
                        player.Heal(missing, true);
                    }
                }

                EffectVisuals.Flash(player.transform.position, "gold", 2f);
                Finish();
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

            float slump = SlumpWeight(elapsed);
            float w = PoseWeight(elapsed);
            Vector3 right = player.transform.right;
            Vector3 forward = player.transform.forward;
            Vector3 down = -Vector3.up;

            // Lift body up into the pillar of light. While slumped, the hips sink a little toward the ground.
            if (hips != null)
            {
                hips.position += Vector3.up * ((LiftHeight * w) - (0.45f * slump));
            }

            // Slumped: torso and head fold forward and down before the rise.
            if (slump > 0f)
            {
                if (spine != null)
                {
                    spine.rotation = Quaternion.AngleAxis(30f * slump, right) * spine.rotation;
                }

                if (chest != null)
                {
                    chest.rotation = Quaternion.AngleAxis(25f * slump, right) * chest.rotation;
                }

                if (neck != null)
                {
                    neck.rotation = Quaternion.AngleAxis(15f * slump, right) * neck.rotation;
                }

                if (head != null)
                {
                    head.rotation = Quaternion.AngleAxis(15f * slump, right) * head.rotation;
                }
            }

            // Arch torso backwards, lifelessly.
            if (spine != null)
            {
                spine.rotation = Quaternion.AngleAxis(-24f * w, right) * spine.rotation;
            }

            if (chest != null)
            {
                chest.rotation = Quaternion.AngleAxis(-28f * w, right) * chest.rotation;
            }

            // Head tilts further backwards.
            if (neck != null)
            {
                neck.rotation = Quaternion.AngleAxis(-26f * w, right) * neck.rotation;
            }

            if (head != null)
            {
                head.rotation = Quaternion.AngleAxis(-30f * w, right) * head.rotation;
            }

            // Arms hang limp toward the ground.
            HangLimb(leftUpperArm, leftLowerArm, (down * 0.96f - right * 0.22f - forward * 0.08f).normalized, w);
            HangLimb(rightUpperArm, rightLowerArm, (down * 0.96f + right * 0.22f - forward * 0.08f).normalized, w);

            // Legs dangle downward slightly behind.
            if (leftUpperLeg != null)
            {
                leftUpperLeg.rotation = Quaternion.AngleAxis(16f * w, right) * leftUpperLeg.rotation;
            }

            if (rightUpperLeg != null)
            {
                rightUpperLeg.rotation = Quaternion.AngleAxis(16f * w, right) * rightUpperLeg.rotation;
            }
        }

        private static void HangLimb(Transform upper, Transform lower, Vector3 wantDir, float weight)
        {
            if (upper == null || lower == null)
            {
                return;
            }

            Vector3 cur = lower.position - upper.position;
            if (cur.sqrMagnitude > 0.0001f)
            {
                Quaternion delta = Quaternion.FromToRotation(cur.normalized, wantDir);
                upper.rotation = Quaternion.Slerp(Quaternion.identity, delta, weight) * upper.rotation;
            }

            if (lower.childCount > 0)
            {
                Transform child = lower.GetChild(0);
                Vector3 curLow = child.position - lower.position;
                if (curLow.sqrMagnitude > 0.0001f)
                {
                    Quaternion deltaLow = Quaternion.FromToRotation(curLow.normalized, -Vector3.up);
                    lower.rotation = Quaternion.Slerp(Quaternion.identity, deltaLow, weight) * lower.rotation;
                }
            }
        }

        /// <summary>1 while the body lies slumped, easing to 0 as the rise begins.</summary>
        private static float SlumpWeight(float t)
        {
            if (t < SlumpTime * 0.6f)
            {
                return 1f;
            }

            if (t < SlumpTime)
            {
                return Mathf.SmoothStep(1f, 0f, (t - (SlumpTime * 0.6f)) / (SlumpTime * 0.4f));
            }

            return 0f;
        }

        private static float PoseWeight(float t)
        {
            if (t < SlumpTime)
            {
                return 0f;
            }

            if (t < SlumpTime + RiseTime)
            {
                return Mathf.SmoothStep(0f, 1f, (t - SlumpTime) / RiseTime);
            }

            if (t > Duration - DropTime)
            {
                return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Duration - t) / DropTime));
            }

            return 1f;
        }

        private void SpawnLightBeam(Player target)
        {
            DestroyBeam();

            beamRoot = new GameObject("vc_divine_intervention_beam");
            beamRoot.transform.position = target.transform.position;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Color");
            }

            // Outer golden column of light
            CreateBeamCylinder(beamRoot.transform, shader, "outer", 0.95f, 7f, new Color(1f, 0.92f, 0.55f, 0.09f));
            // Inner bright core beam
            CreateBeamCylinder(beamRoot.transform, shader, "inner", 0.42f, 7f, new Color(1f, 0.98f, 0.85f, 0.15f));

            // Bright overhead light shining down
            GameObject lightGo = new GameObject("light");
            lightGo.transform.SetParent(beamRoot.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 4.2f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.94f, 0.68f);
            light.range = 9f;
            light.intensity = 1.4f;

            // Golden ascending/descending sparkles
            GameObject psGo = new GameObject("motes");
            psGo.transform.SetParent(beamRoot.transform, false);
            psGo.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = 1.4f;
            main.startSpeed = 1.2f;
            main.startSize = 0.14f;
            main.startColor = new Color(1f, 0.96f, 0.72f, 0.45f);
            main.maxParticles = 80;
            main.gravityModifier = -0.15f;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 16f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = 0.85f;
            shape.length = 4.5f;

            ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null && shader != null)
            {
                Material mat = new Material(shader);
                mat.color = new Color(1f, 0.95f, 0.7f, 0.45f);
                psr.material = mat;
            }
        }

        private static void CreateBeamCylinder(Transform parent, Shader shader, string name, float radius, float height, Color color)
        {
            GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = name;
            Collider col = cyl.GetComponent<Collider>();
            if (col != null)
            {
                Object.Destroy(col);
            }

            cyl.transform.SetParent(parent, false);
            cyl.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            cyl.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);

            Renderer rend = cyl.GetComponent<Renderer>();
            if (rend != null && shader != null)
            {
                Material mat = new Material(shader);
                mat.color = color;
                rend.material = mat;
            }
        }

        private void DestroyBeam()
        {
            if (beamRoot != null)
            {
                Object.Destroy(beamRoot);
                beamRoot = null;
            }
        }

        private void Capture()
        {
            if (hips != null) savedHipsPos = hips.position;
            if (spine != null) savedSpineRot = spine.rotation;
            if (chest != null) savedChestRot = chest.rotation;
            if (neck != null) savedNeckRot = neck.rotation;
            if (head != null) savedHeadRot = head.rotation;
            if (leftUpperArm != null) savedLeftUpperArm = leftUpperArm.rotation;
            if (leftLowerArm != null) savedLeftLowerArm = leftLowerArm.rotation;
            if (rightUpperArm != null) savedRightUpperArm = rightUpperArm.rotation;
            if (rightLowerArm != null) savedRightLowerArm = rightLowerArm.rotation;
            if (leftUpperLeg != null) savedLeftUpperLeg = leftUpperLeg.rotation;
            if (rightUpperLeg != null) savedRightUpperLeg = rightUpperLeg.rotation;
            captured = true;
        }

        private void Restore()
        {
            if (!captured)
            {
                return;
            }

            if (hips != null) hips.position = savedHipsPos;
            if (spine != null) spine.rotation = savedSpineRot;
            if (chest != null) chest.rotation = savedChestRot;
            if (neck != null) neck.rotation = savedNeckRot;
            if (head != null) head.rotation = savedHeadRot;
            if (leftUpperArm != null) leftUpperArm.rotation = savedLeftUpperArm;
            if (leftLowerArm != null) leftLowerArm.rotation = savedLeftLowerArm;
            if (rightUpperArm != null) rightUpperArm.rotation = savedRightUpperArm;
            if (rightLowerArm != null) rightLowerArm.rotation = savedRightLowerArm;
            if (leftUpperLeg != null) leftUpperLeg.rotation = savedLeftUpperLeg;
            if (rightUpperLeg != null) rightUpperLeg.rotation = savedRightUpperLeg;
            captured = false;
        }

        private void Finish()
        {
            Restore();
            DestroyBeam();
            if (player != null)
            {
                activeIds.Remove(player.GetInstanceID());
            }

            active = false;
        }

        private void OnDisable()
        {
            Finish();
        }
    }

    [HarmonyPatch(typeof(Character), "Damage")]
    internal static class DivineInterventionInvulnPatch
    {
        private static bool Prefix(Character __instance)
        {
            return !DivineInterventionEffect.IsActive(__instance);
        }
    }

    [HarmonyPatch(typeof(Player), "SetControls")]
    internal static class DivineInterventionControlsPatch
    {
        private static void Prefix(
            Player __instance,
            ref Vector3 movedir,
            ref bool attack,
            ref bool attackHold,
            ref bool secondaryAttack,
            ref bool secondaryAttackHold,
            ref bool block,
            ref bool blockHold,
            ref bool jump,
            ref bool crouch,
            ref bool run,
            ref bool autoRun)
        {
            if (!DivineInterventionEffect.IsActive(__instance))
            {
                return;
            }

            movedir = Vector3.zero;
            attack = false;
            attackHold = false;
            secondaryAttack = false;
            secondaryAttackHold = false;
            block = false;
            blockHold = false;
            jump = false;
            crouch = false;
            run = false;
            autoRun = false;
        }
    }

    [HarmonyPatch(typeof(Humanoid), "StartAttack")]
    internal static class DivineInterventionAttackPatch
    {
        private static bool Prefix(Humanoid __instance)
        {
            return !DivineInterventionEffect.IsActive(__instance);
        }
    }
}
