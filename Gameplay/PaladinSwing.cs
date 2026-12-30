using System;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Plays one vanilla attack clip for a Paladin skill at a chosen speed and reports the clip's own hit event.
    /// The vanilla hit that event would repeat from the player's last normal attack is skipped.
    /// The game syncs the clip and its speed to every client.
    /// </summary>
    internal sealed class PaladinSwing : MonoBehaviour
    {
        private const float StartGrace = 0.5f;
        private const float Longest = 5f;
        private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
        private static readonly int AttackTag = Animator.StringToHash("attack");

        private Player player;
        private Animator animator;
        private CharacterAnimEvent events;
        private Attack stale;
        private int state;
        private bool known;
        private bool entered;
        private bool struck;
        private bool speedSet;
        private bool done = true;
        private float scale = 1f;
        private bool monk;
        private bool rapid;
        internal static int LastMonkState;
        private float clipSpeed = 1f;
        private float elapsed;
        private float expected;
        private float hitPoint;
        private float progress;
        private Action onHit;
        private Action<bool> onEnd;

        /// <summary>How far through the clip the swing is, from 0 to 1.</summary>
        internal float Progress
        {
            get { return progress; }
        }

        /// <summary>True once the clip's hit event has fired.</summary>
        internal bool Struck
        {
            get { return struck; }
        }

        /// <summary>True while the swing is still being followed.</summary>
        internal bool Running
        {
            get { return !done; }
        }

        /// <summary>
        /// Starts a swing on the local paladin.
        /// </summary>
        /// <param name="player">The paladin swinging.</param>
        /// <param name="trigger">The vanilla attack trigger.</param>
        /// <param name="stateName">The animator state that trigger enters.</param>
        /// <param name="scale">Multiplier on the clip's own speed.</param>
        /// <param name="hitSeconds">Seconds to the hit at normal speed, used only when the clip cannot play.</param>
        /// <param name="hitPoint">Where the hit sits in the clip, from 0 to 1.</param>
        /// <param name="onHit">Runs once when the clip reaches its hit.</param>
        /// <param name="onEnd">Runs once when the swing ends, with true when it was cut short before the hit.</param>
        /// <returns>The swing being followed.</returns>
        internal static PaladinSwing Begin(Player player, string trigger, string stateName, float scale, float hitSeconds, float hitPoint, Action onHit, Action<bool> onEnd)
        {
            PaladinSwing swing = player.GetComponent<PaladinSwing>();
            if (swing == null)
            {
                swing = player.gameObject.AddComponent<PaladinSwing>();
            }

            swing.End(!swing.struck);
            CleaveTracker.Cancel(player);
            swing.player = player;
            swing.events = player.GetComponentInChildren<CharacterAnimEvent>();
            swing.animator = swing.events != null ? swing.events.GetComponent<Animator>() : State.GameRefs.AnimatorOf(player);
            swing.stale = CurrentAttack(player);
            swing.state = Animator.StringToHash("Base Layer." + stateName);
            swing.known = swing.animator != null && swing.animator.HasState(0, swing.state);
            swing.scale = scale;
            swing.monk = false;
            swing.rapid = false;
            swing.clipSpeed = 1f;
            swing.expected = hitSeconds / scale;
            swing.hitPoint = hitPoint;
            swing.elapsed = 0f;
            swing.progress = 0f;
            swing.entered = false;
            swing.struck = false;
            swing.speedSet = false;
            swing.done = false;
            swing.onHit = onHit;
            swing.onEnd = onEnd;
            ZSyncAnimation anim = player.GetZAnim();
            if (anim != null)
            {
                anim.SetTrigger(trigger);
            }

            return swing;
        }

        internal PaladinSwing AsMonk(bool rapidPunch = false)
        {
            monk = true;
            rapid = rapidPunch;
            LastMonkState = state;
            return this;
        }

        internal static bool Rapid(Player player)
        {
            PaladinSwing swing = Of(player);
            return swing != null && swing.rapid;
        }

        internal static float MonkMultiplier(Player player, bool rapidPunch = false)
        {
            if (player == null || State.ClassSave.GetClassId(player) != "monk")
            {
                return 1f;
            }
            float bonus = MonkFists.FastBonus(player);
            float normal = 1f + bonus;
            return rapidPunch ? MonkFists.EffectiveSpeed(normal, true) : normal;
        }

        /// <summary>Finds the clip time of this swing in the animator.</summary>
        internal static bool ClipTime(Animator animator, int state, bool known, out float time)
        {
            time = 0f;
            if (animator == null)
            {
                return false;
            }

            AnimatorStateInfo info;
            if (animator.IsInTransition(0))
            {
                info = animator.GetNextAnimatorStateInfo(0);
            }
            else
            {
                info = animator.GetCurrentAnimatorStateInfo(0);
            }

            if (known ? info.fullPathHash != state : info.tagHash != AttackTag)
            {
                return false;
            }

            time = info.normalizedTime;
            return true;
        }

        internal static PaladinSwing Of(Humanoid humanoid)
        {
            Player who = humanoid as Player;
            if (who == null || who != Player.m_localPlayer)
            {
                return null;
            }

            PaladinSwing swing = who.GetComponent<PaladinSwing>();
            return swing != null && !swing.done ? swing : null;
        }

        /// <summary>Takes the clip's hit event. True when the vanilla hit must be skipped.</summary>
        internal bool OnTrigger()
        {
            if (CurrentAttack(player) != stale)
            {
                End(!struck);
                return false;
            }

            float time;
            if (!ClipTime(animator, state, known, out time))
            {
                // An event from a clip that was already playing before this swing.
                return entered;
            }

            entered = true;
            progress = Mathf.Max(progress, time);
            Strike();
            return true;
        }

        /// <summary>Scales a speed the clip sets on itself.</summary>
        internal float ClipSpeed(CharacterAnimEvent source, float speed)
        {
            float time;
            if (source != events || !ClipTime(animator, state, known, out time))
            {
                return speed;
            }

            clipSpeed = speed;
            speedSet = true;
            return speed * scale;
        }

        private void Update()
        {
            if (done)
            {
                return;
            }

            if (player == null || player.IsDead())
            {
                End(!struck);
                return;
            }

            elapsed += Time.deltaTime * (monk ? MonkMultiplier(player, rapid) : 1f);
            if (CurrentAttack(player) != stale || elapsed > Longest)
            {
                End(!struck);
                return;
            }

            float time;
            if (ClipTime(animator, state, known, out time))
            {
                entered = true;
                progress = Mathf.Max(progress, time);
                if (!speedSet && animator.speed > 0.05f)
                {
                    speedSet = true;
                    clipSpeed = 1f;
                    animator.speed = scale;
                    if (monk)
                    {
                        AttackSpeedPatch.RefreshMonk(player, animator, true);
                    }
                }

                // Safety net in case the hit event is never delivered.
                if (!struck && progress > Mathf.Min(0.95f, hitPoint + 0.15f))
                {
                    Strike();
                }

                return;
            }

            if (entered)
            {
                End(!struck);
                return;
            }

            if (player.IsStaggering() || player.InDodge())
            {
                End(true);
                return;
            }

            // The clip never started, so the swing is followed on a clock instead.
            progress = elapsed / expected * hitPoint;
            if (elapsed >= Mathf.Max(expected, StartGrace))
            {
                Strike();
                if (elapsed >= Mathf.Max(expected, StartGrace) + 0.4f)
                {
                    End(false);
                }
            }
        }

        private void Strike()
        {
            if (struck)
            {
                return;
            }

            struck = true;
            Action hit = onHit;
            onHit = null;
            if (hit != null)
            {
                hit();
            }
        }

        private void End(bool cutShort)
        {
            if (done)
            {
                return;
            }

            done = true;
            onHit = null;
            if (monk && speedSet && animator != null && player != null && player.InAttack())
            {
                AttackSpeedPatch.EndCustomSpeed(player, animator, clipSpeed * scale, clipSpeed);
            }
            if (speedSet && animator != null && player != null && player.InAttack() && Mathf.Abs(animator.speed - (clipSpeed * scale)) < 0.02f)
            {
                animator.speed = clipSpeed;
                if (monk)
                {
                    AttackSpeedPatch.RefreshMonk(player, animator, true);
                }
            }

            Action<bool> end = onEnd;
            onEnd = null;
            if (end != null)
            {
                end(cutShort);
            }
        }

        private void OnDestroy()
        {
            End(!struck);
        }
    }

    /// <summary>Hands a Paladin skill swing's hit event to that skill instead of the last vanilla attack.</summary>
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.OnAttackTrigger))]
    internal static class PaladinSwingHitPatch
    {
        [HarmonyPriority(Priority.High)]
        private static bool Prefix(Humanoid __instance)
        {
            PaladinSwing swing = PaladinSwing.Of(__instance);
            return swing == null || !swing.OnTrigger();
        }
    }

    /// <summary>Keeps a Paladin skill swing at its chosen speed through the clip's own speed changes.</summary>
    [HarmonyPatch(typeof(CharacterAnimEvent), nameof(CharacterAnimEvent.Speed))]
    internal static class PaladinSwingSpeedPatch
    {
        private static void Prefix(CharacterAnimEvent __instance, ref float speedScale)
        {
            Player local = Player.m_localPlayer;
            if (local == null || !__instance.transform.IsChildOf(local.transform))
            {
                return;
            }

            PaladinSwing swing = PaladinSwing.Of(local);
            if (swing != null)
            {
                speedScale = swing.ClipSpeed(__instance, speedScale);
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(CharacterAnimEvent __instance)
        {
            Player local = Player.m_localPlayer;
            if (local == null || State.ClassSave.GetClassId(local) != "monk")
            {
                return;
            }
            if (__instance.GetComponentInParent<Player>() == local)
            {
                AttackSpeedPatch.RefreshMonk(local, __instance.GetComponent<Animator>(), true);
            }
        }
    }

    /// <summary>Reapplies Monk attack speed after the game resets the animator or finishes a hit pause.</summary>
    [HarmonyPatch(typeof(CharacterAnimEvent), nameof(CharacterAnimEvent.CustomFixedUpdate))]
    internal static class MonkFixedSpeedPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(CharacterAnimEvent __instance)
        {
            Player local = Player.m_localPlayer;
            if (local == null || State.ClassSave.GetClassId(local) != "monk")
            {
                return;
            }
            if (MonkFists.FastBonus(local) <= 0f && !PaladinSwing.Rapid(local))
            {
                return;
            }
            if (__instance.GetComponentInParent<Player>() == local)
            {
                AttackSpeedPatch.RefreshMonk(local, __instance.GetComponent<Animator>(), false, true);
            }
        }
    }
}
