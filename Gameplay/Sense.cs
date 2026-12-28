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

        // Bright, high-contrast colors for creature types. Dark or muddy colors are left out so dots read on the map.
        private static readonly Color[] TypePalette = new Color[]
        {
            new Color(0.30f, 0.90f, 0.38f, 1f), // green
            new Color(1.00f, 0.78f, 0.18f, 1f), // amber
            new Color(0.30f, 0.72f, 1.00f, 1f), // sky blue
            new Color(1.00f, 0.36f, 0.30f, 1f), // red
            new Color(0.80f, 0.45f, 1.00f, 1f), // violet
            new Color(0.20f, 0.92f, 0.86f, 1f), // teal
            new Color(1.00f, 0.56f, 0.16f, 1f), // orange
            new Color(1.00f, 0.50f, 0.78f, 1f), // pink
            new Color(0.74f, 0.96f, 0.26f, 1f), // lime
            new Color(0.58f, 0.64f, 1.00f, 1f), // periwinkle
            new Color(1.00f, 0.92f, 0.50f, 1f), // pale yellow
            new Color(0.42f, 1.00f, 0.72f, 1f), // mint
            new Color(1.00f, 0.30f, 0.60f, 1f), // magenta
            new Color(0.62f, 0.88f, 1.00f, 1f), // light blue
            new Color(0.98f, 0.68f, 0.44f, 1f), // peach
            new Color(0.86f, 0.80f, 1.00f, 1f)  // lavender
        };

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
        private static Texture2D pawPrintTexture;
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
            print.transform.localScale = new Vector3(0.55f, 1f, 0.65f);

            if (pawPrintProps == null)
            {
                pawPrintProps = new MaterialPropertyBlock();
            }

            MeshRenderer mr = trailRenderers[slot];
            if (mr != null)
            {
                pawPrintProps.SetColor("_Color", new Color(1.00f, 0.80f, 0.24f, 0.92f));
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
            mat.mainTexture = PawPrintTexture();
            mat.color = new Color(1.00f, 0.80f, 0.24f, 0.92f);
            pawPrintMaterial = mat;
            return pawPrintMaterial;
        }

        private static Texture2D PawPrintTexture()
        {
            if (pawPrintTexture != null)
            {
                return pawPrintTexture;
            }

            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) / size;
                    float py = (y + 0.5f) / size;

                    // Crisp main pad and four toes pointing along +V (forward toward the target).
                    float core = PawEllipse(px, py, 0.50f, 0.34f, 0.24f, 0.18f, 6f);
                    core = Mathf.Max(core, PawEllipse(px, py, 0.22f, 0.64f, 0.085f, 0.105f, 6f));
                    core = Mathf.Max(core, PawEllipse(px, py, 0.40f, 0.77f, 0.085f, 0.115f, 6f));
                    core = Mathf.Max(core, PawEllipse(px, py, 0.60f, 0.77f, 0.085f, 0.115f, 6f));
                    core = Mathf.Max(core, PawEllipse(px, py, 0.78f, 0.64f, 0.085f, 0.105f, 6f));

                    // Soft luminous outer halo so prints read clearly in grass, forest shade, and snow.
                    float glow = PawEllipse(px, py, 0.50f, 0.34f, 0.33f, 0.26f, 1.8f);
                    glow = Mathf.Max(glow, PawEllipse(px, py, 0.22f, 0.64f, 0.14f, 0.16f, 1.8f));
                    glow = Mathf.Max(glow, PawEllipse(px, py, 0.40f, 0.77f, 0.14f, 0.17f, 1.8f));
                    glow = Mathf.Max(glow, PawEllipse(px, py, 0.60f, 0.77f, 0.14f, 0.17f, 1.8f));
                    glow = Mathf.Max(glow, PawEllipse(px, py, 0.78f, 0.64f, 0.14f, 0.16f, 1.8f));

                    float alpha = Mathf.Clamp01(Mathf.Max(core, glow * 0.38f));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply(false, true);
            pawPrintTexture = tex;
            return pawPrintTexture;
        }

        private static float PawEllipse(float x, float y, float cx, float cy, float rx, float ry, float sharpness)
        {
            float dx = (x - cx) / rx;
            float dy = (y - cy) / ry;
            float d = Mathf.Sqrt((dx * dx) + (dy * dy));
            return Mathf.Clamp01((1f - d) * sharpness);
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
        /// Gives each creature type a palette color from its name, so a type keeps its color between refreshes.
        /// When two types in range would share a color, the later name in alphabetical order moves to the next free color.
        /// </summary>
        /// <param name="kinds">Creature type name of each tracked creature.</param>
        private static void AssignColors(List<string> kinds)
        {
            List<string> distinct = new List<string>();
            for (int i = 0; i < kinds.Count; i++)
            {
                if (!distinct.Contains(kinds[i]))
                {
                    distinct.Add(kinds[i]);
                }
            }

            distinct.Sort(System.StringComparer.OrdinalIgnoreCase);
            typeColors.Clear();
            bool[] used = new bool[TypePalette.Length];
            int taken = 0;
            for (int i = 0; i < distinct.Count; i++)
            {
                int slot = StableHash(distinct[i]) % TypePalette.Length;
                if (taken < TypePalette.Length)
                {
                    while (used[slot])
                    {
                        slot = (slot + 1) % TypePalette.Length;
                    }

                    used[slot] = true;
                    taken++;
                }

                typeColors[distinct[i]] = slot;
            }
        }

        private static int StableHash(string text)
        {
            unchecked
            {
                uint hash = 2166136261u;
                string lower = text.ToLowerInvariant();
                for (int i = 0; i < lower.Length; i++)
                {
                    hash ^= lower[i];
                    hash *= 16777619u;
                }

                return (int)(hash & 0x7fffffffu);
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
            Color rim = new Color(0.08f, 0.06f, 0.05f, 0.95f);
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
