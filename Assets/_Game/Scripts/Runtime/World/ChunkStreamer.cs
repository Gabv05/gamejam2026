using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace GameJam.World
{
    /// <summary>
    /// Loads and unloads additive chunk scenes by distance to a target (the player).
    /// Cell containing the target plus neighbours stay loaded; others use load/unload radii (hysteresis). Loads are async, limited per frame.
    /// Put one in the main scene. Chunk scenes must be in the build scene list (the editor splitter adds them).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class ChunkStreamer : MonoBehaviour
    {
        [SerializeField] ChunkManifest manifest;
        [Tooltip("Target to stream around. Empty: the object tagged Player.")]
        [SerializeField] Transform target;
        [SerializeField] float checkInterval = 0.2f;
        [SerializeField, Min(1)] int maxConcurrentLoads = 2;
        [SerializeField, Min(1)] int maxConcurrentUnloads = 1;
        [Tooltip("Logs every load/unload with its duration.")]
        [SerializeField] bool logLoads = true;
        [Tooltip("Load every chunk before first frame play (used for A/B comparison).")]
        [SerializeField] bool loadEverything;

        enum State { Unloaded, Loading, Loaded, Unloading }

        sealed class Slot
        {
            public ChunkManifest.Entry entry;
            public State state;
            public Scene scene;
            public AsyncOperation op;
            public Stopwatch timer;
            public Bounds bounds;
        }

        public struct LoadRecord { public string scene; public bool load; public float ms; public float maxFrameMs; }

        public readonly List<LoadRecord> History = new List<LoadRecord>();
        public int LoadedCount { get; private set; }
        public int PendingCount { get; private set; }

        Slot[] slots;
        float nextCheck;
        int activeLoads, activeUnloads;
        float worstFrameDuringOp;

        public ChunkManifest Manifest { get => manifest; set => manifest = value; }
        public Transform Target { get => target; set => target = value; }
        public bool LoadEverything { get => loadEverything; set => loadEverything = value; }

        void Start()
        {
            if (manifest == null) { enabled = false; return; }
            slots = new Slot[manifest.chunks.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                var e = manifest.chunks[i];
                slots[i] = new Slot { entry = e, bounds = new Bounds(e.boundsCenter, e.boundsExtents * 2f) };
                // A chunk already open (opened in the editor next to the main scene) counts as loaded: avoids loading it twice.
                Scene s = SceneManager.GetSceneByPath(e.scenePath);
                if (s.IsValid() && s.isLoaded) { slots[i].scene = s; slots[i].state = State.Loaded; LoadedCount++; }
            }
            Evaluate(true);
        }

        void Update()
        {
            if (slots == null) return;
            if (activeLoads + activeUnloads > 0) worstFrameDuringOp = Mathf.Max(worstFrameDuringOp, Time.unscaledDeltaTime * 1000f);
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + checkInterval;
            Evaluate(false);
        }

        Vector3 TargetPos()
        {
            if (target == null)
            {
                var go = GameObject.FindWithTag("Player");
                if (go != null) target = go.transform;
            }
            return target != null ? target.position : transform.position;
        }

        static float HorizontalDistance(Bounds b, Vector3 p)
        {
            float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x);
            float dz = Mathf.Max(b.min.z - p.z, 0f, p.z - b.max.z);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        void Evaluate(bool startup)
        {
            Vector3 p = TargetPos();
            int pendingLoads = 0;
            // order: nearest first, so the chunk under the player is first in the queue.
            var order = new List<(float d, Slot s)>(slots.Length);
            foreach (var s in slots) order.Add((HorizontalDistance(s.bounds, p), s));
            order.Sort((a, b) => a.d.CompareTo(b.d));

            foreach (var (d, s) in order)
            {
                var e = s.entry;
                bool near = d <= 0f || NeighbourOfTarget(e, p);
                bool want = loadEverything || e.alwaysLoaded || near || d < e.loadRadius;
                bool keep = loadEverything || e.alwaysLoaded || near || d < e.unloadRadius;
                if (s.state == State.Unloaded && want)
                {
                    if (activeLoads < maxConcurrentLoads || (startup && d <= 0f)) BeginLoad(s); else pendingLoads++;
                }
                else if (s.state == State.Loaded && !keep && activeUnloads < maxConcurrentUnloads) BeginUnload(s);
            }
            PendingCount = pendingLoads;
        }

        bool NeighbourOfTarget(ChunkManifest.Entry e, Vector3 p)
        {
            float cell = e.layer == "Mountains" ? manifest.mountainCellSize : manifest.rockCellSize;
            int cx = Mathf.FloorToInt((p.x - manifest.gridOrigin.x) / cell);
            int cz = Mathf.FloorToInt((p.z - manifest.gridOrigin.y) / cell);
            return Mathf.Abs(e.gx - cx) <= manifest.neighbourRing && Mathf.Abs(e.gz - cz) <= manifest.neighbourRing;
        }

        void BeginLoad(Slot s)
        {
            s.state = State.Loading;
            activeLoads++;
            worstFrameDuringOp = 0f;
            s.timer = Stopwatch.StartNew();
            s.op = SceneManager.LoadSceneAsync(s.entry.scenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            if (s.op == null) { s.state = State.Unloaded; activeLoads--; Debug.LogError("[ChunkStreamer] cannot load " + s.entry.scenePath + " (not in build scene list?)"); return; }
            s.op.completed += _ =>
            {
                s.timer.Stop();
                s.scene = SceneManager.GetSceneByPath(s.entry.scenePath);
                s.state = State.Loaded; activeLoads--; LoadedCount++;
                Record(s, true);
            };
        }

        void BeginUnload(Slot s)
        {
            if (!s.scene.IsValid() || !s.scene.isLoaded) { s.state = State.Unloaded; LoadedCount--; return; }
            s.state = State.Unloading;
            activeUnloads++;
            s.timer = Stopwatch.StartNew();
            s.op = SceneManager.UnloadSceneAsync(s.scene, UnloadSceneOptions.None);
            if (s.op == null) { s.state = State.Loaded; activeUnloads--; return; }
            s.op.completed += _ =>
            {
                s.timer.Stop();
                s.state = State.Unloaded; activeUnloads--; LoadedCount--;
                Record(s, false);
            };
        }

        void Record(Slot s, bool load)
        {
            var r = new LoadRecord { scene = System.IO.Path.GetFileNameWithoutExtension(s.entry.scenePath), load = load, ms = (float)s.timer.Elapsed.TotalMilliseconds, maxFrameMs = worstFrameDuringOp };
            History.Add(r);
            if (logLoads) Debug.Log($"[ChunkStreamer] {(load ? "loaded" : "unloaded")} {r.scene} in {r.ms:F0} ms (worst frame during op {r.maxFrameMs:F1} ms)");
        }
    }
}
