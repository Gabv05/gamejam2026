// Jungle_Map_Main generator, inspector and verifier (owner: level designer; editor-only).
// Batch: Unity -batchmode -projectPath <root> -executeMethod GameJam.Editor.JungleMapBuilder.<Inspect|Build|Verify> -quit
// Results: Library/JungleMap/<Method>.json and log lines prefixed JUNGLE_RESULT. Captures: Library/JungleMap/captures.
// Deterministic: same Seed -> same map. Assets come from Assets/BK (PureNature Jungle); nothing in Assets/BK is modified.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Random = System.Random;

namespace GameJam.Editor
{
    public static partial class JungleMapBuilder
    {
        public const string ScenePath = "Assets/_Game/Scenes/Jungle_Map_Main.unity";
        const string LevelDir = "Assets/_Game/Levels/Jungle";
        const string TerrainDataPath = LevelDir + "/Jungle_Map_Main_TerrainData.asset";
        const string BK = "Assets/BK/PureNature_Jungle";
        const string DemoTerrain = BK + "/Models/Terrain/Terrain_Jungle.asset";

        // ---------- spec (numbers every later check compares against) ----------
        const int Seed = 2026;
        const float Size = 1000f;          // X and Z footprint, metres (1 unit = 1 m)
        const float HeightRange = 320f;    // TerrainData.size.y (headroom for the two climbable mountains)
        const int HeightRes = 1025;        // 2^n+1, ~0.98 m per sample
        const int SplatRes = 1024;
        const int DetailRes = 1024;        // ~0.98 m cells, coverage mode
        const int DetailPatch = 16;

