using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    public static partial class DownedBody
    {
        // The token identifies one downed period, so a leftover cooldown record cannot apply to a later one.
        internal static string DownToken(Player player)
        {
            string raw;
            if (player == null || player.m_customData == null || !player.m_customData.TryGetValue(SavedKey, out raw) || raw == null)
            {
                return null;
            }

            int end = raw.IndexOfAny(new[] { ';', '\n' });
            return end < 0 ? raw : raw.Substring(0, end);
        }

        private static Player reviving;

        // True when this player should not recover health or eitr. The revive itself is never blocked.
        internal static bool BlocksRecovery(Character character)
        {
            Player player = character as Player;
            if (player == null)
            {
                return false;
            }

            if (reviving != null && reviving == player)
            {
                return false;
            }

            return Active(player);
        }

        [HarmonyPatch(typeof(Character), nameof(Character.Heal))]
        private static class DownedHealPatch
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(Character __instance)
            {
                return !BlocksRecovery(__instance);
            }
        }

        [HarmonyPatch(typeof(Character), "RPC_Heal")]
        private static class DownedReceiveHealPatch
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(Character __instance)
            {
                return !BlocksRecovery(__instance);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.AddEitr))]
        private static class DownedAddEitrPatch
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(Player __instance, float v)
            {
                return v <= 0f || !BlocksRecovery(__instance);
            }
        }

        [HarmonyPatch(typeof(Player), "UpdateStats", new Type[] { typeof(float) })]
        private static class DownedNaturalEitrPatch
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(Player __instance, out float __state)
            {
                __state = __instance != null ? __instance.GetEitr() : 0f;
            }

            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Player __instance, float __state)
            {
                if (__instance == null || !BlocksRecovery(__instance))
                {
                    return;
                }

                float gained = __instance.GetEitr() - __state;
                if (gained <= 0f)
                {
                    return;
                }

                __instance.AddEitr(-gained);
                ZNetView view = __instance.GetComponent<ZNetView>();
                if (view != null && view.IsValid() && view.IsOwner())
                {
                    view.GetZDO().Set(ZDOVars.s_eitr, __instance.GetEitr());
                }
            }
        }
    }

    // Holds the local player's remaining ability cooldowns while downed, including across logout.
    internal static class DownedCooldowns
    {
        // Not prefixed "ValheimClasses.", so SaveSync does not copy it to the network.
        private const string SavedKey = "vc_downed_cooldowns";

        private sealed class Held
        {
            public float Left;
            public float Written;
        }

        private static readonly Dictionary<string, Held> held = new Dictionary<string, Held>();
        private static readonly Dictionary<string, float> current = new Dictionary<string, float>();
        private static readonly List<string> removed = new List<string>();
        private static bool active;
        private static Player owner;
        private static float songTotal;
        private static bool orbHeld;
        private static long orbLeft;
        private static bool dirty;
        private static bool warned;

        internal static void Sync()
        {
            try
            {
                Update();
            }
            catch (Exception ex)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("Valheim Classes could not hold downed cooldowns: " + ex.Message);
                }
            }
        }

        private static void Update()
        {
            Player player = Player.m_localPlayer;
            if (player == null)
            {
                // The character's saved record remains for the next login.
                if (active)
                {
                    ClearMemory();
                }

                return;
            }

            if (active && !ReferenceEquals(owner, player))
            {
                ClearMemory();
            }

            if (DownedBody.Active(player))
            {
                if (!active)
                {
                    Begin(player);
                }

                Hold(player);
                if (dirty)
                {
                    Store(player);
                }

                return;
            }

            if (active)
            {
                Release(player);
            }
            else if (player.m_customData != null && player.m_customData.ContainsKey(SavedKey))
            {
                // A record left from an interrupted ending is restored once, then removed.
                Begin(player);
                Hold(player);
                Release(player);
            }
        }

        private static void Begin(Player player)
        {
            active = true;
            owner = player;
            held.Clear();
            orbHeld = false;
            orbLeft = 0L;
            songTotal = 0f;
            dirty = true;

            string raw;
            bool restored = false;
            if (player.m_customData != null && player.m_customData.TryGetValue(SavedKey, out raw) && !string.IsNullOrEmpty(raw))
            {
                string[] rows = raw.Split('\n');
                string token = DownedBody.DownToken(player);
                if (rows.Length > 0 && rows[0].StartsWith("v1\t", StringComparison.Ordinal)
                    && (token == null || rows[0].Substring(3) == token))
                {
                    restored = true;
                    float now = Time.time;
                    for (int i = 1; i < rows.Length; i++)
                    {
                        string[] fields = rows[i].Split('\t');
                        float value;
                        if (fields.Length != 2
                            || !float.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                            || float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
                        {
                            continue;
                        }

                        string key;
                        try
                        {
                            key = Uri.UnescapeDataString(fields[0]);
                        }
                        catch (UriFormatException)
                        {
                            continue;
                        }

                        if (key == "@orb")
                        {
                            orbHeld = true;
                            orbLeft = (long)value;
                            CallingOrbCooldown.HoldWhileDowned(player, orbLeft);
                        }
                        else if (key == "@songtotal")
                        {
                            songTotal = value;
                        }
                        else
                        {
                            Held item = new Held { Left = value, Written = now + value };
                            held[key] = item;
                            Write(player, key, item.Written);
                        }
                    }

                    if (held.ContainsKey("@song") && songTotal > 0f)
                    {
                        SkillCast.RestoreSongWait(player, songTotal);
                    }
                }
            }

            if (!restored || !orbHeld)
            {
                if (!restored)
                {
                    long left = CallingOrbCooldown.RawRemaining(player);
                    if (left > 0L)
                    {
                        orbHeld = true;
                        orbLeft = left;
                        CallingOrbCooldown.HoldWhileDowned(player, orbLeft);
                    }
                }
            }
        }

        private static void Hold(Player player)
        {
            current.Clear();
            long id = player.GetPlayerID();
            SkillCast.CollectDownedTimers(player, current);
            DrakeBreath.CollectDownedTimer(current);
            PassiveHooks.CollectDownedTimer(id, current);
            WarriorKit.CollectDownedTimer(id, current);
            SpirePortalBody.CollectDownedTimer(current);

            removed.Clear();
            foreach (string key in held.Keys)
            {
                if (!current.ContainsKey(key))
                {
                    removed.Add(key);
                }
            }

            for (int i = 0; i < removed.Count; i++)
            {
                held.Remove(removed[i]);
                dirty = true;
            }

            float now = Time.time;
            foreach (KeyValuePair<string, float> pair in current)
            {
                Held item;
                if (held.TryGetValue(pair.Key, out item))
                {
                    if (pair.Value.Equals(item.Written))
                    {
                        continue;
                    }

                    // Another effect started or changed this cooldown while the player was downed.
                    held.Remove(pair.Key);
                }
            }

            foreach (KeyValuePair<string, float> pair in current)
            {
                if (!held.ContainsKey(pair.Key))
                {
                    float left = pair.Value - now;
                    if (!(left > 0f) || float.IsInfinity(left))
                    {
                        continue;
                    }

                    held[pair.Key] = new Held { Left = left };
                    dirty = true;
                }
            }

            foreach (KeyValuePair<string, Held> pair in held)
            {
                Held item = pair.Value;
                item.Written = now + item.Left;
                Write(player, pair.Key, item.Written);
            }

            if (held.ContainsKey("@song"))
            {
                float total = SkillCast.SongWaitTotal(player);
                if (!total.Equals(songTotal))
                {
                    songTotal = total;
                    dirty = true;
                }
            }
        }

        private static void Write(Player player, string key, float value)
        {
            long id = player.GetPlayerID();
            if (key.StartsWith("skill:", StringComparison.Ordinal) || key == "@song")
            {
                SkillCast.WriteDownedTimer(player, key, value);
            }
            else if (key == "@drake")
            {
                DrakeBreath.WriteDownedTimer(value);
            }
            else if (key == "@taunt")
            {
                PassiveHooks.WriteDownedTimer(id, value);
            }
            else if (key == "@rally")
            {
                WarriorKit.WriteDownedTimer(id, value);
            }
            else if (key == "@portal")
            {
                SpirePortalBody.WriteDownedTimer(value);
            }
        }

        internal static void Store(Player player)
        {
            if (!active || player == null || !ReferenceEquals(owner, player))
            {
                return;
            }

            if (player.m_customData == null)
            {
                player.m_customData = new Dictionary<string, string>();
            }

            CultureInfo inv = CultureInfo.InvariantCulture;
            StringBuilder text = new StringBuilder();
            text.Append("v1\t").Append(DownedBody.DownToken(player) ?? string.Empty);
            foreach (KeyValuePair<string, Held> pair in held)
            {
                Append(text, pair.Key, pair.Value.Left.ToString("R", inv));
            }

            if (held.ContainsKey("@song") && songTotal > 0f)
            {
                Append(text, "@songtotal", songTotal.ToString("R", inv));
            }

            if (orbHeld && orbLeft > 0L)
            {
                Append(text, "@orb", orbLeft.ToString(inv));
            }

            player.m_customData[SavedKey] = text.ToString();
            dirty = false;
        }

        private static void Append(StringBuilder text, string key, string value)
        {
            text.Append('\n').Append(Uri.EscapeDataString(key)).Append('\t').Append(value);
        }

        private static void Release(Player player)
        {
            float now = Time.time;
            current.Clear();
            long id = player.GetPlayerID();
            SkillCast.CollectDownedTimers(player, current);
            DrakeBreath.CollectDownedTimer(current);
            PassiveHooks.CollectDownedTimer(id, current);
            WarriorKit.CollectDownedTimer(id, current);
            SpirePortalBody.CollectDownedTimer(current);
            foreach (KeyValuePair<string, Held> pair in held)
            {
                float value;
                if (current.TryGetValue(pair.Key, out value) && value.Equals(pair.Value.Written))
                {
                    Write(player, pair.Key, now + pair.Value.Left);
                }
            }

            if (orbHeld)
            {
                CallingOrbCooldown.ResumeAfterDowned(player, orbLeft);
            }

            if (player.m_customData != null)
            {
                player.m_customData.Remove(SavedKey);
            }

            ClearMemory();
        }

        internal static void BeforeRevive(Player player)
        {
            Sync();
        }

        internal static void ClearMemory()
        {
            active = false;
            owner = null;
            held.Clear();
            orbHeld = false;
            orbLeft = 0L;
            songTotal = 0f;
            dirty = false;
            CallingOrbCooldown.ForgetDowned();
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Save))]
        private static class SavePatch
        {
            private static void Prefix(Player __instance)
            {
                if (__instance != null && __instance == Player.m_localPlayer)
                {
                    Sync();
                    Store(__instance);
                }
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Load))]
        private static class LoadPatch
        {
            private static void Postfix(Player __instance)
            {
                if (__instance != null && __instance == Player.m_localPlayer)
                {
                    if (active && ReferenceEquals(owner, __instance))
                    {
                        ClearMemory();
                    }

                    Sync();
                }
            }
        }
    }
}
