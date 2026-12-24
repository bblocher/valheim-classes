using System.Collections.Generic;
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
        private Animator[] animators = new Animator[0];
        private float missing;
        private float hiddenScan;
        private bool restored;
        private bool primed;
        private string attackBase = "attack";
        private int attackVariants = 1;
        private bool attackIsBool;
        private bool wasAttacking;
        private string firedTrigger = string.Empty;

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

        private void LateUpdate()
        {
            if (restored || player == null)
            {
                return;
            }

            HoldHidden();
            player.HideHandItems(true, true);
        }

        private void OnDestroy()
        {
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
                case "drake":
                    prefabName = "Hatchling";
                    scale = 0.85f;
                    break;
                case "avatar":
                    prefabName = "Bjorn";
                    scale = 0.95f;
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

        private static void Strip(GameObject copy)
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

            bool swinging = player.InAttack();
            Vector3 velocity = player.GetVelocity();
            velocity.y = 0f;
            float forward = swinging ? 0f : Vector3.Dot(velocity, player.transform.forward);
            float side = swinging ? 0f : Vector3.Dot(velocity, player.transform.right);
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

                if (swinging && !wasAttacking)
                {
                    FireAttack(anim);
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
                SetBool(anim, "onGround", true);
                SetBool(anim, "inWater", false);
                SetBool(anim, "flying", false);
                SetBool(anim, "encumbered", false);
            }

            if (any)
            {
                primed = true;
                wasAttacking = swinging;
            }
        }

        /// <summary>
        /// Reads the creature's unarmed attack trigger before the copy is stripped of its Humanoid.
        /// </summary>
        /// <param name="prefab">The creature prefab the mesh is copied from.</param>
        private void ReadAttack(GameObject prefab)
        {
            attackBase = "attack";
            attackVariants = 1;
            if (prefab == null)
            {
                return;
            }

            Humanoid body = prefab.GetComponentInChildren<Humanoid>(true);
            if (body == null || body.m_unarmedWeapon == null || body.m_unarmedWeapon.m_itemData == null)
            {
                return;
            }

            ItemDrop.ItemData item = body.m_unarmedWeapon.m_itemData;
            if (item.m_shared == null || item.m_shared.m_attack == null)
            {
                return;
            }

            Attack attack = item.m_shared.m_attack;
            if (string.IsNullOrEmpty(attack.m_attackAnimation))
            {
                return;
            }

            attackBase = attack.m_attackAnimation;
            if (attack.m_attackChainLevels > 1)
            {
                attackBase = attack.m_attackAnimation + "0";
                attackVariants = 1;
            }
            else if (attack.m_attackRandomAnimations >= 2)
            {
                attackVariants = attack.m_attackRandomAnimations;
            }
        }

        private void FireAttack(Animator anim)
        {
            string chosen = ChooseTrigger(anim);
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

        private string ChooseTrigger(Animator anim)
        {
            if (attackVariants > 1)
            {
                int roll = Random.Range(0, attackVariants);
                string named = attackBase + roll.ToString();
                if (Has(anim, named, AnimatorControllerParameterType.Trigger))
                {
                    return named;
                }
            }

            if (Has(anim, attackBase, AnimatorControllerParameterType.Trigger))
            {
                return attackBase;
            }

            if (attackBase != "attack" && Has(anim, "attack", AnimatorControllerParameterType.Trigger))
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
