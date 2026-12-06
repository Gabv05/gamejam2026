// Jungle_Map_Main layout from the producer's annotated top-down sketch (map_diagram.png, 2026-12-05):
// start circle -> small temple -> Mountain_South summit -> medium temple -> big temple, plus the northern range.
// Part of JungleMapBuilder (partial). Local coordinates are metres in [0, 1000] on X and Z.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace GameJam.Editor
{
    public static partial class JungleMapBuilder
    {
        // ---- sketch calibration ----
        // The sketch is a scene-view top-down rotated 90 degrees: sketch right = local -Z, sketch down = local -X.
        // Map frame in the 748x766 sketch: x 8..745 px, y 35..760 px. Checked against both mountain centres
        // (predicted px (159,209) and (579,568); drawn at about (160,210) and (565,595), i.e. within ~35 m).
        static Vector2 FromSketch(float px, float py) => new Vector2(1000f - (py - 35f) / 725f * 1000f, 1000f - (px - 8f) / 737f * 1000f);

        static readonly Vector2 StartC = FromSketch(105f, 675f);     // "start" circle
        const float StartR = 12f;                                    // small circular area, grass only
        static readonly Vector2 ChevronTip = FromSketch(150f, 490f); // the dog-leg on "Path to big temple"

        class Temple { public string name; public Vector2 c; public float size, apron = 8f, h; public float S => size * 0.5f + apron; }
        // Placeholder cubes. Sketch footprints (~65/93/147 m) are schematic; cube edges keep their 1 : 1.6 : 2.6 ratio.
        static readonly Temple[] s_Temples =
        {
            new Temple { name = "Temple_Small",  c = FromSketch(385f, 675f), size = 10f },
            new Temple { name = "Temple_Medium", c = FromSketch(305f, 545f), size = 16f },
            new Temple { name = "Temple_Big",    c = FromSketch(385f, 365f), size = 26f },
        };
        static float s_StartH;

        // Path 3 corridor: the sketch's "Path to medium temple" band crosses a 70+ m generated hill (x 290-365, z 450-520).
        // Design wins over noise: inside this corridor the ground is cut (never filled) to a shelf falling ~10 % toward the temple.
        static readonly Vector2 Path3Corridor0 = new Vector2(343f, 380f), Path3Corridor1 = new Vector2(300f, 585f);
        static float DesignCut(float x, float z, float h)
        {
            var a = Path3Corridor0; var ab = Path3Corridor1 - a; var p = new Vector2(x, z);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            float d = Vector2.Distance(p, a + ab * t);
            float w = 1f - SmoothStep(35f, 90f, d);
            if (w <= 0f) return h;
            float target = Mathf.Lerp(46f, 24f, t) + 4f * (Fbm(x, z, 70f, 2, 74) - 0.5f);
            return Mathf.Lerp(h, Mathf.Min(h, target), w);
        }

        static float BoxSdf(Vector2 p, Vector2 c, float s)
        {
            float qx = Mathf.Abs(p.x - c.x) - s, qz = Mathf.Abs(p.y - c.y) - s;
            return new Vector2(Mathf.Max(qx, 0), Mathf.Max(qz, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qz), 0f);
        }
        static float StartSdf(float x, float z) => Vector2.Distance(new Vector2(x, z), StartC) - StartR;
        static float TempleSdf(float x, float z, out Temple t)
        {
            t = null; float best = float.MaxValue;
            foreach (var tp in s_Temples) { float d = BoxSdf(new Vector2(x, z), tp.c, tp.S); if (d < best) { best = d; t = tp; } }
            return best;
        }
        static float FeatureSdf(float x, float z) => Mathf.Min(StartSdf(x, z), TempleSdf(x, z, out _));
        // entrance on a plaza edge (or the start circle) facing a target
        static Vector2 Entrance(Temple t, Vector2 toward) { var d = (toward - t.c).normalized; return t.c + d * (t.S + 0.5f); }
        static Vector2 StartExit(Vector2 toward) { var d = (toward - StartC).normalized; return StartC + d * (StartR + 0.5f); }

        // ---- northern range: the sketch's red band, sketch y 137..290 px = local X 648..859, the full Z length ----
        static readonly float RangeX0 = FromSketch(0f, 290f).x, RangeX1 = FromSketch(0f, 137f).x;
        static readonly Vector2 RangePeak = new Vector2(760f, 795f);   // the old Mountain_North summit stays the high point
        static float RangeAxis(float z) => (RangeX0 + RangeX1) * 0.5f + 22f * (Fbm(z, 911f, 260f, 2, 71) - 0.5f) * 2f;
        static float RangeHalfW(float z) => (RangeX1 - RangeX0) * 0.5f * (0.88f + 0.24f * Fbm(z, 733f, 150f, 2, 72));
        // height added by the range (metres) and its 0..1 cross-section weight
        static float RangeLift(float x, float z, out float frac)
        {
            frac = 0f;
            float hw = RangeHalfW(z), u = Mathf.Abs(x - RangeAxis(z)) / hw;
            float rp = Vector2.Distance(new Vector2(x, z), RangePeak);
            if (u >= 1f && rp > 175f) return 0f;
            float cross = u < 1f ? SmoothStep(0f, 1f, 1f - u) : 0f;
            float crest = 80f + 60f * Fbm(z, 517f, 170f, 3, 70);                          // saddles and summits along the crest
            float h = crest * cross;
            if (rp < 175f) h = Mathf.Max(h, 172f * Mathf.Pow(1f - rp / 175f, 1.3f));     // main peak
            h += (Ridged(x, z, 60f, 4, 73) - 0.45f) * 24f * Mathf.Clamp01(h / 60f);        // crags
            frac = Mathf.Clamp01(h / 172f);
            return Mathf.Max(0f, h);
        }
        static float RangeFrac(float x, float z) { RangeLift(x, z, out var f); return f; }
        static bool InRange(float x, float z, float margin = 0f) => x > RangeX0 - margin && x < RangeX1 + margin || Vector2.Distance(new Vector2(x, z), RangePeak) < 175f + margin;

        // ---- flatten the start circle and temple plazas after erosion (levels stored for anchors and cubes) ----
        static void FlattenFeatures(float[,] hn, float step)
        {
            int n = hn.GetLength(0);
            float Level(Func<float, float, bool> inside)
            {
                double s = 0; int c = 0;
                for (int z = 0; z < n; z += 2) for (int x = 0; x < n; x += 2) if (inside(x * step, z * step)) { s += hn[z, x]; c++; }
                return (float)(s / Math.Max(1, c));
            }
            void Apply(Func<float, float, float> sdf, float level, float shoulder, Vector2 c, float reach)
            {
                int x0 = Math.Max(0, (int)((c.x - reach) / step)), x1 = Math.Min(n - 1, (int)((c.x + reach) / step) + 1);
                int z0 = Math.Max(0, (int)((c.y - reach) / step)), z1 = Math.Min(n - 1, (int)((c.y + reach) / step) + 1);
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    {
                        float t = 1f - SmoothStep(0f, shoulder, sdf(x * step, z * step));
                        if (t > 0f) hn[z, x] = Mathf.Lerp(hn[z, x], level, t);
                    }
            }
            float ls = Level((x, z) => StartSdf(x, z) < 0f);
            Apply(StartSdf, ls, 6f, StartC, StartR + 8f); s_StartH = ls * HeightRange;
            foreach (var t in s_Temples)
            {
                var tt = t;
                float lt = Level((x, z) => BoxSdf(new Vector2(x, z), tt.c, tt.S) < 0f);
                Apply((x, z) => BoxSdf(new Vector2(x, z), tt.c, tt.S), lt, 10f, t.c, t.S * 1.5f + 12f);
                t.h = lt * HeightRange;
            }
        }

        // ---- distance to the nearest walkable route (paths, mountain trail, start, plazas) on a 4 m grid ----
        const float ProxCell = 4f;
        static float[] s_Prox; static int s_ProxN;
        static void BuildProximity()
        {
            s_ProxN = Mathf.RoundToInt(Size / ProxCell) + 1;
            s_Prox = new float[s_ProxN * s_ProxN];
            var pts = new List<Vector2>();
            foreach (var t in s_Paths) for (int i = 0; i < t.pts.Count; i += 3) pts.Add(new Vector2(t.pts[i].x, t.pts[i].z));
            foreach (var m in s_Mountains) for (int i = 0; i < m.path.Count; i += 3) pts.Add(new Vector2(m.path[i].x, m.path[i].z));
            var hash = new SpatialHash(32f); for (int i = 0; i < pts.Count; i++) hash.Add(pts[i], 0, i);
            for (int z = 0; z < s_ProxN; z++)
                for (int x = 0; x < s_ProxN; x++)
                {
                    float wx = x * ProxCell, wz = z * ProxCell;
                    float d;
                    var (d1, i1) = hash.Nearest(new Vector2(wx, wz), -1, 48f); d = d1;
                    if (i1 < 0) { var (d2, i2) = hash.Nearest(new Vector2(wx, wz), -1, 150f); d = i2 < 0 ? 150f : d2; }   // Nearest returns maxD when empty; FarK saturates at 130 m
                    d = Mathf.Min(d, Mathf.Max(0f, FeatureSdf(wx, wz)));
                    s_Prox[z * s_ProxN + x] = d;
                }
        }
        static float Prox(float x, float z)
        {
            if (s_Prox == null) return 0f;
            float fx = Mathf.Clamp(x / ProxCell, 0, s_ProxN - 1.001f), fz = Mathf.Clamp(z / ProxCell, 0, s_ProxN - 1.001f);
            int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz; int N = s_ProxN;
            return Mathf.Lerp(Mathf.Lerp(s_Prox[iz * N + ix], s_Prox[iz * N + ix + 1], tx), Mathf.Lerp(s_Prox[(iz + 1) * N + ix], s_Prox[(iz + 1) * N + ix + 1], tx), tz);
        }
        // foliage multiplier: full within ~35 m of a route, down to `floor` beyond ~130 m (performance: far areas are rarely seen up close)
        static float FarK(float x, float z, float floor) => Mathf.Lerp(1f, floor, SmoothStep(35f, 130f, Prox(x, z)));
        // performance thinning (requested 2026-12-06): keep 90% of trees/foliage near the paths, 70% elsewhere (smooth 35-50 m blend, no visible seam)
        const float KeepNearPath = 0.9f, KeepElsewhere = 0.7f;
        static float PerfK(float x, float z) => Mathf.Lerp(KeepNearPath, KeepElsewhere, SmoothStep(35f, 50f, Prox(x, z)));

        // ---- placeholder temples ----
        const string TempleMatPath = "Assets/_Game/Art/Materials/Greybox_Temple.mat";
        static Material EnsureTempleMaterial()
        {
            System.IO.Directory.CreateDirectory("Assets/_Game/Art/Materials");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(TempleMatPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, TempleMatPath);
            }
            mat.SetColor("_BaseColor", new Color(0.66f, 0.62f, 0.55f));
            mat.SetFloat("_Smoothness", 0.15f);
            EditorUtility.SetDirty(mat);
            return mat;
        }
        static void PlaceTemples(Transform parent, Vector3 origin)
        {
            var mat = EnsureTempleMaterial();
            var root = new GameObject("Temples_Placeholder"); root.transform.SetParent(parent, false);
            foreach (var t in s_Temples)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"{t.name}_PlaceholderCube_{t.size:0}m";
                go.transform.SetParent(root.transform, false);
                go.transform.localScale = Vector3.one * t.size;
                go.transform.position = origin + new Vector3(t.c.x, t.h + t.size * 0.5f - 0.3f, t.c.y);   // sunk 0.3 m so no gap shows
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic);
            }
            var st = new GameObject("Start_Area"); st.transform.SetParent(parent, false); st.transform.position = origin + new Vector3(StartC.x, s_StartH, StartC.y);
        }

        // ---- verification of the sketch layout ----
        static string VerifyLayout(Terrain t, List<string> issues)
        {
            var td = t.terrainData; var o = t.transform.position; var col = t.GetComponent<TerrainCollider>();
            BuildProximity();
            var sb = new System.Text.StringBuilder("{");
            var trees = td.treeInstances.Select(ti => new Vector2(ti.position.x * td.size.x, ti.position.z * td.size.z)).ToArray();
            int dw = td.detailWidth; float dc = td.size.x / dw;
            var protos = td.detailPrototypes; var det = new int[protos.Length][,];
            for (int i = 0; i < det.Length; i++) det[i] = td.GetDetailLayer(0, 0, dw, dw, i);
            bool IsGrass(int i) => protos[i].prototype && protos[i].prototype.name.StartsWith("Grass");
            int NonTerrain(Vector3 c, Vector3 half, Func<Vector3, bool> keep)
            {
                int n = 0; foreach (var cc in Physics.OverlapBox(c, half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    if (cc != col && keep(cc.ClosestPoint(c))) n++;
                return n;
            }
            Physics.SyncTransforms();
            // start circle
            {
                int tr = trees.Count(p => Vector2.Distance(p, StartC) < StartR + 0.5f), grassCells = 0, otherCells = 0, cells = 0;
                for (int z = (int)((StartC.y - StartR) / dc); z <= (int)((StartC.y + StartR) / dc); z++)
                    for (int x = (int)((StartC.x - StartR) / dc); x <= (int)((StartC.x + StartR) / dc); x++)
                    {
                        if (Vector2.Distance(new Vector2((x + 0.5f) * dc, (z + 0.5f) * dc), StartC) > StartR) continue;
                        cells++; int g = 0, ot = 0; for (int i = 0; i < det.Length; i++) { if (IsGrass(i)) g += det[i][z, x]; else ot += det[i][z, x]; }
                        if (g > 0) grassCells++; if (ot > 0) otherCells++;
                    }
                var c3 = o + new Vector3(StartC.x, s_StartH + 3f, StartC.y);
                int rocks = NonTerrain(c3, new Vector3(StartR, 4f, StartR), q => Vector2.Distance(new Vector2(q.x - o.x, q.z - o.z), StartC) < StartR);
                if (tr > 0) issues.Add($"start: {tr} trees in the circle");
                if (otherCells > 0) issues.Add($"start: non-grass foliage on {otherCells} cells");
                if (rocks > 0) issues.Add($"start: {rocks} colliders in the circle");
                if (grassCells < cells * 0.3f) issues.Add($"start: grass on only {grassCells}/{cells} cells");
                sb.Append($"\"start\":{{\"centre\":\"{F(StartC.x)},{F(StartC.y)}\",\"radius_m\":{F(StartR)},\"trees\":{tr},\"rock_colliders\":{rocks},\"cells\":{cells},\"grass_cells\":{grassCells},\"non_grass_cells\":{otherCells}}},");
            }
            // temples
            var tl = new List<string>();
            foreach (var tp in s_Temples)
            {
                var go = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(x => x.name.StartsWith(tp.name + "_PlaceholderCube"));
                bool hasCol = go && go.GetComponent<BoxCollider>(); float posErr = go ? Vector2.Distance(new Vector2(go.position.x - o.x, go.position.z - o.z), tp.c) : -1f;
                float hmin = float.MaxValue, hmax = float.MinValue;
                for (float z = -tp.S; z <= tp.S; z += 2f) for (float x = -tp.S; x <= tp.S; x += 2f)
                    { if (Mathf.Abs(x) < tp.size * 0.5f + 0.5f && Mathf.Abs(z) < tp.size * 0.5f + 0.5f) continue; float h = Height(tp.c.x + x, tp.c.y + z); hmin = Mathf.Min(hmin, h); hmax = Mathf.Max(hmax, h); }
                int tr = trees.Count(p => BoxSdf(p, tp.c, tp.S) < 0.5f);
                bool cubeOnGround = go && Mathf.Abs(go.position.y - go.localScale.y * 0.5f - (tp.h + o.y)) < 0.6f;
                if (!go) issues.Add($"{tp.name}: placeholder cube missing"); else if (!hasCol) issues.Add($"{tp.name}: no collider");
                if (tr > 0) issues.Add($"{tp.name}: {tr} trees on the plaza");
                if (hmax - hmin > 1.0f) issues.Add($"{tp.name}: plaza not level ({F(hmax - hmin)} m)");
                if (go && !cubeOnGround) issues.Add($"{tp.name}: cube not seated on the plaza");
                tl.Add($"{{\"name\":\"{tp.name}\",\"centre\":\"{F(tp.c.x)},{F(tp.c.y)}\",\"cube_m\":{F(tp.size)},\"plaza_m\":{F(tp.S * 2f)},\"cube\":{(go != null).ToString().ToLower()},\"collider\":{hasCol.ToString().ToLower()},\"pos_err_m\":{F(posErr)},\"plaza_relief_m\":{F(hmax - hmin)},\"trees_on_plaza\":{tr},\"seated\":{cubeOnGround.ToString().ToLower()}}}");
            }
            sb.Append("\"temples\":[" + string.Join(",", tl) + "],");
            // chain: each leg starts where the previous one ended (same plaza / trailhead)
            var chain = new List<string>();
            for (int i = 0; i + 1 < s_Paths.Count; i++)
            {
                var e = s_Paths[i].pts[s_Paths[i].pts.Count - 1]; var b = s_Paths[i + 1].pts[0];
                float gap = Vector2.Distance(new Vector2(e.x, e.z), new Vector2(b.x, b.z));
                var feat = s_Temples.FirstOrDefault(tp => BoxSdf(new Vector2(e.x, e.z), tp.c, tp.S) < 1.5f);
                float allowed = feat != null ? feat.S * 2.9f : 3f;    // across a plaza, or the same trailhead point
                if (gap > allowed) issues.Add($"{s_Paths[i].name} -> {s_Paths[i + 1].name}: gap {F(gap)} m");
                chain.Add($"\"{s_Paths[i].name}->{s_Paths[i + 1].name}\":{F(gap)}");
            }
            if (s_Paths.Count > 0 && Vector2.Distance(new Vector2(s_Paths[0].pts[0].x, s_Paths[0].pts[0].z), StartC) > StartR + 2f) issues.Add("Path 1 does not start at the start circle");
            sb.Append("\"chain_gaps_m\":{" + string.Join(",", chain) + "},");
            // guidance: the spawn camera faces down Path 1
            var cam = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(c => c.CompareTag("MainCamera"));
            float dot = -1f;
            if (cam && s_Paths.Count > 0) { var q = s_Paths[0].pts[Mathf.Min(30, s_Paths[0].pts.Count - 1)]; var dir = (o + new Vector3(q.x, Height(q.x, q.z) + 1.5f, q.z) - cam.transform.position); dir.y = 0; var fw = cam.transform.forward; fw.y = 0; dot = Vector3.Dot(fw.normalized, dir.normalized); }
            if (dot < 0.7f) issues.Add($"spawn camera faces away from Path 1 (dot {F(dot)})");
            sb.Append($"\"spawn_facing_dot\":{F(dot)},");
            // foliage near vs far from the route
            double nearA = 0, farA = 0; int nearT = 0, farT = 0; double nearD = 0, farD = 0; int nearC = 0, farC = 0;
            for (float z = 2; z < Size; z += 4f) for (float x = 2; x < Size; x += 4f)
                {
                    float pr = Prox(x, z); bool near = pr < 30f, far = pr > 130f; if (!near && !far) continue;
                    int ix = Mathf.Clamp((int)(x / dc), 0, dw - 1), iz = Mathf.Clamp((int)(z / dc), 0, dw - 1); int sum = 0; for (int i = 0; i < det.Length; i++) sum += det[i][iz, ix];
                    if (near) { nearA += 16; nearD += sum; nearC++; } else { farA += 16; farD += sum; farC++; }
                }
            foreach (var p in trees) { float pr = Prox(p.x, p.y); if (pr < 30f) nearT++; else if (pr > 130f) farT++; }
            double tNear = nearT / Math.Max(1, nearA) * 10000, tFar = farT / Math.Max(1, farA) * 10000;
            if (farA > 0 && tFar >= tNear) issues.Add("tree density far from the route is not lower than near it");
            sb.Append($"\"foliage\":{{\"near_lt30m_ha\":{F((float)(nearA / 10000))},\"far_gt130m_ha\":{F((float)(farA / 10000))},\"trees_per_ha_near\":{F((float)tNear)},\"trees_per_ha_far\":{F((float)tFar)},\"detail_density_near\":{F((float)(nearD / Math.Max(1, nearC)))},\"detail_density_far\":{F((float)(farD / Math.Max(1, farC)))}}},");
            // range: continuous along its whole length (no gorge or pass lower than 60 m on the crest line)
            float rmax = 0, rmin = float.MaxValue, rminZ = 0;
            for (float z = 30; z <= Size - 30; z += 5) { float best = 0; for (float dx = -40; dx <= 40; dx += 5) best = Mathf.Max(best, Height(RangeAxis(z) + dx, z)); rmax = Mathf.Max(rmax, best); if (best < rmin) { rmin = best; rminZ = z; } }
            if (rmin < 60f) issues.Add($"range crest drops to {F(rmin)} m at z {F(rminZ)} (gap)");
            sb.Append($"\"range\":{{\"x\":\"{F(RangeX0)}..{F(RangeX1)}\",\"crest_max_m\":{F(rmax)},\"crest_min_m\":{F(rmin)},\"crest_min_at_z\":{F(rminZ)}}},");
            // no path texture left anywhere except the sketch paths, the mountain trail, the plazas and the start
            BuildRoadField();
            int pl = Array.FindIndex(td.terrainLayers, l => l && l.name == "RockyTrail"); int stray = 0, strayMax = 0; var al = td.GetAlphamaps(0, 0, td.alphamapWidth, td.alphamapHeight); float ac = td.size.x / td.alphamapWidth;
            if (pl >= 0) for (int z = 0; z < td.alphamapHeight; z += 2) for (int x = 0; x < td.alphamapWidth; x += 2)
                    {
                        if (al[z, x, pl] < 0.3f) continue; float wx = (x + 0.5f) * ac, wz = (z + 0.5f) * ac;
                        if (WalkEdgeDist(wx, wz) > 3f && FeatureSdf(wx, wz) > 2f) stray++;
                    }
            if (stray > 0) issues.Add($"path texture on {stray} sampled cells away from the sketch routes");
            // enclosure: every 8 m on both sides, a tree or rock stands 6-16 m beyond the path edge
            var th = new SpatialHash(8f); for (int i = 0; i < trees.Length; i++) th.Add(trees[i], 0, i);
            var enc = new List<string>(); int encAll = 0, smpAll = 0;
            foreach (var pth in s_Paths)
            {
                int smp = 0, ok = 0;
                for (int i = 4; i < pth.pts.Count - 4; i += 8)
                {
                    var q = pth.pts[i]; var q2 = pth.pts[i + 1]; var tan = new Vector2(q2.x - q.x, q2.z - q.z).normalized; var lat = new Vector2(-tan.y, tan.x);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var c = new Vector2(q.x, q.z) + lat * side * (pth.w[i] * 0.5f + 11f);
                        if (FeatureSdf(c.x, c.y) < 4f || WalkEdgeDist(c.x, c.y) < 5f) continue;   // plaza/start openings and junctions
                        smp++;
                        bool hit = th.CountWithin(c, 6f) > 0;
                        if (!hit) { var hc = o + new Vector3(c.x, Height(c.x, c.y) + 2f, c.y); foreach (var cc in Physics.OverlapSphere(hc, 6f, ~0, QueryTriggerInteraction.Ignore)) if (cc != col) { hit = true; break; } }
                        if (hit) ok++;
                    }
                }
                encAll += ok; smpAll += smp;
                enc.Add($"\"{pth.name}\":{F(ok / (float)Math.Max(1, smp))}");
            }
            float encR = encAll / (float)Math.Max(1, smpAll);
            if (encR < 0.8f) issues.Add($"paths enclosed on only {F(encR * 100f)} % of side samples");
            sb.Append($"\"stray_path_texture_cells\":{stray},\"enclosure\":{{\"all\":{F(encR)}," + string.Join(",", enc) + "}");
            return sb.Append("}").ToString();
        }
    }
}
