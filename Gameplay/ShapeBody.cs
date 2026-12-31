using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Shows a creature mesh on a shaped player and hides the human body until the form drops.
    /// </summary>
    public class ShapeBody : MonoBehaviour
    {
        private const float MissingGrace = 0.5f;
        private Player player;
        private string form = string.Empty;
        private readonly List<Renderer> hidden = new List<Renderer>();
        private readonly List<bool> hiddenWasOn = new List<bool>();
        private readonly FormBackItems backItems = new FormBackItems();
        private Animator[] animators = new Animator[0];
        private float missing;
        private float hiddenScan;
        private bool restored;
        private bool primed;
        private const float ComboReset = 3f;
        private readonly List<string> swings = new List<string>();
        private int swingIndex;
        private float lastSwingEnd;
        private Attack lastAttack;
        private string attackBase = "attack";
        private bool attackIsBool;
        private bool wasAttacking;
        private bool swingsSettled;
        private string firedTrigger = string.Empty;
        private bool flightOn;
        private static readonly AccessTools.FieldRef<Character, Rigidbody> bodyRef = AccessTools.FieldRefAccess<Character, Rigidbody>("m_body");
        private static readonly AccessTools.FieldRef<Character, float> groundRef = AccessTools.FieldRefAccess<Character, float>("m_lastGroundTouch");
        private static readonly AccessTools.FieldRef<Humanoid, Attack> attackRef = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
        private static readonly AccessTools.FieldRef<Character, float> altitudeRef = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");

        /// <summary>
        /// Puts the form's creature mesh on the player. A missing prefab leaves the human body visible.
        /// </summary>
        /// <param name="player">The player who is shaping.</param>
        /// <param name="form">wolf, bear, lox, or avatar.</param>
        public static void Apply(Player player, string form)
        {
            if (player == null || string.IsNullOrEmpty(form))
            {
                return;
            }

            Clear(player);
            GameObject anchor = new GameObject("vc-shape");
            anchor.transform.SetParent(player.transform, false);
            ShapeBody body = anchor.AddComponent<ShapeBody>();
            if (!body.Build(player, form))
            {
                Object.DestroyImmediate(anchor);
            }
        }

        /// <summary>
        /// The creature shape a character is wearing on this client, if any.
        /// </summary>
        /// <param name="character">The character to check.</param>
        /// <returns>The shape, or null for a character in its own body.</returns>
        public static ShapeBody On(Character character)
        {
            Player owner = character as Player;
            return owner == null ? null : owner.GetComponentInChildren<ShapeBody>();
        }

        /// <summary>
        /// The id of the worn form: wolf, bear, lox, drake, anglerfish, or avatar.
        /// </summary>
        public string FormId
        {
            get { return form; }
        }

        /// <summary>
        /// The creature mesh that stands in for the body.
        /// </summary>
        public Transform FormMesh
        {
            get { return transform.Find("vc-shape-mesh"); }
        }

        /// <summary>
        /// Removes the creature mesh and shows the human body again.
        /// </summary>
        /// <param name="player">The player leaving the form.</param>
        public static void Clear(Player player)
        {
            if (player == null)
            {
                return;
            }

            ShapeBody[] bodies = player.GetComponentsInChildren<ShapeBody>(true);
            for (int i = 0; i < bodies.Length; i++)
            {
                if (bodies[i] != null)
                {
                    Object.DestroyImmediate(bodies[i].gameObject);
                }
            }
        }

        private bool Build(Player owner, string nextForm)
        {
            player = owner;
            form = nextForm;
            if (ZNetScene.instance == null)
            {
                return false;
            }

            string prefabName;
            float scale;
            float lift;
            Pick(nextForm, out prefabName, out scale, out lift);
            GameObject prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (prefab == null && (nextForm == "bear" || nextForm == "avatar"))
            {
                prefab = ZNetScene.instance.GetPrefab("Ulv");
                scale = nextForm == "avatar" ? 1.15f : 1f;
            }

            if (prefab == null)
            {
                return false;
            }

            if (!Attach(prefab, scale, lift))
            {
                return false;
            }

            if (prefabName == "Eikthyr" && prefab.name == "Eikthyr")
            {
                fitAt = Time.time + 0.25f;
            }

            HideHuman();
            return true;
        }

        private void Update()
        {
            if (restored)
            {
                return;
            }

            if (player == null || player.IsDead())
            {
                Object.Destroy(gameObject);
                return;
            }

            ClassStatus status = Statuses.Find(player, "vc_shape");
            if (status == null || status.DotElement != form)
            {
                missing += Time.deltaTime;
                if (missing > MissingGrace)
                {
                    Object.Destroy(gameObject);
                }

                return;
            }

            missing = 0f;
            DriveAnimator();
        }

        private AudioSource wings;
        private Transform wingBone;
        private Transform wingBody;
        private bool wingSearched;
        private float lastWingHeight;
        private float wingPeak;
        private float wingTrough;
        private bool wingFalling;
        private bool wingSampled;
        private float lastFlapSound = -10f;
        private float lastAnimPhase = -1f;
        private const float FlapCooldown = 0.15f;

        // Finds a wing bone on the copied drake, preferring the outer wing so the swing is largest.
        private void FindWing()
        {
            wingSearched = true;
            Transform mesh = transform.Find("vc-shape-mesh");
            if (mesh == null)
            {
                return;
            }

            Transform[] all = mesh.GetComponentsInChildren<Transform>(true);
            string[] wanted = { "Mwing.l", "Lwing.l", "Uwing.l", "Mwing.r", "Lwing.r", "Uwing.r" };
            for (int w = 0; w < wanted.Length && wingBone == null; w++)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i].name == wanted[w])
                    {
                        wingBone = all[i];
                        break;
                    }
                }
            }

            if (wingBone == null)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i].name.ToLowerInvariant().Contains("wing"))
                    {
                        wingBone = all[i];
                        break;
                    }
                }
            }

            wingBody = mesh;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == "Spine2")
                {
                    wingBody = all[i];
                    break;
                }
            }
        }

        /// <summary>
        /// Plays one wing-flap sound on each downward sweep of the drake's wing.
        /// The wing bone's height relative to the body is followed each frame: a downstroke is the drop from the top
        /// of a beat, and the sound plays once the wing has fallen past part of that beat. Still or gliding wings stay silent.
        /// </summary>
        private void BeatWings()
        {
            if (!wingSearched)
            {
                FindWing();
            }

            if (wingBone == null || wingBody == null)
            {
                BeatWingsByPhase();
                return;
            }

            float height = wingBody.InverseTransformPoint(wingBone.position).y;
            if (!wingSampled)
            {
                wingSampled = true;
                lastWingHeight = height;
                wingPeak = height;
                wingTrough = height;
                return;
            }

            float delta = height - lastWingHeight;
            lastWingHeight = height;
            float range = wingPeak - wingTrough;
            if (delta > 0.0005f)
            {
                if (wingFalling)
                {
                    // Rising again: this low point starts the next beat.
                    wingFalling = false;
                    wingTrough = height;
                    wingPeak = height;
                }

                wingPeak = Mathf.Max(wingPeak, height);
            }
            else if (delta < -0.0005f)
            {
                if (!wingFalling)
                {
                    wingFalling = true;
                }

                wingTrough = Mathf.Min(wingTrough, height);
                // Only a real beat counts, not a small bob. The threshold is a share of the last full swing.
                float swing = Mathf.Max(range, wingPeak - wingTrough);
                float drop = wingPeak - height;
                if (swing > 0.015f && drop > swing * 0.35f && Time.time - lastFlapSound >= FlapCooldown)
                {
                    PlayFlap();
                    // Wait for the next rise before another sound.
                    wingPeak = height;
                }
            }
        }

        // Fallback when the wing bones are missing: one sound per flap cycle of the animator, at the downstroke part.
        private void BeatWingsByPhase()
        {
            if (animators == null || animators.Length == 0 || animators[0] == null || animators[0].runtimeAnimatorController == null)
            {
                return;
            }

            AnimatorStateInfo state = animators[0].GetCurrentAnimatorStateInfo(0);
            float phase = state.normalizedTime % 1f;
            if (lastAnimPhase >= 0f && lastAnimPhase < 0.5f && phase >= 0.5f && Time.time - lastFlapSound >= FlapCooldown)
            {
                PlayFlap();
            }

            lastAnimPhase = phase;
        }

        private void PlayFlap()
        {
            if (wings == null)
            {
                wings = gameObject.AddComponent<AudioSource>();
                wings.playOnAwake = false;
                wings.spatialBlend = 1f;
                wings.minDistance = 4f;
                wings.maxDistance = 30f;
                if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
                {
                    UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                    if (groups.Length > 0)
                    {
                        wings.outputAudioMixerGroup = groups[0];
                    }
                }
            }

            lastFlapSound = Time.time;
            wings.pitch = Random.Range(0.92f, 1.08f);
            State.ClassAudio.PlayOneShot(wings, DrakeControls.Flap(), 0.25f, State.ClassAudio.IsLocalPlayer(player));
        }

        /// <summary>
        /// Runs Drake Form flight after the game's own movement step, so walking does not overwrite it.
        /// </summary>
        /// <param name="__instance">The character the game just moved.</param>
        [HarmonyPatch(typeof(Character), "CustomFixedUpdate")]
        private static class DrakeFlightPatch
        {
            /// <summary>
            /// Flies the local player while Drake Form is up.
            /// </summary>
            /// <param name="__instance">The character the game just moved.</param>
            private static void Postfix(Character __instance)
            {
                Player local = Player.m_localPlayer;
                if (local == null || __instance != local)
                {
                    return;
                }

                ShapeBody[] bodies = local.GetComponentsInChildren<ShapeBody>(true);
                for (int i = 0; i < bodies.Length; i++)
                {
                    ShapeBody body = bodies[i];
                    if (body != null && !body.restored && body.form == "drake" && body.player == local)
                    {
                        body.Fly();
                    }
                }
            }
        }

        /// <summary>
        /// Drake Form flight. Gravity is off and the drake hovers. While you move, you travel along your look direction,
        /// so looking up climbs and looking down descends. Speed comes from the form's own speed bonus.
        /// </summary>
        private void Fly()
        {
            if (player != Player.m_localPlayer)
            {
                return;
            }

            Rigidbody body = bodyRef(player);
            if (body == null)
            {
                return;
            }

            flightOn = true;
            body.useGravity = false;
            groundRef(player) = 0f;
            altitudeRef(player) = player.transform.position.y;
            Vector3 move = player.GetMoveDir();
            Vector3 want = Vector3.zero;
            if (move.sqrMagnitude > 0.01f && !player.InAttack())
            {
                Vector3 look = player.GetLookDir();
                Vector3 flatLook = look;
                flatLook.y = 0f;
                Vector3 flatMove = move;
                flatMove.y = 0f;
                bool backward = flatLook.sqrMagnitude > 0.001f && Vector3.Dot(flatMove.normalized, flatLook.normalized) < -0.3f;
                Vector3 dir = backward ? -look : look;
                if (flatMove.sqrMagnitude > 0.001f && Mathf.Abs(Vector3.Dot(flatMove.normalized, flatLook.normalized)) < 0.7f)
                {
                    dir = flatMove.normalized;
                }

                float speed = player.m_runSpeed * 2f;
                want = dir.normalized * speed * Mathf.Clamp01(move.magnitude);
            }

            // Jump climbs and Ctrl dives, with or without moving. They override the look direction's climb.
            float climb = DrakeControls.Climb(player);
            if (climb != 0f)
            {
                want.y = climb * player.m_runSpeed * 1.2f;
            }

            if (player.IsCrouching())
            {
                AccessTools.Method(typeof(Player), "SetCrouch").Invoke(player, new object[] { false });
            }

            body.linearVelocity = Vector3.Lerp(body.linearVelocity, want, 0.2f);
        }

        /// <summary>
        /// Ends Drake Form flight and gives gravity back.
        /// </summary>
        private void StopFlight()
        {
            if (!flightOn || player == null)
            {
                flightOn = false;
                return;
            }

            flightOn = false;
            Rigidbody body = bodyRef(player);
            if (body != null)
            {
                body.useGravity = true;
            }
        }

        private void LateUpdate()
        {
            if (restored || player == null)
            {
                return;
            }

            HoldHidden();
            if (form == "drake")
            {
                BeatWings();
            }

            player.HideHandItems(true, true);
            backItems.Hide(player);
            FitAvatar();
        }

        private void OnDestroy()
        {
            StopFlight();
            RestoreHuman();
        }

        private static void Pick(string nextForm, out string prefabName, out float scale, out float lift)
        {
            lift = 0f;
            switch (nextForm)
            {
                case "bear":
                    prefabName = "Bjorn";
                    scale = 0.72f;
                    break;
                case "lox":
                    prefabName = "Lox";
                    scale = 0.6f;
                    break;
                case "anglerfish":
                    prefabName = Anglerfish.Prefab;
                    scale = Anglerfish.Scale;
                    break;
                case "drake":
                    prefabName = "Hatchling";
                    scale = 0.85f;
                    break;
                case "avatar":
                    prefabName = "Eikthyr";
                    scale = 0.6f;
                    break;
                default:
                    prefabName = "Wolf";
                    scale = 1.15f;
                    break;
            }
        }

        private bool Attach(GameObject prefab, float scale, float lift)
        {
            ReadAttack(prefab);
            GameObject hold = new GameObject("vc-shape-hold");
            hold.SetActive(false);
            GameObject copy = Object.Instantiate(prefab, hold.transform);
            copy.name = "vc-shape-mesh";
            Strip(copy);
            copy.transform.SetParent(transform, false);
            copy.transform.localPosition = new Vector3(0f, lift, 0f);
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one * scale;
            Object.DestroyImmediate(hold);
            SetLayer(copy.transform, player.gameObject.layer);
            if (form == Anglerfish.Form)
            {
                Anglerfish.Dress(transform, copy.transform);
            }

            animators = copy.GetComponentsInChildren<Animator>(true);
            SkinnedMeshRenderer[] skins = copy.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skins.Length; i++)
            {
                skins[i].updateWhenOffscreen = true;
            }

            LODGroup[] lods = copy.GetComponentsInChildren<LODGroup>(true);
            for (int i = 0; i < lods.Length; i++)
            {
                lods[i].ForceLOD(0);
            }

            return copy.GetComponentInChildren<Renderer>() != null;
        }

        private const float AvatarHeight = 3.2f;
        private float biteUntil;
        private float fitAt;

        /// <summary>
        /// Plays the form's attack animation for an attack the game itself does not run.
        /// </summary>
        /// <param name="player">The shaped player.</param>
        public static void Bite(Player player)
        {
            ShapeBody body = player == null ? null : player.GetComponentInChildren<ShapeBody>();
            if (body != null)
            {
                body.biteUntil = Time.time + 0.4f;
            }
        }

        // Sizes the avatar from its posed mesh and stands its hooves on the ground, once the animator has settled.
        private void FitAvatar()
        {
            if (fitAt <= 0f || Time.time < fitAt || restored || player == null)
            {
                return;
            }

            fitAt = 0f;
            Transform mesh = transform.Find("vc-shape-mesh");
            if (mesh == null)
            {
                return;
            }

            SkinnedMeshRenderer[] skins = mesh.GetComponentsInChildren<SkinnedMeshRenderer>();
            bool found = false;
            Bounds all = new Bounds();
            for (int i = 0; i < skins.Length; i++)
            {
                if (!skins[i].enabled)
                {
                    continue;
                }

                if (!found)
                {
                    all = skins[i].bounds;
                    found = true;
                }
                else
                {
                    all.Encapsulate(skins[i].bounds);
                }
            }

            if (!found || all.size.y < 0.1f)
            {
                return;
            }

            float factor = AvatarHeight / all.size.y;
            float foot = all.min.y - mesh.position.y;
            mesh.localScale *= factor;
            mesh.localPosition = new Vector3(0f, -foot * factor, 0f);
        }

        /// <summary>
        /// Removes every script and collider from a creature copy, leaving only what draws it.
        /// </summary>
        /// <param name="copy">The inactive copy to strip.</param>
        internal static void Strip(GameObject copy)
        {
            Component[] parts = copy.GetComponentsInChildren<Component>(true);
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                Component part = parts[i];
                if (part == null
                    || part is Transform
                    || part is Animator
                    || part is SkinnedMeshRenderer
                    || part is MeshRenderer
                    || part is MeshFilter
                    || part is LODGroup)
                {
                    continue;
                }

                try
                {
                    Object.DestroyImmediate(part);
                }
                catch (System.Exception)
                {
                    // A creature script can touch a view that was already removed. The mesh stays.
                }
            }
        }

        private void DriveAnimator()
        {
            if (animators == null || animators.Length == 0)
            {
                return;
            }

            bool swinging = player.InAttack() || Time.time < biteUntil;
            Vector3 velocity = player.GetVelocity();
            velocity.y = 0f;
            // Creature walk and run clips only play for forward motion. Blocking faces the camera and moves the body backward,
            // so drive the clip from how fast the form is moving along its facing, in either direction.
            float forward = swinging ? 0f : Mathf.Abs(Vector3.Dot(velocity, player.transform.forward));
            float side = swinging ? 0f : Vector3.Dot(velocity, player.transform.right);
            // A chained attack can start before the last one ends, so a new attack object also counts as a new swing.
            Attack current = swinging ? attackRef(player) : null;
            bool newSwing = swinging && (!wasAttacking || (current != null && current != lastAttack));
            string next = newSwing ? NextSwing() : string.Empty;
            lastAttack = current;
            if (swinging)
            {
                lastSwingEnd = Time.time;
            }

            bool any = false;
            for (int i = 0; i < animators.Length; i++)
            {
                Animator anim = animators[i];
                if (anim == null || anim.runtimeAnimatorController == null)
                {
                    continue;
                }

                any = true;
                anim.enabled = true;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (!primed)
                {
                    anim.Rebind();
                    anim.Update(0f);
                }

                if (newSwing)
                {
                    ReleaseAttack(anim);
                    FireAttack(anim, next);
                }
                else if (!swinging && wasAttacking)
                {
                    ReleaseAttack(anim);
                }
                else if (swinging && attackIsBool)
                {
                    SetBool(anim, "attack", true);
                }

                SetFloat(anim, "forward_speed", forward);
                SetFloat(anim, "sideway_speed", side);
                SetFloat(anim, "turn_speed", 0f);
                bool drake = form == "drake";
                SetBool(anim, "onGround", !drake);
                SetBool(anim, "inWater", false);
                SetBool(anim, "flying", drake);
                SetBool(anim, "encumbered", false);
            }

            if (any)
            {
                primed = true;
                wasAttacking = swinging;
            }
        }

        /// <summary>
        /// Reads every melee swing the creature has, before the copy is stripped of its Humanoid.
        /// The drake keeps only its spit.
        /// </summary>
        /// <param name="prefab">The creature prefab the mesh is copied from.</param>
        private void ReadAttack(GameObject prefab)
        {
            attackBase = "attack";
            swings.Clear();
            swingIndex = 0;
            if (prefab == null)
            {
                return;
            }

            Humanoid body = prefab.GetComponentInChildren<Humanoid>(true);
            if (body == null)
            {
                return;
            }

            if (form == "drake")
            {
                Attack frost = DrakeBreath.FrostAttack();
                if (frost != null && !string.IsNullOrEmpty(frost.m_attackAnimation))
                {
                    attackBase = frost.m_attackAnimation;
                }

                return;
            }

            if (body.m_unarmedWeapon != null)
            {
                AddSwings(body.m_unarmedWeapon.gameObject);
            }

            AddSwings(body.m_defaultItems);
            AddSwings(body.m_randomWeapon);
            if (body.m_randomSets != null)
            {
                for (int i = 0; i < body.m_randomSets.Length; i++)
                {
                    AddSwings(body.m_randomSets[i]?.m_items);
                }
            }

            if (body.m_randomItems != null)
            {
                for (int i = 0; i < body.m_randomItems.Length; i++)
                {
                    AddSwings(body.m_randomItems[i]?.m_prefab);
                }
            }

            swings.Sort(System.StringComparer.Ordinal);
        }

        private void AddSwings(GameObject[] items)
        {
            if (items == null)
            {
                return;
            }

            for (int i = 0; i < items.Length; i++)
            {
                AddSwings(items[i]);
            }
        }

        private void AddSwings(GameObject item)
        {
            ItemDrop weapon = item == null ? null : item.GetComponent<ItemDrop>();
            Attack attack = weapon?.m_itemData?.m_shared?.m_attack;
            if (attack == null || string.IsNullOrEmpty(attack.m_attackAnimation))
            {
                return;
            }

            // Spits, howls, and summons are not swings.
            if (attack.m_attackType != Attack.AttackType.Horizontal
                && attack.m_attackType != Attack.AttackType.Vertical
                && attack.m_attackType != Attack.AttackType.Area)
            {
                return;
            }

            int steps = attack.m_attackChainLevels > 1 ? attack.m_attackChainLevels : attack.m_attackRandomAnimations;
            if (steps < 2)
            {
                AddSwing(attack.m_attackAnimation);
                return;
            }

            for (int i = 0; i < steps; i++)
            {
                AddSwing(attack.m_attackAnimation + i);
            }
        }

        private void AddSwing(string trigger)
        {
            if (!swings.Contains(trigger))
            {
                swings.Add(trigger);
            }
        }

        // Drops names the mesh cannot play. A creature with one listed swing also uses its other attack triggers.
        private void SettleSwings()
        {
            List<string> triggers = new List<string>();
            for (int i = 0; i < animators.Length; i++)
            {
                if (animators[i] == null || animators[i].runtimeAnimatorController == null)
                {
                    continue;
                }

                AnimatorControllerParameter[] parameters = animators[i].parameters;
                for (int j = 0; j < parameters.Length; j++)
                {
                    if (parameters[j].type == AnimatorControllerParameterType.Trigger)
                    {
                        triggers.Add(parameters[j].name);
                    }
                }
            }

            swings.RemoveAll(name => !triggers.Contains(name));
            if (swings.Count < 2)
            {
                triggers.Sort(System.StringComparer.Ordinal);
                for (int i = 0; i < triggers.Count; i++)
                {
                    if (triggers[i].StartsWith("attack"))
                    {
                        AddSwing(triggers[i]);
                    }
                }
            }

            Jotunn.Logger.LogInfo($"{form} form swings: {string.Join(", ", swings)}");
        }

        // The next swing in the combo. A pause starts the combo over.
        private string NextSwing()
        {
            if (form == "drake")
            {
                return attackBase;
            }

            if (!swingsSettled)
            {
                swingsSettled = true;
                SettleSwings();
            }

            if (swings.Count == 0)
            {
                return attackBase;
            }

            if (Time.time - lastSwingEnd > ComboReset)
            {
                swingIndex = 0;
            }

            string name = swings[swingIndex % swings.Count];
            swingIndex++;
            return name;
        }

        private void FireAttack(Animator anim, string next)
        {
            string chosen = ChooseTrigger(anim, next);
            if (!string.IsNullOrEmpty(chosen))
            {
                anim.SetTrigger(chosen);
                firedTrigger = chosen;
                return;
            }

            if (Has(anim, "attack", AnimatorControllerParameterType.Bool))
            {
                attackIsBool = true;
                anim.SetBool("attack", true);
            }
        }

        private void ReleaseAttack(Animator anim)
        {
            if (attackIsBool)
            {
                SetBool(anim, "attack", false);
            }

            if (!string.IsNullOrEmpty(firedTrigger))
            {
                anim.ResetTrigger(firedTrigger);
                firedTrigger = string.Empty;
            }
        }

        private static string ChooseTrigger(Animator anim, string next)
        {
            if (Has(anim, next, AnimatorControllerParameterType.Trigger))
            {
                return next;
            }

            if (next != "attack" && Has(anim, "attack", AnimatorControllerParameterType.Trigger))
            {
                return "attack";
            }

            AnimatorControllerParameter[] parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter parameter = parameters[i];
                if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name.StartsWith("attack"))
                {
                    return parameter.name;
                }
            }

            return string.Empty;
        }

        private static void SetFloat(Animator anim, string name, float value)
        {
            if (Has(anim, name, AnimatorControllerParameterType.Float))
            {
                anim.SetFloat(name, value);
            }
        }

        private static void SetBool(Animator anim, string name, bool value)
        {
            if (Has(anim, name, AnimatorControllerParameterType.Bool))
            {
                anim.SetBool(name, value);
            }
        }

        private static bool Has(Animator anim, string name, AnimatorControllerParameterType type)
        {
            AnimatorControllerParameter[] parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].type == type && parameters[i].name == name)
                {
                    return true;
                }
            }

            return false;
        }

        private void HideHuman()
        {
            HoldHidden();
        }

        private void HoldHidden()
        {
            if (player == null)
            {
                return;
            }

            backItems.Hide(player);
            if (Time.time >= hiddenScan)
            {
                hiddenScan = Time.time + 0.5f;
                Renderer[] all = player.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Renderer renderer = all[i];
                    if (renderer == null || renderer.transform.IsChildOf(transform))
                    {
                        continue;
                    }

                    if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
                    {
                        continue;
                    }

                    if (!hidden.Contains(renderer))
                    {
                        hidden.Add(renderer);
                        hiddenWasOn.Add(renderer.enabled);
                    }
                }
            }

            for (int i = 0; i < hidden.Count; i++)
            {
                if (hidden[i] != null)
                {
                    hidden[i].enabled = false;
                }
            }
        }

        private void RestoreHuman()
        {
            if (restored || hidden == null)
            {
                restored = true;
                return;
            }

            restored = true;
            backItems.Restore();
            for (int i = 0; i < hidden.Count; i++)
            {
                if (hidden[i] != null)
                {
                    hidden[i].enabled = hiddenWasOn[i];
                }
            }

            if (player != null)
            {
                player.HideHandItems(false, false);
            }
        }

        private static void SetLayer(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
            {
                SetLayer(root.GetChild(i), layer);
            }
        }
    }
}