        static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
        static void Emit(string method, string json)
        {
            Directory.CreateDirectory("Library/JungleMap");
            File.WriteAllText($"Library/JungleMap/{method}.json", json);
            Debug.Log($"JUNGLE_RESULT {method} {json}");
        }
        static string F(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        // =====================================================================
        // NOISE AND FIELDS
        // =====================================================================
        static Vector2[] s_Off;
        static void InitNoise()
        {
            var r = new Random(Seed);
            s_Off = new Vector2[64];
            for (int i = 0; i < s_Off.Length; i++) s_Off[i] = new Vector2((float)r.NextDouble() * 9000f + 500f, (float)r.NextDouble() * 9000f + 500f);
        }
        static float Perlin(float x, float z, int ch) => Mathf.PerlinNoise(x + s_Off[ch].x, z + s_Off[ch].y);
        static float Fbm(float x, float z, float scale, int oct, int ch, float pers = 0.5f, float lac = 2.03f)
        {
            float a = 1f, f = 1f / scale, sum = 0f, norm = 0f;
            for (int o = 0; o < oct; o++)
            {
                sum += a * Perlin(x * f, z * f, (ch + o * 7) % 64);
                norm += a; a *= pers; f *= lac;
            }
            return sum / norm; // ~0.2..0.8, centred 0.5
        }
        static float Ridged(float x, float z, float scale, int oct, int ch)
        {
            float a = 1f, f = 1f / scale, sum = 0f, norm = 0f, w = 1f;
            for (int o = 0; o < oct; o++)
            {
                float n = 1f - Mathf.Abs(Perlin(x * f, z * f, (ch + o * 5) % 64) * 2f - 1f);
                n *= n; n *= w; w = Mathf.Clamp01(n * 1.6f);
                sum += a * n; norm += a; a *= 0.5f; f *= 2.1f;
            }
            return sum / norm;
        }
        static float SmoothStep(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        // Creek: a meandering centreline crossing the map west to east (local coords 0..1000).
        static float CreekZ(float x) => 520f + 150f * Mathf.Sin(x / 240f + 0.6f) + 55f * Mathf.Sin(x / 83f + 2.1f) + 20f * Mathf.Sin(x / 31f);
        static float CreekEnd => RangeX0 - 40f;
        static float CreekDist(float x, float z)
        {
            // distance to the polyline, sampled +-60 m along x (centreline is smooth, 4 m steps is enough)
            float best = float.MaxValue;
            for (float dx = -60f; dx <= 60f; dx += 4f)
            {
                float cx = Mathf.Clamp(x + dx, -50f, CreekEnd);   // the valley ends at the foot of the northern range
                float cz = CreekZ(cx);
                float d = (cx - x) * (cx - x) + (cz - z) * (cz - z);
                if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        // ---------- climbable mountains (terrain core + spiral trail bench + rock dressing) ----------
        class Mountain
        {
            public string name; public Vector2 c; public float R, H, p, rS = 12f, B, startAngle; public int ch;
            public float trailW = 6f, grade = 0.17f;              // trail width (m) and rise per metre (9.6 deg)
            public List<Vector3> path = new List<Vector3>();      // local metres, y = design height, 1 m steps
            public SpatialHash hash;
            public float Rat(float ang) => R * (0.8f + 0.55f * (Fbm(Mathf.Cos(ang) * 140f + c.x, Mathf.Sin(ang) * 140f + c.y, 110f, 2, ch + 1) - 0.32f));   // lobed footprint
            public float M(float r) { float rr = Mathf.Clamp(r, rS, R); return H * Mathf.Pow(1f - rr / R, p); }
            // lobes = radial stretch of ONE profile: height strictly rises as r shrinks at every angle (no stacked trail loops)
            public float Stretch(float ang) => Rat(ang) / R;
            public float M(float r, float ang) => M(r / Stretch(ang));
            public float Rinv(float dh, float ang) => R * (1f - Mathf.Pow(Mathf.Clamp01(dh / H), 1f / p)) * Stretch(ang);
        }
        static List<Mountain> s_Mountains = new List<Mountain>();
        // Player metrics (scenario-unity-world-building defaults; no controller exists yet): capsule r 0.4, h 1.8, slope 45, step 0.3
        const float PlayerRadius = 0.4f, PlayerHeight = 1.8f, PlayerSlope = 45f, PlayerStep = 0.3f;
        static void InitMountains()
        {
            s_Clearings = s_Clearings ?? new List<Clearing>();
            s_Mountains = new List<Mountain>
            {
                new Mountain { name = "Mountain_South", c = new Vector2(265f, 225f), R = 150f, H = 140f, p = 1.35f, ch = 55 },
            };
            foreach (var m in s_Mountains)
            {
                // base level: mean of the un-mountained terrain on the foot ring
                float sum = 0; for (int i = 0; i < 24; i++) { float a = i * Mathf.PI * 2f / 24f; sum += RawBase(m.c.x + Mathf.Cos(a) * m.R, m.c.y + Mathf.Sin(a) * m.R); }
                m.B = sum / 24f;
                // trailhead faces between the small and medium temples: Path 2 arrives there and Path 3 leaves from it (sketch)
                var toward = (s_Temples[0].c + s_Temples[1].c) * 0.5f;
                m.startAngle = Mathf.Atan2(toward.y - m.c.y, toward.x - m.c.x);
                // spiral trail: climb at a constant grade; the radius follows the mountain profile so the trail hugs the slope
                float ang = m.startAngle, r = m.Rat(m.startAngle) * 0.97f, along = 0f;
                float h = RawHeightAt(m.c.x + Mathf.Cos(ang) * r, m.c.y + Mathf.Sin(ang) * r);
                float top = m.B + m.M(m.rS);
                m.path.Add(new Vector3(m.c.x + Mathf.Cos(ang) * r, h, m.c.y + Mathf.Sin(ang) * r));
                int guard = 0;
                while (h < top && guard++ < 5000)
                {
                    float g = m.grade * (0.72f + 0.55f * Fbm(along, m.ch * 13f, 55f, 2, m.ch + 2));   // 0.12..0.21 rise per metre (7..12 deg)
                    along += 1f;
                    float hn = Mathf.Min(top, h + g);
                    float rn = Mathf.Min(r, Mathf.Max(m.rS * m.Stretch(ang), m.Rinv(hn - m.B, ang)));
                    float dr = r - rn;
                    float arc = Mathf.Sqrt(Mathf.Max(0.05f, 1f - dr * dr));
                    ang += arc / Mathf.Max(r, 4f);                        // counter-clockwise
                    r = rn; h = hn;
                    m.path.Add(new Vector3(m.c.x + Mathf.Cos(ang) * r, h, m.c.y + Mathf.Sin(ang) * r));
                }
                // last few metres walk straight onto the summit plateau
                var last = m.path[m.path.Count - 1];
                for (int k = 1; k <= 8; k++) m.path.Add(Vector3.Lerp(last, new Vector3(m.c.x, top, m.c.y), k / 8f * 0.85f));
                m.hash = new SpatialHash(4f);
                for (int i = 0; i < m.path.Count; i++) m.hash.Add(new Vector2(m.path[i].x, m.path[i].z), 0f, i);
            }
        }
        // nearest trail point: horizontal distance and design height (float.MaxValue when no mountain is near)
        static float PathDist(float x, float z, out float pathH, out Mountain mt)
        {
            pathH = 0; mt = null; float best = float.MaxValue;
            foreach (var m in s_Mountains)
            {
                if ((new Vector2(x, z) - m.c).sqrMagnitude > (m.R * 1.25f) * (m.R * 1.25f)) continue;
                var (d, i) = m.hash.Nearest(new Vector2(x, z), -1, 16f);
                if (i >= 0 && d < best) { best = d; pathH = m.path[i].y; mt = m; }
            }
            return best;
        }
        static float RawHeightAt(float x, float z) => ApplyMountains(x, z, RawBase(x, z) + RangeLift(x, z, out _));
        static float ApplyMountains(float x, float z, float h)
        {
            foreach (var m in s_Mountains)
            {
                float r = Vector2.Distance(new Vector2(x, z), m.c);
                if (r > m.R * 1.2f) continue;
                float w = 1f - SmoothStep(m.R * 0.85f, m.R * 1.2f, r);
                float ang = Mathf.Atan2(z - m.c.y, x - m.c.x);
                float relief = (Ridged(x, z, 70f, 4, m.ch) - 0.45f) * 26f * SmoothStep(m.rS, m.rS + 30f, r) * (1f - SmoothStep(m.R * 0.7f, m.R, r));
                float core = m.M(r, ang);
                h = Mathf.Lerp(h, m.B, w) + core + relief;
            }
            return h;
        }
        static float MountainHeightFrac(float x, float z, float h)
        {
            float f = 0;
            foreach (var m in s_Mountains)
                if ((new Vector2(x, z) - m.c).sqrMagnitude < m.R * m.R * 1.2f) f = Mathf.Max(f, Mathf.Clamp01((h - m.B) / m.H));
            return f;
        }

        struct Clearing { public Vector2 c; public float r; public int ch; }
        static List<Clearing> s_Clearings;
        static void InitClearings()
        {
            // Irregular clearings: Poisson-like rejection so they never line up; radii 16..62 m.
            var r = new Random(Seed + 11);
            s_Clearings = new List<Clearing>();
            int tries = 0;
            while (s_Clearings.Count < 16 && tries++ < 4000)
            {
                var c = new Vector2(60f + (float)r.NextDouble() * (Size - 120f), 60f + (float)r.NextDouble() * (Size - 120f));
                float rad = 16f + (float)Math.Pow(r.NextDouble(), 1.6) * 46f;
                if (s_Clearings.Any(o => Vector2.Distance(o.c, c) < (o.r + rad) * 1.9f + 40f)) continue;
                if (CreekDist(c.x, c.y) < rad * 0.6f) continue;
                if (s_Mountains.Any(mt => Vector2.Distance(mt.c, c) < mt.R + rad + 25f)) continue;
                if (InRange(c.x, c.y, rad + 20f) || Vector2.Distance(c, StartC) < rad + 60f || s_Temples.Any(t => Vector2.Distance(t.c, c) < rad + t.S + 40f)) continue;
                s_Clearings.Add(new Clearing { c = c, r = rad, ch = 20 + s_Clearings.Count % 30 });
            }
        }
        static float ClearingMask(float x, float z)
        {
            float m = 0f;
            foreach (var c in s_Clearings)
            {
                float dx = x - c.c.x, dz = z - c.c.y;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > c.r * 1.8f + 30f) continue;
                float ang = Mathf.Atan2(dz, dx);
                // angular + positional noise -> lobed, irregular edge
                float edgeR = c.r * (0.72f + 0.55f * Fbm(Mathf.Cos(ang) * 40f + c.c.x, Mathf.Sin(ang) * 40f + c.c.y, 38f, 3, c.ch));
                float t = 1f - SmoothStep(edgeR * 0.65f, edgeR * 1.25f + 8f, d);
                m = Mathf.Max(m, t);
            }
            return m;
        }

        // Height in metres at local (x, z) before erosion.
        static float RawHeight(float x, float z) => ApplyMountains(x, z, RawBase(x, z) + RangeLift(x, z, out _));
        static float RawBase(float x, float z)
        {
            float wx = x + 70f * (Fbm(x, z, 420f, 3, 1) - 0.5f) * 2f;
            float wz = z + 70f * (Fbm(x, z, 420f, 3, 2) - 0.5f) * 2f;
            float rolling = Fbm(wx, wz, 330f, 5, 3);                       // broad lowland swell
            float hillMask = SmoothStep(0.42f, 0.66f, Fbm(wx, wz, 520f, 2, 4)); // where highlands exist
            float ridges = Ridged(wx, wz, 270f, 5, 5);
            float h = 14f + 36f * rolling + 78f * hillMask * ridges + 6f * (Fbm(wx, wz, 60f, 3, 6) - 0.5f);
            // world edge: a raised, noisy rim so the 1 km boundary reads as hills, not a cliff
            float edge = Mathf.Min(Mathf.Min(x, Size - x), Mathf.Min(z, Size - z));
            float rim = 1f - SmoothStep(0f, 210f, edge);
            h += rim * rim * (22f + 22f * Fbm(x, z, 90f, 3, 7));
            // creek valley: wide soft banks, narrow bed
            float dc = CreekDist(x, z);
            float valley = 1f - SmoothStep(10f, 120f, dc);
            float floor = 10f + 4f * Fbm(x, z, 200f, 2, 8);
            h = Mathf.Lerp(h, Mathf.Min(h, floor + 2f + Mathf.Max(0f, dc - 12f) * 0.14f), valley);
            // clearings: a gentle levelling so they read as open floor, not pits
            float cm = s_Clearings == null ? 0f : ClearingMask(x, z);
            h = Mathf.Lerp(h, h * 0.92f + 2f, cm * 0.5f);
            return DesignCut(x, z, h);
        }

        // Lague-style droplet erosion on normalised heights [z,x].
        static void Erode(float[,] h, int droplets, int seed)
        {
            int n = h.GetLength(0);
            var r = new Random(seed);
            const float inertia = 0.05f, capacityK = 4f, minCap = 0.01f, erodeK = 0.3f, depositK = 0.3f, evap = 0.01f, gravity = 4f;
            const int life = 30, rad = 2;
            for (int d = 0; d < droplets; d++)
            {
                float px = (float)r.NextDouble() * (n - 2), pz = (float)r.NextDouble() * (n - 2);
                float dx = 0, dz = 0, speed = 1, water = 1, sed = 0;
                for (int l = 0; l < life; l++)
                {
                    int ix = (int)px, iz = (int)pz; float fx = px - ix, fz = pz - iz;
                    float h00 = h[iz, ix], h10 = h[iz, ix + 1], h01 = h[iz + 1, ix], h11 = h[iz + 1, ix + 1];
                    float gx = (h10 - h00) * (1 - fz) + (h11 - h01) * fz;
                    float gz = (h01 - h00) * (1 - fx) + (h11 - h10) * fx;
                    float hOld = h00 * (1 - fx) * (1 - fz) + h10 * fx * (1 - fz) + h01 * (1 - fx) * fz + h11 * fx * fz;
                    dx = dx * inertia - gx * (1 - inertia); dz = dz * inertia - gz * (1 - inertia);
                    float len = Mathf.Sqrt(dx * dx + dz * dz); if (len < 1e-6f) break;
                    dx /= len; dz /= len; px += dx; pz += dz;
                    if (px < 1 || pz < 1 || px >= n - 2 || pz >= n - 2) break;
                    int jx = (int)px, jz = (int)pz; float gx2 = px - jx, gz2 = pz - jz;
                    float hNew = h[jz, jx] * (1 - gx2) * (1 - gz2) + h[jz, jx + 1] * gx2 * (1 - gz2) + h[jz + 1, jx] * (1 - gx2) * gz2 + h[jz + 1, jx + 1] * gx2 * gz2;
                    float dh = hNew - hOld;
                    float cap = Mathf.Max(-dh * speed * water * capacityK, minCap * 0.001f);
                    if (sed > cap || dh > 0)
                    {
                        float dep = dh > 0 ? Mathf.Min(dh, sed) : (sed - cap) * depositK;
                        sed -= dep;
                        h[iz, ix] += dep * (1 - fx) * (1 - fz); h[iz, ix + 1] += dep * fx * (1 - fz);
                        h[iz + 1, ix] += dep * (1 - fx) * fz; h[iz + 1, ix + 1] += dep * fx * fz;
                    }
                    else
                    {
                        float er = Mathf.Min((cap - sed) * erodeK, -dh);
                        float wsum = 0;
                        for (int oz = -rad; oz <= rad; oz++) for (int ox = -rad; ox <= rad; ox++)
                        { float w = Mathf.Max(0, rad - Mathf.Sqrt(ox * ox + oz * oz)); wsum += w; }
                        for (int oz = -rad; oz <= rad; oz++) for (int ox = -rad; ox <= rad; ox++)
                        {
                            int cx = ix + ox, cz = iz + oz; if (cx < 0 || cz < 0 || cx >= n || cz >= n) continue;
                            float w = Mathf.Max(0, rad - Mathf.Sqrt(ox * ox + oz * oz)) / wsum;
                            float take = Mathf.Min(h[cz, cx], er * w);
                            h[cz, cx] -= take; sed += take;
                        }
                    }
                    speed = Mathf.Sqrt(Mathf.Max(0f, speed * speed - dh * gravity));   // downhill (dh < 0) accelerates
                    water *= 1 - evap;
                }
            }
        }

        // Canopy density 0..1 at local (x, z), using the finished terrain for slope/height.
        static TerrainData s_TD;
        static float s_HMin, s_HMax;
        static float Slope(float x, float z) => s_TD.GetSteepness(Mathf.Clamp01(x / Size), Mathf.Clamp01(z / Size));
        static float Height(float x, float z) => s_TD.GetInterpolatedHeight(Mathf.Clamp01(x / Size), Mathf.Clamp01(z / Size));
        static float Moisture(float x, float z, float h)
        {
            float dc = CreekDist(x, z);
            float near = 1f - SmoothStep(8f, 140f, dc);
            float low = 1f - SmoothStep(s_HMin + 5f, s_HMin + 45f, h);
            return Mathf.Clamp01(0.65f * near + 0.35f * low + 0.15f * (Fbm(x, z, 150f, 2, 30) - 0.5f));
        }
        static float Canopy(float x, float z, out float slope, out float h, out float moist, out float clear, out float dc)
        {
            slope = Slope(x, z); h = Height(x, z); moist = Moisture(x, z, h); clear = ClearingMask(x, z); dc = CreekDist(x, z);
            float wx = x + 45f * (Fbm(x, z, 260f, 2, 31) - 0.5f) * 2f, wz = z + 45f * (Fbm(x, z, 260f, 2, 32) - 0.5f) * 2f;
            float big = SmoothStep(0.30f, 0.66f, Fbm(wx, wz, 310f, 4, 33));   // dense vs sparse regions (hundreds of metres)
            float med = Fbm(wx, wz, 85f, 3, 34) - 0.5f;                         // gaps and thickets (tens of metres)
            float d = 0.38f + 0.72f * big + 0.5f * med;
            d *= 0.82f + 0.3f * moist;
            float hn = Mathf.InverseLerp(s_HMin, s_HMax, h);
            d *= Mathf.Lerp(1f, 0.55f, SmoothStep(0.62f, 0.95f, hn));          // exposed ridge tops thin out
            d *= 1f - SmoothStep(33f, 46f, slope);                              // steep faces stay open (cliffs go there)
            d *= 1f - clear;
            d *= 1f - SmoothStep(0.4f, 0.75f, MountainHeightFrac(x, z, h));    // rocky upper mountain, open summit
            float dp = PathDist(x, z, out _, out var mtn);
            if (mtn != null) d *= SmoothStep(mtn.trailW * 0.5f + 1f, mtn.trailW * 0.5f + 6f, dp);   // trail stays open
            d *= 1f - SmoothStep(0.35f, 0.75f, RangeFrac(x, z));               // bare upper range
            d *= FarK(x, z, 0.3f);                                               // thin out far from any route (performance)
            {
                float dr = RoadField(x, z, out var rhw);
                if (dr < float.MaxValue)
                {
                    float band = SmoothStep(rhw + 2f, rhw + 5f, dr) * (1f - SmoothStep(rhw + 10f, rhw + 18f, dr));
                    d = Mathf.Max(d, 0.85f * band * (1f - SmoothStep(33f, 46f, slope)) * SmoothStep(5f, 16f, dc));   // dense walls line every path
                    d *= SmoothStep(rhw + 0.5f, rhw + 5f, dr);                    // the path itself stays open
                }
            }
            d *= SmoothStep(0f, 8f, FeatureSdf(x, z));                           // start circle and temple plazas open
            return Mathf.Clamp01(d);
        }

        // =====================================================================
        // BUILD
        // =====================================================================
        public static void Build()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var timings = new List<string>();
            void Mark(string what) { timings.Add($"\"{what}\":{sw.ElapsedMilliseconds}"); }
            InitNoise(); s_Clearings = null; InitMountains(); InitClearings();

            var demo = AssetDatabase.LoadAssetAtPath<TerrainData>(DemoTerrain);
            if (demo == null) throw new Exception("Demo terrain missing: " + DemoTerrain);

            Directory.CreateDirectory(LevelDir); Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---- 1. TerrainData: resolutions first, then size, then persist BEFORE layers/splat ----
            AssetDatabase.DeleteAsset(TerrainDataPath);
            var td = new TerrainData();
            td.heightmapResolution = HeightRes;
            td.size = new Vector3(Size, HeightRange, Size);
            td.alphamapResolution = SplatRes;
            td.baseMapResolution = 1024;
            td.SetDetailResolution(DetailRes, DetailPatch);
            td.SetDetailScatterMode(DetailScatterMode.CoverageMode);
            AssetDatabase.CreateAsset(td, TerrainDataPath);
            s_TD = td;

            // ---- 2. Heights: warped fBm + ridges + rim + creek valley, then erosion, then light smoothing ----
            var hn = new float[HeightRes, HeightRes];
            float step = Size / (HeightRes - 1);
            for (int z = 0; z < HeightRes; z++)
                for (int x = 0; x < HeightRes; x++)
                    hn[z, x] = Mathf.Clamp(RawHeight(x * step, z * step), 1f, HeightRange - 2f) / HeightRange;
            Mark("heights_ms");
            var pre = (float[,])hn.Clone();
            Erode(hn, 200000, Seed + 3);
            Mark("erosion_ms");
            float maxChange = 0; int pits = 0;
            var sm = (float[,])hn.Clone();
            for (int z = 1; z < HeightRes - 1; z++)
                for (int x = 1; x < HeightRes - 1; x++)
                {
                    float avg = 0; for (int oz = -1; oz <= 1; oz++) for (int ox = -1; ox <= 1; ox++) avg += hn[z + oz, x + ox];
                    avg /= 9f;
                    sm[z, x] = Mathf.Lerp(hn[z, x], avg, 0.5f);
                    float ch = (sm[z, x] - pre[z, x]) * HeightRange;
                    if (Mathf.Abs(ch) > maxChange) maxChange = Mathf.Abs(ch);
                    if (ch < -0.05f) pits++;
                }
            hn = sm;
            FlattenFeatures(hn, step);           // start circle and temple plazas, levels kept for anchors and cubes
            BuildPaths(hn, step);                // path network routed on the eroded terrain and cut in
            BuildRoadField();
            BuildProximity();
            Mark("paths_ms");
            // trail bench: re-flatten the spiral trail to its design height after erosion (flat across, 9.6 deg along)
            int benchCells = 0;
            foreach (var mt in s_Mountains)
            {
                int x0 = Mathf.Max(0, (int)((mt.c.x - mt.R * 1.15f) / step)), x1 = Mathf.Min(HeightRes - 1, (int)((mt.c.x + mt.R * 1.15f) / step));
                int z0 = Mathf.Max(0, (int)((mt.c.y - mt.R * 1.15f) / step)), z1 = Mathf.Min(HeightRes - 1, (int)((mt.c.y + mt.R * 1.15f) / step));
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dp = PathDist(x * step, z * step, out var ph, out var owner);
                        if (owner != mt) continue;
                        float t = 1f - SmoothStep(mt.trailW * 0.5f, mt.trailW * 0.5f + 5f, dp);
                        if (t <= 0f) continue;
                        hn[z, x] = Mathf.Lerp(hn[z, x], ph / HeightRange, t); benchCells++;
                    }
                // summit plateau
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float r = Vector2.Distance(new Vector2(x * step, z * step), mt.c);
                        float t = 1f - SmoothStep(mt.rS * 0.6f, mt.rS * 0.6f + 3f, r);
                        if (t > 0f) hn[z, x] = Mathf.Lerp(hn[z, x], (mt.B + mt.M(mt.rS)) / HeightRange, t);
                    }
            }
            td.SetHeights(0, 0, hn);
            s_HMin = float.MaxValue; s_HMax = float.MinValue;
            foreach (var v in hn) { s_HMin = Mathf.Min(s_HMin, v * HeightRange); s_HMax = Mathf.Max(s_HMax, v * HeightRange); }

            // ---- 3. Layers from the pack (Moss, Moss2, MudJungle), rule-based splat ----
            td.terrainLayers = demo.terrainLayers.Concat(new[] { EnsurePathLayer() }).ToArray();
            int L = td.terrainLayers.Length;
            int iMoss = Array.FindIndex(td.terrainLayers, l => l.name == "Moss");
            int iMoss2 = Array.FindIndex(td.terrainLayers, l => l.name == "Moss2");
            int iMud = Array.FindIndex(td.terrainLayers, l => l.name == "MudJungle");
            int iPath = Array.FindIndex(td.terrainLayers, l => l.name == "RockyTrail");
            double covPath = 0;
            var alpha = new float[SplatRes, SplatRes, L];
            var canopyGrid = new float[SplatRes, SplatRes];
            float cell = Size / SplatRes;
            double cov0 = 0, cov1 = 0, cov2 = 0;
            for (int z = 0; z < SplatRes; z++)
                for (int x = 0; x < SplatRes; x++)
                {
                    float wx = (x + 0.5f) * cell, wz = (z + 0.5f) * cell;
                    float D = Canopy(wx, wz, out var s, out var h, out var m, out var c, out var dc);
                    canopyGrid[z, x] = D;
                    float mud = SmoothStep(31f, 44f, s) * 0.9f * (1f - 0.75f * SmoothStep(0.05f, 0.25f, MountainHeightFrac(wx, wz, h)));
                    mud = Mathf.Max(mud, SmoothStep(0.64f, 0.8f, Fbm(wx, wz, 35f, 3, 40)) * (0.25f + 0.45f * D));  // trampled floor under canopy
                    mud = Mathf.Max(mud, c * SmoothStep(0.55f, 0.7f, Fbm(wx, wz, 18f, 2, 41)) * 0.7f);            // worn patches in clearings
                    // paths and mountain trails: RockyTrail with a ragged edge, a thin worn-mud verge outside it
                    float wP = 0f;
                    {
                        float jag = 0.7f * (Fbm(wx, wz, 4f, 2, 62) - 0.5f) * 2f;
                        float dr = RoadField(wx, wz, out var rhw);
                        if (dr < float.MaxValue) { wP = Mathf.Max(wP, 1f - SmoothStep(rhw - 0.4f + jag, rhw + 0.8f + jag, dr)); mud = Mathf.Max(mud, (1f - SmoothStep(rhw + 0.5f, rhw + 2.2f + jag, dr)) * 0.45f); }
                        float dpt = PathDist(wx, wz, out _, out var mtt);
                        if (mtt != null) wP = Mathf.Max(wP, 1f - SmoothStep(mtt.trailW * 0.5f - 0.4f + jag, mtt.trailW * 0.5f + 0.8f + jag, dpt));
                    }
                    { float ts = TempleSdf(wx, wz, out _); wP = Mathf.Max(wP, 1f - SmoothStep(-0.6f, 0.6f, ts)); }   // plaza paving
                    mud *= SmoothStep(0f, 3f, StartSdf(wx, wz));                                                    // start: clean grass
                    float m2 = SmoothStep(0.38f, 0.66f, Fbm(wx, wz, 110f, 4, 42) + 0.25f * (D - 0.5f) - 0.15f * c);
                    float wMud = Mathf.Clamp01(mud), wM2 = (1 - wMud) * m2, wM = (1 - wMud) * (1 - m2);
                    wMud *= 1f - wP; wM2 *= 1f - wP; wM *= 1f - wP;
                    if (iPath >= 0) alpha[z, x, iPath] = wP; covPath += wP;
                    if (iMud >= 0) alpha[z, x, iMud] = wMud;
                    if (iMoss2 >= 0) alpha[z, x, iMoss2] = wM2;
                    if (iMoss >= 0) alpha[z, x, iMoss] = wM;
                    cov0 += wM; cov1 += wM2; cov2 += wMud;
                }
            td.SetAlphamaps(0, 0, alpha);
            Mark("splat_ms");

            // ---- 4. Root objects ----
            var env = new GameObject("Environment");
            var terrainGo = Terrain.CreateTerrainGameObject(td);
            terrainGo.name = "Jungle_Terrain_1000m";
            terrainGo.transform.position = new Vector3(-Size / 2f, 0f, -Size / 2f);   // footprint X,Z in [-500, 500]
            var terrain = terrainGo.GetComponent<Terrain>();
            var demoMat = AssetDatabase.LoadAssetAtPath<Material>(BK + "/Textures/Surfaces/TerrainLayers/Terrain.mat");
            if (demoMat != null) terrain.materialTemplate = demoMat;
            terrain.heightmapPixelError = 5;
            terrain.basemapDistance = 1000;
            terrain.drawInstanced = true;
            terrain.treeDistance = 1200;
            terrain.treeBillboardDistance = 80;
            terrain.treeCrossFadeLength = 5;
            terrain.treeMaximumFullLODCount = 50;
            terrain.detailObjectDistance = 90;
            terrain.detailObjectDensity = 1f;
            terrain.shadowCastingMode = ShadowCastingMode.TwoSided;
            terrain.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            GameObjectUtility.SetStaticEditorFlags(terrainGo, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
            terrainGo.transform.SetParent(env.transform, true);
            Vector3 origin = terrainGo.transform.position;

            // ---- 5. Rocks first (trees then avoid them) ----
            var rocksRoot = new GameObject("Rocks"); rocksRoot.transform.SetParent(env.transform, false);
            var cliffs = Enumerable.Range(0, 5).Select(i => AssetDatabase.LoadAssetAtPath<GameObject>($"{BK}/Prefabs/Rocks/JungleCliff_{i}.prefab")).ToArray();
            var boulders = Enumerable.Range(0, 4).Select(i => AssetDatabase.LoadAssetAtPath<GameObject>($"{BK}/Prefabs/Rocks/JungleBoulder_{i}.prefab")).ToArray();
            var blocks = Enumerable.Range(1, 3).Select(i => AssetDatabase.LoadAssetAtPath<GameObject>($"{BK}/Prefabs/Rocks/Block_{i}.prefab")).ToArray();
            var rng = new Random(Seed + 21);
            var occupied = new SpatialHash(8f);   // rocks + trees, local coords, with radius
            int nCliff = 0, nBoulder = 0, nBlock = 0, rocksRejected = 0, nMtnRock = 0;

            GameObject PlaceRock(GameObject prefab, float x, float z, float scale, float sinkFrac, float tiltMax, float alignToSlope, Transform parent)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                float h = Height(x, z);
                Vector3 n = s_TD.GetInterpolatedNormal(x / Size, z / Size);
                var up = Vector3.Slerp(Vector3.up, n, alignToSlope);
                var rot = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler((float)(rng.NextDouble() * 2 - 1) * tiltMax, (float)rng.NextDouble() * 360f, (float)(rng.NextDouble() * 2 - 1) * tiltMax);
                var sc = scale * new Vector3(Rand(rng, 0.85f, 1.15f), Rand(rng, 0.8f, 1.2f), Rand(rng, 0.85f, 1.15f));
                go.transform.SetPositionAndRotation(origin + new Vector3(x, h, z), rot);
                go.transform.localScale = sc;
                var b = WorldBounds(go);
                go.transform.position -= new Vector3(0, b.size.y * sinkFrac, 0);
                if (FeatureSdf(x, z) < Mathf.Max(b.extents.x, b.extents.z) + 3f) { UnityEngine.Object.DestroyImmediate(go); rocksRejected++; return null; }
                if (RockBlocksTrail(go, origin)) { UnityEngine.Object.DestroyImmediate(go); rocksRejected++; return null; }
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic);
                return go;
            }

