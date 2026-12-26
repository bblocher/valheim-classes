using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Makes the ground under a Sheet of Ice read as a clean sheet: the terrain is leveled, grass is cleared,
    /// and rocks, bushes, and plants are hidden until the sheet ends. Only the caster's client edits terrain,
    /// and the game shares the change with everyone; each client hides props on its own.
    /// </summary>
    public static class IceSheet
    {
        private const float PieceGap = 1.5f;
        private const float Footing = 1.5f;
        private const float PlayerRise = 0.5f;
        private const float Limit = 8f;
        private const float Edge = 1f;
        private const float RescanSeconds = 2f;

        private sealed class Ground
        {
            public Vector3 At;
            public Vector3 Center;
            public float Radius;
            public readonly Dictionary<int, float> Added = new Dictionary<int, float>();
            public readonly Dictionary<int, float> Smoothed = new Dictionary<int, float>();
            public readonly List<int> FreshHeight = new List<int>();
            public readonly Dictionary<int, Color> Paint = new Dictionary<int, Color>();
            
        }

        private sealed class Hidden
        {
            public GameObject Root;
            public int Sheets;
            public readonly List<Renderer> Renderers = new List<Renderer>();
            public readonly List<Collider> Colliders = new List<Collider>();
        }

        private sealed class Sheet
        {
            public int Id;
            public Vector3 Center;
            public float Radius;
            public float NextScan;
            public readonly List<Ground> Grounds = new List<Ground>();
            public readonly HashSet<GameObject> Props = new HashSet<GameObject>();
        }

        private sealed class Paint
        {
            public Color Was;
            public Color Now;
            public bool Fresh;
            public readonly HashSet<Ground> Owners = new HashSet<Ground>();
        }

        private static readonly List<Ground> grounds = new List<Ground>();
        private static readonly Dictionary<GameObject, Hidden> hidden = new Dictionary<GameObject, Hidden>();
        private static readonly Dictionary<Vector3, Dictionary<int, Paint>> paints = new Dictionary<Vector3, Dictionary<int, Paint>>();
        private static readonly List<Ground> pending = new List<Ground>();
        private static readonly Dictionary<int, Sheet> sheets = new Dictionary<int, Sheet>();
        private static int nextId;
        private static int warded;
        private static int sited;
        private static int built;
        private static int stood;
        private static int flat;

        /// <summary>
        /// Levels the terrain in a circle to the height of its middle and clears the grass there, on the caster's client.
        /// Ground under buildings, inside wards the caster cannot use, and inside dungeons is left alone, and ground is
        /// not raised under a player's feet. No-build world locations are leveled too, unlike with the hoe, because the
        /// ground is put back when the sheet ends.
        /// </summary>
        /// <param name="center">The middle of the circle, on the ground.</param>
        /// <param name="radius">The radius in meters.</param>
        /// <returns>The sheet's id, used to put the ground back.</returns>
        public static int Flatten(Vector3 center, float radius)
        {
            Sheet sheet = NewSheet(center, radius);
            if (center.y > 3000f)
            {
                return sheet.Id;
            }

            List<Heightmap> maps = new List<Heightmap>();
            Heightmap.FindHeightmap(center, radius, maps);
            List<Piece> pieces = new List<Piece>();
            Piece.GetAllPiecesInRadius(center, radius + 40f, pieces);
            // World-built pieces inside a no-build location keep their footing too, so leveling cannot break them.
            pieces.RemoveAll(delegate (Piece piece)
            {
                return piece == null || (!piece.IsPlacedByPlayer() && !Location.IsInsideNoBuildLocation(piece.transform.position));
            });
            float target = center.y;
            Heightmap middle = Heightmap.FindHeightmap(center);
            float ground;
            if (middle != null && middle.GetWorldHeight(center, out ground))
            {
                target = ground;
            }

            int leveled = 0;
            int cleared = 0;
            warded = sited = built = stood = flat = 0;
            int touched = 0;
            int unready = 0;
            for (int i = 0; i < maps.Count; i++)
            {
                Heightmap map = maps[i];
                if (map == null || map.IsDistantLod)
                {
                    continue;
                }

                TerrainComp comp = map.GetAndCreateTerrainCompiler();
                if (comp == null || !Open(comp))
                {
                    unready++;
                    continue;
                }

                Ground change = new Ground();
                change.At = map.transform.position;
                change.Center = center;
                change.Radius = radius;
                Level(comp, map, change, pieces, target);
                PaintDirt(comp, map, change, pieces);
                if (change.Added.Count > 0 || change.Paint.Count > 0)
                {
                    leveled += change.Added.Count;
                    cleared += change.Paint.Count;
                    touched++;
                    grounds.Add(change);
                    sheet.Grounds.Add(change);
                    Publish(comp, map, center, radius);
                }
            }

            string summary = "leveled " + leveled + " ground points and painted dirt over " + cleared + " on " + touched + " of "
                + maps.Count + " heightmaps (radius " + radius.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                + " m, " + sited + " points in a no-build location included); skipped: ward " + warded + ", building " + built
                + ", raise under player " + stood + ", already level " + flat + ", heightmaps not ready " + unready;
            ZLog.Log("Sheet of Ice " + summary);
            SkillAudit.Detail(summary);
            return sheet.Id;
        }

        /// <summary>
        /// Starts hiding rocks, bushes, and plants inside a sheet on this client.
        /// </summary>
        /// <param name="center">The middle of the sheet.</param>
        /// <param name="radius">The radius in meters.</param>
        /// <returns>The sheet's id, used to show the props again.</returns>
        public static int Cover(Vector3 center, float radius)
        {
            Sheet sheet = NewSheet(center, radius);
            Scan(sheet);
            return sheet.Id;
        }

        /// <summary>
        /// Looks again for rocks, bushes, and plants inside every sheet, since zones can load while a sheet lies.
        /// </summary>
        public static void Tick()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (Restore(pending[i], false))
                {
                    pending.RemoveAt(i);
                }
            }

            foreach (Sheet sheet in sheets.Values)
            {
                if (Time.time >= sheet.NextScan)
                {
                    Scan(sheet);
                }
            }
        }

        /// <summary>
        /// Puts back the ground and props of one sheet. Ground another sheet still covers is put back when that sheet ends.
        /// </summary>
        /// <param name="id">The id returned by Flatten or Cover.</param>
        public static void End(int id)
        {
            Sheet sheet;
            if (!sheets.TryGetValue(id, out sheet))
            {
                return;
            }

            sheets.Remove(id);
            for (int i = 0; i < sheet.Grounds.Count; i++)
            {
                Ground change = sheet.Grounds[i];
                if (!Restore(change, false))
                {
                    // The patch is unloaded; it is put back once it loads again.
                    pending.Add(change);
                }
            }

            foreach (GameObject prop in sheet.Props)
            {
                Release(prop);
            }
        }

        /// <summary>
        /// Puts back every sheet's ground and props, for leaving the world.
        /// </summary>
        public static void EndAll()
        {
            List<int> ids = new List<int>(sheets.Keys);
            for (int i = 0; i < ids.Count; i++)
            {
                End(ids[i]);
            }

            for (int i = grounds.Count - 1; i >= 0; i--)
            {
                Restore(grounds[i], true);
            }

            paints.Clear();
            pending.Clear();

            foreach (Hidden state in hidden.Values)
            {
                Show(state);
            }

            hidden.Clear();
            sheets.Clear();
        }

        private static Sheet NewSheet(Vector3 center, float radius)
        {
            Sheet sheet = new Sheet();
            sheet.Id = ++nextId;
            sheet.Center = center;
            sheet.Radius = radius;
            sheets.Add(sheet.Id, sheet);
            return sheet;
        }

        // Levels like the hoe: the smoothing already on a point is folded into its level change and cleared,
        // so the point lands exactly on the sheet's height. The smoothing is put back with the ground.
        private static void Level(TerrainComp comp, Heightmap map, Ground change, List<Piece> pieces, float target)
        {
            bool[] modified = Traverse.Create(comp).Field("m_modifiedHeight").GetValue<bool[]>();
            float[] level = Traverse.Create(comp).Field("m_levelDelta").GetValue<float[]>();
            float[] smooth = Traverse.Create(comp).Field("m_smoothDelta").GetValue<float[]>();
            if (modified == null || level == null || smooth == null)
            {
                return;
            }

            int width = map.m_width;
            int pitch = width + 1;
            Vector3 origin = map.transform.position;
            for (int z = 0; z < pitch; z++)
            {
                for (int x = 0; x < pitch; x++)
                {
                    Vector3 point = Vertex(origin, x, z, width, map.m_scale);
                    float distance = Utils.DistanceXZ(point, change.Center);
                    if (distance > change.Radius || Protected(point, pieces, true))
                    {
                        continue;
                    }

                    int index = (z * pitch) + x;
                    float current = origin.y + map.GetHeight(x, z);
                    // The outer meter eases back to the untouched ground so the sheet has no sharp rim.
                    float weight = Mathf.Clamp01((change.Radius - distance) / Edge);
                    float delta = (target - current) * weight;
                    float total = level[index] + smooth[index];
                    float next = Mathf.Clamp(total + delta, -Limit, Limit);
                    float added = next - level[index];
                    // Lowering ground under someone is safe; raising it could bury their feet.
                    if (delta > PlayerRise && PlayerOn(point))
                    {
                        stood++;
                        continue;
                    }

                    if (Location.IsInsideNoBuildLocation(point))
                    {
                        sited++;
                    }

                    if (Mathf.Abs(added) < 0.01f && smooth[index] == 0f)
                    {
                        flat++;
                        continue;
                    }

                    if (!modified[index])
                    {
                        change.FreshHeight.Add(index);
                    }

                    change.Smoothed[index] = smooth[index];
                    change.Added[index] = added;
                    level[index] = next;
                    smooth[index] = 0f;
                    modified[index] = true;
                }
            }
        }

        // Grass clutter grows only where the ground is not cleared, and Heightmap.IsCleared checks the red, green,
        // and blue paint channels, not alpha. The hoe's dirt paint is red (1, 0, 0), which marks the ground cleared
        // and shows dirt; the cultivator's cleared-vegetation paint only lowers alpha and leaves grass standing.
        private static readonly Color Dirt = new Color(1f, 0f, 0f, 1f);

        private static void PaintDirt(TerrainComp comp, Heightmap map, Ground change, List<Piece> pieces)
        {
            bool[] modified = Traverse.Create(comp).Field("m_modifiedPaint").GetValue<bool[]>();
            Color[] paint = Traverse.Create(comp).Field("m_paintMask").GetValue<Color[]>();
            if (modified == null || paint == null)
            {
                return;
            }

            int width = map.m_width;
            int pitch = width + 1;
            Vector3 origin = map.transform.position;
            for (int z = 0; z < pitch; z++)
            {
                for (int x = 0; x < pitch; x++)
                {
                    Vector3 point = Vertex(origin, x, z, width, map.m_scale);
                    if (Utils.DistanceXZ(point, change.Center) > change.Radius || Protected(point, pieces, false))
                    {
                        continue;
                    }

                    int index = (z * pitch) + x;
                    if (index >= paint.Length)
                    {
                        continue;
                    }

                    Color was = paint[index];
                    Dictionary<int, Paint> saved;
                    if (!paints.TryGetValue(comp.transform.position, out saved))
                    {
                        saved = new Dictionary<int, Paint>();
                        paints.Add(comp.transform.position, saved);
                    }

                    Paint record;
                    if (!saved.TryGetValue(index, out record))
                    {
                        // Already dirt from the hoe or an earlier sheet that is still lying there: nothing to change.
                        if (IsDirt(was))
                        {
                            continue;
                        }

                        record = new Paint();
                        record.Was = was;
                        record.Fresh = !modified[index];
                        saved.Add(index, record);
                    }

                    record.Owners.Add(change);
                    Color dirt = Dirt;
                    dirt.a = was.a;
                    record.Now = dirt;
                    change.Paint[index] = was;
                    paint[index] = dirt;
                    modified[index] = true;
                }
            }
        }

        private static bool IsDirt(Color color)
        {
            return color.r > 0.9f && color.g < 0.1f && color.b < 0.1f;
        }

        private static Vector3 Vertex(Vector3 origin, int x, int z, int width, float scale)
        {
            return new Vector3(origin.x + ((x - (width / 2)) * scale), origin.y, origin.z + ((z - (width / 2)) * scale));
        }

        private static bool Protected(Vector3 point, List<Piece> pieces, bool count)
        {
            // Another player's ward stays untouched. No-build locations do not: the spell's ground is only borrowed.
            if (!PrivateArea.CheckAccess(point, 0f, false, true))
            {
                if (count)
                {
                    warded++;
                }

                return true;
            }

            for (int i = 0; i < pieces.Count; i++)
            {
                if (Utils.DistanceXZ(pieces[i].transform.position, point) < PieceGap)
                {
                    if (count)
                    {
                        built++;
                    }

                    return true;
                }
            }

            return false;
        }

        private static bool PlayerOn(Vector3 point)
        {
            List<Player> players = GameRefs.Players;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != null && Utils.DistanceXZ(players[i].transform.position, point) < Footing)
                {
                    return true;
                }
            }

            return false;
        }

        private static void Scan(Sheet sheet)
        {
            sheet.NextScan = Time.time + RescanSeconds;
            Collider[] hits = Physics.OverlapSphere(sheet.Center, sheet.Radius + 4f, ~0, QueryTriggerInteraction.Ignore);
            int found = 0;
            for (int i = 0; i < hits.Length; i++)
            {
                GameObject root = Prop(hits[i]);
                if (root == null || Utils.DistanceXZ(hits[i].bounds.center, sheet.Center) > sheet.Radius + 1f)
                {
                    continue;
                }

                if (!sheet.Props.Add(root))
                {
                    continue;
                }

                if (Hide(root))
                {
                    found++;
                }
            }

            if (found > 0)
            {
                ZLog.Log("Sheet of Ice hid " + found + " rocks and plants");
            }
        }

        // Rocks, mineable boulders, bushes, and pickable plants. Trees, logs, creatures, dropped items, and anything
        // built or placed by a player are left alone.
        private static GameObject Prop(Collider collider)
        {
            if (collider == null)
            {
                return null;
            }

            Transform t = collider.transform;
            if (t.GetComponentInParent<Piece>() != null || t.GetComponentInParent<Character>() != null
                || t.GetComponentInParent<TreeBase>() != null || t.GetComponentInParent<TreeLog>() != null
                || t.GetComponentInParent<ItemDrop>() != null || t.GetComponentInParent<Container>() != null
                || t.GetComponentInParent<PrivateArea>() != null || t.GetComponentInParent<TeleportWorld>() != null)
            {
                return null;
            }

            Component prop = t.GetComponentInParent<MineRock5>();
            if (prop == null)
            {
                prop = t.GetComponentInParent<MineRock>();
            }

            if (prop == null)
            {
                prop = t.GetComponentInParent<Pickable>();
            }

            if (prop == null)
            {
                Destructible destructible = t.GetComponentInParent<Destructible>();
                if (destructible != null && destructible.GetDestructibleType() != DestructibleType.Tree
                    && destructible.GetDestructibleType() != DestructibleType.Character)
                {
                    prop = destructible;
                }
            }

            if (prop == null)
            {
                return null;
            }

            GameObject root = prop.gameObject;
            ZNetView view = root.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.GetZDO().GetLong(ZDOVars.s_creator, 0L) != 0L)
            {
                return null;
            }

            return root.activeInHierarchy || hidden.ContainsKey(root) ? root : null;
        }

        private static bool Hide(GameObject root)
        {
            Hidden state;
            if (hidden.TryGetValue(root, out state))
            {
                state.Sheets++;
                return false;
            }

            state = new Hidden();
            state.Root = root;
            state.Sheets = 1;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].enabled)
                {
                    renderers[i].enabled = false;
                    state.Renderers.Add(renderers[i]);
                }
            }

            Collider[] colliders = root.GetComponentsInChildren<Collider>(false);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i].enabled)
                {
                    colliders[i].enabled = false;
                    state.Colliders.Add(colliders[i]);
                }
            }

            hidden.Add(root, state);
            return true;
        }

        private static void Release(GameObject root)
        {
            Hidden state;
            if (root == null || !hidden.TryGetValue(root, out state))
            {
                if ((object)root != null)
                {
                    hidden.Remove(root);
                }

                return;
            }

            state.Sheets--;
            if (state.Sheets > 0)
            {
                return;
            }

            Show(state);
            hidden.Remove(root);
        }

        private static void Show(Hidden state)
        {
            for (int i = 0; i < state.Renderers.Count; i++)
            {
                if (state.Renderers[i] != null)
                {
                    state.Renderers[i].enabled = true;
                }
            }

            for (int i = 0; i < state.Colliders.Count; i++)
            {
                if (state.Colliders[i] != null)
                {
                    state.Colliders[i].enabled = true;
                }
            }
        }

        private static bool Restore(Ground change, bool leaving)
        {
            TerrainComp comp = TerrainComp.FindTerrainCompiler(change.At);
            Heightmap map = Heightmap.FindHeightmap(change.At);
            if (comp == null || map == null || !Open(comp))
            {
                return false;
            }

            bool[] modified = Traverse.Create(comp).Field("m_modifiedHeight").GetValue<bool[]>();
            float[] level = Traverse.Create(comp).Field("m_levelDelta").GetValue<float[]>();
            float[] smooth = Traverse.Create(comp).Field("m_smoothDelta").GetValue<float[]>();
            foreach (KeyValuePair<int, float> entry in change.Added)
            {
                level[entry.Key] -= entry.Value;
            }

            foreach (KeyValuePair<int, float> entry in change.Smoothed)
            {
                smooth[entry.Key] += entry.Value;
            }

            for (int i = 0; i < change.FreshHeight.Count; i++)
            {
                int index = change.FreshHeight[i];
                if (Mathf.Abs(level[index]) < 0.001f && Mathf.Abs(smooth[index]) < 0.001f)
                {
                    level[index] = 0f;
                    modified[index] = false;
                }
            }

            bool[] painted = Traverse.Create(comp).Field("m_modifiedPaint").GetValue<bool[]>();
            Color[] paint = Traverse.Create(comp).Field("m_paintMask").GetValue<Color[]>();
            Dictionary<int, Paint> saved;
            if (painted != null && paint != null && paints.TryGetValue(comp.transform.position, out saved))
            {
                foreach (KeyValuePair<int, Color> entry in change.Paint)
                {
                    Paint record;
                    if (!saved.TryGetValue(entry.Key, out record))
                    {
                        continue;
                    }

                    record.Owners.Remove(change);
                    // Grass comes back only once no other sheet still covers this point.
                    if (record.Owners.Count > 0 && !leaving)
                    {
                        continue;
                    }

                    saved.Remove(entry.Key);
                    // Only undo paint nobody else changed while the sheet lay there.
                    if (Same(paint[entry.Key], record.Now))
                    {
                        paint[entry.Key] = record.Was;
                        if (record.Fresh)
                        {
                            painted[entry.Key] = false;
                        }
                    }
                }

                if (saved.Count == 0)
                {
                    paints.Remove(comp.transform.position);
                }
            }

            Publish(comp, map, change.Center, change.Radius);
            grounds.Remove(change);
            return true;
        }

        private static bool Same(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f && Mathf.Abs(a.a - b.a) < 0.01f;
        }

        // Takes ownership and reads the newest saved terrain before editing it.
        private static bool Open(TerrainComp comp)
        {
            ZNetView view = comp.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return false;
            }

            AccessTools.Method(typeof(TerrainComp), "CheckLoad").Invoke(comp, null);
            view.ClaimOwnership();
            return Traverse.Create(comp).Field("m_initialized").GetValue<bool>();
        }

        private static void Publish(TerrainComp comp, Heightmap map, Vector3 center, float radius)
        {
            Traverse data = Traverse.Create(comp);
            data.Field("m_operations").SetValue(data.Field("m_operations").GetValue<int>() + 1);
            data.Field("m_lastOpPoint").SetValue(center);
            data.Field("m_lastOpRadius").SetValue(radius);
            AccessTools.Method(typeof(TerrainComp), "Save").Invoke(comp, new object[] { false });
            // Rebuild now, so the ice sheet is laid over the leveled dirt rather than the old ground.
            map.Poke(0, false);
            Physics.SyncTransforms();
            if (ClutterSystem.instance != null)
            {
                ClutterSystem.instance.ResetGrass(center, radius + map.m_scale);
            }
        }
    }

    /// <summary>
    /// Puts ice sheet ground and props back before the world is saved and left.
    /// </summary>
    [HarmonyPatch(typeof(Game), "Shutdown")]
    public static class IceSheetShutdownPatch
    {
        /// <summary>
        /// Puts the terrain and props back.
        /// </summary>
        [HarmonyPrefix]
        public static void Prefix()
        {
            IceSheet.EndAll();
        }
    }
}
