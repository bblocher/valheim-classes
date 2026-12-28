using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Managers;
using Splatform;
using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Local mist sight, short-lived creature pings, and in-world paw-print trails to a map-selected animal.
    /// Nothing is written onto the saved map.
    /// </summary>
    public static class Sense
    {
        private const float PinRefreshSeconds = 0.5f;
        private const float TrackClickRadius = 26f;
        private const float TrailDurationSeconds = 60f;
        private const float TrailArriveDistance = 5f;
        private const float TrailStartOffset = 2.5f;
        private const float TrailStepDistance = 2.8f;
        private const float TrailTargetStopBuffer = 2f;
        private const float TrailLateralOffset = 0.30f;
        private const float TrailGroundLift = 0.10f;
        private const int TrailMaxPrints = 80;
        private const float TrailReachDistance = 2.0f;
        private const float TrailPassLateralDistance = 15f;

        private struct TrackedPin
        {
            public Minimap.PinData Pin;
            public Character Creature;
            public string Kind;
            public int ColorSlot;
        }

        // Maximally distinct, high-contrast colors, handed out in this order so the types on the map never get similar colors.
        private static readonly Color[] TypePalette = new Color[]
        {
            Hex(0xFF2222), // pure red
            Hex(0x00E5FF), // electric cyan
            Hex(0xFFE600), // bright yellow
            Hex(0xFF00CC), // vivid magenta
            Hex(0xFFFFFF), // pure white
            Hex(0x39FF14), // neon lime
            Hex(0x2E6BFF), // royal blue
            Hex(0xFF7A00), // vivid orange
            Hex(0x9D3BFF), // deep purple
            Hex(0x1A1A1A), // charcoal black
            Hex(0xFF9ECF), // light pink
            Hex(0x00857A)  // dark teal
        };

        private static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
        }

        private static GameObject demister;
        private static long demisterOwner;
        private static bool demisterFailed;
        private static float pinWait = PinRefreshSeconds;
        private static Minimap pinMap;
        private static readonly Dictionary<int, Sprite> pinDotSprites = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> selectedPinDotSprites = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> legendDotSprites = new Dictionary<int, Sprite>();
        private static readonly List<TrackedPin> trackedPins = new List<TrackedPin>();
        private static readonly List<string> trackedTypes = new List<string>();
        private static readonly Dictionary<string, int> typeColors = new Dictionary<string, int>();
        private static GameObject legendRoot;
        private static Minimap legendMap;
        private static string legendSignature;
        private static float trackingXpWait;

        private static Character trailTarget;
        private static string trailTargetName;
        private static float trailExpiresAt;
        private static int pickedFrame = -1;
        private static GameObject trailRoot;
        private static readonly List<GameObject> trailPrints = new List<GameObject>();
        private static readonly List<MeshRenderer> trailRenderers = new List<MeshRenderer>();
        // Placed prints in trail order (index 0 is the head nearest the player). Each entry indexes the pooled objects above.
        private static readonly List<int> trailOrder = new List<int>();
        private static readonly List<Vector3> trailAnchors = new List<Vector3>();
        private static readonly Stack<int> trailFree = new Stack<int>();
        private static Vector3 trailLastAnchor;
        private static bool trailSeeded;
        private static int trailNextStride;
        private static Mesh pawPrintMesh;
        private static Material pawPrintMaterial;
        private static MaterialPropertyBlock pawPrintProps;

        /// <summary>
        /// Keeps the local player's mist sight, creature pings, and active paw-print trail in step with their skills.
        /// </summary>
        /// <param name="player">The local player. Other clients draw their own.</param>
        public static void Tick(Player player)
        {
            if (player == null)
            {
                ClearDemister();
                StopTracking();
                ClearTrail();
                return;
            }

            if (SeesMist(player))
            {
                EnsureDemister(player);
            }
            else
            {
                ClearDemister();
            }

            if (player.IsDead())
            {
                StopTracking();
                ClearTrail();
                return;
            }

            // Keep an already-selected paw-print trail alive for its full 60 s window even after the 10 s map scan ends.
            TickTrail(player);

            // Mobs only show on the maps while the Track active is running.
            if (!Statuses.Has(player, SkillCast.TrackStatus))
            {
                StopTracking();
                return;
            }

            TrainTracking(player);

            pinWait += Time.deltaTime;
            if (pinWait < PinRefreshSeconds)
            {
                UpdateLegend(trackedTypes.Count > 0);
                return;
            }

            pinWait = 0f;
            RefreshPins(player, TrackingSkill.Range(player));
            UpdateLegend(trackedTypes.Count > 0);
        }

        private static void StopTracking()
        {
            trackingXpWait = 0f;
            if (trackedPins.Count > 0)
            {
                ClearPins();
            }

            trackedTypes.Clear();
            typeColors.Clear();
            UpdateLegend(false);
        }

        private static void TrainTracking(Player player)
        {
            trackingXpWait += Time.deltaTime;
            while (trackingXpWait >= TrackingSkill.ExperienceInterval)
            {
                trackingXpWait -= TrackingSkill.ExperienceInterval;
                TrackingSkill.GrantTick(player);
            }
        }

        private static bool KnowsTrack(Player player)
        {
            return SkillMath.Best(player, "track") != null;
        }

        private static bool SeesMist(Player player)
        {
            // Track's mist sight stays on once Track is learned, as it was while Track was a passive.
            if (SkillMath.Stat(player, "mist") >= 1f || KnowsTrack(player))
            {
                return true;
            }

            if (GameRefs.Players == null)
            {
                return false;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player bard = GameRefs.Players[i];
                if (bard == null || Vector3.Distance(bard.transform.position, player.transform.position) > 20f)
                {
                    continue;
                }

                if (SkillCast.AnySong(bard, "mist"))
                {
                    return true;
                }
            }

            return false;
        }

        private static void EnsureDemister(Player player)
        {
            long owner = player.GetPlayerID();
            if (demister != null && demisterOwner == owner)
            {
                return;
            }

            // Stripping the wisp's net view can destroy the object. Do not spawn that prefab again.
            if (demister == null && demisterOwner == owner)
            {
                demisterFailed = true;
            }

            if (demisterFailed)
            {
                if (demister == null || demisterOwner != owner)
                {
                    if (demister != null)
                    {
                        Object.Destroy(demister);
                    }

                    demisterOwner = owner;
                    AttachLight(player);
                }

                return;
            }

            ClearDemister();
            demisterOwner = owner;
            GameObject prefab = FindDemister();
            if (prefab != null)
            {
                try
                {
                    demister = Object.Instantiate(prefab, player.transform);
                    demister.transform.localPosition = Vector3.up * 0.6f;
                    ZNetView view = demister.GetComponent<ZNetView>();
                    if (view != null)
                    {
                        Object.Destroy(view);
                    }

                    ZSyncTransform sync = demister.GetComponent<ZSyncTransform>();
                    if (sync != null)
                    {
                        Object.Destroy(sync);
                    }

                    return;
                }
                catch (System.Exception)
                {
                    demisterFailed = true;
                    if (demister != null)
                    {
                        Object.Destroy(demister);
                        demister = null;
                    }
                }
            }

            AttachLight(player);
        }

        private static void AttachLight(Player player)
        {
            demister = new GameObject("vc-demister");
            demister.transform.SetParent(player.transform, false);
            demister.transform.localPosition = Vector3.up * 1.2f;
            Light light = demister.AddComponent<Light>();
            light.color = new Color(0.75f, 0.88f, 1f);
            light.range = 24f;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;
        }

        private static GameObject FindDemister()
        {
            if (ZNetScene.instance == null)
            {
                return null;
            }

            string[] names = { "demister", "Demister", "piece_demister" };
            for (int i = 0; i < names.Length; i++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(names[i]);
                if (prefab != null)
                {
                    return prefab;
                }
            }

            return null;
        }

        private static void ClearDemister()
        {
            if (demister != null)
            {
                Object.Destroy(demister);
                demister = null;
            }

            demisterOwner = 0;
        }

        private static void RefreshPins(Player player, float range)
        {
            ClearPins();
            trackedTypes.Clear();
            Minimap map = Minimap.instance;
            if (map == null)
            {
                return;
            }

            pinMap = map;
            List<Character> near = new List<Character>();
            List<string> kinds = new List<string>();
            Character.GetCharactersInRange(player.transform.position, range, near);
            for (int i = 0; i < near.Count; i++)
            {
                Character creature = near[i];
                if (!IsWildAnimal(creature))
                {
                    continue;
                }

                kinds.Add(CreatureType(creature));
            }

            AssignColors(kinds);
            int drawn = 0;
            for (int i = 0; i < near.Count; i++)
            {
                Character creature = near[i];
                if (!IsWildAnimal(creature))
                {
                    continue;
                }

                string kind = kinds[drawn];
                drawn++;
                int colorSlot = typeColors[kind];
                bool selected = trailTarget != null && creature == trailTarget;
                Sprite dot = selected ? SelectedPinDotSprite(colorSlot) : PinDotSprite(colorSlot);
                Minimap.PinData pin = map.AddPin(creature.transform.position, Minimap.PinType.Ping, string.Empty, false, false, 0L, default(PlatformUserID));
                if (pin != null)
                {
                    if (dot != null)
                    {
                        pin.m_icon = dot;
                    }

                    pin.m_animate = false;
                    pin.m_doubleSize = false;
                    TrackedPin entry = new TrackedPin();
                    entry.Pin = pin;
                    entry.Creature = creature;
                    entry.Kind = kind;
                    entry.ColorSlot = colorSlot;
                    trackedPins.Add(entry);
                }

                if (!trackedTypes.Contains(kind))
                {
                    trackedTypes.Add(kind);
                }
            }

            trackedTypes.Sort(System.StringComparer.OrdinalIgnoreCase);
        }

        private static bool TrySelectTrackedPin(Minimap map)
        {
            if (map == null || map.m_mode != Minimap.MapMode.Large || trackedPins.Count == 0)
            {
                return false;
            }

            Player player = Player.m_localPlayer;
            if (player == null || player.IsDead() || !Statuses.Has(player, SkillCast.TrackStatus))
            {
                return false;
            }

            Vector2 pointer = ZInput.pointerPosition;
            int bestIndex = -1;
            float closest = float.MaxValue;
            for (int i = 0; i < trackedPins.Count; i++)
            {
                TrackedPin entry = trackedPins[i];
                if (entry.Creature == null || entry.Creature.IsDead() || entry.Pin == null)
                {
                    continue;
                }

                RectTransform mark = entry.Pin.m_uiElement;
                if (mark == null || !mark.gameObject.activeInHierarchy)
                {
                    continue;
                }

                float radius = TrackClickRadius * Mathf.Max(0.75f, mark.lossyScale.x);
                float distance = Vector2.Distance(pointer, RectTransformUtility.WorldToScreenPoint(null, mark.position));
                if (distance < closest && distance <= radius)
                {
                    closest = distance;
                    bestIndex = i;
                }
            }

            if (bestIndex < 0)
            {
                return false;
            }

            TrackedPin chosen = trackedPins[bestIndex];
            trailTarget = chosen.Creature;
            trailTargetName = chosen.Kind;
            trailExpiresAt = Time.time + TrailDurationSeconds;
            pickedFrame = Time.frameCount;

            // Immediately highlight the newly selected dot and unhighlight any previously selected dot.
            for (int i = 0; i < trackedPins.Count; i++)
            {
                TrackedPin entry = trackedPins[i];
                if (entry.Pin == null)
                {
                    continue;
                }

                bool isSelected = entry.Creature == trailTarget;
                Sprite sprite = isSelected ? SelectedPinDotSprite(entry.ColorSlot) : PinDotSprite(entry.ColorSlot);
                entry.Pin.m_icon = sprite;
                if (entry.Pin.m_iconElement != null)
                {
                    entry.Pin.m_iconElement.sprite = sprite;
                }
            }

            player.Message(MessageHud.MessageType.TopLeft, "Tracking " + trailTargetName);
            SeedTrail(player);
            return true;
        }

        private static void TickTrail(Player player)
        {
            if (trailTarget == null)
            {
                if (trailRoot != null || trailPrints.Count > 0 || trailSeeded)
                {
                    ClearTrail();
                }

                return;
            }

            if (trailTarget.IsDead() || Time.time >= trailExpiresAt)
            {
                ClearTrail();
                return;
            }

            Vector3 toTarget = trailTarget.transform.position - player.transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude <= TrailArriveDistance * TrailArriveDistance)
            {
                ClearTrail();
                return;
            }

            if (!trailSeeded)
            {
                SeedTrail(player);
                return;
            }

            // Existing prints never move: only drop prints the player has walked past and add prints where the animal has gone.
            PruneTrailHead(player);
            ExtendTrailTail();
        }

        /// <summary>
        /// Clears any previous paw prints and lays a new stationary trail from just ahead of the player to the selected animal.
        /// </summary>
        /// <param name="player">The local player who picked the animal on the large map.</param>
        private static void SeedTrail(Player player)
        {
            RecycleAllPrints();
            trailSeeded = false;
            trailNextStride = 0;
            UpdateTrailPrintStyle();
            if (player == null || trailTarget == null || trailTarget.IsDead())
            {
                ClearTrail();
                return;
            }

            Vector3 origin = player.transform.position;
            Vector3 dest = trailTarget.transform.position;
            Vector3 flat = dest - origin;
            flat.y = 0f;
            float totalDist = flat.magnitude;
            if (totalDist <= TrailArriveDistance)
            {
                ClearTrail();
                return;
            }

            EnsureTrailPool();
            if (trailRoot == null || trailPrints.Count == 0)
            {
                return;
            }

            Vector3 dir = flat / totalDist;
            float maxDist = Mathf.Max(0f, totalDist - TrailTargetStopBuffer);
            trailLastAnchor = origin;
            for (float along = TrailStartOffset; along <= maxDist && trailOrder.Count < TrailMaxPrints; along += TrailStepDistance)
            {
                Vector3 anchor = origin + (dir * along);
                PlacePrint(anchor, dir);
                trailLastAnchor = anchor;
            }

            trailSeeded = true;
        }

        /// <summary>
        /// Places one pooled paw print at a fixed world position and appends it to the tail of the trail.
        /// </summary>
        /// <param name="anchor">The centerline world position of the print. The visible print is offset sideways from it for the stride.</param>
        /// <param name="dir">The horizontal direction of travel at this print, used to face the print and offset the stride.</param>
        private static void PlacePrint(Vector3 anchor, Vector3 dir)
        {
            if (trailFree.Count == 0)
            {
                if (trailOrder.Count == 0)
                {
                    return;
                }

                // A very long chase filled the pool: recycle the oldest print at the head.
                RemoveHeadPrint();
            }

            int slot = trailFree.Pop();
            GameObject print = trailPrints[slot];
            if (print == null)
            {
                return;
            }

            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = Vector3.forward;
            }
            else
            {
                dir.Normalize();
            }

            float side = (trailNextStride % 2 == 0 ? -1f : 1f) * TrailLateralOffset;
            trailNextStride++;
            Vector3 right = new Vector3(dir.z, 0f, -dir.x);
            Vector3 pos = anchor + (right * side);
            pos.y = anchor.y;
            Vector3 normal = Vector3.up;
            if (ZoneSystem.instance != null)
            {
                Heightmap.Biome biome;
                Heightmap.BiomeArea biomeArea;
                Heightmap hmap;
                ZoneSystem.instance.GetGroundData(ref pos, out normal, out biome, out biomeArea, out hmap);
                if (normal.sqrMagnitude < 0.01f)
                {
                    normal = Vector3.up;
                }
                else
                {
                    normal.Normalize();
                }
            }

            Vector3 tangentFwd = Vector3.ProjectOnPlane(dir, normal);
            if (tangentFwd.sqrMagnitude < 0.001f)
            {
                tangentFwd = dir;
            }
            else
            {
                tangentFwd.Normalize();
            }

            print.transform.position = pos + (normal * TrailGroundLift);
            print.transform.rotation = Quaternion.LookRotation(tangentFwd, normal);
            print.transform.localScale = new Vector3(trailPrintSize, 1f, trailPrintSize);

            if (pawPrintProps == null)
            {
                pawPrintProps = new MaterialPropertyBlock();
            }

            MeshRenderer mr = trailRenderers[slot];
            if (mr != null)
            {
                pawPrintProps.SetColor("_Color", Color.white);
                pawPrintProps.SetTexture("_MainTex", PrintTexture(trailPrintKey));
                mr.SetPropertyBlock(pawPrintProps);
            }

            if (!print.activeSelf)
            {
                print.SetActive(true);
            }

            trailOrder.Add(slot);
            trailAnchors.Add(anchor);
        }

        /// <summary>
        /// Removes prints from the head of the trail that the player has reached or walked past, leaving every print ahead untouched.
        /// </summary>
        /// <param name="player">The local player following the trail.</param>
        private static void PruneTrailHead(Player player)
        {
            Vector3 playerPos = player.transform.position;
            int guard = TrailMaxPrints + 1;
            while (trailOrder.Count > 0 && guard-- > 0)
            {
                Vector3 head = trailAnchors[0];
                Vector3 toHead = head - playerPos;
                toHead.y = 0f;
                bool reached = toHead.sqrMagnitude <= TrailReachDistance * TrailReachDistance;
                bool passed = false;
                if (!reached)
                {
                    Vector3 next;
                    Vector3 from;
                    if (trailOrder.Count > 1)
                    {
                        from = head;
                        next = trailAnchors[1];
                    }
                    else if (trailTarget != null)
                    {
                        from = head;
                        next = trailTarget.transform.position;
                    }
                    else
                    {
                        from = head;
                        next = head;
                    }

                    Vector3 seg = next - from;
                    seg.y = 0f;
                    if (seg.sqrMagnitude > 0.0001f)
                    {
                        Vector3 rel = playerPos - from;
                        rel.y = 0f;
                        float along = Vector3.Dot(rel, seg) / seg.magnitude;
                        if (along > 0f)
                        {
                            Vector3 lateral = rel - (seg.normalized * along);
                            passed = lateral.magnitude <= TrailPassLateralDistance;
                        }
                    }
                }

                if (!reached && !passed)
                {
                    break;
                }

                RemoveHeadPrint();
            }
        }

        private static void RemoveHeadPrint()
        {
            if (trailOrder.Count == 0)
            {
                return;
            }

            int slot = trailOrder[0];
            trailOrder.RemoveAt(0);
            trailAnchors.RemoveAt(0);
            if (slot < trailPrints.Count && trailPrints[slot] != null && trailPrints[slot].activeSelf)
            {
                trailPrints[slot].SetActive(false);
            }

            trailFree.Push(slot);
        }

        private static void ExtendTrailTail()
        {
            if (trailTarget == null)
            {
                return;
            }

            Vector3 dest = trailTarget.transform.position;
            int guard = TrailMaxPrints * 2;
            while (guard-- > 0)
            {
                Vector3 flat = dest - trailLastAnchor;
                flat.y = 0f;
                float dist = flat.magnitude;
                if (dist < TrailStepDistance)
                {
                    return;
                }

                Vector3 dir = flat / dist;
                Vector3 anchor = trailLastAnchor + (dir * TrailStepDistance);
                anchor.y = dest.y;
                PlacePrint(anchor, dir);
                trailLastAnchor = anchor;
            }
        }

        private static void RecycleAllPrints()
        {
            trailOrder.Clear();
            trailAnchors.Clear();
            trailFree.Clear();
            for (int i = trailPrints.Count - 1; i >= 0; i--)
            {
                if (trailPrints[i] != null && trailPrints[i].activeSelf)
                {
                    trailPrints[i].SetActive(false);
                }

                trailFree.Push(i);
            }
        }

        private static void EnsureTrailPool()
        {
            if (trailRoot != null && trailPrints.Count == TrailMaxPrints)
            {
                return;
            }

            DestroyTrailObjects();
            Material mat = PawPrintMaterial();
            Mesh mesh = PawPrintMesh();
            if (mat == null || mesh == null)
            {
                return;
            }

            trailRoot = new GameObject("ValheimClassesTrackTrail");
            for (int i = 0; i < TrailMaxPrints; i++)
            {
                GameObject go = new GameObject("PawPrint_" + i);
                go.transform.SetParent(trailRoot.transform, false);
                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                trailPrints.Add(go);
                trailRenderers.Add(mr);
            }

            RecycleAllPrints();
        }

        private static void ClearTrail()
        {
            trailTarget = null;
            trailTargetName = null;
            trailExpiresAt = 0f;
            trailSeeded = false;
            trailNextStride = 0;
            trailLastAnchor = Vector3.zero;
            DestroyTrailObjects();

            // Unhighlight any pin that was marked as selected while Track is still open.
            for (int i = 0; i < trackedPins.Count; i++)
            {
                TrackedPin entry = trackedPins[i];
                if (entry.Pin == null)
                {
                    continue;
                }

                Sprite sprite = PinDotSprite(entry.ColorSlot);
                entry.Pin.m_icon = sprite;
                if (entry.Pin.m_iconElement != null)
                {
                    entry.Pin.m_iconElement.sprite = sprite;
                }
            }
        }

        private static void DestroyTrailObjects()
        {
            if (trailRoot != null)
            {
                Object.Destroy(trailRoot);
                trailRoot = null;
            }

            trailPrints.Clear();
            trailRenderers.Clear();
            trailOrder.Clear();
            trailAnchors.Clear();
            trailFree.Clear();
        }

        private static Mesh PawPrintMesh()
        {
            if (pawPrintMesh != null)
            {
                return pawPrintMesh;
            }

            Mesh mesh = new Mesh();
            mesh.name = "vc-track-paw-quad";
            mesh.vertices = new Vector3[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f, -0.5f)
            };
            mesh.normals = new Vector3[]
            {
                Vector3.up,
                Vector3.up,
                Vector3.up,
                Vector3.up
            };
            mesh.uv = new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f)
            };
            mesh.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            pawPrintMesh = mesh;
            return pawPrintMesh;
        }

        private static Material PawPrintMaterial()
        {
            if (pawPrintMaterial != null)
            {
                return pawPrintMaterial;
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Particles/Standard Unlit");
            }

            if (shader == null)
            {
                shader = Shader.Find("Custom/Piece");
            }

            if (shader == null)
            {
                return null;
            }

            Material mat = new Material(shader);
            mat.name = "vc-track-paw-mat";
            mat.mainTexture = PrintTexture("wolf");
            mat.color = Color.white;
            pawPrintMaterial = mat;
            return pawPrintMaterial;
        }

        private const int PrintTextureSize = 128;

        private enum PrintShape
        {
            Deer,
            Moose,
            Boar,
            Lox,
            Neck,
            Wolf,
            Bear,
            Hen,
            Hare,
            Asksvin,
            Seal,
            Slither,
            Bat
        }

        private static readonly Dictionary<string, Texture2D> printTextures = new Dictionary<string, Texture2D>(System.StringComparer.Ordinal);
        private static string trailPrintKey = "wolf";
        private static float trailPrintSize = 0.55f;

        /// <summary>
        /// Chooses the muddy footprint shape and world size for the animal the trail currently follows, from its prefab name.
        /// </summary>
        private static void UpdateTrailPrintStyle()
        {
            string prefab = trailTarget != null ? Utils.GetPrefabName(trailTarget.gameObject) : string.Empty;
            switch (prefab)
            {
                case "Deer":
                case "Deer_White":
                    trailPrintKey = "deer"; trailPrintSize = 0.50f; break;
                case "Moose":
                    trailPrintKey = "moose"; trailPrintSize = 0.75f; break;
                case "Moose_calf":
                    trailPrintKey = "moose"; trailPrintSize = 0.50f; break;
                case "Boar":
                    trailPrintKey = "boar"; trailPrintSize = 0.50f; break;
                case "Boar_piggy":
                    trailPrintKey = "boar"; trailPrintSize = 0.36f; break;
                case "Lox":
                    trailPrintKey = "lox"; trailPrintSize = 0.95f; break;
                case "Lox_Calf":
                    trailPrintKey = "lox"; trailPrintSize = 0.62f; break;
                case "Neck":
                    trailPrintKey = "neck"; trailPrintSize = 0.48f; break;
                case "Wolf":
                    trailPrintKey = "wolf"; trailPrintSize = 0.55f; break;
                case "Wolf_cub":
                    trailPrintKey = "wolf"; trailPrintSize = 0.38f; break;
                case "Bjorn":
                case "Bjorn_sleeping":
                    trailPrintKey = "bear"; trailPrintSize = 0.80f; break;
                case "Hen":
                    trailPrintKey = "hen"; trailPrintSize = 0.42f; break;
                case "Chicken":
                    trailPrintKey = "hen"; trailPrintSize = 0.30f; break;
                case "Hare":
                    trailPrintKey = "hare"; trailPrintSize = 0.45f; break;
                case "Asksvin":
                    trailPrintKey = "asksvin"; trailPrintSize = 0.72f; break;
                case "Asksvin_hatchling":
                    trailPrintKey = "asksvin"; trailPrintSize = 0.45f; break;
                case "Seal":
                    trailPrintKey = "seal"; trailPrintSize = 0.68f; break;
                case "Seal_Pup":
                    trailPrintKey = "seal"; trailPrintSize = 0.45f; break;
                case "Leech":
                case "Leech_cave":
                    trailPrintKey = "slither"; trailPrintSize = 0.60f; break;
                case "Serpent":
                    trailPrintKey = "slither"; trailPrintSize = 0.90f; break;
                case "Bat":
                case "Bat_Swamp":
                    trailPrintKey = "bat"; trailPrintSize = 0.40f; break;
                default:
                    // Other wild animals (AnimalsVeg species without a dedicated shape) leave a generic paw.
                    trailPrintKey = "wolf"; trailPrintSize = 0.50f; break;
            }
        }

        private static PrintShape PrintShapeFor(string key)
        {
            switch (key)
            {
                case "deer": return PrintShape.Deer;
                case "moose": return PrintShape.Moose;
                case "boar": return PrintShape.Boar;
                case "lox": return PrintShape.Lox;
                case "neck": return PrintShape.Neck;
                case "bear": return PrintShape.Bear;
                case "hen": return PrintShape.Hen;
                case "hare": return PrintShape.Hare;
                case "asksvin": return PrintShape.Asksvin;
                case "seal": return PrintShape.Seal;
                case "slither": return PrintShape.Slither;
                case "bat": return PrintShape.Bat;
                default: return PrintShape.Wolf;
            }
        }

        /// <summary>
        /// Returns the cached muddy footprint texture for a footprint shape key, drawing it the first time it is needed.
        /// </summary>
        /// <param name="key">The footprint shape key chosen for the tracked animal.</param>
        /// <returns>A 128x128 brown muddy footprint texture.</returns>
        private static Texture2D PrintTexture(string key)
        {
            Texture2D cached;
            if (printTextures.TryGetValue(key, out cached) && cached != null)
            {
                return cached;
            }

            PrintShape shape = PrintShapeFor(key);
            int size = PrintTextureSize;
            float px = 1f / size;
            float[] dist = new float[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) * px;
                    // Texture row 0 is the bottom, which is the back of the print; the toes point toward +V (forward).
                    float v = (y + 0.5f) * px;
                    dist[(y * size) + x] = ShapeDistance(shape, u, v);
                }
            }

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "vc-track-print-" + key;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            Color deep = new Color(0x3B / 255f, 0x24 / 255f, 0x14 / 255f, 1f);
            Color light = new Color(0x6E / 255f, 0x46 / 255f, 0x26 / 255f, 1f);
            Color rim = new Color(0x4A / 255f, 0x2D / 255f, 0x18 / 255f, 1f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = dist[(y * size) + x];
                    float noise = SmoothNoise(x, y, size);
                    float mottle = 0.88f + (0.24f * noise);
                    Color c;
                    float alpha;
                    if (d > 0f)
                    {
                        // Soft damp-mud halo pressed around the print, fading outward.
                        float halo = Mathf.Pow(Mathf.Clamp01(1f - (d / 0.055f)), 1.6f);
                        c = rim;
                        alpha = 0.50f * halo;
                    }
                    else
                    {
                        // Deeper, wetter mud toward the middle of each impression.
                        float depth = Mathf.Clamp01(-d / 0.06f);
                        c = Color.Lerp(light, deep, depth);
                        float inside = Mathf.Clamp01(0.5f - (d / px));
                        alpha = (0.86f + (0.06f * depth)) * inside;
                    }

                    c = new Color(Mathf.Clamp01(c.r * mottle), Mathf.Clamp01(c.g * mottle), Mathf.Clamp01(c.b * mottle), Mathf.Clamp01(alpha));
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply(false, true);
            printTextures[key] = tex;
            return tex;
        }

        private static float SmoothNoise(int x, int y, int size)
        {
            float sum = 0f;
            float weight = 0f;
            for (int oy = -2; oy <= 2; oy++)
            {
                for (int ox = -2; ox <= 2; ox++)
                {
                    int sx = Mathf.Clamp(x + ox, 0, size - 1);
                    int sy = Mathf.Clamp(y + oy, 0, size - 1);
                    float w = 1f / (1f + Mathf.Abs(ox) + Mathf.Abs(oy));
                    sum += HashNoise(sx, sy) * w;
                    weight += w;
                }
            }

            return weight > 0f ? sum / weight : 0.5f;
        }

        private static float HashNoise(int x, int y)
        {
            unchecked
            {
                int n = (x * 374761393) + (y * 668265263);
                n = (n ^ (n >> 13)) * 1274126177;
                n ^= n >> 16;
                return (n & 0x7fffffff) / 2147483647f;
            }
        }

        private static float ShapeDistance(PrintShape shape, float x, float y)
        {
            switch (shape)
            {
                case PrintShape.Deer:
                    return Mathf.Min(HoofHalf(x, y, -1f, 0.025f, 0.13f, 0.16f, 0.90f, 0.05f), HoofHalf(x, y, 1f, 0.025f, 0.13f, 0.16f, 0.90f, 0.05f));
                case PrintShape.Moose:
                {
                    float h = Mathf.Min(HoofHalf(x, y, -1f, 0.03f, 0.19f, 0.24f, 0.90f, 0.06f), HoofHalf(x, y, 1f, 0.03f, 0.19f, 0.24f, 0.90f, 0.06f));
                    h = Mathf.Min(h, EllipseD(x, y, 0.20f, 0.14f, 0.055f, 0.065f, 0f));
                    return Mathf.Min(h, EllipseD(x, y, 0.80f, 0.14f, 0.055f, 0.065f, 0f));
                }
                case PrintShape.Boar:
                {
                    float d = EllipseD(x, y, 0.40f, 0.56f, 0.095f, 0.22f, -10f);
                    d = Mathf.Min(d, EllipseD(x, y, 0.60f, 0.56f, 0.095f, 0.22f, 10f));
                    d = Mathf.Min(d, EllipseD(x, y, 0.25f, 0.20f, 0.055f, 0.06f, 0f));
                    return Mathf.Min(d, EllipseD(x, y, 0.75f, 0.20f, 0.055f, 0.06f, 0f));
                }
                case PrintShape.Lox:
                {
                    float d = EllipseD(x, y, 0.50f, 0.40f, 0.34f, 0.28f, 0f);
                    d = Mathf.Min(d, EllipseD(x, y, 0.50f, 0.74f, 0.12f, 0.13f, 0f));
                    d = Mathf.Min(d, EllipseD(x, y, 0.25f, 0.66f, 0.11f, 0.12f, -25f));
                    return Mathf.Min(d, EllipseD(x, y, 0.75f, 0.66f, 0.11f, 0.12f, 25f));
                }
                case PrintShape.Neck:
                {
                    float d = EllipseD(x, y, 0.50f, 0.26f, 0.09f, 0.08f, 0f);
                    d = Mathf.Min(d, PolyD(x, y, new float[] { 0.50f, 0.30f, 0.26f, 0.50f, 0.38f, 0.58f, 0.50f, 0.60f, 0.62f, 0.58f, 0.74f, 0.50f }));
                    float[] angles = { -50f, -18f, 18f, 50f };
                    float[] lengths = { 0.30f, 0.40f, 0.40f, 0.30f };
                    for (int i = 0; i < angles.Length; i++)
                    {
                        float a = angles[i] * Mathf.Deg2Rad;
                        d = Mathf.Min(d, CapsuleD(x, y, 0.50f, 0.30f, 0.50f + (Mathf.Sin(a) * lengths[i]), 0.30f + (Mathf.Cos(a) * lengths[i]), 0.045f, 0.025f));
                    }

                    return d;
                }
                case PrintShape.Bear:
                {
                    float d = EllipseD(x, y, 0.50f, 0.36f, 0.32f, 0.20f, 0f);
                    float[] xs = { -0.32f, -0.17f, 0f, 0.17f, 0.32f };
                    float[] ys = { 0.56f, 0.64f, 0.67f, 0.64f, 0.56f };
                    for (int i = 0; i < xs.Length; i++)
                    {
                        d = Mathf.Min(d, EllipseD(x, y, 0.50f + xs[i], ys[i], 0.06f, 0.07f, 0f));
                        d = Mathf.Min(d, CapsuleD(x, y, 0.50f + xs[i], ys[i] + 0.06f, 0.50f + (xs[i] * 1.12f), ys[i] + 0.17f, 0.02f, 0.006f));
                    }

                    return d;
                }
                case PrintShape.Hen:
                {
                    float d = CapsuleD(x, y, 0.50f, 0.36f, 0.50f, 0.86f, 0.035f, 0.012f);
                    d = Mathf.Min(d, CapsuleD(x, y, 0.50f, 0.36f, 0.20f, 0.70f, 0.032f, 0.012f));
                    d = Mathf.Min(d, CapsuleD(x, y, 0.50f, 0.36f, 0.80f, 0.70f, 0.032f, 0.012f));
                    return Mathf.Min(d, CapsuleD(x, y, 0.50f, 0.36f, 0.50f, 0.12f, 0.03f, 0.012f));
                }
                case PrintShape.Hare:
                    return Mathf.Min(EllipseD(x, y, 0.50f, 0.62f, 0.085f, 0.28f, 0f), EllipseD(x, y, 0.50f, 0.20f, 0.10f, 0.09f, 0f));
                case PrintShape.Asksvin:
                {
                    float d = EllipseD(x, y, 0.50f, 0.26f, 0.13f, 0.11f, 0f);
                    d = Mathf.Min(d, CapsuleD(x, y, 0.50f, 0.30f, 0.50f, 0.78f, 0.075f, 0.05f));
                    d = Mathf.Min(d, CapsuleD(x, y, 0.50f, 0.32f, 0.20f, 0.66f, 0.075f, 0.05f));
                    d = Mathf.Min(d, CapsuleD(x, y, 0.50f, 0.32f, 0.80f, 0.66f, 0.075f, 0.05f));
                    d = Mathf.Min(d, PolyD(x, y, new float[] { 0.47f, 0.80f, 0.53f, 0.80f, 0.50f, 0.92f }));
                    d = Mathf.Min(d, PolyD(x, y, new float[] { 0.17f, 0.66f, 0.23f, 0.70f, 0.10f, 0.78f }));
                    return Mathf.Min(d, PolyD(x, y, new float[] { 0.83f, 0.66f, 0.77f, 0.70f, 0.90f, 0.78f }));
                }
                case PrintShape.Seal:
                {
                    float body = EllipseD(x, y, 0.50f, 0.50f, 0.22f, 0.40f, 0f);
                    float d = body;
                    for (int i = 0; i < 4; i++)
                    {
                        float yy = 0.32f + (0.14f * i);
                        float ridge = Mathf.Abs(y - (yy + (0.10f * (x - 0.5f)))) - 0.012f;
                        d = Mathf.Max(d, -ridge);
                    }

                    float rails = Mathf.Max(body, -EllipseD(x, y, 0.50f, 0.50f, 0.17f, 0.40f, 0f));
                    d = Mathf.Min(d, rails);
                    float[] dxs = { -0.12f, -0.04f, 0.04f, 0.12f };
                    for (int i = 0; i < dxs.Length; i++)
                    {
                        d = Mathf.Min(d, CapsuleD(x, y, 0.50f + dxs[i], 0.86f, 0.50f + (dxs[i] * 1.1f), 0.95f, 0.015f, 0.005f));
                    }

                    return d;
                }
                case PrintShape.Slither:
                {
                    float d = float.MaxValue;
                    float prevX = 0f;
                    float prevY = 0f;
                    for (int i = 0; i < 24; i++)
                    {
                        float t = i / 23f;
                        float yy = 0.08f + (0.84f * t);
                        float xx = 0.50f + (0.16f * Mathf.Sin(t * 2f * Mathf.PI * 1.5f));
                        if (i > 0)
                        {
                            d = Mathf.Min(d, CapsuleD(x, y, prevX, prevY, xx, yy, 0.075f, 0.075f));
                        }

                        prevX = xx;
                        prevY = yy;
                    }

                    return d;
                }
                case PrintShape.Bat:
                {
                    float d = EllipseD(x, y, 0.42f, 0.45f, 0.07f, 0.06f, 0f);
                    d = Mathf.Min(d, EllipseD(x, y, 0.66f, 0.62f, 0.035f, 0.05f, 0f));
                    d = Mathf.Min(d, EllipseD(x, y, 0.30f, 0.25f, 0.03f, 0.04f, 0f));
                    float[] dxs = { -0.08f, -0.02f, 0.05f, 0.10f };
                    float[] dys = { 0.10f, 0.13f, 0.12f, 0.07f };
                    for (int i = 0; i < dxs.Length; i++)
                    {
                        d = Mathf.Min(d, CapsuleD(x, y, 0.42f, 0.47f, 0.42f + dxs[i], 0.47f + dys[i], 0.015f, 0.006f));
                    }

                    return d;
                }
                default:
                {
                    // Wolf and wolf cub: elongated four-toe canine paw with claw marks and a triangular heel pad.
                    float d = PolyD(x, y, new float[] { 0.50f, 0.50f, 0.66f, 0.40f, 0.60f, 0.20f, 0.40f, 0.20f, 0.34f, 0.40f });
                    d = Mathf.Min(d, EllipseD(x, y, 0.25f, 0.58f, 0.065f, 0.085f, -20f));
                    d = Mathf.Min(d, EllipseD(x, y, 0.41f, 0.70f, 0.065f, 0.09f, 0f));
                    d = Mathf.Min(d, EllipseD(x, y, 0.59f, 0.70f, 0.065f, 0.09f, 0f));
                    d = Mathf.Min(d, EllipseD(x, y, 0.75f, 0.58f, 0.065f, 0.085f, 20f));
                    d = Mathf.Min(d, EllipseD(x, y, 0.22f, 0.70f, 0.018f, 0.035f, -20f));
                    d = Mathf.Min(d, EllipseD(x, y, 0.40f, 0.83f, 0.018f, 0.035f, 0f));
                    d = Mathf.Min(d, EllipseD(x, y, 0.60f, 0.83f, 0.018f, 0.035f, 0f));
                    return Mathf.Min(d, EllipseD(x, y, 0.78f, 0.70f, 0.018f, 0.035f, 20f));
                }
            }
        }

        /// <summary>
        /// Signed distance to one half of a split cloven hoof: a crescent that is rounded at the rear and narrows to a sharp front tip.
        /// </summary>
        /// <param name="x">Horizontal texture coordinate, 0 to 1.</param>
        /// <param name="y">Vertical texture coordinate, 0 at the back of the print and 1 at the front.</param>
        /// <param name="side">-1 for the left half, 1 for the right half.</param>
        /// <param name="inner">Gap from the center line to the inner edge of this half.</param>
        /// <param name="ow">Width of this half at its widest.</param>
        /// <param name="y0">Rear of the hoof.</param>
        /// <param name="y1">Front tip of the hoof.</param>
        /// <param name="spread">How far the front tip leans outward.</param>
        /// <returns>Negative inside the hoof half, positive outside.</returns>
        private static float HoofHalf(float x, float y, float side, float inner, float ow, float y0, float y1, float spread)
        {
            float px = side * (x - 0.5f);
            float t = Mathf.Clamp01((y - y0) / (y1 - y0));
            float outer = inner + (ow * (0.55f + (0.45f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((t * 0.9f) + 0.05f)))));
            outer *= 1f - (0.75f * Mathf.Pow(Mathf.Clamp01((t - 0.55f) / 0.45f), 1.3f));
            float shift = spread * t * t;
            float dOut = (px - shift) - outer;
            float inn = inner + (spread * t * t * 0.6f);
            float dIn = inn - px;
            float cxr = inner + (ow * 0.5f);
            float rr = ow * 0.62f;
            float dBack = y < y0 + rr ? Mathf.Sqrt(((px - shift - cxr) * (px - shift - cxr)) + ((y - (y0 + rr)) * (y - (y0 + rr)))) - (rr * 1.05f) : -1f;
            return Mathf.Max(Mathf.Max(dOut, dIn), dBack);
        }

        private static float EllipseD(float x, float y, float cx, float cy, float rx, float ry, float ang)
        {
            float a = ang * Mathf.Deg2Rad;
            float dx = x - cx;
            float dy = y - cy;
            float u = (dx * Mathf.Cos(a)) + (dy * Mathf.Sin(a));
            float v = (-dx * Mathf.Sin(a)) + (dy * Mathf.Cos(a));
            return ((Mathf.Sqrt(((u / rx) * (u / rx)) + ((v / ry) * (v / ry)))) - 1f) * Mathf.Min(rx, ry);
        }

        private static float CapsuleD(float x, float y, float x0, float y0, float x1, float y1, float r0, float r1)
        {
            float dx = x1 - x0;
            float dy = y1 - y0;
            float l2 = (dx * dx) + (dy * dy);
            float t = l2 > 0f ? Mathf.Clamp01((((x - x0) * dx) + ((y - y0) * dy)) / l2) : 0f;
            float d = Mathf.Sqrt(((x - (x0 + (t * dx))) * (x - (x0 + (t * dx)))) + ((y - (y0 + (t * dy))) * (y - (y0 + (t * dy)))));
            return d - (r0 + ((r1 - r0) * t));
        }

        private static float PolyD(float x, float y, float[] pts)
        {
            int n = pts.Length / 2;
            float area = 0f;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                area += (pts[i * 2] * pts[(j * 2) + 1]) - (pts[j * 2] * pts[(i * 2) + 1]);
            }

            float s = area > 0f ? 1f : -1f;
            bool inside = true;
            float dist = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float ax = pts[i * 2];
                float ay = pts[(i * 2) + 1];
                float ex = pts[j * 2] - ax;
                float ey = pts[(j * 2) + 1] - ay;
                float cross = (ex * (y - ay)) - (ey * (x - ax));
                if (s * cross < 0f)
                {
                    inside = false;
                }

                float l2 = (ex * ex) + (ey * ey);
                float t = l2 > 0f ? Mathf.Clamp01((((x - ax) * ex) + ((y - ay) * ey)) / l2) : 0f;
                float d = Mathf.Sqrt(((x - ax - (t * ex)) * (x - ax - (t * ex))) + ((y - ay - (t * ey)) * (y - ay - (t * ey))));
                dist = Mathf.Min(dist, d);
            }

            return inside ? -dist : dist;
        }

        // Wild animals whose faction is not AnimalsVeg. Valheim puts most animals in monster factions
        // (Boar, Neck, and Deer are ForestMonsters, Wolf is MountainMonsters, Lox is PlainsMonsters, and so on),
        // so the faction alone cannot tell animals apart from monsters.
        private static readonly HashSet<string> WildAnimalPrefabs = new HashSet<string>(System.StringComparer.Ordinal)
        {
            "Deer", "Deer_White",
            "Boar", "Boar_piggy",
            "Neck",
            "Hen", "Chicken",
            "Bjorn", "Bjorn_sleeping",
            "Leech", "Leech_cave",
            "Bat", "Bat_Swamp",
            "Wolf", "Wolf_cub",
            "Serpent",
            "Lox", "Lox_Calf",
            "Hare",
            "Asksvin", "Asksvin_hatchling",
            "Moose", "Moose_calf",
            "Seal", "Seal_Pup"
        };

        /// <summary>
        /// True when Track should show this creature: a living wild animal that is not a player, boss, tamed creature, or summoned pet.
        /// </summary>
        /// <param name="creature">The creature found in tracking range. Null is not a wild animal.</param>
        /// <returns>True when the creature is a wild animal Track should mark on the map.</returns>
        private static bool IsWildAnimal(Character creature)
        {
            if (creature == null || creature.IsDead() || creature is Player || creature.IsPlayer()
                || creature.IsBoss() || creature.IsTamed())
            {
                return false;
            }

            if (creature.GetComponent<PetMark>() != null || creature.GetComponentInParent<PetMark>() != null)
            {
                return false;
            }

            Character.Faction faction = creature.GetFaction();
            if (faction == Character.Faction.Players || faction == Character.Faction.PlayerSpawned)
            {
                return false;
            }

            if (faction == Character.Faction.AnimalsVeg)
            {
                return true;
            }

            string prefab = Utils.GetPrefabName(creature.gameObject);
            return WildAnimalPrefabs.Contains(prefab);
        }

        private static string CreatureType(Character creature)
        {
            string raw = creature.m_name;
            if (string.IsNullOrEmpty(raw))
            {
                return "Creature";
            }

            string name = Localization.instance != null ? Localization.instance.Localize(raw) : raw;
            name = (name ?? string.Empty).Trim();
            return name.Length == 0 ? "Creature" : name;
        }

        /// <summary>
        /// Gives each newly seen creature type the lowest palette index not yet used in this Track cast, in alphabetical order.
        /// Types keep their color for the rest of the cast even if they leave range, and the assignments reset when Track ends.
        /// </summary>
        /// <param name="kinds">Creature type name of each tracked creature.</param>
        private static void AssignColors(List<string> kinds)
        {
            List<string> fresh = new List<string>();
            for (int i = 0; i < kinds.Count; i++)
            {
                if (!typeColors.ContainsKey(kinds[i]) && !fresh.Contains(kinds[i]))
                {
                    fresh.Add(kinds[i]);
                }
            }

            fresh.Sort(System.StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < fresh.Count; i++)
            {
                bool[] used = new bool[TypePalette.Length];
                foreach (KeyValuePair<string, int> pair in typeColors)
                {
                    if (pair.Value >= 0 && pair.Value < used.Length)
                    {
                        used[pair.Value] = true;
                    }
                }

                int slot = 0;
                while (slot < used.Length && used[slot])
                {
                    slot++;
                }

                if (slot >= TypePalette.Length)
                {
                    slot = typeColors.Count % TypePalette.Length;
                }

                typeColors[fresh[i]] = slot;
            }
        }

        private static Sprite PinDotSprite(int slot)
        {
            Sprite sprite;
            if (pinDotSprites.TryGetValue(slot, out sprite) && sprite != null)
            {
                return sprite;
            }

            // Half-size dot inside a 32x32 canvas so Minimap.UpdatePins draws it at half diameter on both small and large maps.
            sprite = BuildDotSprite(32, 0.24f, 0.17f, TypePalette[slot], false);
            pinDotSprites[slot] = sprite;
            return sprite;
        }

        private static Sprite SelectedPinDotSprite(int slot)
        {
            Sprite sprite;
            if (selectedPinDotSprites.TryGetValue(slot, out sprite) && sprite != null)
            {
                return sprite;
            }

            sprite = BuildDotSprite(32, 0.30f, 0.21f, TypePalette[slot], true);
            selectedPinDotSprites[slot] = sprite;
            return sprite;
        }

        private static Sprite LegendDotSprite(int slot)
        {
            Sprite sprite;
            if (legendDotSprites.TryGetValue(slot, out sprite) && sprite != null)
            {
                return sprite;
            }

            sprite = BuildDotSprite(16, 0.46f, 0.34f, TypePalette[slot], false);
            legendDotSprites[slot] = sprite;
            return sprite;
        }

        private static Sprite BuildDotSprite(int size, float outerShare, float innerShare, Color fill, bool goldHalo)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            float center = (size - 1) * 0.5f;
            float outer = size * outerShare;
            float inner = size * innerShare;
            float haloOuter = size * 0.46f;
            // Dark fills (charcoal) get a light rim so the dot still reads against its dark outline.
            float luminance = (0.299f * fill.r) + (0.587f * fill.g) + (0.114f * fill.b);
            Color rim = luminance < 0.2f ? new Color(0.92f, 0.92f, 0.92f, 0.95f) : new Color(0.08f, 0.06f, 0.05f, 0.95f);
            Color halo = new Color(1.00f, 0.86f, 0.32f, 0.98f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt((dx * dx) + (dy * dy));
                    if (dist <= inner)
                    {
                        tex.SetPixel(x, y, fill);
                    }
                    else if (dist <= outer)
                    {
                        tex.SetPixel(x, y, rim);
                    }
                    else if (goldHalo && dist <= haloOuter)
                    {
                        tex.SetPixel(x, y, halo);
                    }
                    else if (goldHalo && dist <= haloOuter + 1f)
                    {
                        float alpha = halo.a * Mathf.Clamp01(haloOuter + 1f - dist);
                        tex.SetPixel(x, y, new Color(halo.r, halo.g, halo.b, alpha));
                    }
                    else if (!goldHalo && dist <= outer + 1f)
                    {
                        float alpha = rim.a * Mathf.Clamp01(outer + 1f - dist);
                        tex.SetPixel(x, y, new Color(rim.r, rim.g, rim.b, alpha));
                    }
                    else
                    {
                        tex.SetPixel(x, y, Color.clear);
                    }
                }
            }

            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static void UpdateLegend(bool show)
        {
            Minimap map = Minimap.instance;
            if (map == null || map.m_largeRoot == null)
            {
                legendRoot = null;
                legendMap = null;
                legendSignature = null;
                return;
            }

            if (legendRoot != null && legendMap != map)
            {
                Object.Destroy(legendRoot);
                legendRoot = null;
                legendSignature = null;
            }

            bool active = show && trackedTypes.Count > 0 && map.m_mode == Minimap.MapMode.Large;
            if (!active)
            {
                if (legendRoot != null && legendRoot.activeSelf)
                {
                    legendRoot.SetActive(false);
                }

                return;
            }

            string signature = LegendSignature();
            if (legendRoot == null || legendSignature != signature)
            {
                if (legendRoot != null)
                {
                    Object.Destroy(legendRoot);
                }

                legendMap = map;
                legendRoot = BuildLegend(map.m_largeRoot.transform);
                legendSignature = signature;
            }

            if (legendRoot != null && !legendRoot.activeSelf)
            {
                legendRoot.SetActive(true);
            }
        }

        private static string LegendSignature()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < trackedTypes.Count; i++)
            {
                int slot;
                typeColors.TryGetValue(trackedTypes[i], out slot);
                sb.Append(trackedTypes[i]).Append('=').Append(slot).Append('|');
            }

            return sb.ToString();
        }

        private static GameObject BuildLegend(Transform parent)
        {
            GameObject root = new GameObject("ValheimClassesTrackKey", typeof(RectTransform));
            root.transform.SetParent(parent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 18f);

            Image bg = root.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.06f, 0.08f, 0.8f);
            bg.raycastTarget = false;

            Outline border = root.AddComponent<Outline>();
            border.effectColor = new Color(0.58f, 0.5f, 0.36f, 0.7f);
            border.effectDistance = new Vector2(1f, -1f);

            Font font = GUIManager.Instance != null
                ? (GUIManager.Instance.AveriaSerifBold ?? GUIManager.Instance.AveriaSerif ?? Resources.GetBuiltinResource<Font>("Arial.ttf"))
                : Resources.GetBuiltinResource<Font>("Arial.ttf");

            // Lay entries out left to right and wrap onto new rows so the key never runs off the screen.
            RectTransform parentRt = parent as RectTransform;
            float parentWidth = parentRt != null ? parentRt.rect.width : 0f;
            float maxWidth = parentWidth > 300f ? Mathf.Min(parentWidth - 120f, 1100f) : 760f;
            const float padX = 12f;
            const float padY = 5f;
            const float rowHeight = 22f;
            const float dotSize = 12f;
            const float dotGap = 6f;
            const float itemGap = 18f;

            List<Text> labels = new List<Text>();
            List<RectTransform> dots = new List<RectTransform>();
            List<float> widths = new List<float>();
            for (int i = 0; i < trackedTypes.Count; i++)
            {
                string kind = trackedTypes[i];
                int slot;
                if (!typeColors.TryGetValue(kind, out slot))
                {
                    slot = 0;
                }

                GameObject dotGo = new GameObject("Dot_" + kind, typeof(RectTransform));
                dotGo.transform.SetParent(root.transform, false);
                RectTransform dotRt = dotGo.GetComponent<RectTransform>();
                dotRt.anchorMin = new Vector2(0f, 1f);
                dotRt.anchorMax = dotRt.anchorMin;
                dotRt.pivot = new Vector2(0f, 0.5f);
                dotRt.sizeDelta = new Vector2(dotSize, dotSize);
                Image dotImg = dotGo.AddComponent<Image>();
                dotImg.sprite = LegendDotSprite(slot);
                dotImg.raycastTarget = false;

                GameObject labelGo = new GameObject("Label_" + kind, typeof(RectTransform));
                labelGo.transform.SetParent(root.transform, false);
                RectTransform labelRt = labelGo.GetComponent<RectTransform>();
                labelRt.anchorMin = new Vector2(0f, 1f);
                labelRt.anchorMax = labelRt.anchorMin;
                labelRt.pivot = new Vector2(0f, 0.5f);
                labelRt.sizeDelta = new Vector2(200f, rowHeight);

                Text text = labelGo.AddComponent<Text>();
                text.font = font;
                text.fontSize = 13;
                text.color = new Color(0.95f, 0.92f, 0.85f, 1f);
                text.alignment = TextAnchor.MiddleLeft;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.text = kind;
                text.raycastTarget = false;

                Shadow shadow = labelGo.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
                shadow.effectDistance = new Vector2(1f, -1f);

                float labelWidth = Mathf.Max(text.preferredWidth, 10f);
                labelRt.sizeDelta = new Vector2(labelWidth + 2f, rowHeight);
                dots.Add(dotRt);
                labels.Add(text);
                widths.Add(dotSize + dotGap + labelWidth);
            }

            // Break into rows.
            List<int> rowStart = new List<int>();
            List<float> rowWidth = new List<float>();
            float usable = maxWidth - (padX * 2f);
            int start = 0;
            float current = 0f;
            for (int i = 0; i < widths.Count; i++)
            {
                float add = widths[i] + (i > start ? itemGap : 0f);
                if (i > start && current + add > usable)
                {
                    rowStart.Add(start);
                    rowWidth.Add(current);
                    start = i;
                    current = widths[i];
                }
                else
                {
                    current += add;
                }
            }

            rowStart.Add(start);
            rowWidth.Add(current);

            float widest = 0f;
            for (int r = 0; r < rowWidth.Count; r++)
            {
                widest = Mathf.Max(widest, rowWidth[r]);
            }

            float boxWidth = Mathf.Min(maxWidth, widest + (padX * 2f));
            float boxHeight = (rowStart.Count * rowHeight) + (padY * 2f);
            rt.sizeDelta = new Vector2(boxWidth, boxHeight);

            for (int r = 0; r < rowStart.Count; r++)
            {
                int from = rowStart[r];
                int to = r + 1 < rowStart.Count ? rowStart[r + 1] : widths.Count;
                float x = (boxWidth - rowWidth[r]) * 0.5f;
                float y = -(padY + (r * rowHeight) + (rowHeight * 0.5f));
                for (int i = from; i < to; i++)
                {
                    dots[i].anchoredPosition = new Vector2(x, y);
                    RectTransform labelRt = labels[i].rectTransform;
                    labelRt.anchoredPosition = new Vector2(x + dotSize + dotGap, y);
                    x += widths[i] + itemGap;
                }
            }

            return root;
        }

        private static void ClearPins()
        {
            Minimap map = Minimap.instance;
            if (map != null && (pinMap == null || pinMap == map))
            {
                for (int i = 0; i < trackedPins.Count; i++)
                {
                    if (trackedPins[i].Pin != null)
                    {
                        map.RemovePin(trackedPins[i].Pin);
                    }
                }
            }

            trackedPins.Clear();
            pinMap = null;
        }

        [HarmonyPatch(typeof(Minimap), nameof(Minimap.OnMapLeftClick))]
        private static class TrackLeftClick
        {
            private static bool Prefix(Minimap __instance)
            {
                return !TrySelectTrackedPin(__instance);
            }
        }

        [HarmonyPatch(typeof(Minimap), nameof(Minimap.OnMapDblClick))]
        private static class TrackDoubleClick
        {
            private static bool Prefix()
            {
                return Time.frameCount != pickedFrame;
            }
        }
    }
}