            // 5a. cliffs on steep ground (Poisson r = 7 m over the slope field)
            var cliffRoot = new GameObject("Cliffs"); cliffRoot.transform.SetParent(rocksRoot.transform, false);
            foreach (var p in Poisson(rng, 9f, 2f))
            {
                float s = Slope(p.x, p.y);
                float pAcc = SmoothStep(32f, 45f, s) * 0.6f;
                if (rng.NextDouble() > pAcc) continue;
                float scale = Mathf.Lerp(1.2f, 3.2f, SmoothStep(30f, 50f, s)) * Rand(rng, 0.75f, 1.25f);
                if (RangeFrac(p.x, p.y) > 0.05f) { if (rng.NextDouble() > 0.4) continue; scale *= 2f; }   // range: fewer, bigger crags
                if (s_Mountains.Any(mt => Vector2.Distance(mt.c, p) < mt.R * 1.1f)) continue;   // mountains get their own dressing
                var go = PlaceRock(cliffs[rng.Next(cliffs.Length)], p.x, p.y, scale, 0.3f, 12f, 0.65f, cliffRoot.transform);
                if (go == null) continue;
                occupied.Add(p, 2.2f * scale);
                nCliff++;
            }
            // 5b. boulder clusters: centres biased to moderate slopes, ridges and creek banks
            var boulderRoot = new GameObject("Boulders"); boulderRoot.transform.SetParent(rocksRoot.transform, false);
            foreach (var c in Poisson(rng, 55f, 20f))
            {
                float s = Slope(c.x, c.y), dc = CreekDist(c.x, c.y), cl = ClearingMask(c.x, c.y);
                float bias = (0.12f + 0.55f * SmoothStep(12f, 30f, s) + 0.5f * (1f - SmoothStep(6f, 30f, dc)) + 0.25f * cl) * FarK(c.x, c.y, 0.3f);
                if (rng.NextDouble() > Mathf.Clamp01(bias)) continue;
                int count = 2 + rng.Next(7);
                float sig = Rand(rng, 3f, 7f), ang = Rand(rng, 0f, Mathf.PI), asp = Rand(rng, 1f, 2.4f);
                for (int i = 0; i < count; i++)
                {
                    var o = Gauss2(rng, sig, sig / asp, ang);
                    float x = c.x + o.x, z = c.y + o.y;
                    if (!Inside(x, z, 3f) || Slope(x, z) > 45f) continue;
                    bool big = i == 0 || rng.NextDouble() < 0.3;
                    var prefab = big ? boulders[2 + rng.Next(2)] : boulders[rng.Next(2)];
                    float scale = (big ? Rand(rng, 1.0f, 2.2f) : Rand(rng, 0.6f, 1.4f));
                    if (occupied.Blocked(new Vector2(x, z), 1.2f * scale)) continue;
                    if (PlaceRock(prefab, x, z, scale, Rand(rng, 0.15f, 0.35f), 25f, 0.4f, boulderRoot.transform) == null) continue;
                    occupied.Add(new Vector2(x, z), 1.3f * scale);
                    nBoulder++;
                    if (rng.NextDouble() < 0.45)
                    {   // a few small blocks spilled around the larger stones
                        int k = 1 + rng.Next(3);
                        for (int j = 0; j < k; j++)
                        {
                            var o2 = Gauss2(rng, 2.5f * scale, 2.5f * scale, Rand(rng, 0, Mathf.PI));
                            float bx = x + o2.x, bz = z + o2.y;
                            if (!Inside(bx, bz, 2f)) continue;
                            if (PlaceRock(blocks[rng.Next(blocks.Length)], bx, bz, Rand(rng, 0.7f, 1.6f), 0.25f, 35f, 0.6f, boulderRoot.transform) != null) nBlock++;
                        }
                    }
                }
            }
            // 5b2. barrier: tall upright rocks 7-13 m beyond each path edge (RockBlocksTrail keeps them off every walking surface)
            var wallRoot = new GameObject("PathBarrier_Rocks"); wallRoot.transform.SetParent(rocksRoot.transform, false);
            int nWallRock = 0;
            foreach (var pth in s_Paths)
                for (float a = 4f; a < pth.pts.Count - 4; a += Rand(rng, 7f, 12f))
                {
                    int i = (int)a; var q = pth.pts[i]; var q2 = pth.pts[Mathf.Min(i + 1, pth.pts.Count - 1)];
                    var tan = new Vector2(q2.x - q.x, q2.z - q.z).normalized; var lat = new Vector2(-tan.y, tan.x);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        if (rng.NextDouble() < 0.3) continue;
                        var at = new Vector2(q.x, q.z) + lat * side * (pth.w[i] * 0.5f + Rand(rng, 7f, 13f)) + tan * Rand(rng, -3f, 3f);
                        if (!Inside(at.x, at.y, 3f) || WalkEdgeDist(at.x, at.y) < 5.5f) continue;
                        bool tall = rng.NextDouble() < 0.65;
                        float sc = tall ? Rand(rng, 2.2f, 4f) : Rand(rng, 1.8f, 3f);
                        if (occupied.Blocked(at, 1.6f * sc)) continue;
                        var go = tall ? PlaceRock(cliffs[rng.Next(cliffs.Length)], at.x, at.y, sc, 0.25f, 6f, 0.25f, wallRoot.transform)
                                      : PlaceRock(boulders[2 + rng.Next(2)], at.x, at.y, sc, 0.2f, 15f, 0.4f, wallRoot.transform);
                        if (go == null) continue;
                        occupied.Add(at, 1.4f * sc); nWallRock++;
                    }
                }
            // 5c. mountains: rock faces from scaled cliffs, scree boulders, a summit crown, trail-edge guard stones, markers
            var mtnRoot = new GameObject("Mountains"); mtnRoot.transform.SetParent(env.transform, false);
            foreach (var mt in s_Mountains)
            {
                var root = new GameObject(mt.name); root.transform.SetParent(mtnRoot.transform, false);
                var faces = new GameObject("RockFaces"); faces.transform.SetParent(root.transform, false);
                foreach (var p in Poisson(rng, 6f, 2f))
                {
                    float r = Vector2.Distance(p, mt.c); if (r > mt.R * 1.1f || r < mt.rS + 2f) continue;
                    float s = Slope(p.x, p.y), hf = MountainHeightFrac(p.x, p.y, Height(p.x, p.y));
                    float acc = SmoothStep(18f, 34f, s) * 0.95f + 0.35f * SmoothStep(0.35f, 0.8f, hf);
                    if (rng.NextDouble() > acc) continue;
                    bool face = s > 24f || hf > 0.45f;
                    GameObject go;
                    if (face) go = PlaceRock(cliffs[rng.Next(cliffs.Length)], p.x, p.y, Mathf.Lerp(4f, 11f, SmoothStep(24f, 50f, s)) * Rand(rng, 0.75f, 1.25f), 0.38f, 12f, 0.7f, faces.transform);
                    else go = PlaceRock(boulders[1 + rng.Next(3)], p.x, p.y, Rand(rng, 1.8f, 4f), 0.3f, 20f, 0.5f, faces.transform);
                    if (go == null) continue;
                    occupied.Add(p, face ? 6f : 2.5f); nMtnRock++;
                }
                // upper mountain: smaller pieces that fit between the tight trail loops (big ones are rejected there)
                foreach (var p in Poisson(rng, 3.5f, 2f))
                {
                    float r = Vector2.Distance(p, mt.c); if (r > mt.R * 0.75f || r < mt.rS * 0.6f + 2f) continue;
                    float hf = MountainHeightFrac(p.x, p.y, Height(p.x, p.y));
                    if (hf < 0.45f || rng.NextDouble() > 0.75f) continue;
                    var dpp = PathDist(p.x, p.y, out _, out _); if (dpp < mt.trailW * 0.5f + 0.8f) continue;
                    bool cl = rng.NextDouble() < 0.6;
                    var go = cl ? PlaceRock(cliffs[rng.Next(cliffs.Length)], p.x, p.y, Rand(rng, 1.4f, 3.2f), 0.35f, 15f, 0.8f, faces.transform)
                                : PlaceRock(boulders[1 + rng.Next(3)], p.x, p.y, Rand(rng, 1.2f, 2.6f), 0.3f, 25f, 0.6f, faces.transform);
                    if (go != null) { occupied.Add(p, 2f); nMtnRock++; }
                }
                var crown = new GameObject("SummitCrown"); crown.transform.SetParent(root.transform, false);
                for (int i = 0; i < 9; i++)
                {
                    float a = i * Mathf.PI * 2f / 9f + Rand(rng, -0.2f, 0.2f), rr = mt.rS + Rand(rng, 3f, 7f);
                    var go = PlaceRock(cliffs[rng.Next(cliffs.Length)], mt.c.x + Mathf.Cos(a) * rr, mt.c.y + Mathf.Sin(a) * rr, Rand(rng, 3f, 5.5f), 0.35f, 15f, 0.3f, crown.transform);
                    if (go != null) nMtnRock++;
                }
                var guard = new GameObject("TrailGuardStones"); guard.transform.SetParent(root.transform, false);
                for (int i = 6; i < mt.path.Count - 10; i += 5 + rng.Next(5))
                {
                    var pp = mt.path[i]; var outward = new Vector2(pp.x - mt.c.x, pp.z - mt.c.y).normalized;
                    float off = mt.trailW * 0.5f + Rand(rng, 1.8f, 3.0f);
                    var q = new Vector2(pp.x, pp.z) + outward * off;
                    var go = rng.NextDouble() < 0.4 ? PlaceRock(cliffs[rng.Next(cliffs.Length)], q.x, q.y, Rand(rng, 1.2f, 2.0f), 0.3f, 8f, 0.4f, guard.transform)   // tall guard slabs
                                                    : PlaceRock(boulders[1 + rng.Next(3)], q.x, q.y, Rand(rng, 1.2f, 2.2f), 0.3f, 20f, 0.5f, guard.transform);
                    if (go != null) nMtnRock++;
                }
                var th = new GameObject("Trailhead"); th.transform.SetParent(root.transform, false); th.transform.position = origin + mt.path[0];
                var sm2 = new GameObject("Summit"); sm2.transform.SetParent(root.transform, false); sm2.transform.position = origin + new Vector3(mt.c.x, mt.B + mt.M(mt.rS), mt.c.y);
            }
            var netRoot = new GameObject("PathNetwork"); netRoot.transform.SetParent(env.transform, false);
            PlaceTemples(env.transform, origin);
            foreach (var pth in s_Paths)
            {
                var e = pth.pts[pth.pts.Count - 1];
                var eg = new GameObject(pth.name + "_End"); eg.transform.SetParent(netRoot.transform, false); eg.transform.position = origin + new Vector3(e.x, Height(e.x, e.z), e.z);
            }
            SavePaths();
            Mark("rocks_ms");

