using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Aquatic Form (button id anglerfish): the swimming speed and stamina changes, the swim motion on the tuna model, and the water-only rules.
    /// </summary>
    public static class Anglerfish
    {
        internal const string Form = "anglerfish";
        internal const string Prefab = "Fish3";
        // Fish3 is the Tuna, about 1.74 m from mouth to tail. 1.6 times that is a little under 2.8 m, about player size.
        internal const float Scale = 1.6f;
        private const float LandGraceSeconds = 0.35f;
        private static Player landPlayer;
        private static float landSince = -1f;
        // Cruising Aquatic Form swims 1.8 times a normal swim; holding Sprint raises that to 3 times.
        private const float SwimSpeedMul = 1.8f;
        private const float SprintSpeedMul = 3f;
        private const float LandSpeedMul = 0.45f;
        private const float SwimStaminaShare = 0.08f;
        // Extra stamina per second while sprinting, before the Aquatic Form swim stamina share is applied.
        private const float SprintStaminaPerSecond = 4f;
        private static bool sprintHeld;
        private static Player accelPlayer;
        private static float accelBase = -1f;

        /// <summary>
        /// True when this player is wearing Aquatic Form.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True in Aquatic Form.</returns>
        public static bool IsAnglerfish(Player player)
        {
            ClassStatus shape = player == null ? null : Statuses.Find(player, "vc_shape");
            return shape != null && shape.DotElement == Form;
        }

        /// <summary>
        /// Keeps the copied Fish3 tuna model facing forward and starts its swim motion.
        /// The tuna's head already points along the prefab's +Z, so the copy is not turned.
        /// </summary>
        /// <param name="body">The shape anchor on the player.</param>
        /// <param name="mesh">The copied fish model.</param>
        public static void Dress(Transform body, Transform mesh)
        {
            if (body == null || mesh == null)
            {
                return;
            }

            mesh.localRotation = Quaternion.identity;
            // The fish sits with its belly near the prefab origin, so lift it to swim around the player's middle.
            mesh.localPosition = new Vector3(0f, 0.25f, 0f);

            AnglerfishMotion motion = mesh.gameObject.AddComponent<AnglerfishMotion>();
            motion.Begin(mesh);
        }

        /// <summary>
        /// True when the player is in water deep enough to swim, which Aquatic Form needs.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True while in swimming-depth water.</returns>
        public static bool InWater(Player player)
        {
            return player != null && player.IsSwimming();
        }

        /// <summary>
        /// Ends Aquatic Form shortly after the player leaves swimming-depth water. Call once a frame.
        /// </summary>
        public static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.IsDead() || !IsAnglerfish(player))
            {
                RestoreAcceleration();
                landPlayer = null;
                landSince = -1f;
                return;
            }

            UpdateAcceleration(player);

            if (InWater(player))
            {
                landSince = -1f;
                DrainSprintStamina(player);
                return;
            }

            // A short grace keeps a wave or a jump out of the water from ending the form.
            if (landPlayer != player || landSince < 0f)
            {
                landPlayer = player;
                landSince = Time.time;
                return;
            }

            if (Time.time - landSince < LandGraceSeconds)
            {
                return;
            }

            landSince = -1f;
            SkillCast.EndShape(player, Form);
            EffectVisuals.Say(player, "Aquatic Form ends out of water.");
        }

        /// <summary>
        /// True when Aquatic Form is sprinting: Sprint is held, the player is moving and swimming, and stamina is left.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True while the Aquatic Form sprint boost applies.</returns>
        public static bool IsSprinting(Player player)
        {
            return sprintHeld && player != null && player == Player.m_localPlayer && IsAnglerfish(player)
                && player.IsSwimming() && player.HaveStamina()
                && new Vector3(player.GetVelocity().x, 0f, player.GetVelocity().z).magnitude > 0.1f;
        }

        private static void DrainSprintStamina(Player player)
        {
            if (IsSprinting(player))
            {
                // UseStamina passes through the swim stamina share, so the sprint cost stays small.
                player.UseStamina(SprintStaminaPerSecond * Time.deltaTime);
            }
        }

        private static void UpdateAcceleration(Player player)
        {
            // Swim acceleration is a lerp share per physics step, so raising it with the speed keeps the faster swim from feeling sluggish.
            if (accelPlayer != player)
            {
                RestoreAcceleration();
                accelPlayer = player;
                accelBase = player.m_swimAcceleration;
            }

            if (accelBase < 0f)
            {
                return;
            }

            float mul = 1f;
            if (player.IsSwimming())
            {
                mul = IsSprinting(player) ? SprintSpeedMul : SwimSpeedMul;
            }

            player.m_swimAcceleration = Mathf.Min(1f, accelBase * mul);
        }

        private static void RestoreAcceleration()
        {
            if (accelPlayer != null && accelBase >= 0f)
            {
                accelPlayer.m_swimAcceleration = accelBase;
            }

            accelPlayer = null;
            accelBase = -1f;
        }

        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        private static class ControlsPatch
        {
            /// <summary>
            /// Remembers whether Sprint is held. Vanilla swimming never reads this, so Aquatic Form reads it here.
            /// </summary>
            /// <param name="__instance">The player receiving input.</param>
            /// <param name="run">True while Sprint is held.</param>
            private static void Postfix(Player __instance, bool run)
            {
                if (__instance != null && __instance == Player.m_localPlayer)
                {
                    sprintHeld = run;
                }
            }
        }

        [HarmonyPatch(typeof(SEMan), "ApplyStatusEffectSpeedMods")]
        private static class SpeedPatch
        {
            /// <summary>
            /// Aquatic Form swims much faster and moves slowly on land.
            /// </summary>
            /// <param name="___m_character">The creature the speed belongs to.</param>
            /// <param name="speed">The speed after status effects.</param>
            private static void Postfix(Character ___m_character, ref float speed)
            {
                Player player = ___m_character as Player;
                if (player == null || !IsAnglerfish(player))
                {
                    return;
                }

                if (!player.IsSwimming())
                {
                    speed *= LandSpeedMul;
                    return;
                }

                speed *= IsSprinting(player) ? SprintSpeedMul : SwimSpeedMul;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.UseStamina))]
        private static class StaminaPatch
        {
            /// <summary>
            /// Swimming in Aquatic Form uses very little stamina.
            /// </summary>
            /// <param name="__instance">The player spending stamina.</param>
            /// <param name="v">The stamina cost about to be spent.</param>
            private static void Prefix(Player __instance, ref float v)
            {
                if (__instance != null && __instance.IsSwimming() && IsAnglerfish(__instance))
                {
                    v *= SwimStaminaShare;
                }
            }
        }
    }

    /// <summary>
    /// Swishes the tuna tail while moving and rocks the body gently.
    /// </summary>
    public class AnglerfishMotion : MonoBehaviour
    {
        private Transform mesh;
        private MeshFilter filter;
        private Mesh source;
        private Mesh work;
        private Vector3[] rest;
        private Vector3[] posed;
        private float tailX;
        private float noseX;
        private bool tailAtMin;
        private float phase;
        private Quaternion baseTurn;
        private Vector3 basePosition;
        private Player player;

        /// <summary>
        /// Remembers the model's rest pose and makes a readable copy of its mesh for the tail swish.
        /// </summary>
        /// <param name="model">The copied fish model.</param>
        public void Begin(Transform model)
        {
            mesh = model;
            baseTurn = model.localRotation;
            basePosition = model.localPosition;
            player = GetComponentInParent<Player>();
            MeshFilter[] filters = model.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                if (filters[i] != null && filters[i].sharedMesh != null && filters[i].gameObject.activeInHierarchy)
                {
                    filter = filters[i];
                    break;
                }
            }

            if (filter == null || !filter.sharedMesh.isReadable)
            {
                return;
            }

            source = filter.sharedMesh;
            work = Object.Instantiate(source);
            work.name = "vc-tuna";
            rest = work.vertices;
            posed = new Vector3[rest.Length];
            // The mesh is turned inside the prefab: prefab Z is the mesh's X, and the tail is at the mesh's +X.
            Bounds b = work.bounds;
            tailX = b.max.x;
            noseX = b.min.x;
            // The tuna's tail is at the mesh's -X, the opposite end from the anglerfish.
            tailAtMin = true;
        }

        private void LateUpdate()
        {
            if (mesh == null)
            {
                return;
            }

            float speed = 0f;
            bool swimming = false;
            if (player != null)
            {
                Vector3 v = player.GetVelocity();
                speed = new Vector3(v.x, 0f, v.z).magnitude;
                swimming = player.IsSwimming();
            }

            float rate = swimming ? 3.2f + (speed * 1.1f) : 1.6f + (speed * 0.8f);
            phase += Time.deltaTime * rate;
            float amount = Mathf.Clamp01(0.25f + (speed / 4f));
            float wave = Mathf.Sin(phase);

            float yaw = wave * (swimming ? 5f : 3f) * amount;
            float roll = Mathf.Sin(phase * 0.5f) * (swimming ? 3f : 6f);
            mesh.localRotation = baseTurn * Quaternion.Euler(0f, yaw, roll);
            mesh.localPosition = basePosition + (Vector3.up * (Mathf.Sin(phase * 0.7f) * 0.03f));

            if (work == null || filter == null || rest == null)
            {
                return;
            }

            // Bend the rear part of the body sideways, more toward the tail.
            float span = Mathf.Max(0.01f, tailX - noseX);
            float swing = wave * span * 0.16f * amount;
            for (int i = 0; i < rest.Length; i++)
            {
                Vector3 p = rest[i];
                float along = tailAtMin ? Mathf.Clamp01((tailX - p.x) / span) : Mathf.Clamp01((p.x - noseX) / span);
                float bend = along * along;
                p.x += swing * bend;
                posed[i] = p;
            }

            work.vertices = posed;
            work.RecalculateNormals();
            filter.sharedMesh = work;
        }

        private void OnDestroy()
        {
            if (filter != null && source != null)
            {
                filter.sharedMesh = source;
            }

            if (work != null)
            {
                Object.Destroy(work);
            }
        }
    }
}
