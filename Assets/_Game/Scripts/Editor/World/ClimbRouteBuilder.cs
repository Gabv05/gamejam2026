// JAM-054: climb routes on the concept map's steep cliffs (owner: level designer; editor-only).
// A route is a diagonal rib of flat-faced rock piers ("ClimbSlab") bolted to a cliff face: pier k's top is the ledge, its end face (towards the route start)
// is the wall the player grabs from the ledge below. Rise per step 2.6-3.6 m, tread (lip) depth D along the rib, protrusion P from the cliff.
// Menu: World/Climb Routes/Rebuild (concept scene), World/Climb Routes/Verify (edit-mode ledge probes). Idempotent: Rebuild replaces the "ClimbRoutes" root.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameJam.Editor.World
{
    public static class ClimbRouteBuilder
    {
        public const string SceneName = "GAB_THIS_IS_THE_CONCEPT_MAP_USE_THIS_ONE_YOU_CUNT";
        public const string Dir = "Assets/_Game/Art/Environment/ClimbRoute";
        public const string PrefabPath = Dir + "/ClimbSlab.prefab";
        public const string BodyMatPath = Dir + "/ClimbRock_Body.mat";
        public const string LipMatPath = Dir + "/ClimbRock_Lip.mat";
        public const string MeshDir = Dir + "/Meshes";
        public const string RootName = "ClimbRoutes";
        const string BkRockMat = "Assets/BK/PureNature_Jungle/Models/Rocks/Textures/Materials/Block_1.mat";

        public const float Tread = 1.1f;      // lip depth along the rib (probe needs >= landingInset 0.494 + standingRoomRadius 0.468 at the 1.3x player)
        public const float Protrude = 2.6f;   // how far a pier front stands off the cliff at its own top height
        public const float StandDepth = 1.9f;  // the terrain at the previous tread level stays at least this far behind a pier front (CC r 0.52 + 0.45 lateral reach + margin)
        public const float Overlap = 0.9f;    // a pier runs this far under the next one so the rib is one solid mass
        public const float Embed = 1.5f;      // back of a pier sits this far inside the cliff

        public class RouteDef
        {
            public string name;
            public Vector2 point;   // a point on the cliff face (world xz)
            public Vector2 uphill;  // horizontal direction into the cliff
            public int side = 1;    // +1 / -1: which way along the face the rib runs
            public float? topOverride;
            public float baseOffset = float.NaN; // metres along uphill from `point` to the foot of the cliff (auto when NaN)
            public float tOffset;     // shift the rib start along the face (to begin on flat ground)
        }

        public static readonly RouteDef[] Routes =
        {
            new RouteDef { name = "A_SpawnBluff",   point = new Vector2(-370f, 386f), uphill = new Vector2(0.87f, 0.49f),  side = -1, tOffset = 3.5f },
            new RouteDef { name = "C_GolemWest",    point = new Vector2(-94f, 176f),  uphill = new Vector2(-0.31f, 0.95f), side = 1, baseOffset = -5f },
            new RouteDef { name = "D_BigTemple",    point = new Vector2(20f, 182f),   uphill = new Vector2(0.07f, 1.0f),   side = 1 },
            new RouteDef { name = "E_MediumTemple", point = new Vector2(-208f, -22f), uphill = new Vector2(-1f, -0.05f),  side = 1 },
            new RouteDef { name = "F_GolemSouth",   point = new Vector2(-88f, 248f),  uphill = new Vector2(-0.46f, -0.89f), side = -1 },
        };

        // ---- geometry result, also used by the verifier ----
        public class Pier
        {
            public int k; public float t0, len, uf, ub, yBot, yTop; public Vector3 centre; public Vector3 size;
        }
        public class Route
        {
            public RouteDef def; public Vector2 O, g, t; public float yg, yTop, rise; public int n; public List<Pier> piers = new List<Pier>();
            public Vector3 World(float tt, float u, float y) => new Vector3(O.x + g.x * u + t.x * tt, y, O.y + g.y * u + t.y * tt);
            public string log;
        }

        static Terrain terr;
        static float TH(float x, float z) => terr.SampleHeight(new Vector3(x, 0, z)) + terr.transform.position.y;
        static float TS(float x, float z) { var td = terr.terrainData; var o = terr.transform.position; return td.GetSteepness((x - o.x) / td.size.x, (z - o.z) / td.size.z); }

        static readonly RaycastHit[] hits = new RaycastHit[32];
        static float UHit(Route r, float tt, float y, float maxD = 100f)
        {
            Vector3 o = r.World(tt, -25f, y); Vector3 d = new Vector3(r.g.x, 0, r.g.y);
            int n = Physics.RaycastNonAlloc(o, d, hits, maxD, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NaN;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider; if (c is CharacterController || c.GetComponentInParent<CharacterController>() != null) continue;
                if (c.transform.root.name == RootName) continue;
                if (float.IsNaN(best) || hits[i].distance < best) best = hits[i].distance;
            }
            return float.IsNaN(best) ? float.NaN : -25f + best;
        }

        public static Route Plan(RouteDef def)
        {
            terr = Terrain.activeTerrain;
            var r = new Route { def = def };
            r.g = def.uphill.normalized; r.t = new Vector2(-r.g.y, r.g.x) * def.side;
            // foot of the cliff and plateau height along the centre line
            float sBase = float.IsNaN(def.baseOffset) ? float.NaN : def.baseOffset; float yTopAuto = 0f; bool seen = false;
            for (float s = -25f; s <= 60f; s += 0.5f)
            {
                var q = def.point + r.g * s; float st = TS(q.x, q.y);
                if (!seen && st >= 55f) { seen = true; if (float.IsNaN(sBase)) sBase = s - 1.5f; }
                if (seen && st < 20f && s > sBase + 3f) { yTopAuto = TH(q.x, q.y); break; }
            }
            if (!seen) { r.log = "no cliff found"; return r; }
            r.O = def.point + r.g * sBase + r.t * def.tOffset; r.yg = TH(r.O.x, r.O.y);
            r.yTop = def.topOverride ?? Mathf.Round(yTopAuto * 2f) / 2f;
            for (int iter = 0; iter < 2; iter++)
            {
                r.n = Mathf.Max(2, Mathf.RoundToInt((r.yTop - r.yg) / 3.1f));
                // refine plateau height from the terrain just behind the last pier
                float tLast = (r.n - 1) * Tread + 1f; var ys = new List<float>();
                float uProbe = UHit(r, tLast, r.yTop - 0.3f);
                if (!float.IsNaN(uProbe)) for (float du = 1.5f; du <= 4f; du += 0.5f) { var p = r.World(tLast, uProbe + du, 0); ys.Add(TH(p.x, p.z)); }
                if (ys.Count > 0 && !def.topOverride.HasValue) { ys.Sort(); float med = ys[ys.Count / 2]; if (med > r.yTop - 2.5f && med < r.yTop + 2.5f) r.yTop = med; }
            }
            r.n = Mathf.Max(2, Mathf.RoundToInt((r.yTop - r.yg) / 3.1f));
            r.rise = (r.yTop - r.yg) / r.n;
            var sb = new StringBuilder();
            for (int k = 0; k < r.n; k++)
            {
                var p = new Pier { k = k, t0 = k * Tread, len = Tread + (k == r.n - 1 ? 3.0f : Overlap) };
                p.yTop = k == r.n - 1 ? r.yTop : r.yg + r.rise * (k + 1);
                p.yBot = r.yg - Embed;
                float uMin = float.MaxValue, uMax = float.MinValue; int miss = 0;
                foreach (float dt in new[] { -1.4f, -0.8f, 0f, Tread * 0.5f, Tread, Tread + Overlap })
                    foreach (float dy in new[] { -0.3f, 0.8f, 1.8f, 2.6f })
                    {
                        float u = UHit(r, p.t0 + dt, p.yTop + dy);
                        if (float.IsNaN(u)) { if (dy < 0f) miss++; continue; }
                        uMin = Mathf.Min(uMin, u); uMax = Mathf.Max(uMax, u);
                    }
                float yPrev = k == 0 ? r.yg : r.yg + r.rise * k; float uPrevMin = float.MaxValue;
                foreach (float dt in new[] { -1.4f, -0.8f, 0f, Tread })
                    foreach (float dy in new[] { 0.3f, 1.3f, 2.3f })
                    {
                        float u = UHit(r, p.t0 + dt, yPrev + dy);
                        if (!float.IsNaN(u)) uPrevMin = Mathf.Min(uPrevMin, u);
                    }
                if (miss >= 6) { sb.AppendLine($"pier {k}: no cliff behind"); uMin = r.piers.Count > 0 ? r.piers.Last().uf + Protrude + 0.5f : 2f; uMax = uMin; }
                p.uf = Mathf.Min(uMin - Protrude, uPrevMin - StandDepth); p.ub = uMax + Embed;
                p.size = new Vector3(p.ub - p.uf, p.yTop - p.yBot, p.len);
                p.centre = r.World(p.t0 + p.len * 0.5f, (p.uf + p.ub) * 0.5f, (p.yBot + p.yTop) * 0.5f);
                r.piers.Add(p);
            }
            r.log = sb.ToString();
            return r;
        }

        // ---- assets ----
        static void EnsureDir(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureDir(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        public static GameObject EnsurePrefab(out Material body, out Material lip)
        {
            EnsureDir(Dir); EnsureDir(MeshDir);
            body = AssetDatabase.LoadAssetAtPath<Material>(BodyMatPath);
            lip = AssetDatabase.LoadAssetAtPath<Material>(LipMatPath);
            var src = AssetDatabase.LoadAssetAtPath<Material>(BkRockMat);
            if (body == null) { body = new Material(src) { name = "ClimbRock_Body" }; body.SetColor("_Color", new Color(1.12f, 1.10f, 1.05f, 1f)); AssetDatabase.CreateAsset(body, BodyMatPath); }
            if (lip == null) { lip = new Material(src) { name = "ClimbRock_Lip" }; lip.SetColor("_Color", new Color(1.45f, 1.42f, 1.32f, 1f)); AssetDatabase.CreateAsset(lip, LipMatPath); }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab != null) return prefab;
            var root = new GameObject("ClimbSlab");
            var bc = root.AddComponent<BoxCollider>(); bc.size = Vector3.one;
            var vis = new GameObject("Visual"); vis.transform.SetParent(root.transform, false);
            vis.AddComponent<MeshFilter>().sharedMesh = SlabMesh(1f, 1f, 1f);
            vis.AddComponent<MeshRenderer>().sharedMaterials = new[] { body, lip };
            prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();
        /// <summary>Box centred on the origin: x = depth (along the cliff normal), y = height, z = length along the rib. Submesh 0 body, submesh 1 the worn lip ring on top. UVs are metric (0.25 per m).</summary>
        public static Mesh SlabMesh(float sx, float sy, float sz, bool flipX = false)
        {
            sx = Mathf.Round(sx * 4f) / 4f; sy = Mathf.Round(sy * 4f) / 4f; sz = Mathf.Round(sz * 4f) / 4f; sx = Mathf.Max(sx, 0.25f); sy = Mathf.Max(sy, 0.25f); sz = Mathf.Max(sz, 0.25f);
            string key = $"Slab_{sx:0.00}x{sy:0.00}x{sz:0.00}" + (flipX ? "_m" : "");
            if (meshCache.TryGetValue(key, out var cached) && cached != null) return cached;
            string path = $"{MeshDir}/{key}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { meshCache[key] = existing; return existing; }
            EnsureDir(MeshDir);
            var m = new Mesh { name = key };
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var body = new List<int>(); var lip = new List<int>();
            float hx = sx / 2, hy = sy / 2, hz = sz / 2; const float tile = 0.25f; float L = Mathf.Min(0.28f, Mathf.Min(sx, sz) * 0.45f);
            void Quad(List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nrm, Vector2 ua, Vector2 ub2, Vector2 uc, Vector2 ud)
            {
                int i0 = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); for (int i = 0; i < 4; i++) n.Add(nrm); uv.Add(ua); uv.Add(ub2); uv.Add(uc); uv.Add(ud);
                if (nrm == Vector3.up) { tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1); tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2); } // JAM-066: top quads were wound inward (culled from above)
                else { tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2); tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3); }
            }
            // winding: outward normal is (b-a)x(c-a) for tris (0,1,2)
            Vector2 U(float p, float q) => new Vector2(p * tile, q * tile);
            // +x face (back, into the cliff): normal +x; axes (z,y)
            Quad(body, new Vector3(hx, -hy, -hz), new Vector3(hx, hy, -hz), new Vector3(hx, hy, hz), new Vector3(hx, -hy, hz), Vector3.right, U(0, 0), U(0, sy), U(sz, sy), U(sz, 0));
            // -x face (front, facing out of the cliff)
            Quad(body, new Vector3(-hx, -hy, hz), new Vector3(-hx, hy, hz), new Vector3(-hx, hy, -hz), new Vector3(-hx, -hy, -hz), Vector3.left, U(0, 0), U(0, sy), U(sz, sy), U(sz, 0));
            // +z face (end, further up the rib)
            Quad(body, new Vector3(hx, -hy, hz), new Vector3(hx, hy, hz), new Vector3(-hx, hy, hz), new Vector3(-hx, -hy, hz), Vector3.forward, U(0, 0), U(0, sy), U(sx, sy), U(sx, 0));
            // -z face (start end: the wall the player grabs)
            Quad(body, new Vector3(-hx, -hy, -hz), new Vector3(-hx, hy, -hz), new Vector3(hx, hy, -hz), new Vector3(hx, -hy, -hz), Vector3.back, U(0, 0), U(0, sy), U(sx, sy), U(sx, 0));
            // bottom
            Quad(body, new Vector3(-hx, -hy, -hz), new Vector3(hx, -hy, -hz), new Vector3(hx, -hy, hz), new Vector3(-hx, -hy, hz), Vector3.down, U(0, 0), U(sx, 0), U(sx, sz), U(0, sz));
            // top: centre body quad plus a lip ring of width L on the front, start-end and end faces (the back is buried)
            Vector3 up = Vector3.up;
            Quad(body, new Vector3(-hx + L, hy, -hz + L), new Vector3(hx, hy, -hz + L), new Vector3(hx, hy, hz - L), new Vector3(-hx + L, hy, hz - L), up, U(L, L), U(sx, L), U(sx, sz - L), U(L, sz - L));
            Quad(lip, new Vector3(-hx, hy, -hz), new Vector3(hx, hy, -hz), new Vector3(hx, hy, -hz + L), new Vector3(-hx, hy, -hz + L), up, U(0, 0), U(sx, 0), U(sx, L), U(0, L));
            Quad(lip, new Vector3(-hx, hy, hz - L), new Vector3(hx, hy, hz - L), new Vector3(hx, hy, hz), new Vector3(-hx, hy, hz), up, U(0, sz - L), U(sx, sz - L), U(sx, sz), U(0, sz));
            Quad(lip, new Vector3(-hx, hy, -hz + L), new Vector3(-hx + L, hy, -hz + L), new Vector3(-hx + L, hy, hz - L), new Vector3(-hx, hy, hz - L), up, U(0, L), U(L, L), U(L, sz - L), U(0, sz - L));
            if (flipX)
            {
                for (int i = 0; i < v.Count; i++) { v[i] = new Vector3(-v[i].x, v[i].y, v[i].z); n[i] = new Vector3(-n[i].x, n[i].y, n[i].z); }
                for (int i = 0; i < body.Count; i += 3) { int tmp = body[i + 1]; body[i + 1] = body[i + 2]; body[i + 2] = tmp; }
                for (int i = 0; i < lip.Count; i += 3) { int tmp = lip[i + 1]; lip[i + 1] = lip[i + 2]; lip[i + 2] = tmp; }
            }
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.subMeshCount = 2; m.SetTriangles(body, 0); m.SetTriangles(lip, 1); m.RecalculateBounds(); m.RecalculateTangents();
            AssetDatabase.CreateAsset(m, path);
            meshCache[key] = m; return m;
        }

        public static GameObject PlaceSlab(GameObject prefab, Transform parent, string name, Vector3 centre, Quaternion rot, Vector3 size, bool flipX)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name; go.transform.SetPositionAndRotation(centre, rot);
            var bc = go.GetComponent<BoxCollider>(); bc.size = size; bc.center = Vector3.zero;
            var mf = go.GetComponentInChildren<MeshFilter>(); mf.sharedMesh = SlabMesh(size.x, size.y, size.z, flipX);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(bc);
            PrefabUtility.RecordPrefabInstancePropertyModifications(mf);
            return go;
        }

        static Quaternion RotFor(Route r) => Quaternion.LookRotation(new Vector3(r.t.x, 0, r.t.y), Vector3.up);

        public static Scene ConceptScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++) { var s = SceneManager.GetSceneAt(i); if (s.name == SceneName) return s; }
            return default;
        }

        public static string BuildAll(bool save)
        {
            var sc = ConceptScene(); if (!sc.IsValid()) return "concept scene not open";
            if (EditorApplication.isPlaying) return "leave Play mode";
            SceneManager.SetActiveScene(sc);
            var old = sc.GetRootGameObjects().FirstOrDefault(g => g.name == RootName); if (old != null) Object.DestroyImmediate(old);
            Physics.SyncTransforms();
            var prefab = EnsurePrefab(out _, out _);
            var root = new GameObject(RootName); SceneManager.MoveGameObjectToScene(root, sc);
            var sb = new StringBuilder();
            foreach (var def in Routes)
            {
                var r = Plan(def);
                if (r.piers.Count == 0) { sb.AppendLine($"{def.name}: {r.log}"); continue; }
                var rg = new GameObject("Route_" + def.name); rg.transform.SetParent(root.transform, false);
                var rot = RotFor(r);
                foreach (var p in r.piers) PlaceSlab(prefab, rg.transform, $"Slab_{p.k:00}", p.centre, rot, p.size, def.side == -1);
                sb.AppendLine($"{def.name}: O=({r.O.x:F1},{r.O.y:F1}) yg={r.yg:F2} yTop={r.yTop:F2} n={r.n} rise={r.rise:F2} {r.log}");
            }
            foreach (var wn in new[] { "D_BigTemple", "E_MediumTemple" }) sb.AppendLine(BuildWall(prefab, root.transform, Routes.First(d => d.name == wn)));
            AssetDatabase.SaveAssets();
            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(sc);
            if (save) EditorSceneManager.SaveScene(sc);
            return sb.ToString();
        }

        public static string Build() => BuildAll(false);
        public static string Verify() => ClimbRouteVerify.Run();
        [MenuItem("World/Climb Routes/Verify (edit-mode ledge probes)")]
        static void MenuVerify() { Debug.Log("[ClimbRoutes]\n" + ClimbRouteVerify.Run() + ClimbRouteVerify.WallCheck()); }
        public static string BuildSave() => BuildAll(true);

        public const float WallLen = 10f, WallH = 8f;
        /// <summary>A freestanding flat vertical rock wall (10 m) beside the route start with a start pad at the far end: wall run across the gap towards the route's first ledge.</summary>
        static string BuildWall(GameObject prefab, Transform parent, RouteDef def)
        {
            var r = Plan(def); var rot = RotFor(r);
            float t0 = -16.5f, t1 = t0 + WallLen; float uMin = float.MaxValue, uMax = float.MinValue;
            for (float tt = t0 - 3f; tt <= -0.5f; tt += 1f) foreach (float dy in new[] { 1f, 3f, 5f, 7f }) { float u = UHit(r, tt, r.yg + dy); if (!float.IsNaN(u)) { uMin = Mathf.Min(uMin, u); uMax = Mathf.Max(uMax, u); } }
            if (uMin == float.MaxValue) return def.name + " wall: no cliff behind";
            float uf = uMin - 2.2f, ub = uf + 1.5f; float yb = r.yg - Embed, yt = r.yg + WallH;
            var g = new GameObject("WallRun_" + def.name); g.transform.SetParent(parent, false);
            var size = new Vector3(ub - uf, yt - yb, WallLen);
            PlaceSlab(prefab, g.transform, "Wall", r.World(t0 + WallLen * 0.5f, (uf + ub) * 0.5f, (yb + yt) * 0.5f), rot, size, def.side == -1);
            float padT0 = t0 - 3.2f, padLen = 2.6f, padTop = r.yg + r.rise;
            var padSize = new Vector3(3.0f, padTop - yb, padLen); float padU = uf + 1.5f;
            PlaceSlab(prefab, g.transform, "StartPad", r.World(padT0 + padLen * 0.5f, padU + 1.5f, (yb + padTop) * 0.5f), rot, padSize, def.side == -1);
            return $"{def.name} wall: length {WallLen} m, height above ground {WallH} m, face plane u={uf:F1}, start pad top y={padTop:F2}, pad->route gap {Mathf.Abs(padT0 + padLen):F1} m";
        }

        [MenuItem("World/Climb Routes/Rebuild (concept scene)")]
        static void MenuRebuild() { Debug.Log("[ClimbRoutes]\n" + BuildAll(true)); }
    }
}