            // ---- 6. Trees: clustered placement (cluster centres from canopy density, elliptical Gaussian clusters) ----
            td.treePrototypes = demo.treePrototypes;
            var protoIdx = new Dictionary<string, int>();
            for (int i = 0; i < td.treePrototypes.Length; i++) protoIdx[td.treePrototypes[i].prefab.name] = i;
            int[] Group(string prefix) => protoIdx.Where(kv => kv.Key.StartsWith(prefix)).OrderBy(kv => kv.Key).Select(kv => kv.Value).ToArray();
            var gKapok = Group("Kapokier"); var gBanana = Group("Banana"); var gMusa = Group("Musa"); var gTropica = Group("Tropica"); var gRattle = Group("Rattle");
            float Spacing(int proto)
            {
                string n = td.treePrototypes[proto].prefab.name;
                if (n.StartsWith("Kapokier")) return n == "Kapokier3" ? 8f : n == "Kapokier4" ? 7f : 5.5f;
                if (n.StartsWith("Banana")) return 2.6f;
                return 1.7f;
            }
            float MaxSlope(int proto) => td.treePrototypes[proto].prefab.name.StartsWith("Kapokier") ? 32f : 38f;

            const float TreeScale = 1.5f;   // all jungle trees 1.5x the demo prototype size (requested 2026-12-05)
            var trees = new List<TreeInstance>();
            var trng = new Random(Seed + 31);
            int clusters = 0;
            void TryTree(int proto, float x, float z, float centreBoost, bool force = false, float hBoost = 1f)
            {
                if (!Inside(x, z, 2f)) return;
                float clr = td.treePrototypes[proto].prefab.name.StartsWith("Kapokier") ? 1.5f : 0.6f;   // wider trunks/roots at 1.5x keep clear of the walking surface
                { float dpt = PathDist(x, z, out _, out var mtt); if (mtt != null && dpt < mtt.trailW * 0.5f + 2.5f + clr) return; }
                { float dr = RoadField(x, z, out var rhw); if (dr < rhw + 2.2f + clr) return; }
                if (FeatureSdf(x, z) < 2f + clr) return;
                float D = Canopy(x, z, out var s, out var h, out var m, out var c, out var dc);
                if (s > MaxSlope(proto)) return;
                bool big = td.treePrototypes[proto].prefab.name.StartsWith("Kapokier");
                if (!force && trng.NextDouble() > Mathf.Clamp01(0.2f + D * 1.25f)) return;            // soft density acceptance -> gradual edges
                float sp = Spacing(proto) * Rand(trng, 0.8f, 1.25f);
                if (occupied.Blocked(new Vector2(x, z), sp)) return;
                occupied.Add(new Vector2(x, z), sp * 0.5f);
                float hs = Rand(trng, 0.78f, 1.18f) * (1f + 0.18f * centreBoost) * hBoost;           // taller near the cluster heart
                float ws = hs * Rand(trng, 0.88f, 1.12f);
                float tint = Rand(trng, 0.86f, 1f);
                trees.Add(new TreeInstance
                {
                    prototypeIndex = proto,
                    position = new Vector3(x / Size, 0f, z / Size),
                    heightScale = hs * TreeScale, widthScale = ws * TreeScale,
                    rotation = Rand(trng, 0f, Mathf.PI * 2f),
                    color = new Color(tint, tint, tint, 1f), lightmapColor = Color.white
                });
            }
            int Pick(int[] g) => g[trng.Next(g.Length)];
            int PickWeighted(int[] g, float[] w) { float t = (float)trng.NextDouble() * w.Sum(); for (int i = 0; i < g.Length; i++) { t -= w[i]; if (t <= 0) return g[i]; } return g[g.Length - 1]; }
            float[] kapW = gKapok.Select(i => { var n = td.treePrototypes[i].prefab.name; return n == "Kapokier1" ? 0.5f : n == "Kapokier2" ? 0.9f : 1.3f; }).ToArray();

