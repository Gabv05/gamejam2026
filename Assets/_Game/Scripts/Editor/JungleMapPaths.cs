// Jungle_Map_Main path network: slope-aware A* routes, graded height profiles cut into the terrain, a dedicated
// RockyTrail terrain layer (CC0, Poly Haven rocky_trail, see Docs/Assets.csv TEX-PATH-001), and verification helpers.
// Part of JungleMapBuilder (partial). Local coordinates are metres in [0, 1000] on X and Z.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GameJam.Editor
{
    public static partial class JungleMapBuilder
    {
        const string PathTexDir = "Assets/_Game/Art/Textures/Terrain";
        const string PathDiffuse = PathTexDir + "/rocky_trail_diff_1k.jpg";
        const string PathNormal = PathTexDir + "/rocky_trail_nor_gl_1k.jpg";
        const string PathMask = PathTexDir + "/RockyTrail_mask.png";
        const string PathLayerPath = LevelDir + "/RockyTrail.terrainlayer";
        const string PathSourceDir = "SourceArt/Textures/rocky_trail";
        const string PathsJson = LevelDir + "/Jungle_Paths.json";

        class Trail
        {
            public string name; public float baseW;
            public List<Vector3> pts = new List<Vector3>();   // local metres, 1 m spacing, y = graded profile height
            public List<float> w = new List<float>();         // walkable width per point
            public string from, to;
            public SpatialHash hash;
            public void Index() { hash = new SpatialHash(4f); for (int i = 0; i < pts.Count; i++) hash.Add(new Vector2(pts[i].x, pts[i].z), 0f, i); }
        }
        static List<Trail> s_Paths = new List<Trail>();

        // nearest path (not mountain trail): horizontal distance, half width there, profile height
        static float RoadDist(float x, float z, out float halfW, out float roadH)
        {
            halfW = 0; roadH = 0; float best = float.MaxValue;
            foreach (var t in s_Paths)
            {
                var (d, i) = t.hash.Nearest(new Vector2(x, z), -1, 14f);
                if (i >= 0 && d < best) { best = d; halfW = t.w[i] * 0.5f; roadH = t.pts[i].y; }
            }
            return best;
        }
        // Road distance field on the 1024 splat/detail grid (cell centres), stamped from path segments: exact at cell centres.
        const int FieldRes = 1024;
        static float[] s_RoadD, s_RoadHW;
        static void BuildRoadField()
        {
            s_RoadD = new float[FieldRes * FieldRes]; s_RoadHW = new float[FieldRes * FieldRes];
            for (int i = 0; i < s_RoadD.Length; i++) s_RoadD[i] = float.MaxValue;
            float cell = Size / FieldRes;
            foreach (var t in s_Paths)
                for (int i = 1; i < t.pts.Count; i++)
                {
                    var a = new Vector2(t.pts[i - 1].x, t.pts[i - 1].z); var b = new Vector2(t.pts[i].x, t.pts[i].z);
                    float hw = 0.5f * Mathf.Max(t.w[i - 1], t.w[i]), reach = hw + 8f;
                    int x0 = Math.Max(0, (int)((Mathf.Min(a.x, b.x) - reach) / cell)), x1 = Math.Min(FieldRes - 1, (int)((Mathf.Max(a.x, b.x) + reach) / cell));
                    int z0 = Math.Max(0, (int)((Mathf.Min(a.y, b.y) - reach) / cell)), z1 = Math.Min(FieldRes - 1, (int)((Mathf.Max(a.y, b.y) + reach) / cell));
                    var ab = b - a; float l2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
                    for (int z = z0; z <= z1; z++)
                        for (int x = x0; x <= x1; x++)
                        {
                            var c = new Vector2((x + 0.5f) * cell, (z + 0.5f) * cell);
                            float tt = Mathf.Clamp01(Vector2.Dot(c - a, ab) / l2);
                            float d = Vector2.Distance(c, a + ab * tt);
                            int k = z * FieldRes + x;
                            float hwi = Mathf.Lerp(t.w[i - 1], t.w[i], tt) * 0.5f;
                            if (s_RoadD[k] == float.MaxValue || d - hwi < s_RoadD[k] - s_RoadHW[k]) { s_RoadD[k] = d; s_RoadHW[k] = hwi; }
                        }
                }
        }
        static float RoadField(float x, float z, out float halfW)
        {
            halfW = 0; if (s_RoadD == null) return float.MaxValue;
            float cell = Size / FieldRes;
            int ix = Mathf.Clamp((int)(x / cell), 0, FieldRes - 1), iz = Mathf.Clamp((int)(z / cell), 0, FieldRes - 1);
            int k = iz * FieldRes + ix; halfW = s_RoadHW[k]; return s_RoadD[k];
        }
        // distance outside the walkable edge of ANY path or mountain trail (negative = on the walking surface)
        static float WalkEdgeDist(float x, float z)
        {
            float e = float.MaxValue;
            float d = RoadField(x, z, out var hw); if (d < float.MaxValue) e = d - hw;
            float dm = PathDist(x, z, out _, out var mt); if (mt != null) e = Mathf.Min(e, dm - mt.trailW * 0.5f);
            return e;
        }
        // every walking line with its width, for rock clearance and walk tests
        static IEnumerable<(string name, List<Vector3> pts, Func<int, float> width)> WalkLines()
        {
            foreach (var m in s_Mountains) { var mm = m; yield return (mm.name + "_Trail", mm.path, i => mm.trailW); }
            foreach (var t in s_Paths) { var tt = t; yield return (tt.name, tt.pts, i => tt.w[i]); }
        }

        // ---------------- terrain layer ----------------
        static TerrainLayer EnsurePathLayer()
        {
            Directory.CreateDirectory(PathTexDir);
            // mask map (R metallic, G occlusion, B height, A smoothness) from the Poly Haven ARM + displacement masters
            if (!File.Exists(PathMask))
            {
                var arm = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                var disp = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                arm.LoadImage(File.ReadAllBytes(PathSourceDir + "/rocky_trail_arm_1k.jpg"));
                disp.LoadImage(File.ReadAllBytes(PathSourceDir + "/rocky_trail_disp_1k.jpg"));
                var a = arm.GetPixels32(); var dsp = disp.GetPixels32();
                var o = new Color32[a.Length];
                for (int i = 0; i < a.Length; i++) o[i] = new Color32(a[i].b, a[i].r, dsp[i].r, (byte)(255 - a[i].g));
                var mask = new Texture2D(arm.width, arm.height, TextureFormat.RGBA32, false, true);
                mask.SetPixels32(o); mask.Apply();
                File.WriteAllBytes(PathMask, mask.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(arm); UnityEngine.Object.DestroyImmediate(disp); UnityEngine.Object.DestroyImmediate(mask);
                AssetDatabase.ImportAsset(PathMask);
            }
            void Imp(string p, bool normal, bool srgb)
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                bool dirty = false;
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
                if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
                if (ti.maxTextureSize != 1024) { ti.maxTextureSize = 1024; dirty = true; }
                if (ti.anisoLevel != 4) { ti.anisoLevel = 4; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }
            Imp(PathDiffuse, false, true); Imp(PathNormal, true, false); Imp(PathMask, false, false);
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(PathLayerPath);
            if (layer == null) { layer = new TerrainLayer(); AssetDatabase.CreateAsset(layer, PathLayerPath); }
            layer.name = "RockyTrail";
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(PathDiffuse);
            layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(PathNormal);
            layer.maskMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(PathMask);
            layer.normalScale = 1f;
            layer.tileSize = new Vector2(4f, 4f);
            layer.diffuseRemapMin = Vector4.zero; layer.diffuseRemapMax = new Vector4(1.12f, 1.08f, 1.02f, 1f);   // lift a touch toward the pack's bright palette
            layer.maskMapRemapMin = Vector4.zero; layer.maskMapRemapMax = Vector4.one;
            EditorUtility.SetDirty(layer);
            AssetDatabase.SaveAssets();
            return layer;
        }

        // ---------------- routing ----------------
        const float RouteCell = 4f;
        const float MaxGrade = 0.16f;   // design grade <= 16 % (9 deg): straighter routes that keep to the sketch; player slope limit is 45 deg, mountain trail runs ~17 %

        static float SampleHn(float[,] hn, float step, float x, float z)
        {
            int n = hn.GetLength(0);
            float fx = Mathf.Clamp(x / step, 0, n - 1.001f), fz = Mathf.Clamp(z / step, 0, n - 1.001f);
            int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz;
            float h = Mathf.Lerp(Mathf.Lerp(hn[iz, ix], hn[iz, ix + 1], tx), Mathf.Lerp(hn[iz + 1, ix], hn[iz + 1, ix + 1], tx), tz);
            return h * HeightRange;
        }

        static List<Vector2> AStar(float[,] hn, float step, Vector2 from, Vector2 to, bool[] reuse)
        {
            int N = Mathf.RoundToInt(Size / RouteCell) + 1;
            Func<int, int, float> H = (x, z) => SampleHn(hn, step, x * RouteCell, z * RouteCell);
            var hgrid = new float[N * N];
            for (int z = 0; z < N; z++) for (int x = 0; x < N; x++) hgrid[z * N + x] = H(x, z);
            // static per-cell multipliers
            var mult = new float[N * N]; var blocked = new bool[N * N];
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    float wx = x * RouteCell, wz = z * RouteCell; int id = z * N + x;
                    // slope from the grid
                    int x0 = Math.Max(0, x - 1), x1 = Math.Min(N - 1, x + 1), z0 = Math.Max(0, z - 1), z1 = Math.Min(N - 1, z + 1);
                    float gx = (hgrid[z * N + x1] - hgrid[z * N + x0]) / ((x1 - x0) * RouteCell), gz = (hgrid[z1 * N + x] - hgrid[z0 * N + x]) / ((z1 - z0) * RouteCell);
                    float slopeDeg = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
                    float m = 0.72f + 0.6f * Fbm(wx, wz, 90f, 3, 60);                       // meander
                    m += Mathf.Max(0f, slopeDeg - 14f) * 0.12f;                              // stay off steep side-slopes
                    if (ClearingMask(wx, wz) > 0.5f) m *= 0.8f;                              // trails like clearings
                    foreach (var mt in s_Mountains)
                    {
                        float r = Vector2.Distance(new Vector2(wx, wz), mt.c);
                        float ang = Mathf.Atan2(wz - mt.c.y, wx - mt.c.x);
                        if (r < mt.Rat(ang) * 0.93f) blocked[id] = true;                     // never over a mountain face
                        else if (r < mt.Rat(ang) * 1.15f) m += 1.5f;
                    }
                    { float ts = TempleSdf(wx, wz, out var tp); if (ts < -(tp.apron - 2f)) blocked[id] = true; }   // never through a temple cube
                    if (reuse != null && reuse[id] && Vector2.Distance(new Vector2(wx, wz), from) > 30f) m *= 1.8f;   // sketch legs are separate lanes: avoid earlier paths except where a leg starts
                    mult[id] = m;
                }
            int Cell(Vector2 p) => Mathf.Clamp(Mathf.RoundToInt(p.y / RouteCell), 0, N - 1) * N + Mathf.Clamp(Mathf.RoundToInt(p.x / RouteCell), 0, N - 1);
            int s = Cell(from), g = Cell(to);
            blocked[s] = false; blocked[g] = false;
            // let the goal be reached even if it sits on a blocked ring (trailheads): unblock a small disc around it
            for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++)
                {
                    int gx2 = g % N + dx, gz2 = g / N + dz; if (gx2 < 0 || gz2 < 0 || gx2 >= N || gz2 >= N) continue;
                    blocked[gz2 * N + gx2] = false;
                }
            var dirs = new (int dx, int dz)[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1), (2, 1), (2, -1), (-2, 1), (-2, -1), (1, 2), (1, -2), (-1, 2), (-1, -2) };
            var gScore = new float[N * N]; for (int i = 0; i < gScore.Length; i++) gScore[i] = float.MaxValue;
            var came = new int[N * N]; for (int i = 0; i < came.Length; i++) came[i] = -1;
            var closed = new bool[N * N];
            var open = new SortedSet<(float f, int id)>();
            gScore[s] = 0; open.Add((0, s));
            int gxg = g % N, gzg = g / N;
            while (open.Count > 0)
            {
                var cur = open.Min; open.Remove(cur);
                int c = cur.id; if (closed[c]) continue; closed[c] = true;
                if (c == g) break;
                int cx = c % N, cz = c / N;
                foreach (var (dx, dz) in dirs)
                {
                    int nx = cx + dx, nz = cz + dz; if (nx < 0 || nz < 0 || nx >= N || nz >= N) continue;
                    int nid = nz * N + nx; if (blocked[nid] || closed[nid]) continue;
                    {   // no corner cutting: cells the move passes over must be open too
                        int sx = Math.Sign(dx), sz = Math.Sign(dz); bool cut = false;
                        if (Math.Abs(dx) == 2) cut = blocked[cz * N + cx + sx] || blocked[(cz + dz) * N + cx + sx];
                        else if (Math.Abs(dz) == 2) cut = blocked[(cz + sz) * N + cx] || blocked[(cz + sz) * N + cx + dx];
                        else if (dx != 0 && dz != 0) cut = blocked[cz * N + cx + dx] || blocked[(cz + dz) * N + cx];
                        if (cut) continue;
                    }
                    float len = Mathf.Sqrt(dx * dx + dz * dz) * RouteCell;
                    float grade = Mathf.Abs(hgrid[nid] - hgrid[c]) / len;
                    float cost = len * 0.5f * (mult[c] + mult[nid]) * (1f + 25f * grade * grade) + (grade > MaxGrade ? len * 60f * (grade - MaxGrade) : 0f);
                    float ng = gScore[c] + cost;
                    if (ng < gScore[nid])
                    {
                        gScore[nid] = ng; came[nid] = c;
                        float hh = Mathf.Sqrt((nx - gxg) * (nx - gxg) + (nz - gzg) * (nz - gzg)) * RouteCell * 0.25f;
                        open.Add((ng + hh + nid * 1e-9f, nid));
                    }
                }
            }
            var cells = new List<Vector2>();
            for (int c = g; c != -1; c = came[c]) cells.Add(new Vector2((c % N) * RouteCell, (c / N) * RouteCell));
            cells.Reverse();
            if (cells.Count < 2 || cells[0] != new Vector2((s % N) * RouteCell, (s / N) * RouteCell)) throw new Exception($"A* found no route {from} -> {to}");
            cells[0] = from; cells[cells.Count - 1] = to;
            return cells;
        }

        static List<Vector2> Chaikin(List<Vector2> p, int iters)
        {
            for (int k = 0; k < iters; k++)
            {
                var q = new List<Vector2> { p[0] };
                for (int i = 0; i < p.Count - 1; i++) { q.Add(Vector2.Lerp(p[i], p[i + 1], 0.25f)); q.Add(Vector2.Lerp(p[i], p[i + 1], 0.75f)); }
                q.Add(p[p.Count - 1]); p = q;
            }
            return p;
        }
        static List<Vector2> Rdp(List<Vector2> p, float eps)
        {
            if (p.Count < 3) return new List<Vector2>(p);
            int idx = -1; float dmax = 0; var a = p[0]; var b = p[p.Count - 1]; var ab = b - a; float l = ab.magnitude;
            for (int i = 1; i < p.Count - 1; i++)
            {
                float d = l < 1e-4f ? Vector2.Distance(p[i], a) : Mathf.Abs(ab.x * (a.y - p[i].y) - ab.y * (a.x - p[i].x)) / l;
                if (d > dmax) { dmax = d; idx = i; }
            }
            if (dmax <= eps) return new List<Vector2> { a, b };
            var left = Rdp(p.GetRange(0, idx + 1), eps); var right = Rdp(p.GetRange(idx, p.Count - idx), eps);
            left.RemoveAt(left.Count - 1); left.AddRange(right); return left;
        }
        static List<Vector2> CatmullRom(List<Vector2> k, float step)
        {
            var o = new List<Vector2>();
            for (int i = 0; i < k.Count - 1; i++)
            {
                Vector2 p0 = i > 0 ? k[i - 1] : 2 * k[i] - k[i + 1], p1 = k[i], p2 = k[i + 1], p3 = i + 2 < k.Count ? k[i + 2] : 2 * k[i + 1] - k[i];
                float t0 = 0, t1 = t0 + Mathf.Sqrt(Mathf.Max(1e-3f, Vector2.Distance(p0, p1))), t2 = t1 + Mathf.Sqrt(Mathf.Max(1e-3f, Vector2.Distance(p1, p2))), t3 = t2 + Mathf.Sqrt(Mathf.Max(1e-3f, Vector2.Distance(p2, p3)));
                int n = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(p1, p2) / (step * 0.5f)));
                for (int j = 0; j < n; j++)
                {
                    float t = Mathf.Lerp(t1, t2, j / (float)n);
                    Vector2 A1 = (t1 - t) / (t1 - t0) * p0 + (t - t0) / (t1 - t0) * p1, A2 = (t2 - t) / (t2 - t1) * p1 + (t - t1) / (t2 - t1) * p2, A3 = (t3 - t) / (t3 - t2) * p2 + (t - t2) / (t3 - t2) * p3;
                    Vector2 B1 = (t2 - t) / (t2 - t0) * A1 + (t - t0) / (t2 - t0) * A2, B2 = (t3 - t) / (t3 - t1) * A2 + (t - t1) / (t3 - t1) * A3;
                    o.Add((t2 - t) / (t2 - t1) * B1 + (t - t1) / (t2 - t1) * B2);
                }
            }
            o.Add(k[k.Count - 1]);
            return o;
        }
        static List<Vector2> Resample(List<Vector2> p, float d)
        {
            var o = new List<Vector2> { p[0] }; float carry = 0;
            for (int i = 1; i < p.Count; i++)
            {
                var a = p[i - 1]; var b = p[i]; float seg = Vector2.Distance(a, b); float t = d - carry;
                while (t <= seg) { o.Add(Vector2.Lerp(a, b, t / seg)); t += d; }
                carry = seg - (t - d);
            }
            if (Vector2.Distance(o[o.Count - 1], p[p.Count - 1]) > 0.3f) o.Add(p[p.Count - 1]);
            return o;
        }

        // Builds every path, cutting each into hn before the next is routed (later paths meet earlier ones on grade).
        static void BuildPaths(float[,] hn, float step)
        {
            s_Paths = new List<Trail>();
            int N = Mathf.RoundToInt(Size / RouteCell) + 1;
            var reuse = new bool[N * N];
            var ms = s_Mountains.First(m => m.name == "Mountain_South");
            Vector2 TH(Mountain m) => new Vector2(m.path[0].x, m.path[0].z);
            var tS = s_Temples[0]; var tM = s_Temples[1]; var tB = s_Temples[2]; var th = TH(ms); float thH = ms.path[0].y;
            // waypoints are read off the sketch strokes (FromSketch px): the band centre of Path 1 and its ford at local x 150 (inside the band), Path 3's 'up then left' (leaves the mountain, then runs the designed corridor cut through the hill to the medium temple), the upper arm of Path 4
            // the producer's sketch, in order: start -> small temple -> mountain (spiral trail to the summit) -> medium temple -> big temple
            var plan = new List<(string name, float w, Vector2[] wps, string from, string to, float? h0, float? h1)>
            {
                ("Path_1_Start_To_Small_Temple",   4.2f, new[] { StartExit(tS.c), FromSketch(245f, 676f), new Vector2(150f, CreekZ(150f)), Entrance(tS, new Vector2(150f, CreekZ(150f))) }, "Start", tS.name, s_StartH, tS.h),
                ("Path_2_Small_Temple_To_Mountain", 4.0f, new[] { Entrance(tS, th), th }, tS.name, "Mountain_South trailhead (spiral trail to the summit)", tS.h, thH),
                ("Path_3_Mountain_To_Medium_Temple",4.0f, new[] { th, Path3Corridor0, Entrance(tM, Path3Corridor0) }, "Mountain_South trailhead", tM.name, thH, tM.h),
                ("Path_4_Medium_To_Big_Temple",     4.2f, new[] { Entrance(tM, ChevronTip), ChevronTip, FromSketch(240f, 445f), Entrance(tB, FromSketch(240f, 445f)) }, tM.name, tB.name, tM.h, tB.h),
            };
            int pi = 0;
            foreach (var (name, w, wps, from, to, h0, h1) in plan)
            {
                var poly = new List<Vector2>();
                for (int k = 0; k < wps.Length - 1; k++)
                {
                    var leg = AStar(hn, step, wps[k], wps[k + 1], reuse);
                    if (poly.Count > 0) leg.RemoveAt(0);
                    poly.AddRange(leg);
                    // the next leg (and later paths) keep their own lane: mark this leg's cells dilated by 2 cells (8 m)
                    foreach (var c in leg)
                    {
                        int cx = Mathf.RoundToInt(c.x / RouteCell), cz = Mathf.RoundToInt(c.y / RouteCell);
                        for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) { int xx = cx + dx, zz = cz + dz; if (xx >= 0 && zz >= 0 && xx < N && zz < N) reuse[zz * N + xx] = true; }
                    }
                }
                var pts = Resample(CatmullRom(Rdp(poly, 4f), 1f), 1f);
                var t = new Trail { name = name, baseW = w, from = from, to = to };
                // profile: terrain under the line, smoothed, anchored, then grade-clamped both ways
                var h = pts.Select(p => SampleHn(hn, step, p.x, p.y)).ToArray();
                var hs = new float[h.Length];
                for (int i = 0; i < h.Length; i++) { float s = 0; int c = 0; for (int j = Math.Max(0, i - 12); j <= Math.Min(h.Length - 1, i + 12); j++) { s += h[j]; c++; } hs[i] = s / c; }
                // anchors: an existing path at the start/end, or a trailhead design height
                float? a0 = null, a1 = null;
                var e0 = pts[0]; var e1 = pts[pts.Count - 1];
                if (s_Paths.Count > 0) { var d0 = RoadDist(e0.x, e0.y, out _, out var rh0); if (d0 < 3f) a0 = rh0; var d1 = RoadDist(e1.x, e1.y, out _, out var rh1); if (d1 < 3f) a1 = rh1; }
                if (h0.HasValue) a0 = h0; if (h1.HasValue) a1 = h1;
                var fixedH = new bool[hs.Length];
                if (s_Paths.Count > 0)
                    for (int i = 0; i < hs.Length; i++)
                    {
                        float dd = RoadDist(pts[i].x, pts[i].y, out var ehw, out var eh);
                        if (dd < ehw + 0.5f) { hs[i] = eh; fixedH[i] = true; }
                    }
                // on its own plaza / start circle a path is exactly level with it
                for (int i = 0; i < hs.Length; i++)
                {
                    foreach (var tp in s_Temples) if ((tp.name == from || tp.name == to) && BoxSdf(pts[i], tp.c, tp.S) < 0.5f) { hs[i] = tp.h; fixedH[i] = true; }
                    if (from == "Start" && StartSdf(pts[i].x, pts[i].y) < 0.5f) { hs[i] = s_StartH; fixedH[i] = true; }
                }
                int ramp = Math.Min(40, hs.Length / 3);
                if (a0.HasValue) { float d = a0.Value - hs[0]; for (int i = 0; i < ramp; i++) if (!fixedH[i]) hs[i] += d * (1f - i / (float)ramp); fixedH[0] = true; hs[0] = a0.Value; }
                if (a1.HasValue) { float d = a1.Value - hs[hs.Length - 1]; for (int i = 0; i < ramp; i++) if (!fixedH[hs.Length - 1 - i]) hs[hs.Length - 1 - i] += d * (1f - i / (float)ramp); fixedH[hs.Length - 1] = true; hs[hs.Length - 1] = a1.Value; }
                for (int pass = 0; pass < 3; pass++)
                {
                    for (int i = 1; i < hs.Length; i++) if (!fixedH[i]) hs[i] = Mathf.Clamp(hs[i], hs[i - 1] - MaxGrade, hs[i - 1] + MaxGrade);
                    for (int i = hs.Length - 2; i >= 0; i--) if (!fixedH[i]) hs[i] = Mathf.Clamp(hs[i], hs[i + 1] - MaxGrade, hs[i + 1] + MaxGrade);
                }
                for (int i = 0; i < pts.Count; i++)
                {
                    t.pts.Add(new Vector3(pts[i].x, hs[i], pts[i].y));
                    t.w.Add(w * (0.82f + 0.36f * Fbm(i * 1f, pi * 97f, 45f, 2, 61)));   // width breathes along the path
                }
                t.Index();
                CarvePath(hn, step, t);
                s_Paths.Add(t);
                // mark cells for reuse by later paths
                foreach (var p in t.pts)
                {
                    int cx = Mathf.RoundToInt(p.x / RouteCell), cz = Mathf.RoundToInt(p.z / RouteCell);
                    if (cx >= 0 && cz >= 0 && cx < N && cz < N) reuse[cz * N + cx] = true;
                }
                pi++;
            }
        }

        static void CarvePath(float[,] hn, float step, Trail t)
        {
            int n = hn.GetLength(0);
            const float shoulder = 4.5f;
            // plazas and the start circle: a path may ramp onto the edge of the ones it starts/ends at, and keeps 4 m clear of all others
            var e0 = new Vector2(t.pts[0].x, t.pts[0].z); var e1 = new Vector2(t.pts[t.pts.Count - 1].x, t.pts[t.pts.Count - 1].z);
            bool Own(Func<Vector2, float> sdf) => sdf(e0) < 2f || sdf(e1) < 2f;
            float Protect(float x, float z)
            {
                float k = 1f; var p = new Vector2(x, z);
                foreach (var tp in s_Temples) { var tt2 = tp; float sd = BoxSdf(p, tp.c, tp.S); k = Mathf.Min(k, Own(q => BoxSdf(q, tt2.c, tt2.S)) ? SmoothStep(-1.5f, 0f, sd) : SmoothStep(0f, 4f, sd)); }
                float ss = StartSdf(x, z); k = Mathf.Min(k, Own(q => StartSdf(q.x, q.y)) ? SmoothStep(-1.5f, 0f, ss) : SmoothStep(0f, 4f, ss));
                return k;
            }
            var bestD = new Dictionary<int, (float d, float h, float hw)>();
            for (int i = 0; i < t.pts.Count; i++)
            {
                var p = t.pts[i]; float hw = t.w[i] * 0.5f, reach = hw + shoulder;
                int x0 = Math.Max(0, (int)((p.x - reach) / step)), x1 = Math.Min(n - 1, (int)((p.x + reach) / step) + 1);
                int z0 = Math.Max(0, (int)((p.z - reach) / step)), z1 = Math.Min(n - 1, (int)((p.z + reach) / step) + 1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float d = new Vector2(x * step - p.x, z * step - p.z).magnitude;
                        int key = z * n + x;
                        if (!bestD.TryGetValue(key, out var b) || d < b.d) bestD[key] = (d, p.y, hw);
                    }
            }
            foreach (var kv in bestD)
            {
                var (d, h, hw) = kv.Value;
                float tt = 1f - SmoothStep(hw + 0.3f, hw + shoulder, d);
                if (tt <= 0f) continue;
                int z = kv.Key / n, x = kv.Key % n;
                if (s_Paths.Count > 0) { float de = RoadDist(x * step, z * step, out var ehw, out _) - ehw; if (de < 3f) tt *= SmoothStep(0.3f, 3f, de); if (tt <= 0f) continue; }
                tt *= Protect(x * step, z * step); if (tt <= 0f) continue;
                hn[z, x] = Mathf.Lerp(hn[z, x], h / HeightRange, tt);
            }
        }

        // ---------------- persistence (for Verify and for gameplay: AI routes, waypoints) ----------------
        static void SavePaths()
        {
            var sb = new StringBuilder("{\"units\":\"metres, local terrain space [0,1000]; world = local + (-500,0,-500)\",\"paths\":[");
            sb.Append(string.Join(",", s_Paths.Select(t => $"{{\"name\":\"{t.name}\",\"from\":\"{t.from}\",\"to\":\"{t.to}\",\"width\":{F(t.baseW)},\"pts\":[" +
                string.Join(",", t.pts.Select((p, i) => $"[{F(p.x)},{F(p.y)},{F(p.z)},{F(t.w[i])}]")) + "]}")));
            sb.Append("]}");
            File.WriteAllText(PathsJson, sb.ToString());
            AssetDatabase.ImportAsset(PathsJson);
        }
        static void LoadPaths()
        {
            s_Paths = new List<Trail>();
            if (!File.Exists(PathsJson)) return;
            var txt = File.ReadAllText(PathsJson);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(txt, "\\{\"name\":\"([^\"]+)\",\"from\":\"([^\"]*)\",\"to\":\"([^\"]*)\",\"width\":([0-9.]+),\"pts\":\\[(.*?)\\]\\}"))
            {
                var t = new Trail { name = m.Groups[1].Value, from = m.Groups[2].Value, to = m.Groups[3].Value, baseW = float.Parse(m.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture) };
                foreach (System.Text.RegularExpressions.Match q in System.Text.RegularExpressions.Regex.Matches(m.Groups[5].Value, "\\[([-0-9.]+),([-0-9.]+),([-0-9.]+),([-0-9.]+)\\]"))
                {
                    float P(int g) => float.Parse(q.Groups[g].Value, System.Globalization.CultureInfo.InvariantCulture);
                    t.pts.Add(new Vector3(P(1), P(2), P(3))); t.w.Add(P(4));
                }
                t.Index(); s_Paths.Add(t);
            }
        }

        // ---------------- verification ----------------
        struct WalkResult { public bool reached; public string why; public int idx; public float walked; }
        static WalkResult WalkLine(List<Vector3> localPts, Vector3 origin)
        {
            var go = new GameObject("_WalkTest");
            var cc = go.AddComponent<CharacterController>();
            cc.radius = PlayerRadius; cc.height = PlayerHeight; cc.center = new Vector3(0, PlayerHeight / 2f, 0);
            cc.slopeLimit = PlayerSlope; cc.stepOffset = PlayerStep; cc.skinWidth = 0.08f; cc.minMoveDistance = 0f;
            var pts = localPts.Select(p => origin + p).ToList();
            go.transform.position = pts[0] + Vector3.up * 0.5f; Physics.SyncTransforms();
            var r = new WalkResult { why = "ok" }; int idx = 1, since = 0; float vy = 0, dt = 0.04f; var last = go.transform.position;
            for (int step = 0; step < 200000 && idx < pts.Count; step++)
            {
                var pos = go.transform.position; var tgt = pts[idx];
                var flat = new Vector3(tgt.x - pos.x, 0, tgt.z - pos.z);
                if (flat.magnitude < 1.1f) { idx++; since = 0; continue; }
                vy = cc.isGrounded ? -2f : vy - 9.81f * dt;
                cc.Move(flat.normalized * 4f * dt + Vector3.up * vy * dt);
                var np = go.transform.position; r.walked += new Vector3(np.x - last.x, 0, np.z - last.z).magnitude; last = np;
                if (tgt.y - np.y > 4f) { r.why = $"fell at waypoint {idx}"; break; }
                if (++since > 250) { r.why = $"stuck at waypoint {idx} ({np.x:F0},{np.y:F0},{np.z:F0})"; break; }
            }
            r.idx = Math.Min(idx, pts.Count); r.reached = idx >= pts.Count;
            UnityEngine.Object.DestroyImmediate(go);
            return r;
        }

        static string VerifyPaths(Terrain t, List<string> issues)
        {
            LoadPaths();
            var td = t.terrainData; var o = t.transform.position;
            if (s_Paths.Count == 0) { issues.Add("no paths found (" + PathsJson + ")"); return "[]"; }
            int pathLayer = Array.FindIndex(td.terrainLayers, l => l && l.name == "RockyTrail");
            if (pathLayer < 0) issues.Add("RockyTrail terrain layer missing");
            var alpha = td.GetAlphamaps(0, 0, td.alphamapWidth, td.alphamapHeight);
            // detail layers once
            int dw = td.detailWidth; var det = new int[td.detailPrototypes.Length][,];
            for (int i = 0; i < det.Length; i++) det[i] = td.GetDetailLayer(0, 0, dw, dw, i);
            var treePts = td.treeInstances.Select(ti => new Vector2(ti.position.x * td.size.x, ti.position.z * td.size.z)).ToArray();
            var treeHash = new SpatialHash(8f); for (int i = 0; i < treePts.Length; i++) treeHash.Add(treePts[i], 0, i);
            var buf = new Collider[16]; var terrainCol = t.GetComponent<TerrainCollider>();
            Physics.SyncTransforms();
            var res = new List<string>();
            foreach (var p in s_Paths)
            {
                int maxGradeAt = 0; float maxGrade = 0, maxCross = 0, len = 0, layerMin = 1f, layerSum = 0; int trees = 0, detailCells = 0, detailOn = 0, rocks = 0;
                for (int i = 0; i < p.pts.Count; i++)
                {
                    var q = p.pts[i]; float hw = p.w[i] * 0.5f;
                    float h = td.GetInterpolatedHeight(q.x / td.size.x, q.z / td.size.z);
                    if (i > 0)
                    {
                        var pr = p.pts[i - 1]; float hp = td.GetInterpolatedHeight(pr.x / td.size.x, pr.z / td.size.z);
                        float dl = new Vector2(q.x - pr.x, q.z - pr.z).magnitude; len += dl;
                        { float gd = Mathf.Atan(Mathf.Abs(h - hp) / Mathf.Max(0.2f, dl)) * Mathf.Rad2Deg; if (gd > maxGrade) { maxGrade = gd; maxGradeAt = i; } }
                        var dir = new Vector2(q.x - pr.x, q.z - pr.z).normalized; var nrm = new Vector2(-dir.y, dir.x) * (hw - 0.3f);
                        float a = td.GetInterpolatedHeight((q.x + nrm.x) / td.size.x, (q.z + nrm.y) / td.size.z), b = td.GetInterpolatedHeight((q.x - nrm.x) / td.size.x, (q.z - nrm.y) / td.size.z);
                        maxCross = Mathf.Max(maxCross, Mathf.Atan(Mathf.Abs(a - b) / (2f * (hw - 0.3f))) * Mathf.Rad2Deg);
                    }
                    // path texture at the centreline
                    if (pathLayer >= 0)
                    {
                        int ax = Mathf.Clamp((int)(q.x / td.size.x * td.alphamapWidth), 0, td.alphamapWidth - 1), az = Mathf.Clamp((int)(q.z / td.size.z * td.alphamapHeight), 0, td.alphamapHeight - 1);
                        float wgt = alpha[az, ax, pathLayer]; layerMin = Mathf.Min(layerMin, wgt); layerSum += wgt;
                    }
                    // ground cover: detail cells whose centre is on the walking surface
                    int dx = (int)(q.x / td.size.x * dw), dz = (int)(q.z / td.size.z * dw);
                    for (int zz = dz - 3; zz <= dz + 3; zz++) for (int xx = dx - 3; xx <= dx + 3; xx++)
                        {
                            if (xx < 0 || zz < 0 || xx >= dw || zz >= dw) continue;
                            float cxw = (xx + 0.5f) * td.size.x / dw, czw = (zz + 0.5f) * td.size.z / dw;
                            if (new Vector2(cxw - q.x, czw - q.z).magnitude > hw - 0.3f) continue;
                            detailCells++; int sum = 0; for (int k = 0; k < det.Length; k++) sum += det[k][zz, xx];
                            if (sum > 0) detailOn++;
                        }
                    // rocks (non-terrain colliders) intruding into a player capsule on the centreline and both edges, every 2 m
                    if (i % 2 == 0 && i > 0)
                    {
                        var pr = p.pts[i - 1]; var tan = new Vector3(q.x - pr.x, 0, q.z - pr.z).normalized; var lat = new Vector3(-tan.z, 0, tan.x);
                        foreach (float off in new[] { -(hw - 0.5f), 0f, hw - 0.5f })
                        {
                            var bp = o + new Vector3(q.x, h, q.z) + lat * off;
                            int nn = Physics.OverlapCapsuleNonAlloc(bp + Vector3.up * (PlayerRadius + 0.35f), bp + Vector3.up * (PlayerHeight - PlayerRadius + 0.2f), PlayerRadius, buf, ~0, QueryTriggerInteraction.Ignore);
                            for (int k = 0; k < nn; k++) if (buf[k] != terrainCol && !buf[k].transform.name.StartsWith("_")) { rocks++; break; }
                        }
                    }
                }
                // trees: any instance within half width + 0.5 m of the centreline
                var seen = new HashSet<int>();
                for (int i = 0; i < p.pts.Count; i += 2)
                {
                    var q = p.pts[i]; float lim = p.w[i] * 0.5f + 0.5f;
                    var (dn, jn) = treeHash.Nearest(new Vector2(q.x, q.z), -1, lim);
                    if (jn >= 0 && dn < lim) seen.Add(jn);
                }
                trees = seen.Count;
                var walk = WalkLine(p.pts, o);
                var end = p.pts[p.pts.Count - 1]; var st = p.pts[0];
                float edgeGap(Vector3 e) => Mathf.Min(Mathf.Min(e.x, Size - e.x), Mathf.Min(e.z, Size - e.z));
                if (maxGrade > PlayerSlope - 5f) issues.Add($"{p.name}: grade {maxGrade:F1} deg");
                if (trees > 0) issues.Add($"{p.name}: {trees} trees on the path");
                if (detailOn > 0) issues.Add($"{p.name}: foliage on {detailOn} path cells");
                if (rocks > 0) issues.Add($"{p.name}: {rocks} rock intrusions");
                if (pathLayer >= 0 && layerMin < 0.6f) issues.Add($"{p.name}: path texture weight drops to {layerMin:F2}");
                if (!walk.reached) issues.Add($"{p.name}: walk test {walk.why}");
                res.Add($"{{\"name\":\"{p.name}\",\"from\":\"{p.from}\",\"to\":\"{p.to}\",\"length_m\":{F(len)},\"width_m\":{F(p.baseW)},\"max_grade_deg\":{F(maxGrade)},\"max_grade_at\":\"#{maxGradeAt} {F(p.pts[maxGradeAt].x)},{F(p.pts[maxGradeAt].z)} creek {F(CreekDist(p.pts[maxGradeAt].x, p.pts[maxGradeAt].z))}m\",\"max_cross_slope_deg\":{F(maxCross)}," +
                        $"\"path_texture_min\":{F(layerMin)},\"path_texture_mean\":{F(layerSum / p.pts.Count)},\"trees_on_path\":{trees},\"detail_cells_checked\":{detailCells},\"detail_cells_with_foliage\":{detailOn},\"rock_intrusions\":{rocks}," +
                        $"\"start_edge_gap_m\":{F(edgeGap(st))},\"end_edge_gap_m\":{F(edgeGap(end))},\"walk\":{{\"reached_end\":{walk.reached.ToString().ToLower()},\"why\":\"{Esc(walk.why)}\",\"waypoints\":\"{walk.idx}/{p.pts.Count}\",\"walked_m\":{F(walk.walked)}}}}}");
            }
            // coverage of the path texture over the whole map
            double cov = 0; if (pathLayer >= 0) { foreach (var v in Enumerable.Range(0, td.alphamapHeight).SelectMany(z => Enumerable.Range(0, td.alphamapWidth).Select(x => alpha[z, x, pathLayer]))) cov += v; cov /= (double)td.alphamapWidth * td.alphamapHeight; }
            // mountain trail ends must meet the approach paths
            foreach (var m in s_Mountains)
            {
                var th = m.path[0]; float d = RoadDist(th.x, th.z, out _, out _);
                if (d > 3f) issues.Add($"{m.name}: trailhead is {d:F1} m from the nearest path");
            }
            return "{\"path_texture_coverage\":" + F((float)cov) + ",\"paths\":[" + string.Join(",", res) + "]}";
        }
    }
}