namespace GameJam.Editor.World
{
    public static class ClimbRouteVerify
    {
        static readonly System.Reflection.FieldInfo fController = typeof(GameJam.PlayerLedgeClimb).GetField("controller", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        static readonly System.Reflection.FieldInfo fBody = typeof(GameJam.PlayerLedgeClimb).GetField("body", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        public static string LastBlock = ""; static bool CcFree(Vector3 feet, float r = 0.5f, float h = 2.34f, float lift = 0.3f)
        {
            var a = feet + Vector3.up * (r + lift); var b = feet + Vector3.up * (h - r);
            var cols = Physics.OverlapCapsule(a, b, r, ~0, QueryTriggerInteraction.Ignore);
            foreach (var c in cols) { if (c is CharacterController) continue; if (c.GetComponentInParent<CharacterController>() != null) continue; LastBlock = c.name + "@" + c.transform.root.name; return false; }
            return true;
        }
        static bool Ground(Vector3 xz, float fromY, out RaycastHit hit)
        {
            var n = Physics.RaycastAll(new Vector3(xz.x, fromY, xz.z), Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore).Where(h => h.collider.GetComponentInParent<CharacterController>() == null).OrderBy(h => h.distance).ToArray();
            if (n.Length == 0) { hit = default; return false; } hit = n[0]; return true;
        }

        public static string Run(string only = null)
        {
            var sb = new StringBuilder();
            var player = GameObject.Find("Player"); var ledge = player.GetComponent<GameJam.PlayerLedgeClimb>(); var cc = player.GetComponent<CharacterController>();
            fController.SetValue(ledge, player.GetComponent<GameJam.PlayerController>()); fBody.SetValue(ledge, cc);
            Physics.SyncTransforms();
            int totalPass = 0, totalSteps = 0;
            foreach (var def in ClimbRouteBuilder.Routes)
            {
                if (only != null && def.name != only) continue;
                var r = ClimbRouteBuilder.Plan(def);
                var tdir = new Vector3(r.t.x, 0, r.t.y); int pass = 0; var steps = new StringBuilder();
                Vector3 baseP = default, topP = default;
                for (int k = 0; k < r.n; k++)
                {
                    var pk = r.piers[k]; float refY; Vector3 stand;
                    bool free = false; stand = default; refY = 0f; float uPicked = 0f;
                    float[] us = k == 0 ? new[] { 1.0f, 0.8f, 1.2f, 0.6f, 1.4f, 0.4f, 1.6f, 0.2f, 0.0f, -0.4f, -0.8f, -1.2f, -1.6f } : new[] { 1.0f, 0.8f, 1.2f, 0.6f, 1.4f, 0.4f, 1.6f };
                    float[] ts = k == 0 ? new[] { -0.7f, -1.0f, -1.5f, -2.0f } : new[] { -0.7f };
                    float tStand = pk.t0 - 0.7f;
                    foreach (float dtS in ts)
                    {
                        foreach (float du in us)
                        {
                            tStand = pk.t0 + dtS;
                            Vector3 sp = r.World(tStand, pk.uf + du, 0);
                            if (k == 0) { if (!Ground(sp, r.yg + 3f, out var gh)) continue; if (gh.normal.y < 0.8f) continue; refY = gh.point.y; }
                            else refY = r.piers[k - 1].yTop;
                            stand = new Vector3(sp.x, refY, sp.z);
                            if (CcFree(stand, 0.5f, 2.34f, k == 0 ? 0.5f : 0.3f)) { free = true; uPicked = du; break; }
                        }
                        if (free) break;
                    }
                    if (!free) { steps.AppendLine($"  step {k:00}: FAIL no free standing spot (u scan) at t={tStand:F1} blocked by {LastBlock}"); continue; }
                    if (k == 0) baseP = stand;
                    var okJ = new List<float>(); string lastReason = ""; var reasons = new SortedSet<string>(); LedgeInfoLite best = default;
                    for (float j = 0f; j <= 1.95f; j += 0.1f)
                    {
                        var feet = new Vector3(stand.x, refY + j, stand.z);
                        if (ledge.TryFindLedge(feet, tdir, refY, out var info, out var reason) && info.canClimb) { okJ.Add(j); if (best.ok == false) best = new LedgeInfoLite { ok = true, info = info }; }
                        else { lastReason = reason; if (j > 0.25f && j < 1.3f) reasons.Add(reason.Split('(')[0].Trim()); }
                    }
                    bool window = okJ.Any(j => j >= 0.35f && j <= 1.05f);
                    bool climbOk = false; string climbNote = "";
                    if (best.ok)
                    {
                        var land = best.info.landingRoot; bool onPier = Mathf.Abs(land.y - pk.yTop) < 0.35f;
                        bool roomFree = CcFree(land, 0.47f);
                        climbOk = onPier && roomFree; climbNote = $"land=({land.x:F1},{land.y:F1},{land.z:F1}) h={best.info.heightAboveFeet:F2}";
                        if (!onPier) climbNote += " NOT-ON-PIER"; if (!roomFree) climbNote += " NO-ROOM";
                        if (k == r.n - 1) topP = land;
                    }
                    bool ok = free && window && climbOk;
                    if (ok) pass++; 
                    steps.AppendLine($"  step {k:00}: {(ok ? "PASS" : "FAIL")} stand=({stand.x:F1},{stand.y:F1},{stand.z:F1})/u{uPicked:F1} rise={(pk.yTop - refY):F2} ccFree={free} jumpOk=[{(okJ.Count > 0 ? okJ.Min().ToString("F1") + ".." + okJ.Max().ToString("F1") : "none")}] n={okJ.Count} {climbNote} {(okJ.Count == 0 ? "reason:" + string.Join("|", reasons) : "")}");
                }
                // exit onto the plateau
                var last = r.piers[r.n - 1]; var exitFrom = topP; string exitNote = "n/a";
                if (topP != default)
                {
                    var beyond = r.World(last.t0 + 0.6f, last.ub + 1.5f, 0); bool g2 = Ground(beyond, last.yTop + 3f, out var eh);
                    exitNote = g2 ? $"plateau ground y={eh.point.y:F2} (pier top {last.yTop:F2}) normal.y={eh.normal.y:F2}" : "no ground beyond";
                }
                totalPass += pass; totalSteps += r.n;
                sb.AppendLine($"ROUTE {def.name}: base stand=({baseP.x:F1},{baseP.y:F1},{baseP.z:F1}) top landing=({topP.x:F1},{topP.y:F1},{topP.z:F1}) steps={r.n} rise={r.rise:F2} pass={pass}/{r.n} exit: {exitNote}");
                sb.Append(steps);
            }
            sb.AppendLine($"TOTAL {totalPass}/{totalSteps}");
            return sb.ToString();
        }
        public static string WallCheck()
        {
            var sb = new StringBuilder(); var root = ClimbRouteBuilder.ConceptScene().GetRootGameObjects().First(g => g.name == ClimbRouteBuilder.RootName);
            foreach (var w in root.GetComponentsInChildren<Transform>().Where(t => t.name == "Wall"))
            {
                var bc = w.GetComponent<BoxCollider>(); var fwd = w.forward; var outN = -w.right; if (Vector3.Dot(outN, bc.transform.right) > 0) { }
                // sample the outward (front) face: rays toward the wall from in front along the face normal
                float maxNy = 0; int n = 0, hit = 0;
                for (float a = -4.5f; a <= 4.5f; a += 1.5f) for (float y = -3f; y <= 3f; y += 1.5f)
                {
                    var o = w.position + w.forward * a + Vector3.up * y;
                    foreach (var sgn in new[] { 1f, -1f })
                    {
                        var origin = o + w.right * sgn * 6f; n++;
                        if (Physics.Raycast(origin, -w.right * sgn, out var h, 12f, ~0, QueryTriggerInteraction.Ignore) && h.collider.gameObject == w.gameObject) { hit++; maxNy = Mathf.Max(maxNy, Mathf.Abs(h.normal.y)); }
                    }
                }
                sb.AppendLine($"{w.parent.name}/Wall size={bc.size} centre=({w.position.x:F1},{w.position.y:F1},{w.position.z:F1}) length={bc.size.z:F1} height={bc.size.y:F1} max|n.y|={maxNy:F3} rayHits={hit}/{n}");
            }
            return sb.ToString();
        }
        struct LedgeInfoLite { public bool ok; public GameJam.LedgeInfo info; }
    }
}