            // 6.0 avenue: trees lining both verges of every path so the route reads as the way to go
            int avenue0 = trees.Count;
            foreach (var pth in s_Paths)
                for (float a = 6f; a < pth.pts.Count - 6; a += Rand(trng, 6f, 11f))
                {
                    int i = (int)a; var q = pth.pts[i]; var q2 = pth.pts[Mathf.Min(i + 1, pth.pts.Count - 1)];
                    var tan = new Vector2(q2.x - q.x, q2.z - q.z).normalized; var lat = new Vector2(-tan.y, tan.x);
                    float side = trng.NextDouble() < 0.5 ? -1f : 1f;
                    bool kap = trng.NextDouble() < 0.3;
                    int proto = kap ? PickWeighted(gKapok, kapW) : trng.NextDouble() < 0.5 ? Pick(gBanana) : trng.NextDouble() < 0.5 ? Pick(gMusa) : Pick(gTropica);
                    float off = pth.w[i] * 0.5f + (kap ? Rand(trng, 4.6f, 7.5f) : Rand(trng, 3.0f, 5.5f));
                    var at = new Vector2(q.x, q.z) + lat * side * off + tan * Rand(trng, -2f, 2f);
                    TryTree(proto, at.x, at.y, 0.4f, true);
                }
            int avenueTrees = trees.Count - avenue0;
            // 6.0b barrier: tall kapoks 6-15 m beyond each path edge and around the start circle and plazas, so leaving the route is discouraged
            int wall0 = trees.Count;
            foreach (var pth in s_Paths)
                for (float a = 3f; a < pth.pts.Count - 3; a += Rand(trng, 3.5f, 6f))
                {
                    int i = (int)a; var q = pth.pts[i]; var q2 = pth.pts[Mathf.Min(i + 1, pth.pts.Count - 1)];
                    var tan = new Vector2(q2.x - q.x, q2.z - q.z).normalized; var lat = new Vector2(-tan.y, tan.x);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var at = new Vector2(q.x, q.z) + lat * side * (pth.w[i] * 0.5f + Rand(trng, 6f, 15f)) + tan * Rand(trng, -2f, 2f);
                        TryTree(trng.NextDouble() < 0.8 ? PickWeighted(gKapok, kapW) : Pick(gBanana), at.x, at.y, 0.6f, true, Rand(trng, 1.15f, 1.35f));
                    }
                }
            foreach (var (fc, fr) in new[] { (StartC, StartR) }.Concat(s_Temples.Select(tp => (tp.c, tp.S * 1.15f))))
                for (float ang = 0; ang < Mathf.PI * 2f; ang += Rand(trng, 0.12f, 0.22f))
                {
                    float r = fr + Rand(trng, 5f, 12f);
                    TryTree(PickWeighted(gKapok, kapW), fc.x + Mathf.Cos(ang) * r, fc.y + Mathf.Sin(ang) * r, 0.6f, true, Rand(trng, 1.15f, 1.35f));
                }
            int wallTrees = trees.Count - wall0;
            // 6a. canopy clusters
            foreach (var c in Poisson(trng, 17f, 6f))
            {
                float D = Canopy(c.x, c.y, out var s, out var h, out var m, out var cl, out var dc);
                if (trng.NextDouble() > Mathf.Pow(D, 0.9f) + 0.06f) continue;
                clusters++;
                // dominant group from local conditions
                float wK = 1.8f * D * (1f - SmoothStep(22f, 32f, s)) * (dc > 12 ? 1f : 0.15f);
                float wB = 0.25f + 0.9f * m * (1f - D * 0.5f);
                float wU = 0.35f + 0.4f * D;
                float wR = 0.15f + 0.4f * SmoothStep(15f, 30f, s);
                float tot = wK + wB + wU + wR, roll = (float)trng.NextDouble() * tot;
                int dom = roll < wK ? 0 : roll < wK + wB ? 1 : roll < wK + wB + wU ? 2 : 3;
                int n = Mathf.RoundToInt(Mathf.Lerp(3f, 13f, D) * Rand(trng, 0.6f, 1.4f));
                float sig = Mathf.Lerp(13f, 8f, D) * Rand(trng, 0.7f, 1.35f);
                float ang = Rand(trng, 0f, Mathf.PI), asp = Rand(trng, 1f, 2.3f);
                for (int i = 0; i < n; i++)
                {
                    var o = Gauss2(trng, sig, sig / asp, ang);
                    float boost = Mathf.Exp(-o.sqrMagnitude / (2f * sig * sig));
                    int g = trng.NextDouble() < 0.72 ? dom : trng.Next(4);
                    int proto = g == 0 ? PickWeighted(gKapok, kapW) : g == 1 ? Pick(gBanana) : g == 2 ? (trng.NextDouble() < 0.55 ? Pick(gMusa) : Pick(gTropica)) : Pick(gRattle);
                    TryTree(proto, c.x + o.x, c.y + o.y, boost);
                }
            }
            // 6a2. canopy closure: emergent giants wherever the canopy field is dense (soft, density-driven -> no hard edges)
            foreach (var p in Poisson(trng, 8f, 4f))
            {
                float D = Canopy(p.x, p.y, out var s, out var h, out var m, out var cl, out var dc);
                if (trng.NextDouble() > Mathf.Pow(D, 1.3f) * 0.95f) continue;
                TryTree(PickWeighted(gKapok, kapW), p.x + Rand(trng, -2f, 2f), p.y + Rand(trng, -2f, 2f), 0.5f * D);
            }
            // 6b. understory fill under existing canopy (small palms and shrubs-trees), denser where D is high
            foreach (var p in Poisson(trng, 5.5f, 2f))
            {
                float D = Canopy(p.x, p.y, out var s, out var h, out var m, out var cl, out var dc);
                float patch = SmoothStep(0.45f, 0.7f, Fbm(p.x, p.y, 45f, 3, 44));
                if (trng.NextDouble() > D * (0.25f + 0.75f * patch) * 0.6f) continue;
                int proto = trng.NextDouble() < 0.4 ? Pick(gMusa) : trng.NextDouble() < 0.6 ? Pick(gTropica) : trng.NextDouble() < 0.6 ? Pick(gRattle) : Pick(gBanana);
                TryTree(proto, p.x, p.y, 0f);
            }
            // 6c. lone trees in sparse ground and clearing margins (breaks hard edges)
            foreach (var p in Poisson(trng, 30f, 10f))
            {
                float D = Canopy(p.x, p.y, out var s, out var h, out var m, out var cl, out var dc);
                float edge = 4f * D * (1f - D);
                if (trng.NextDouble() > 0.12f + 0.5f * edge) continue;
                int proto = trng.NextDouble() < 0.45 ? PickWeighted(gKapok, kapW) : trng.NextDouble() < 0.5 ? Pick(gBanana) : Pick(gRattle);
                TryTree(proto, p.x, p.y, 0.3f);
            }
            // 6d. performance thinning: drop 10% of trees near the paths and 30% elsewhere (own RNG so the placement above is unchanged)
            int treesBeforeThin = trees.Count;
            var thinRng = new Random(Seed + 77);
            trees = trees.Where(ti => thinRng.NextDouble() < PerfK(ti.position.x * Size, ti.position.z * Size)).ToList();
            td.SetTreeInstances(trees.ToArray(), true);
            Mark("trees_ms");

            // ---- 7. Ground cover: the pack's 31 detail prototypes, coverage from fields + per-prototype clump noise ----
            var dps = demo.detailPrototypes.Select(d => new DetailPrototype(d)).ToArray();
            for (int i = 0; i < dps.Length; i++) dps[i].noiseSeed = Seed * 31 + i;   // distinct seeds per prototype
            td.detailPrototypes = dps;
            var layers = new int[dps.Length][,];
            for (int i = 0; i < dps.Length; i++) layers[i] = new int[DetailRes, DetailRes];
            string[] names = dps.Select(d => d.prototype ? d.prototype.name : "").ToArray();
            float dcell = Size / DetailRes;
            long[] sums = new long[dps.Length];
            // precompute per-cell fields at detail resolution (same grid as splat: 1024)
            for (int z = 0; z < DetailRes; z++)
                for (int x = 0; x < DetailRes; x++)
                {
                    float wx = (x + 0.5f) * dcell, wz = (z + 0.5f) * dcell;
                    float D = canopyGrid[z, x];
                    float s = Slope(wx, wz);
                    float dc = CreekDist(wx, wz);
                    float cl = ClearingMask(wx, wz);
                    float m = Moisture(wx, wz, Height(wx, wz));
                    float slopeK = 1f - SmoothStep(30f, 40f, s);
                    float bedK = 1f;   // the old dry creek bed is overgrown now (it read as a path)
                    float open = 1f - D, edge = 4f * D * (1f - D);
                    float we = WalkEdgeDist(wx, wz);
                    float trailK = we == float.MaxValue ? 1f : SmoothStep(-0.1f, 1.0f, we);            // nothing on the walking surface
                    float vergeBand = we == float.MaxValue ? 0f : SmoothStep(0.6f, 1.6f, we) * (1f - SmoothStep(4.5f, 7f, we));
                    float farK = FarK(wx, wz, 0.2f), farG = FarK(wx, wz, 0.45f);
                    float sSdf = StartSdf(wx, wz), pSdf = TempleSdf(wx, wz, out _);
                    float perfK = PerfK(wx, wz);
                    for (int i = 0; i < dps.Length; i++)
                    {
                        string n = names[i];
                        float clump(float sc, float lo, float hi) => SmoothStep(lo, hi, Fbm(wx, wz, sc, 3, 45 + (i % 18)));
                        float w;
                        if (n.StartsWith("Grass1")) w = (0.35f + 0.65f * open) * clump(30f, 0.35f, 0.6f) * (0.6f + 0.4f * cl);
                        else if (n.StartsWith("Grass2")) w = (0.15f + 0.85f * open) * clump(22f, 0.45f, 0.65f);
                        else if (n.StartsWith("Grass3")) w = open * clump(16f, 0.58f, 0.72f) * 0.8f;
                        else if (n.StartsWith("Shrub")) w = (0.2f + edge) * clump(14f, 0.5f, 0.7f) * 0.9f;
                        else if (n.StartsWith("Heliconia")) w = (0.15f * edge + 0.8f * m * (1 - SmoothStep(6f, 40f, dc))) * clump(10f, 0.55f, 0.72f);
                        else if (n.StartsWith("Elephant")) w = (0.3f * D + 0.8f * m) * clump(11f, 0.55f, 0.72f) * 0.8f;
                        else if (n.StartsWith("Branches")) w = D * clump(20f, 0.5f, 0.7f) * 0.7f;
                        else if (n.StartsWith("Philo") || n.StartsWith("Anthurium")) w = Mathf.Pow(D, 1.3f) * clump(9f, 0.52f, 0.7f);
                        else /* ferns, asplenium */ w = (0.25f + 0.75f * Mathf.Pow(D, 1.2f)) * (0.7f + 0.5f * m) * clump(12f, 0.5f, 0.7f);
                        bool grass = n.StartsWith("Grass");
                        if (!grass) w = Mathf.Max(w, vergeBand * (n.StartsWith("Heliconia") || n.StartsWith("Shrub") || n.StartsWith("Fern") || n.StartsWith("Elephant") ? 0.55f : 0.3f) * clump(6f, 0.35f, 0.6f));   // lush, flowering verges
                        w *= trailK * (grass ? farG : farK);
                        if (!grass) w *= SmoothStep(0f, 1.5f, sSdf);                          // start circle: grass only
                        w *= SmoothStep(0f, 1.0f, pSdf);                                       // plaza paving: bare
                        w *= slopeK * bedK;
                        w *= perfK;                                                           // performance thinning: -10% near paths, -30% elsewhere
                        int v = Mathf.Clamp(Mathf.RoundToInt(w * 255f), 0, 255);
                        layers[i][z, x] = v; sums[i] += v;
                    }
                }
            for (int i = 0; i < dps.Length; i++) td.SetDetailLayer(0, 0, i, layers[i]);
            Mark("details_ms");
            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();

            // ---- 8. Lighting, sky, fog, post, environment manager (values from Jungle_Demo) ----
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.9244292f, 0.7421383f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = new Quaternion(-0.5834229f, -0.3883325f, 0.6083878f, -0.37239745f);
            sunGo.transform.position = new Vector3(0, 3, 0);
            var sky = AssetDatabase.LoadAssetAtPath<Material>(BK + "/Textures/Sky/Sky_Jungle.mat");
            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientSkyColor = new Color(0.6421867f, 0.7098966f, 0.74424046f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0025f;
            RenderSettings.fogColor = new Color(0.3455559f, 0.64804727f, 0.8584906f);

            var emPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BK + "/Prefabs/Environment Manager.prefab");
            var em = (GameObject)PrefabUtility.InstantiatePrefab(emPrefab);
            em.name = "Environment Manager";
            var emc = em.GetComponent("BK_EnvironmentManager");
            if (emc != null)
            {
                var so = new SerializedObject(emc);
                void SetF(string p, float v) { var sp = so.FindProperty(p); if (sp != null) sp.floatValue = v; }
                SetF("Altitude", 800f); SetF("microPower", 0.25f); SetF("microSpeed", 0.7f);
                SetF("volumeSize", 1100f); SetF("baseWindPower", 0.5f); SetF("renderDistance", 0f);
                var vs = so.FindProperty("volumeSamples"); if (vs != null) vs.intValue = 60;
                var dl = so.FindProperty("directionalLight"); if (dl != null) dl.objectReferenceValue = sun;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var volGo = new GameObject("Global Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(BK + "/Settings/Jungle_PostProcess.asset");

            // ---- 9. Ambient FX from the pack: light shafts at clearing edges, ground fog along the creek ----
            var fxRoot = new GameObject("FX"); fxRoot.transform.SetParent(env.transform, false);
            var shafts = AssetDatabase.LoadAssetAtPath<GameObject>(BK + "/Prefabs/Fx/LightShafts.prefab");
            var fog = AssetDatabase.LoadAssetAtPath<GameObject>(BK + "/Prefabs/Fx/DenseFog.prefab");
            int nFx = 0;
            foreach (var c in s_Clearings.Take(10))
            {
                float a = Rand(rng, 0, Mathf.PI * 2), r = c.r * 0.9f;
                float x = Mathf.Clamp(c.c.x + Mathf.Cos(a) * r, 5, Size - 5), z = Mathf.Clamp(c.c.y + Mathf.Sin(a) * r, 5, Size - 5);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(shafts, fxRoot.transform);
                go.transform.position = origin + new Vector3(x, Height(x, z), z); nFx++;
            }
            for (int i = 0; i < 7; i++)
            {
                float x = 70f + i * (CreekEnd - 100f) / 6f + Rand(rng, -30, 30), z = CreekZ(x);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(fog, fxRoot.transform);
                go.transform.position = origin + new Vector3(x, Height(x, z) + 0.5f, z); nFx++;
            }

            // ---- 10. Player-eye camera at the spawn clearing, facing into the forest ----
            var spawn = StartC;
            var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>(); cam.nearClipPlane = 0.1f; cam.farClipPlane = 1500f; cam.fieldOfView = 60f;
            camGo.AddComponent<AudioListener>();
            var p1 = s_Paths[0].pts[Mathf.Min(30, s_Paths[0].pts.Count - 1)]; var look = new Vector2(p1.x, p1.z);   // face down Path 1
            camGo.transform.position = origin + new Vector3(spawn.x, Height(spawn.x, spawn.y) + 1.7f, spawn.y);
            camGo.transform.LookAt(origin + new Vector3(look.x, Height(look.x, look.y) + 6f, look.y));
            var spawnGo = new GameObject("PlayerSpawn"); spawnGo.transform.position = origin + new Vector3(spawn.x, Height(spawn.x, spawn.y) + 0.1f, spawn.y);

            // ---- 11. Save ----
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Mark("total_ms");

            var protoCounts = new int[td.treePrototypes.Length];
            foreach (var t in trees) protoCounts[t.prototypeIndex]++;
            double cells = (double)SplatRes * SplatRes;
            var sb = new StringBuilder("{");
            sb.Append($"\"saved\":{saved.ToString().ToLower()},\"scene\":\"{ScenePath}\",\"terraindata\":\"{TerrainDataPath}\",");
            sb.Append($"\"size\":\"{td.size.x}x{td.size.y}x{td.size.z}\",\"position\":\"{terrainGo.transform.position}\",\"heights_m\":\"{F(s_HMin)}..{F(s_HMax)}\",");
            sb.Append($"\"erosion\":{{\"droplets\":200000,\"max_change_m\":{F(maxChange)},\"pits_gt5cm\":{pits}}},");
            sb.Append($"\"splat\":{{\"moss\":{F((float)(cov0 / cells))},\"moss2\":{F((float)(cov1 / cells))},\"mud\":{F((float)(cov2 / cells))}}},");
            sb.Append($"\"clearings\":{s_Clearings.Count},\"tree_clusters\":{clusters},\"trees\":{trees.Count},\"trees_per_1000m2\":{F(trees.Count / (Size * Size / 1000f))},");
            sb.Append("\"tree_protos\":{" + string.Join(",", td.treePrototypes.Select((p, i) => $"\"{p.prefab.name}\":{protoCounts[i]}")) + "},");
sb.Append($"\"rocks\":{{\"cliffs\":{nCliff},\"boulders\":{nBoulder},\"blocks\":{nBlock},\"mountain_rocks\":{nMtnRock},\"rejected_on_trail\":{rocksRejected}}},\"fx\":{nFx},\"bench_cells\":{benchCells},");
            sb.Append($"\"layout\":{{\"start\":\"{F(StartC.x)},{F(StartC.y)} r{F(StartR)} h{F(s_StartH)}\",\"range_x\":\"{F(RangeX0)}..{F(RangeX1)}\",\"avenue_trees\":{avenueTrees},\"barrier_trees\":{wallTrees},\"barrier_rocks\":{nWallRock},\"trees_before_thin\":{treesBeforeThin},\"trees_after_thin\":{trees.Count},\"temples\":[" + string.Join(",", s_Temples.Select(tp => $"\"{tp.name} {F(tp.c.x)},{F(tp.c.y)} size{F(tp.size)} h{F(tp.h)} creek{F(CreekDist(tp.c.x, tp.c.y))}\"")) + "]},");
            sb.Append($"\"path_texture_coverage\":{F((float)(covPath / cells))},\"paths\":[" + string.Join(",", s_Paths.Select(pp => $"{{\"name\":\"{pp.name}\",\"len_m\":{pp.pts.Count},\"width_m\":{F(pp.baseW)}}}")) + "],");
            sb.Append("\"mountains\":[" + string.Join(",", s_Mountains.Select(mt => $"{{\"name\":\"{mt.name}\",\"centre_world\":\"{F(mt.c.x - Size / 2)},{F(mt.c.y - Size / 2)}\",\"radius\":{F(mt.R)},\"base_m\":{F(mt.B)},\"summit_m\":{F(mt.B + mt.M(mt.rS))},\"rise_m\":{F(mt.M(mt.rS))},\"trail_len_m\":{mt.path.Count},\"trail_start_m\":{F(mt.path[0].y)}}}")) + "],");
            sb.Append("\"detail_mean_coverage\":{" + string.Join(",", names.Select((n, i) => $"\"{i}_{n}\":{F((float)(sums[i] / (double)(DetailRes * DetailRes)))}")) + "},");
            sb.Append("\"timings\":{" + string.Join(",", timings) + "}}");
            Emit("Build", sb.ToString());
        }

        // =====================================================================
        // VERIFY: reopen, measure, find missing references, check patterns, capture views
        // =====================================================================
        public static void Verify()
        {
            InitNoise(); s_Clearings = null; InitMountains(); InitClearings(); LoadPaths();
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var issues = new List<string>();
            var sb = new StringBuilder("{");
            sb.Append($"\"scene\":\"{Esc(scene.path)}\",\"loaded\":{scene.isLoaded.ToString().ToLower()},");

            var terrains = UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            sb.Append($"\"terrains\":{terrains.Length},");
            Terrain t = terrains.FirstOrDefault();
            if (t == null || t.terrainData == null) issues.Add("no terrain / terrain data");
            else
            {
                var td = t.terrainData; s_TD = td;
                foreach (var tp in s_Temples) tp.h = Height(tp.c.x, tp.c.y); s_StartH = Height(StartC.x, StartC.y);
                var col = t.GetComponent<TerrainCollider>();
                var wb = new Bounds(t.transform.position + td.size / 2f, td.size);
                bool exact = td.size.x == 1000f && td.size.z == 1000f;
                if (!exact) issues.Add($"terrain size {td.size}");
                if (t.transform.lossyScale != Vector3.one) issues.Add("terrain transform scaled");
                if (col == null || col.terrainData != td) issues.Add("terrain collider missing or not using the terrain data");
                sb.Append($"\"terrain\":{{\"size_x\":{F(td.size.x)},\"size_z\":{F(td.size.z)},\"size_y\":{F(td.size.y)},\"exact_1000x1000\":{exact.ToString().ToLower()},");
                sb.Append($"\"world_min\":\"{wb.min.x},{wb.min.z}\",\"world_max\":\"{wb.max.x},{wb.max.z}\",\"scale\":\"{t.transform.lossyScale}\",");
                sb.Append($"\"heightmap\":{td.heightmapResolution},\"alphamap\":{td.alphamapResolution},\"detail\":{td.detailResolution},\"patch\":{td.detailResolutionPerPatch},");
                sb.Append($"\"collider\":{(col != null && col.terrainData == td).ToString().ToLower()},\"material\":\"{Esc(t.materialTemplate ? t.materialTemplate.name + " / " + t.materialTemplate.shader.name : "default")}\",");
                sb.Append($"\"trees\":{td.treeInstanceCount},\"tree_protos\":{td.treePrototypes.Length},\"detail_protos\":{td.detailPrototypes.Length},\"layers\":{td.terrainLayers.Length}}},");

                // terrain-held references
                for (int i = 0; i < td.treePrototypes.Length; i++) if (td.treePrototypes[i].prefab == null) issues.Add($"tree prototype {i} prefab missing");
                for (int i = 0; i < td.detailPrototypes.Length; i++)
                {
                    var d = td.detailPrototypes[i];
                    if (d.usePrototypeMesh ? d.prototype == null : d.prototypeTexture == null) issues.Add($"detail prototype {i} missing");
                    if (!d.Validate(out var err)) issues.Add($"detail prototype {i} invalid: {err}");
                }
                for (int i = 0; i < td.terrainLayers.Length; i++)
                {
                    var l = td.terrainLayers[i];
                    if (l == null) issues.Add($"terrain layer {i} missing");
                    else if (l.diffuseTexture == null) issues.Add($"terrain layer {l.name} diffuse missing");
                }
                if (td.treeInstances.Any(ti => ti.prototypeIndex < 0 || ti.prototypeIndex >= td.treePrototypes.Length)) issues.Add("tree instance with bad prototype index");

                // pattern statistics on tree positions (metres)
                var pts = td.treeInstances.Select(ti => new Vector2(ti.position.x * td.size.x, ti.position.z * td.size.z)).ToArray();
                sb.Append("\"tree_pattern\":" + PatternStats(pts, td.size.x) + ",");
                var big = td.treeInstances.Where(ti => td.treePrototypes[ti.prototypeIndex].prefab.name.StartsWith("Kapokier"))
                    .Select(ti => new Vector2(ti.position.x * td.size.x, ti.position.z * td.size.z)).ToArray();
                sb.Append("\"canopy_tree_pattern\":" + PatternStats(big, td.size.x) + ",");
                var hs = td.treeInstances.Select(ti => ti.heightScale).ToArray();
                var rots = td.treeInstances.Select(ti => ti.rotation).ToArray();
                sb.Append($"\"tree_scale\":\"{F(hs.Min())}..{F(hs.Max())} sd {F(Sd(hs))}\",\"tree_rot_sd\":{F(Sd(rots))},");

                // density map + canopy maps as images for the overhead review
                WriteDensityMap(td, "Library/JungleMap/captures/map_tree_density.png");
            }

            // scene-wide missing references
            int missingScripts = 0, missingRefs = 0, missingPrefabs = 0, errorShaders = 0, nullMats = 0, gos = 0;
            var errorShaderNames = new HashSet<string>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                {
                    var go = tr.gameObject; gos++;
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
                    if (PrefabUtility.IsPrefabAssetMissing(go)) missingPrefabs++;
                    foreach (var c in go.GetComponents<Component>())
                    {
                        if (c == null) continue;
                        var so = new SerializedObject(c);
                        var it = so.GetIterator();
                        while (it.NextVisible(true))
                            if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null && it.objectReferenceEntityIdValue != default(EntityId))
                            { missingRefs++; if (missingRefs < 20) issues.Add($"missing ref {go.name}.{c.GetType().Name}.{it.propertyPath}"); }
                        if (c is Renderer r)
                            foreach (var m in r.sharedMaterials)
                            {
                                if (m == null) { nullMats++; continue; }
                                if (m.shader == null || m.shader.name == "Hidden/InternalErrorShader" || !m.shader.isSupported) { errorShaders++; errorShaderNames.Add(m.name); }
                            }
                    }
                }
            // materials used by terrain prototypes (rendered through the terrain, not scene renderers)
            if (t != null)
            {
                var protoGos = t.terrainData.treePrototypes.Select(p => p.prefab).Concat(t.terrainData.detailPrototypes.Select(d => d.prototype)).Where(g => g);
                foreach (var pg in protoGos)
                    foreach (var r in pg.GetComponentsInChildren<Renderer>(true))
                        foreach (var m in r.sharedMaterials)
                        {
                            if (m == null) { nullMats++; issues.Add($"null material in {pg.name}"); continue; }
                            if (m.shader == null || m.shader.name == "Hidden/InternalErrorShader" || !m.shader.isSupported) { errorShaders++; errorShaderNames.Add(pg.name + ":" + m.name); }
                        }
                if (t.materialTemplate && (!t.materialTemplate.shader.isSupported || t.materialTemplate.shader.name == "Hidden/InternalErrorShader")) { errorShaders++; errorShaderNames.Add("terrain material"); }
            }
            if (RenderSettings.skybox == null) issues.Add("skybox missing");
            else if (!RenderSettings.skybox.shader.isSupported) { errorShaders++; errorShaderNames.Add("skybox"); }
            if (missingScripts > 0) issues.Add($"{missingScripts} missing scripts");
            if (missingPrefabs > 0) issues.Add($"{missingPrefabs} missing prefab assets");
            if (nullMats > 0) issues.Add($"{nullMats} null material slots");
            if (errorShaders > 0) issues.Add($"{errorShaders} unsupported/error shaders: " + string.Join(", ", errorShaderNames.Take(10)));
            // asset-level dependency check: every dependency path of the scene exists on disk
            var deps = AssetDatabase.GetDependencies(ScenePath, true);
            var missingDeps = deps.Where(d => !File.Exists(d) && !Directory.Exists(d) && !d.StartsWith("Packages/") && !d.StartsWith("Resources/") && !d.StartsWith("Library/")).ToArray();
            foreach (var d in missingDeps) issues.Add("missing dependency " + d);
            var sceneText = File.ReadAllText(ScenePath);
            var guidRefs = System.Text.RegularExpressions.Regex.Matches(sceneText, @"guid: ([0-9a-f]{32})").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).Distinct().ToArray();
            var unresolved = guidRefs.Where(g => string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(g)) && g != "0000000000000000e000000000000000" && g != "0000000000000000f000000000000000").ToArray();
            foreach (var g in unresolved) issues.Add("unresolved guid " + g);

            sb.Append($"\"gameobjects\":{gos},\"missing_scripts\":{missingScripts},\"missing_refs\":{missingRefs},\"missing_prefabs\":{missingPrefabs},\"null_material_slots\":{nullMats},\"error_shaders\":{errorShaders},");
            sb.Append($"\"dependencies\":{deps.Length},\"missing_dependencies\":{missingDeps.Length},\"scene_guids\":{guidRefs.Length},\"unresolved_guids\":{unresolved.Length},");

            // climbability: survey each trail on the real terrain, then walk it with a CharacterController (player metrics)
            if (t != null)
            {
                var o = t.transform.position; var tdv = t.terrainData;
                var mres = new List<string>();
                foreach (var mt in s_Mountains)
                {
                    float maxGrade = 0, maxCross = 0, maxDev = 0, maxStep = 0; float prevH = float.NaN;
                    for (int i = 0; i < mt.path.Count; i++)
                    {
                        var pp = mt.path[i];
                        float h = tdv.GetInterpolatedHeight(pp.x / tdv.size.x, pp.z / tdv.size.z);
                        maxDev = Mathf.Max(maxDev, Mathf.Abs(h - pp.y));
                        if (!float.IsNaN(prevH)) { float dh = Mathf.Abs(h - prevH); maxStep = Mathf.Max(maxStep, dh); maxGrade = Mathf.Max(maxGrade, Mathf.Atan(dh / 1f) * Mathf.Rad2Deg); }
                        prevH = h;
                        // cross slope: heights 1.5 m either side of the trail centre, perpendicular to travel
                        if (i > 0)
                        {
                            var dir = new Vector2(pp.x - mt.path[i - 1].x, pp.z - mt.path[i - 1].z).normalized; var nrm = new Vector2(-dir.y, dir.x) * 1.5f;
                            float a = tdv.GetInterpolatedHeight((pp.x + nrm.x) / tdv.size.x, (pp.z + nrm.y) / tdv.size.z), b2 = tdv.GetInterpolatedHeight((pp.x - nrm.x) / tdv.size.x, (pp.z - nrm.y) / tdv.size.z);
                            maxCross = Mathf.Max(maxCross, Mathf.Atan(Mathf.Abs(a - b2) / 3f) * Mathf.Rad2Deg);
                        }
                    }
                    var climb = ClimbTest(mt, o);
                    if (maxGrade > PlayerSlope - 5f) issues.Add($"{mt.name}: trail grade {maxGrade:F1} deg");
                    if (!climb.reached) issues.Add($"{mt.name}: climber did not reach the summit ({climb.why})");
                    mres.Add($"{{\"name\":\"{mt.name}\",\"trail_points\":{mt.path.Count},\"summit_m\":{F(mt.B + mt.M(mt.rS))},\"rise_m\":{F(mt.B + mt.M(mt.rS) - mt.path[0].y)},\"trail_max_grade_deg\":{F(maxGrade)},\"trail_max_cross_slope_deg\":{F(maxCross)},\"terrain_vs_design_max_m\":{F(maxDev)},\"max_step_per_m\":{F(maxStep)}," +
                             $"\"climb\":{{\"reached_summit\":{climb.reached.ToString().ToLower()},\"why\":\"{Esc(climb.why)}\",\"waypoints\":\"{climb.idx}/{mt.path.Count}\",\"walked_m\":{F(climb.walked)},\"sim_seconds\":{F(climb.secs)},\"end_height_m\":{F(climb.endY - o.y)},\"min_clearance_below_trail_m\":{F(climb.worstBelow)}}}}}");
                }
                sb.Append("\"mountains\":[" + string.Join(",", mres) + "],");
            }

            if (t != null) sb.Append("\"path_network\":" + VerifyPaths(t, issues) + ",");
            if (t != null) sb.Append("\"layout\":" + VerifyLayout(t, issues) + ",");

            // captures
            var caps = new List<string>();
            if (!Application.isBatchMode || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                caps = CaptureAll(t);
            sb.Append("\"captures\":[" + string.Join(",", caps.Select(c => $"\"{Esc(c)}\"")) + "],");
            sb.Append("\"issues\":[" + string.Join(",", issues.Select(i => $"\"{Esc(i)}\"")) + $"],\"ok\":{(issues.Count == 0).ToString().ToLower()}}}");
            Emit("Verify", sb.ToString());
        }

        struct ClimbResult { public bool reached; public string why; public int idx; public float walked, secs, endY, worstBelow; }
        // Walks the trail with a real CharacterController (r 0.4, h 1.8, slope 45, step 0.3) at 4 m/s with gravity.
        static ClimbResult ClimbTest(Mountain m, Vector3 origin)
        {
            var go = new GameObject("_ClimbTest");
            var cc = go.AddComponent<CharacterController>();
            cc.radius = PlayerRadius; cc.height = PlayerHeight; cc.center = new Vector3(0, PlayerHeight / 2f, 0);
            cc.slopeLimit = PlayerSlope; cc.stepOffset = PlayerStep; cc.skinWidth = 0.08f; cc.minMoveDistance = 0f;
            var pts = m.path.Select(p => origin + p).ToList();
            go.transform.position = pts[0] + Vector3.up * 0.3f;
            Physics.SyncTransforms();
            var res = new ClimbResult { why = "ok", worstBelow = 0f };
            int idx = 1, sinceProgress = 0; float vy = 0, dt = 0.04f, speed = 4f; var last = go.transform.position;
            for (int step = 0; step < 120000; step++)
            {
                var pos = go.transform.position;
                if (idx >= pts.Count) break;
                var tgt = pts[idx];
                var flat = new Vector3(tgt.x - pos.x, 0, tgt.z - pos.z);
                if (flat.magnitude < 1.1f) { idx++; sinceProgress = 0; continue; }
                vy = cc.isGrounded ? -2f : vy - 9.81f * dt;
                cc.Move(flat.normalized * speed * dt + Vector3.up * vy * dt);
                var np = go.transform.position;
                res.walked += new Vector3(np.x - last.x, 0, np.z - last.z).magnitude; last = np;
                res.secs += dt;
                float below = tgt.y - np.y; res.worstBelow = Mathf.Max(res.worstBelow, below);
                if (below > 5f) { res.why = $"fell off at waypoint {idx} ({np.x:F0},{np.y:F0},{np.z:F0})"; break; }
                if (++sinceProgress > 250) { res.why = $"stuck at waypoint {idx} ({np.x:F0},{np.y:F0},{np.z:F0})"; break; }
            }
            res.idx = Mathf.Min(idx, pts.Count);
            res.endY = go.transform.position.y;
            var summit = origin + new Vector3(m.c.x, m.B + m.M(m.rS), m.c.y);
            res.reached = idx >= pts.Count && Mathf.Abs(go.transform.position.y - summit.y) < 2.5f;
            if (idx >= pts.Count && !res.reached) res.why = $"ended {go.transform.position.y - summit.y:F1} m from summit height";
            UnityEngine.Object.DestroyImmediate(go);
            return res;
        }

        static string PatternStats(Vector2[] pts, float size)
        {
            if (pts.Length < 10) return "{\"n\":" + pts.Length + "}";
            var hash = new SpatialHash(10f);
            for (int i = 0; i < pts.Length; i++) hash.Add(pts[i], 0f, i);
            double sumNN = 0; var angBins = new int[12];
            for (int i = 0; i < pts.Length; i++)
            {
                var (d, j) = hash.Nearest(pts[i], i, 60f);
                if (j < 0) { d = 60f; } else
                {
                    var v = pts[j] - pts[i];
                    float a = Mathf.Repeat(Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg, 180f);
                    angBins[Mathf.Min(11, (int)(a / 15f))]++;
                }
                sumNN += d;
            }
            double meanNN = sumNN / pts.Length;
            double expected = 0.5 / Math.Sqrt(pts.Length / (double)(size * size));
            double R = meanNN / expected;                                    // Clark-Evans: <1 clustered, ~1 random, >1.3 regular/grid
            // nearest-neighbour direction uniformity (a grid or row would spike 1-2 bins)
            double meanBin = angBins.Sum() / 12.0, chi = angBins.Sum(b => (b - meanBin) * (b - meanBin) / Math.Max(1, meanBin));
            float maxBinShare = angBins.Max() / (float)Math.Max(1, angBins.Sum());
            // quadrat variance/mean at 25 m and 100 m (>1 = clustered at that scale)
            string Vmr(float q)
            {
                int n = Mathf.CeilToInt(size / q); var cnt = new int[n * n];
                foreach (var p in pts) cnt[Mathf.Min(n - 1, (int)(p.y / q)) * n + Mathf.Min(n - 1, (int)(p.x / q))]++;
                double mean = cnt.Average(), varc = cnt.Sum(c => (c - mean) * (c - mean)) / cnt.Length;
                int empty = cnt.Count(c => c == 0);
                return $"{{\"vmr\":{F((float)(varc / mean))},\"empty_share\":{F(empty / (float)cnt.Length)}}}";
            }
            // row detector: histogram of positions projected on X and Z at 0.5 m bins; a planted row/grid gives sharp periodic peaks
            float RowPeak(Func<Vector2, float> proj)
            {
                var bins = new int[(int)(size * 2)];
                foreach (var p in pts) bins[Mathf.Clamp((int)(proj(p) * 2f), 0, bins.Length - 1)]++;
                double m = bins.Average(); return (float)(bins.Max() / Math.Max(1e-6, m));
            }
            return $"{{\"n\":{pts.Length},\"mean_nn_m\":{F((float)meanNN)},\"clark_evans_R\":{F((float)R)},\"nn_dir_chi2_df11\":{F((float)chi)},\"nn_dir_max_bin_share\":{F(maxBinShare)},\"q25\":{Vmr(25f)},\"q100\":{Vmr(100f)},\"row_peak_x\":{F(RowPeak(p => p.x))},\"row_peak_z\":{F(RowPeak(p => p.y))}}}";
        }
        static float Sd(float[] v) { float m = v.Average(); return Mathf.Sqrt(v.Sum(x => (x - m) * (x - m)) / v.Length); }

        static void WriteDensityMap(TerrainData td, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            int W = 1024; var tex = new Texture2D(W, W, TextureFormat.RGB24, false);
            var px = new Color32[W * W];
            // background: terrain shaded by height with splat mud in brown
            var alpha = td.GetAlphamaps(0, 0, td.alphamapWidth, td.alphamapHeight);
            int mud = Array.FindIndex(td.terrainLayers, l => l && l.name == "MudJungle");
            for (int z = 0; z < W; z++) for (int x = 0; x < W; x++)
                {
                    float h = td.GetInterpolatedHeight(x / (float)W, z / (float)W) / td.size.y;
                    float s = td.GetSteepness(x / (float)W, z / (float)W) / 60f;
                    float mm = mud >= 0 ? alpha[z * td.alphamapHeight / W, x * td.alphamapWidth / W, mud] : 0;
                    var c = Color.Lerp(new Color(0.55f, 0.62f, 0.45f), new Color(0.5f, 0.38f, 0.25f), mm) * (0.55f + 0.6f * h - 0.3f * s);
                    px[z * W + x] = c;
                }
            foreach (var pth in s_Paths)            // paths in light grey under the trees, so any tree on a path shows
                for (int i = 0; i < pth.pts.Count; i++)
                {
                    int r0 = Mathf.CeilToInt(pth.w[i] * 0.5f * W / Size);
                    int px0 = (int)(pth.pts[i].x / Size * W), pz0 = (int)(pth.pts[i].z / Size * W);
                    for (int dz = -r0; dz <= r0; dz++) for (int dx = -r0; dx <= r0; dx++)
                        { int xx = px0 + dx, zz = pz0 + dz; if (xx >= 0 && zz >= 0 && xx < W && zz < W) px[zz * W + xx] = new Color32(215, 210, 195, 255); }
                }
            foreach (var ti in td.treeInstances)
            {
                int x = (int)(ti.position.x * W), z = (int)(ti.position.z * W);
                string n = td.treePrototypes[ti.prototypeIndex].prefab.name;
                Color32 col = n.StartsWith("Kapokier") ? new Color32(10, 70, 20, 255) : n.StartsWith("Banana") ? new Color32(150, 200, 40, 255) : new Color32(40, 140, 60, 255);
                int r = n.StartsWith("Kapokier") ? 3 : 1;
                for (int dz = -r; dz <= r; dz++) for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx * dx + dz * dz > r * r + 1) continue;
                        int xx = x + dx, zz = z + dz; if (xx < 0 || zz < 0 || xx >= W || zz >= W) continue;
                        px[zz * W + xx] = col;
                    }
            }
            tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        // ---------- captures (URP: SubmitRenderRequest into an sRGB RT; one warm-up frame first) ----------
        static List<string> CaptureAll(Terrain t)
        {
            var outDir = "Library/JungleMap/captures"; Directory.CreateDirectory(outDir);
            var list = new List<string>();
            var em = GameObject.Find("Environment Manager");
            if (em) em.SendMessage("Update", SendMessageOptions.DontRequireReceiver);   // push wind/grass globals in batch mode
            var tmpl = Camera.main;
            var camGo = new GameObject("_CaptureCam"); var cam = camGo.AddComponent<Camera>();
            if (tmpl) cam.CopyFrom(tmpl);
            cam.farClipPlane = 3000f; cam.enabled = false;
            var td = t.terrainData; var o = t.transform.position;
            Vector3 P(float x, float z, float up) => o + new Vector3(x, td.GetInterpolatedHeight(x / td.size.x, z / td.size.z) + up, z);
            float prevBias = QualitySettings.lodBias; bool prevFog = RenderSettings.fog;
            float prevDetail = t.detailObjectDistance;

            void Shot(string name, Vector3 pos, Vector3 at, float fov, bool fog, float lodBias, int w = 1600, int h = 900)
            {
                RenderSettings.fog = fog; QualitySettings.lodBias = lodBias;
                cam.fieldOfView = fov; cam.transform.position = pos; cam.transform.LookAt(at);
                string path = $"{outDir}/{name}.png";
                RenderTo(cam, w, h, null); RenderTo(cam, w, h, path);   // warm-up frame, then the real one
                list.Add(path);
            }
            // overhead: true top-down (fog off, high LOD bias so canopy trees are not culled) and two high obliques
            Shot("A_TopDown", o + new Vector3(500, 1150, 500.01f), o + new Vector3(500, 0, 500), 50f, false, 6f, 1400, 1400);
            Shot("B_Aerial_SW", o + new Vector3(-120, 420, -120), o + new Vector3(520, 0, 520), 55f, false, 6f);
            Shot("C_Aerial_NE_fog", o + new Vector3(1100, 300, 1050), o + new Vector3(450, 20, 450), 55f, true, 3f);
            Shot("D_Mid_150m", P(300, 300, 150), P(480, 520, 0), 55f, false, 4f);
            // ground level (player eye 1.7 m, fog on, normal LOD bias)
            var spawn = StartC;
            { var q = s_Paths.Count > 0 ? s_Paths[0].pts[Mathf.Min(30, s_Paths[0].pts.Count - 1)] : new Vector3(spawn.x + 60, 0, spawn.y); Shot("E_Ground_Spawn", P(spawn.x, spawn.y, 1.7f), P(q.x, q.z, 2f), 60f, true, 1f); }
            // densest canopy point and a sparse point found from the trees
            var pts = td.treeInstances.Select(ti => new Vector2(ti.position.x * td.size.x, ti.position.z * td.size.z)).ToArray();
            var hash = new SpatialHash(20f); for (int i = 0; i < pts.Length; i++) hash.Add(pts[i], 0, i);
            Vector2 densest = Vector2.zero; int best = -1;
            for (float x = 150; x <= 850; x += 25) for (float z = 150; z <= 850; z += 25) { int c = hash.CountWithin(new Vector2(x, z), 25f); if (c > best) { best = c; densest = new Vector2(x, z); } }
            Shot("F_Ground_DenseForest", P(densest.x - 4f, densest.y - 4f, 2.2f), P(densest.x + 30, densest.y + 10, 4f), 60f, true, 1f);
            var cl = s_Clearings.OrderByDescending(c => c.r).First();
            Shot("G_Ground_ClearingEdge", P(cl.c.x - cl.r * 0.3f, cl.c.y, 1.7f), P(cl.c.x + cl.r * 1.6f, cl.c.y + 10, 5f), 60f, true, 1f);
            float cx = 420f; Shot("H_Ground_Creek", P(cx, CreekZ(cx), 1.7f), P(cx + 60, CreekZ(cx + 60), 2f), 60f, true, 1f);
            // highest point looking out
            float hx = 0, hz = 0, hm = -1;
            for (float x = 60; x <= 940; x += 10) for (float z = 60; z <= 940; z += 10) { float h = td.GetInterpolatedHeight(x / td.size.x, z / td.size.z); if (h > hm) { hm = h; hx = x; hz = z; } }
            Shot("I_Ground_Ridge", P(hx, hz, 1.7f), P(500, 500, 0), 60f, true, 1f);
            // transition: from a sparse point toward dense
            Shot("J_Ground_Transition", P((spawn.x + densest.x) * 0.5f, (spawn.y + densest.y) * 0.5f, 1.7f), P(densest.x, densest.y, 5f), 60f, true, 1f);

            // mountains: aerial (fog off), trailhead looking up, mid-trail along the bench, summit looking out
            string[] tag = { "K", "L", "M", "N", "O", "P", "Q", "R" }; int ti2 = 0;
            foreach (var mt in s_Mountains)
            {
                Vector3 W(Vector3 lp) => o + lp;
                var top = new Vector3(mt.c.x, mt.B + mt.M(mt.rS), mt.c.y);
                var dirOut = new Vector2(500f - mt.c.x, 500f - mt.c.y).normalized;
                Shot($"{tag[ti2++]}_{mt.name}_Aerial", W(new Vector3(mt.c.x + dirOut.x * mt.R * 2.1f, top.y + 70f, mt.c.y + dirOut.y * mt.R * 2.1f)), W(new Vector3(mt.c.x, mt.B + mt.H * 0.35f, mt.c.y)), 55f, false, 4f);
                var p0 = mt.path[0]; var p1 = mt.path[Mathf.Min(45, mt.path.Count - 1)];
                Shot($"{tag[ti2++]}_{mt.name}_Trailhead", W(p0 + Vector3.up * 1.7f), W(p1 + Vector3.up * 1.2f), 60f, true, 1f);
                int mid = mt.path.Count / 2; var pm = mt.path[mid]; var pn = mt.path[Mathf.Min(mid + 30, mt.path.Count - 1)];
                Shot($"{tag[ti2++]}_{mt.name}_MidTrail", W(pm + Vector3.up * 1.7f), W(pn + Vector3.up * 1.0f), 60f, true, 1f);
                Shot($"{tag[ti2++]}_{mt.name}_SummitView", W(top + Vector3.up * 1.7f + new Vector3(dirOut.x, 0, dirOut.y) * 4f), W(new Vector3(500f, 30f, 500f)), 60f, true, 1f);
            }
            // the sketch route: start, each temple approach, the trailhead fork, the dog-leg, aerials of the route and the range
            if (s_Paths.Count >= 4)
            {
                Vector3 L(Vector3 lp, float up) => o + new Vector3(lp.x, td.GetInterpolatedHeight(lp.x / td.size.x, lp.z / td.size.z) + up, lp.z);
                Vector3 TC(Temple tp) => o + new Vector3(tp.c.x, tp.h + tp.size * 0.45f, tp.c.y);
                Vector3 Back(Trail tr, int fromEnd) => tr.pts[Mathf.Max(0, tr.pts.Count - 1 - fromEnd)];
                Shot("T_Start_Down_Path1", P(spawn.x, spawn.y, 1.7f), L(s_Paths[0].pts[Mathf.Min(40, s_Paths[0].pts.Count - 1)], 1.5f), 60f, true, 1f);
                Shot("U_Path1_Approach_Small_Temple", L(Back(s_Paths[0], 45), 1.7f), TC(s_Temples[0]), 60f, true, 1f);
                Shot("V_Path2_Arriving_Trailhead", L(Back(s_Paths[1], 40), 1.7f), o + s_Mountains[0].path[Mathf.Min(60, s_Mountains[0].path.Count - 1)] + Vector3.up * 2f, 60f, true, 1f);
                Shot("W_Path3_Approach_Medium_Temple", L(Back(s_Paths[2], 50), 1.7f), TC(s_Temples[1]), 60f, true, 1f);
                int kt = 0; float bt = float.MaxValue; var p4 = s_Paths[3];
                for (int i = 0; i < p4.pts.Count; i++) { float dd = Vector2.Distance(new Vector2(p4.pts[i].x, p4.pts[i].z), ChevronTip); if (dd < bt) { bt = dd; kt = i; } }
                Shot("X_Path4_DogLeg", L(p4.pts[Mathf.Max(0, kt - 20)], 1.7f), L(p4.pts[Mathf.Min(p4.pts.Count - 1, kt + 25)], 1.2f), 60f, true, 1f);
                Shot("Y_Path4_Approach_Big_Temple", L(Back(p4, 70), 1.7f), TC(s_Temples[2]), 60f, true, 1f);
                Shot("Z1_Route_Aerial", o + new Vector3(StartC.x - 160f, 330f, StartC.y + 120f), o + new Vector3(330f, 20f, 560f), 60f, false, 4f);
                { float gz = CreekZ(RangeX0 + 60f); Shot("Z3_Range_Former_Gorge", o + new Vector3(RangeX0 - 110f, 95f, gz), o + new Vector3(RangeX0 + 110f, 70f, gz), 60f, false, 4f); }   // the 2026-12-05 annotation viewpoint
                Shot("Z2_Range_Aerial", o + new Vector3(420f, 300f, 160f), o + new Vector3((RangeX0 + RangeX1) * 0.5f, 90f, 560f), 60f, false, 4f);
            }
            { var ms = s_Mountains[0]; Shot("S_Spawn_Looking_At_Mountain_South", P(spawn.x, spawn.y, 1.7f), o + new Vector3(ms.c.x, ms.B + ms.H * 0.6f, ms.c.y), 60f, true, 1f); }
            RenderSettings.fog = prevFog; QualitySettings.lodBias = prevBias; t.detailObjectDistance = prevDetail;
            UnityEngine.Object.DestroyImmediate(camGo);
            return list;
        }
        static void RenderTo(Camera cam, int w, int h, string path)
        {
            var desc = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 };
            var rt = new RenderTexture(desc);
            try
            {
                var req = new RenderPipeline.StandardRequest { destination = rt };
                if (GraphicsSettings.currentRenderPipeline != null && RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                if (path == null) return;
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            finally { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
        }

        // =====================================================================
        // HELPERS
        // =====================================================================
        static float Rand(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        static bool Inside(float x, float z, float margin) => x >= margin && z >= margin && x <= Size - margin && z <= Size - margin;
        static Vector2 Gauss2(Random r, float sx, float sz, float ang)
        {
            double u1 = 1.0 - r.NextDouble(), u2 = r.NextDouble();
            double m = Math.Sqrt(-2.0 * Math.Log(u1));
            float gx = (float)(m * Math.Cos(2 * Math.PI * u2)) * sx, gz = (float)(m * Math.Sin(2 * Math.PI * u2)) * sz;
            float c = Mathf.Cos(ang), s = Mathf.Sin(ang);
            return new Vector2(gx * c - gz * s, gx * s + gz * c);
        }
        // true when a rock's bounds intrude on the walking volume above any trail point (capsule height + clearance)
        static bool HitsTrail(Bounds b, Vector3 origin)
        {
            foreach (var (name, pts, width) in WalkLines())
                for (int i = 0; i < pts.Count; i++)
                {
                    var p = pts[i]; float hw = width(i) * 0.5f;
                    float px = p.x + origin.x, pz = p.z + origin.z, py = p.y + origin.y;
                    float reach = Mathf.Max(b.extents.x, b.extents.z) + hw + 1f;
                    if (Mathf.Abs(px - b.center.x) > reach || Mathf.Abs(pz - b.center.z) > reach) continue;
                    float cx = Mathf.Clamp(px, b.min.x, b.max.x), cz = Mathf.Clamp(pz, b.min.z, b.max.z);
                    if (new Vector2(cx - px, cz - pz).magnitude < hw + 0.6f && b.max.y > py + 0.25f && b.min.y < py + PlayerHeight + 0.6f) return true;
                }
            return false;
        }
        // precise: the rock's own colliders vs player capsules across the full walking width of every path and trail
        static bool RockBlocksTrail(GameObject go, Vector3 origin)
        {
            var b = WorldBounds(go);
            if (!HitsTrail(b, origin)) return false;
            Physics.SyncTransforms();
            var buf = new Collider[16];
            foreach (var (name, pts, width) in WalkLines())
                for (int i = 1; i < pts.Count; i++)
                {
                    var p = pts[i] + origin; float hw = width(i) * 0.5f;
                    float reach = Mathf.Max(b.extents.x, b.extents.z) + hw + 1f;
                    if (Mathf.Abs(p.x - b.center.x) > reach || Mathf.Abs(p.z - b.center.z) > reach) continue;
                    if (b.max.y < p.y + 0.3f || b.min.y > p.y + PlayerHeight + 0.6f) continue;
                    var tan = pts[i] - pts[i - 1]; tan.y = 0; tan.Normalize();
                    var lat = new Vector3(-tan.z, 0, tan.x);
                    for (float o = -(hw - 0.5f); o <= hw - 0.5f + 0.01f; o += Mathf.Max(0.5f, (hw - 0.5f)))
                    {
                        var basePt = p + lat * o;
                        int n = Physics.OverlapCapsuleNonAlloc(basePt + Vector3.up * (PlayerRadius + 0.35f), basePt + Vector3.up * (PlayerHeight - PlayerRadius + 0.3f), PlayerRadius + 0.15f, buf, ~0, QueryTriggerInteraction.Ignore);
                        for (int k = 0; k < n; k++) if (buf[k].transform.IsChildOf(go.transform)) return true;
                    }
                }
            return false;
        }
        static Bounds WorldBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }
        // Bridson Poisson-disc over the map (local metres) -> blue-noise centres, no rows or grids.
        static List<Vector2> Poisson(Random r, float radius, float margin)
        {
            float cellSz = radius / Mathf.Sqrt(2f);
            int n = Mathf.CeilToInt(Size / cellSz);
            var grid = new int[n * n]; for (int i = 0; i < grid.Length; i++) grid[i] = -1;
            var pts = new List<Vector2>(); var active = new List<int>();
            void Add(Vector2 p) { pts.Add(p); active.Add(pts.Count - 1); grid[Mathf.Min(n - 1, (int)(p.y / cellSz)) * n + Mathf.Min(n - 1, (int)(p.x / cellSz))] = pts.Count - 1; }
            Add(new Vector2(Rand(r, margin, Size - margin), Rand(r, margin, Size - margin)));
            while (active.Count > 0)
            {
                int ai = r.Next(active.Count); var p = pts[active[ai]]; bool found = false;
                for (int k = 0; k < 30; k++)
                {
                    float a = Rand(r, 0, Mathf.PI * 2), d = Rand(r, radius, radius * 2);
                    var q = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                    if (q.x < margin || q.y < margin || q.x > Size - margin || q.y > Size - margin) continue;
                    int gx = (int)(q.x / cellSz), gz = (int)(q.y / cellSz); bool ok = true;
                    for (int zz = Math.Max(0, gz - 2); zz <= Math.Min(n - 1, gz + 2) && ok; zz++)
                        for (int xx = Math.Max(0, gx - 2); xx <= Math.Min(n - 1, gx + 2); xx++)
                        { int j = grid[zz * n + xx]; if (j >= 0 && (pts[j] - q).sqrMagnitude < radius * radius) { ok = false; break; } }
                    if (ok) { Add(q); found = true; break; }
                }
                if (!found) active.RemoveAt(ai);
            }
            return pts;
        }
        class SpatialHash
        {
            readonly float cell; readonly Dictionary<long, List<(Vector2 p, float r, int id)>> map = new Dictionary<long, List<(Vector2, float, int)>>();
            float maxR;
            public SpatialHash(float cell) { this.cell = cell; }
            long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
            public void Add(Vector2 p, float r, int id = -1)
            {
                var k = Key(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell));
                if (!map.TryGetValue(k, out var l)) map[k] = l = new List<(Vector2, float, int)>();
                l.Add((p, r, id)); maxR = Mathf.Max(maxR, r);
            }
            IEnumerable<(Vector2 p, float r, int id)> Near(Vector2 p, float reach)
            {
                int k = Mathf.CeilToInt(reach / cell), cx = Mathf.FloorToInt(p.x / cell), cz = Mathf.FloorToInt(p.y / cell);
                for (int z = cz - k; z <= cz + k; z++) for (int x = cx - k; x <= cx + k; x++)
                        if (map.TryGetValue(Key(x, z), out var l)) foreach (var e in l) yield return e;
            }
            public bool Blocked(Vector2 p, float r) { foreach (var e in Near(p, r + maxR)) if ((e.p - p).magnitude < r * 0.5f + e.r) return true; return false; }
            public (float, int) Nearest(Vector2 p, int self, float maxD)
            { float best = maxD; int bi = -1; foreach (var e in Near(p, maxD)) { if (e.id == self) continue; float d = (e.p - p).magnitude; if (d < best) { best = d; bi = e.id; } } return (best, bi); }
            public int CountWithin(Vector2 p, float r) { int c = 0; foreach (var e in Near(p, r)) if ((e.p - p).sqrMagnitude < r * r) c++; return c; }
        }

        // ================= Editor menu (same jobs as batch mode, for when the GUI editor holds the project) =================
        [MenuItem("Tools/Jungle Map/Rebuild Jungle_Map_Main")]
        static void MenuBuild()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!EditorUtility.DisplayDialog("Rebuild Jungle_Map_Main", "Regenerates the terrain, mountains, rocks, trees and ground cover from the seed and overwrites the scene and its TerrainData. Takes about 1-2 minutes.", "Rebuild", "Cancel")) return;
            try { EditorUtility.DisplayProgressBar("Jungle Map", "Building (see Console for JUNGLE_RESULT)...", 0.5f); Build(); }
            finally { EditorUtility.ClearProgressBar(); }
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }
        [MenuItem("Tools/Jungle Map/Verify and Capture")]
        static void MenuVerify()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try { EditorUtility.DisplayProgressBar("Jungle Map", "Verifying, climb test and captures...", 0.5f); Verify(); }
            finally { EditorUtility.ClearProgressBar(); }
            EditorUtility.RevealInFinder("Library/JungleMap/Verify.json");
        }

        // ================= INSPECT (pack + demo facts) =================
        public static void Inspect()
        {
            var sb = new StringBuilder("{");
            sb.Append($"\"unity\":\"{Application.unityVersion}\",");
            sb.Append($"\"quality_pipeline\":\"{Esc(QualitySettings.renderPipeline ? AssetDatabase.GetAssetPath(QualitySettings.renderPipeline) : "none")}\",");
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(DemoTerrain);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(BK + "/Textures/Surfaces/TerrainLayers/Terrain.mat");
            sb.Append($"\"terrain_mat_shader\":\"{Esc(mat ? mat.shader.name : "missing")}\",\"supported\":{(mat && mat.shader.isSupported).ToString().ToLower()},");
            sb.Append($"\"demo_trees\":{(td ? td.treeInstanceCount : -1)}}}");
            Emit("Inspect", sb.ToString());
        }
    }
}
