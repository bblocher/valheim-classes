using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>Keeps the Druid's active form in the character's custom data across logout.</summary>
    internal static class DruidFormSave
    {
        private const string FormKey = "vc_druid_form";
        private const string SkillKey = "vc_druid_form_skill";
        private const string HealthKey = "vc_druid_form_health";

        private static Player pending;
        private static Player spawned;
        private static Player leaving;
        private static float restoreAt;
        private static float pendingSince;
        private static float missingSince = -1f;

        internal static string ActiveSkillId;

        private static string Data(Player player, string key)
        {
            string value;
            return player.m_customData != null && player.m_customData.TryGetValue(key, out value) ? value : string.Empty;
        }

        private static void Put(Player player, string key, string value)
        {
            if (player.m_customData == null)
            {
                player.m_customData = new Dictionary<string, string>();
            }

            player.m_customData[key] = value;
        }

        private static string Current(Player player)
        {
            if (player.IsDead() || ClassSave.GetClassId(player) != "druid")
            {
                return string.Empty;
            }

            if (Statuses.Has(player, "vc_tree"))
            {
                return "tree";
            }

            ClassStatus shape = Statuses.Find(player, "vc_shape");
            return shape != null && !string.IsNullOrEmpty(shape.DotElement) ? shape.DotElement : string.Empty;
        }

        private static void Clear(Player player)
        {
            if (player.m_customData != null)
            {
                player.m_customData.Remove(FormKey);
                player.m_customData.Remove(SkillKey);
                player.m_customData.Remove(HealthKey);
            }
        }

        internal static void Note(Player player, SkillDef skill)
        {
            if (player == null || player != Player.m_localPlayer || skill == null)
            {
                return;
            }

            if (pending == player)
            {
                pending = null;
            }

            ActiveSkillId = skill.Id;
            Record(player, true);
        }

        // Before login restoration finishes, keep the loaded record intact.
        private static void Record(Player player, bool force)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }

            if (pending == player || leaving == player)
            {
                return;
            }

            string form = Current(player);
            if (string.IsNullOrEmpty(form))
            {
                if (!string.IsNullOrEmpty(Data(player, FormKey)))
                {
                    // A status can briefly disappear while its icon is replaced.
                    if (!force && !player.IsDead() && ClassSave.GetClassId(player) == "druid")
                    {
                        if (missingSince < 0f)
                        {
                            missingSince = Time.time;
                        }

                        if (Time.time - missingSince < 0.6f)
                        {
                            return;
                        }
                    }

                    Clear(player);
                }

                missingSince = -1f;
                return;
            }

            missingSince = -1f;
            Put(player, FormKey, form);
            Put(player, SkillKey, ActiveSkillId ?? string.Empty);
            Put(player, HealthKey, player.GetHealth().ToString("R", CultureInfo.InvariantCulture));
        }

        internal static void CancelPending(Player player)
        {
            if (player != null && pending == player)
            {
                pending = null;
                Clear(player);
            }
        }

        internal static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null || Game.instance == null || Game.instance.IsShuttingDown() || leaving == player)
            {
                return;
            }

            if (pending != player)
            {
                Record(player, false);
                return;
            }

            if (player.IsDead())
            {
                CancelPending(player);
                return;
            }

            if (spawned != player || ZNetScene.instance == null || player.GetSEMan() == null
                || player.InIntro() || player.IsTeleporting() || Game.instance.InIntro(true)
                || DownedBody.Active(player) || DownedBody.AwaitingRestore(player))
            {
                restoreAt = Time.time + 1f;
                return;
            }

            VisEquipment vis = player.GetComponentInChildren<VisEquipment>(true);
            ZNetView view = player.GetComponent<ZNetView>();
            if (vis == null || !vis.isActiveAndEnabled || vis.m_bodyModel == null
                || view == null || !view.IsValid() || !view.IsOwner())
            {
                restoreAt = Time.time + 1f;
                return;
            }

            if (Time.time < restoreAt)
            {
                return;
            }

            string form = Data(player, FormKey);
            string cls = ClassSave.GetClassId(player);
            if (string.IsNullOrEmpty(form) || cls != "druid")
            {
                CancelPending(player);
                return;
            }

            // Give newly loaded terrain and water a moment to register under the player.
            bool waitingForGround = form == "tree" && !player.IsOnGround();
            bool waitingForWater = form == Anglerfish.Form && !Anglerfish.InWater(player);
            if ((waitingForGround || waitingForWater) && Time.time - pendingSince < 5f)
            {
                return;
            }

            float savedHealth;
            bool hasHealth = float.TryParse(Data(player, HealthKey), NumberStyles.Float, CultureInfo.InvariantCulture, out savedHealth)
                && !float.IsNaN(savedHealth) && !float.IsInfinity(savedHealth) && savedHealth > 0f;
            string skillId = Data(player, SkillKey);
            float healthBefore = player.GetHealth();
            float maxBefore = player.GetMaxHealth();

            bool success = false;
            try
            {
                success = SkillCast.RestoreSavedForm(player, form, skillId);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: could not restore Druid form: " + ex);
            }

            if (!success && Time.time - pendingSince < 10f && string.IsNullOrEmpty(Current(player)))
            {
                restoreAt = Time.time + 2f;
                return;
            }

            pending = null;
            if (success)
            {
                if (form != "tree")
                {
                    float health;
                    if (hasHealth)
                    {
                        // Preserve the saved health, accounting for any change during the short login delay.
                        health = savedHealth + (healthBefore - loadedHealth);
                    }
                    else
                    {
                        health = healthBefore + (player.GetMaxHealth() - maxBefore);
                    }

                    player.SetHealth(Mathf.Clamp(health, Mathf.Min(1f, player.GetMaxHealth()), player.GetMaxHealth()));
                }

                player.HideHandItems(true, true);
                Record(player, true);
                Debug.Log("Valheim Classes: restored Druid form " + form + " after login.");
            }
            else
            {
                Clear(player);
                Record(player, true);
            }
        }

        private static float loadedHealth;

        [HarmonyPatch(typeof(Player), nameof(Player.Load))]
        private static class LoadPatch
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Player __instance)
            {
                if (__instance == null || __instance != Player.m_localPlayer)
                {
                    return;
                }

                leaving = null;
                ActiveSkillId = Data(__instance, SkillKey);
                missingSince = -1f;
                pending = string.IsNullOrEmpty(Data(__instance, FormKey)) ? null : __instance;
                restoreAt = Time.time + 1f;
                pendingSince = Time.time;
                loadedHealth = __instance.GetHealth();
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.OnSpawned))]
        private static class SpawnPatch
        {
            private static void Postfix(Player __instance)
            {
                if (__instance != null && __instance == Player.m_localPlayer)
                {
                    spawned = __instance;
                    leaving = null;
                    if (pending == __instance)
                    {
                        restoreAt = Time.time + 1f;
                        pendingSince = Time.time;
                    }
                }
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Save))]
        private static class SavePatch
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(Player __instance)
            {
                if (__instance == null || __instance != Player.m_localPlayer)
                {
                    return;
                }

                if (Current(__instance).Length == 0 && !__instance.IsDead() && missingSince >= 0f
                    && Time.time - missingSince < 0.6f && pending != __instance && leaving != __instance)
                {
                    return;
                }

                Record(__instance, true);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.OnDeath))]
        private static class DeathPatch
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Player __instance)
            {
                if (__instance != null && __instance == Player.m_localPlayer && (__instance.IsDead() || __instance.GetHealth() <= 0f))
                {
                    if (pending == __instance)
                    {
                        pending = null;
                    }

                    Clear(__instance);
                }
            }
        }

        [HarmonyPatch(typeof(Game), nameof(Game.Logout))]
        private static class LogoutPatch
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix()
            {
                Record(Player.m_localPlayer, false);
            }
        }

        [HarmonyPatch(typeof(Game), "Shutdown")]
        private static class ShutdownPatch
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(Game __instance)
            {
                Player player = Player.m_localPlayer;
                if (player == null || __instance == null || __instance.IsShuttingDown())
                {
                    return;
                }

                // Freeze the record so cleanup while leaving the world cannot erase the active form.
                Record(player, false);
                leaving = player;
            }
        }
    }
}
