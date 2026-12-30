using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Keeps the downed state across logout, quitting, and disconnects.
    /// A record is written to the character's custom data the moment the player goes down and is removed only
    /// when they are revived or give in. On the next login the player is put back into the same downed state,
    /// with a new ragdoll and inventory bag. The death penalty is settled on the terms that held when they went down.
    /// </summary>
    public static partial class DownedBody
    {
        // Not prefixed "ValheimClasses.", so SaveSync does not copy it to the network.
        private const string SavedKey = "vc_downed_saved";
        private const string BagTokenKey = "vc_downed_token";
        private const float RestoreDelay = 1f;
        private const float RestoreRetry = 2f;
        private const int RestoreTries = 5;

        private sealed class SavedDown
        {
            public string Token = string.Empty;
            public float SinceDeath = 999999f;
            public long World;
            public float Rate = 1f;
            public bool Reset;
            public int HitType;
            public int ToolTier;
            public int Variant;
            public readonly List<EquippedSlot> Equipped = new List<EquippedSlot>();
        }

        private static Player restoreFor;
        private static float restoreAt;
        private static int restoreTries;
        private static Player leftPlayer;
        private static float leftAt;

        /// <summary>
        /// True while the local player carries a saved downed state that has not been restored yet.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True between login and the moment the downed state is back.</returns>
        public static bool AwaitingRestore(Player player)
        {
            return player != null && player == Player.m_localPlayer && (local == null || local.Player != player)
                && player.m_customData != null && player.m_customData.ContainsKey(SavedKey);
        }

        private static long CurrentWorld()
        {
            return ZNet.instance != null ? ZNet.instance.GetWorldUID() : 0L;
        }

        private static SavedDown CaptureDown(Player player, List<EquippedSlot> equipped)
        {
            SavedDown saved = new SavedDown();
            saved.Token = Guid.NewGuid().ToString("N");
            saved.SinceDeath = ReviveSkills.TimeSinceDeath(player);
            saved.World = CurrentWorld();
            saved.Rate = Game.m_skillReductionRate;
            saved.Reset = ReviveSkills.WorldResetsSkills();
            HitData hit = GameRefs.LastHit(player);
            if (hit != null)
            {
                saved.HitType = (int)hit.m_hitType;
                saved.ToolTier = hit.m_toolTier;
                saved.Variant = hit.m_variant;
            }

            saved.Equipped.AddRange(equipped);
            return saved;
        }

        private static void WriteDown(Player player, SavedDown saved)
        {
            if (player == null || saved == null)
            {
                return;
            }

            if (player.m_customData == null)
            {
                player.m_customData = new Dictionary<string, string>();
            }

            CultureInfo inv = CultureInfo.InvariantCulture;
            StringBuilder text = new StringBuilder();
            text.Append(string.Join(";", new[]
            {
                saved.Token,
                saved.SinceDeath.ToString("R", inv),
                saved.World.ToString(inv),
                saved.Rate.ToString("R", inv),
                saved.Reset ? "1" : "0",
                saved.HitType.ToString(inv),
                saved.ToolTier.ToString(inv),
                saved.Variant.ToString(inv)
            }));
            for (int i = 0; i < saved.Equipped.Count; i++)
            {
                EquippedSlot slot = saved.Equipped[i];
                text.Append('\n').Append(string.Join(";", new[]
                {
                    slot.Quality.ToString(inv),
                    slot.Variant.ToString(inv),
                    slot.GridPos.x.ToString(inv),
                    slot.GridPos.y.ToString(inv),
                    slot.SharedName ?? string.Empty
                }));
            }

            player.m_customData[SavedKey] = text.ToString();
        }

        private static void ForgetDown(Player player)
        {
            if (player != null && player.m_customData != null)
            {
                player.m_customData.Remove(SavedKey);
            }
        }

        // A damaged record still counts as downed, on the terms that hold now.
        private static SavedDown ReadDown(Player player)
        {
            string raw;
            player.m_customData.TryGetValue(SavedKey, out raw);
            string[] rows = (raw ?? string.Empty).Split('\n');
            string[] head = rows[0].Split(';');
            CultureInfo inv = CultureInfo.InvariantCulture;
            SavedDown saved = new SavedDown();
            if (head.Length < 8
                || !float.TryParse(head[1], NumberStyles.Float, inv, out saved.SinceDeath)
                || !long.TryParse(head[2], NumberStyles.Integer, inv, out saved.World)
                || !float.TryParse(head[3], NumberStyles.Float, inv, out saved.Rate)
                || !int.TryParse(head[5], NumberStyles.Integer, inv, out saved.HitType)
                || !int.TryParse(head[6], NumberStyles.Integer, inv, out saved.ToolTier)
                || !int.TryParse(head[7], NumberStyles.Integer, inv, out saved.Variant))
            {
                return CaptureDown(player, new List<EquippedSlot>());
            }

            saved.Token = head[0];
            saved.Reset = head[4] == "1";
            for (int i = 1; i < rows.Length; i++)
            {
                string[] f = rows[i].Split(new[] { ';' }, 5);
                int quality, variant, x, y;
                if (f.Length == 5
                    && int.TryParse(f[0], NumberStyles.Integer, inv, out quality)
                    && int.TryParse(f[1], NumberStyles.Integer, inv, out variant)
                    && int.TryParse(f[2], NumberStyles.Integer, inv, out x)
                    && int.TryParse(f[3], NumberStyles.Integer, inv, out y))
                {
                    saved.Equipped.Add(new EquippedSlot { SharedName = f[4], Quality = quality, Variant = variant, GridPos = new Vector2i(x, y) });
                }
            }

            return saved;
        }

        private static void TickRestore()
        {
            Player player = Player.m_localPlayer;
            if (!AwaitingRestore(player) || Game.instance == null || Game.instance.IsShuttingDown() || ZNetScene.instance == null)
            {
                return;
            }

            // Leave ran for this same player. Only restore if the game is somehow still running well afterwards.
            if (leftPlayer == player && Time.unscaledTime - leftAt < 10f)
            {
                return;
            }

            if (restoreFor != player)
            {
                restoreFor = player;
                restoreAt = Time.time + RestoreDelay;
                restoreTries = 0;
            }

            if (player.IsDead() || player.InIntro() || player.IsTeleporting() || Game.instance.InIntro(true))
            {
                restoreAt = Mathf.Max(restoreAt, Time.time + RestoreDelay);
                return;
            }

            if (Time.time < restoreAt)
            {
                return;
            }

            SavedDown saved = ReadDown(player);
            restoreTries++;
            restoreAt = Time.time + RestoreRetry;
            bool restored = false;
            Step("put player back down after login", delegate { restored = Enter(player, saved); });
            if (restored)
            {
                restoreFor = null;
                leftPlayer = null;
                return;
            }

            if (restoreTries >= RestoreTries && AwaitingRestore(player))
            {
                // The same outcome as a downed state that cannot start: an ordinary death.
                restoreFor = null;
                SettleDeath(player, saved);
            }
        }

        // After a crash that followed an autosave while downed, the gear is still in the old bag.
        private static void ReclaimBag(Player player, SavedDown saved)
        {
            if (string.IsNullOrEmpty(saved.Token))
            {
                return;
            }

            TombStone[] stones = UnityEngine.Object.FindObjectsByType<TombStone>(FindObjectsSortMode.None);
            for (int i = 0; i < stones.Length; i++)
            {
                TombStone stone = stones[i];
                ZNetView view = stone != null ? stone.GetComponent<ZNetView>() : null;
                if (view == null || !view.IsValid() || view.GetZDO().GetString(BagTokenKey, string.Empty) != saved.Token
                    || view.GetZDO().GetLong(BagOwnerIdKey, 0L) != player.GetPlayerID())
                {
                    continue;
                }

                Container container = stone.GetComponent<Container>();
                if (container == null)
                {
                    continue;
                }

                CloseRemoteBag(stone);
                RestoreInventory(player, stone, container, saved.Equipped, true);
                if (container.GetInventory() != null && container.GetInventory().NrOfItems() == 0)
                {
                    DestroyNetObject(stone.gameObject);
                }
            }
        }

        // In the world where the player went down, that world's live rules apply.
        // Carrying the character to another world cannot make the penalty lighter.
        private static void Terms(SavedDown saved, out bool reset, out float rate)
        {
            reset = ReviveSkills.WorldResetsSkills();
            rate = Game.m_skillReductionRate;
            if (saved.World != 0L && saved.World != CurrentWorld())
            {
                reset = reset || saved.Reset;
                rate = Mathf.Max(rate, saved.Rate);
            }
        }

        private static void SettleRevive(Player player, SavedDown saved, float restore)
        {
            if (saved == null)
            {
                ReviveSkills.ApplyOnRevive(player, restore);
                return;
            }

            bool reset;
            float rate;
            Terms(saved, out reset, out rate);
            float now = ReviveSkills.TimeSinceDeath(player);
            try
            {
                ReviveSkills.Pin(player, saved.SinceDeath, reset, rate);
                ReviveSkills.ApplyOnRevive(player, restore);
            }
            finally
            {
                ReviveSkills.Unpin();
                ReviveSkills.SetTimeSinceDeath(player, now);
            }
        }

        private static void SettleDeath(Player player, SavedDown saved)
        {
            DownedCooldowns.Sync();
            ForgetDown(player);
            if (saved == null)
            {
                Rescue.TriggerRealDeath(player);
                return;
            }

            if (GameRefs.LastHit(player) == null)
            {
                HitData hit = new HitData();
                hit.m_hitType = (HitData.HitType)saved.HitType;
                hit.m_toolTier = (short)saved.ToolTier;
                hit.m_variant = (short)saved.Variant;
                GameRefs.SetLastHit(player, hit);
            }

            bool reset;
            float rate;
            Terms(saved, out reset, out rate);
            float liveRate = Game.m_skillReductionRate;
            bool wipe = reset && !ReviveSkills.WorldResetsSkills();
            try
            {
                ReviveSkills.SetTimeSinceDeath(player, saved.SinceDeath);
                Game.m_skillReductionRate = rate;
                Rescue.TriggerRealDeath(player);
            }
            finally
            {
                Game.m_skillReductionRate = liveRate;
                if (wipe && player.IsDead() && player.GetSkills() != null)
                {
                    player.GetSkills().Clear();
                }

                // If the death did not happen, the downed state is still owed.
                if (!player.IsDead())
                {
                    WriteDown(player, saved);
                }
            }
        }
    }
}
