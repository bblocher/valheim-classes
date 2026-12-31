using System.Collections.Generic;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Druid Tree Form. The Druid stands as a tree that matches the biome, and creatures ignore them until they move.
    /// The tree's prefab name is published on the player, so every client draws it and hides the body,
    /// and a creature owned by any client knows to leave the Druid alone.
    /// </summary>
    internal static class TreeForm
    {
        private const string Status = "vc_tree";
        private const string Key = "vc_tree_prefab";
        private const float Grace = 0.4f;
        private const float Slack = 0.35f;
        private const float Height = 6.5f;
        private const float ForgetRadius = 40f;

        private sealed class Show
        {
            public Player Player;
            public GameObject Root;
            public string Prefab;
            public float Scan;
            public readonly List<Renderer> Hidden = new List<Renderer>();
            public readonly List<bool> WasOn = new List<bool>();
            public readonly FormBackItems BackItems = new FormBackItems();
        }

        private static readonly Dictionary<int, Show> shown = new Dictionary<int, Show>();
        private static readonly List<int> gone = new List<int>();
        private static Vector3 origin;
        private static float started;
        private static AudioClip rustle;

        /// <summary>
        /// Whether this player is standing as a tree, on this client or as published by theirs.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True while the tree is up.</returns>
        internal static bool Active(Player player)
        {
            return player != null && !player.IsDead() && (Statuses.Has(player, Status) || !string.IsNullOrEmpty(Published(player)));
        }

        /// <summary>
        /// Turns the local Druid into a tree. They must be standing still on solid ground.
        /// </summary>
        /// <param name="player">The Druid.</param>
        /// <param name="skill">The Tree Form row.</param>
        /// <returns>True when the form was taken.</returns>
        internal static bool Begin(Player player, SkillDef skill)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return false;
            }

            if (player.IsSwimming() || player.IsAttached() || !player.IsOnGround() || player.InAttack() || player.InDodge()
                || player.GetVelocity().magnitude > 0.55f || player.GetMoveDir().sqrMagnitude > 0.01f)
            {
                EffectVisuals.Say(player, "Be still.");
                return false;
            }

            return Enter(player, skill);
        }

        internal static bool RestoreSaved(Player player, SkillDef skill)
        {
            if (player == null || player != Player.m_localPlayer || player.IsDead())
            {
                return false;
            }

            return Enter(player, skill);
        }

        private static bool Enter(Player player, SkillDef skill)
        {
            string prefab = PrefabFor(player.transform.position);
            if (prefab == null)
            {
                EffectVisuals.Say(player, "No tree answers here.");
                return false;
            }

            ZNetView view = player.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return false;
            }

            GameRefs.SetCrouch(player, false);
            player.StopMovement();
            player.HideHandItems(true, true);
            origin = player.transform.position;
            started = Time.time;
            Statuses.FromSkill(player, Status, "pet", 99999f, 1f, skill, false, delegate (ClassStatus status)
            {
                status.NoiseMul = 0f;
            });
            Publish(player, prefab);
            DruidFormSave.Note(player, skill);
            return true;
        }

        /// <summary>
        /// Ends the local Druid's Tree Form.
        /// </summary>
        /// <param name="player">The Druid.</param>
        /// <returns>True when a tree was up.</returns>
        internal static bool End(Player player)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return false;
            }

            bool up = Statuses.Has(player, Status) || !string.IsNullOrEmpty(Published(player));
            if (!up)
            {
                return false;
            }

            Statuses.Clear(player, Status);
            Publish(player, string.Empty);
            return true;
        }

        /// <summary>
        /// Breaks the local form on any movement, and keeps every tree on this client in step. Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            Player local = Player.m_localPlayer;
            if (local != null && !string.IsNullOrEmpty(Published(local)))
            {
                if (local.IsDead() || !Statuses.Has(local, Status) || Moved(local))
                {
                    End(local);
                }
            }

            gone.Clear();
            foreach (KeyValuePair<int, Show> pair in shown)
            {
                gone.Add(pair.Key);
            }

            if (local != null || ZNet.instance != null)
            {
                List<Player> players = Player.GetAllPlayers();
                for (int i = 0; i < players.Count; i++)
                {
                    Player player = players[i];
                    if (player == null || player.IsDead())
                    {
                        continue;
                    }

                    string prefab = Published(player);
                    if (string.IsNullOrEmpty(prefab))
                    {
                        continue;
                    }

                    int key = player.GetInstanceID();
                    Show show;
                    if (!shown.TryGetValue(key, out show) || show.Root == null)
                    {
                        show = Grow(player, prefab);
                        if (show == null)
                        {
                            continue;
                        }

                        shown[key] = show;
                    }

                    gone.Remove(key);
                    Hide(show);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                Restore(shown[gone[i]]);
                shown.Remove(gone[i]);
            }
        }

        private static bool Moved(Player player)
        {
            if (Time.time - started < Grace)
            {
                return false;
            }

            Vector3 offset = player.transform.position - origin;
            if (offset.sqrMagnitude > Slack * Slack || player.GetMoveDir().sqrMagnitude > 0.01f)
            {
                return true;
            }

            if (player.InAttack() || player.InDodge() || player.InEmote() || player.IsAttached() || player.IsSwimming() || player.IsCrouching())
            {
                return true;
            }

            if (!SkillBar.AcceptingKeys())
            {
                return false;
            }

            return ZInput.GetButton("Jump") || ZInput.GetButton("JoyJump") || ZInput.GetButton("Attack") || ZInput.GetButton("SecondaryAttack")
                || ZInput.GetButton("Block") || ZInput.GetButton("Crouch");
        }

        private static string Published(Player player)
        {
            ZNetView view = player != null ? player.GetComponent<ZNetView>() : null;
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            return zdo != null ? zdo.GetString(Key, string.Empty) : string.Empty;
        }

        private static void Publish(Player player, string prefab)
        {
            ZNetView view = player.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.IsOwner() && view.GetZDO() != null)
            {
                view.GetZDO().Set(Key, prefab);
            }
        }

        private static string PrefabFor(Vector3 point)
        {
            if (ZNetScene.instance == null)
            {
                return null;
            }

            string[] wanted;
            switch (Heightmap.FindBiome(point))
            {
                case Heightmap.Biome.Meadows:
                    wanted = new[] { "Beech1" };
                    break;
                case Heightmap.Biome.BlackForest:
                    wanted = new[] { "Pinetree_01", "FirTree" };
                    break;
                case Heightmap.Biome.Swamp:
                    wanted = new[] { "SwampTree1" };
                    break;
                case Heightmap.Biome.Mountain:
                    wanted = new[] { "FirTree" };
                    break;
                case Heightmap.Biome.Plains:
                    wanted = new[] { "Birch1", "Birch2" };
                    break;
                case Heightmap.Biome.Mistlands:
                    wanted = new[] { "YggaShoot1", "YggaShoot2", "YggaShoot3" };
                    break;
                case Heightmap.Biome.AshLands:
                    wanted = new[] { "AshlandsTree1", "AshlandsTree3", "AshlandsTree4" };
                    break;
                default:
                    wanted = new[] { "FirTree" };
                    break;
            }

            for (int i = 0; i < wanted.Length; i++)
            {
                if (ZNetScene.instance.GetPrefab(wanted[i]) != null)
                {
                    return wanted[i];
                }
            }

            string[] spare = { "Beech1", "FirTree", "Beech_small1" };
            for (int i = 0; i < spare.Length; i++)
            {
                if (ZNetScene.instance.GetPrefab(spare[i]) != null)
                {
                    return spare[i];
                }
            }

            return null;
        }

        // A drawing-only copy of the tree: no network view, no collider, nothing to chop or save.
        private static Show Grow(Player player, string prefabName)
        {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefabName) : null;
            if (prefab == null)
            {
                return null;
            }

            Show show = new Show();
            show.Player = player;
            show.Prefab = prefabName;
            show.Root = new GameObject("vc-tree");
            show.Root.transform.position = player.transform.position;
            show.Root.transform.rotation = Quaternion.Euler(0f, player.transform.eulerAngles.y, 0f);

            GameObject hold = new GameObject("vc-tree-hold");
            hold.SetActive(false);
            GameObject copy = Object.Instantiate(prefab, hold.transform);
            ShapeBody.Strip(copy);
            copy.transform.SetParent(show.Root.transform, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            Object.DestroyImmediate(hold);

            LODGroup[] lods = copy.GetComponentsInChildren<LODGroup>(true);
            for (int i = 0; i < lods.Length; i++)
            {
                lods[i].ForceLOD(0);
            }

            // Full-grown trees are scaled to a modest height so the camera stays clear of the trunk.
            Renderer[] parts = copy.GetComponentsInChildren<Renderer>();
            if (parts.Length > 0)
            {
                Bounds all = parts[0].bounds;
                for (int i = 1; i < parts.Length; i++)
                {
                    all.Encapsulate(parts[i].bounds);
                }

                float tall = all.max.y - show.Root.transform.position.y;
                if (tall > 0.5f)
                {
                    copy.transform.localScale *= Height / tall;
                }
            }

            Rustle(player);
            return show;
        }

        private static void Hide(Show show)
        {
            if (show.Player == null)
            {
                return;
            }

            if (show.Player == Player.m_localPlayer)
            {
                show.Player.HideHandItems(true, true);
            }

            show.BackItems.Hide(show.Player);

            if (Time.time >= show.Scan)
            {
                show.Scan = Time.time + 0.5f;
                Renderer[] all = show.Player.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Renderer renderer = all[i];
                    if ((renderer is MeshRenderer || renderer is SkinnedMeshRenderer) && !show.Hidden.Contains(renderer))
                    {
                        show.Hidden.Add(renderer);
                        show.WasOn.Add(renderer.enabled);
                    }
                }
            }

            for (int i = 0; i < show.Hidden.Count; i++)
            {
                if (show.Hidden[i] != null)
                {
                    show.Hidden[i].enabled = false;
                }
            }
        }

        private static void Restore(Show show)
        {
            show.BackItems.Restore();
            for (int i = 0; i < show.Hidden.Count; i++)
            {
                if (show.Hidden[i] != null)
                {
                    show.Hidden[i].enabled = show.WasOn[i];
                }
            }

            if (show.Root != null)
            {
                if (show.Player != null)
                {
                    Rustle(show.Player);
                }

                Object.Destroy(show.Root);
            }
        }

        // A burst of falling leaves and a brush of branches, on entering and leaving the form.
        private static void Rustle(Player who)
        {
            Vector3 feet = who != null ? who.transform.position : Vector3.zero;
            GameObject root = new GameObject("vc-tree-leaves");
            root.transform.position = feet;
            ParticleSystem leaves = StormArt.Particles(root.transform, "leaves", 120, 0.35f);
            for (int i = 0; i < 90; i++)
            {
                Vector3 at = feet + (Random.insideUnitSphere * 1.1f) + (Vector3.up * Random.Range(0.6f, 2.6f));
                Vector3 velocity = (Random.insideUnitSphere * 1.6f) + (Vector3.up * 0.8f);
                Color color = Color.Lerp(new Color(0.25f, 0.65f, 0.2f, 0.95f), new Color(0.7f, 0.6f, 0.2f, 0.95f), Random.value);
                StormArt.Emit(leaves, at, velocity, Random.Range(0.08f, 0.18f), Random.Range(0.6f, 1.3f), color);
            }

            WildSounds.Play(root, Leaves(), 0.85f, false, State.ClassAudio.IsLocalPlayer(who));
            Object.Destroy(root, 2f);
        }

        private static AudioClip Leaves()
        {
            if (rustle == null)
            {
                const int rate = 22050;
                float[] data = new float[(int)(rate * 0.8f)];
                System.Random random = new System.Random(38);
                float low = 0f;
                float grain = 0f;
                for (int i = 0; i < data.Length; i++)
                {
                    float t = i / (float)rate;
                    float noise = (float)((random.NextDouble() * 2.0) - 1.0);
                    if (random.NextDouble() < 0.006)
                    {
                        grain = 0.4f + (0.6f * (float)random.NextDouble());
                    }

                    grain *= 0.995f;
                    low = Mathf.Lerp(low, noise, 0.35f);
                    float swell = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((0.8f - t) / 0.55f);
                    data[i] = Mathf.Clamp((noise - low) * (0.2f + (grain * 0.9f)) * swell, -1f, 1f);
                }

                rustle = GroveCastVfx.Clip("vc_tree_rustle", data, rate);
            }

            return rustle;
        }
    }
}
