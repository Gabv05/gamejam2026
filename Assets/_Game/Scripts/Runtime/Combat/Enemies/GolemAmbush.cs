using UnityEngine;
using UnityEngine.Events;
using System.Collections.Generic;

namespace GameJam
{
    /// <summary>
    /// JAM-085: "some of these rocks are rock golems". The designer places N candidate spots (child markers) and a count K. At start K random spots get a real golem
    /// (<see cref="golemPrefab"/>, boulder until she walks within its wake radius) and the other N-K get an inert decoy (<see cref="decoyPrefab"/>, the same model frozen in the
    /// same pose with no AI), so nothing tells them apart until one forms.
    ///
    /// The choice is seeded once per play session (a static seed picked on first use, reset when play starts), mixed with this object's position: a respawn, a checkpoint
    /// restart or a scene reload inside the same session picks the same spots, never a reshuffle. A golem wakes on its own (it counts as an enemy only when it forms); this component
    /// only counts the real ones: when the last real golem dies it disables <see cref="gates"/> and raises <see cref="Cleared"/> once (cleared for the run). Golems that lose her walk
    /// home, heal and curl back into a rock (EnemyMelee). Per-run state lives here.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("GameJam/Combat/Golem Ambush")]
    public sealed class GolemAmbush : MonoBehaviour
    {
        [SerializeField] GameObject golemPrefab;
        [SerializeField] GameObject decoyPrefab;
        [Tooltip("Candidate rocks (child markers). Position and yaw are used; each is snapped down onto the ground.")]
        [SerializeField] Transform[] spots;
        [Tooltip("How many of the spots are real golems (clamped to the number of spots).")]
        [SerializeField, Min(0)] int golemCount = 3;
        [Tooltip("Disabled (SetActive false) when the last real golem dies.")]
        [SerializeField] GameObject[] gates;
        public UnityEvent Cleared;

        public bool IsCleared { get; private set; }
        public int ClearedCount { get; private set; }
        public IReadOnlyList<EnemyMelee> Golems => golems;
        public IReadOnlyList<GameObject> Decoys => decoys;
        /// <summary>Indices into the spots array that hold real golems, ascending.</summary>
        public IReadOnlyList<int> GolemSpotIndices => realIndices;
        public int AliveGolems { get; private set; }

        static int sessionSeed;
        static bool seeded;

        readonly List<EnemyMelee> golems = new List<EnemyMelee>();
        readonly List<GameObject> decoys = new List<GameObject>();
        readonly List<int> realIndices = new List<int>();
        float pollTimer;
        bool begun;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { seeded = false; }

        /// <summary>Tests: forces the session seed (also marks it chosen).</summary>
        public static void SetSessionSeedForTests(int seed) { sessionSeed = seed; seeded = true; }

        static int SessionSeed()
        {
            if (!seeded) { sessionSeed = System.Environment.TickCount ^ (int)System.DateTime.UtcNow.Ticks; seeded = true; }
            return sessionSeed;
        }

        void Start() => Begin();

        /// <summary>Picks and places everything. Start calls it; edit-mode tests call it directly.</summary>
        public void Begin()
        {
            if (begun) return;
            begun = true;
            if (spots == null || spots.Length == 0 || golemPrefab == null || decoyPrefab == null) { Debug.LogWarning($"{nameof(GolemAmbush)} on '{name}' needs spots, a golem prefab and a decoy prefab.", this); return; }
            int n = spots.Length, k = Mathf.Clamp(golemCount, 0, n);
            Vector3 p = transform.position;
            int salt = Mathf.RoundToInt(p.x * 31f) ^ Mathf.RoundToInt(p.z * 17f) ^ Mathf.RoundToInt(p.y * 7f);
            var rng = new System.Random(SessionSeed() ^ salt);
            var order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            for (int i = n - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            var real = new bool[n];
            for (int i = 0; i < k; i++) real[order[i]] = true;
            for (int i = 0; i < n; i++)
            {
                Transform s = spots[i];
                if (s == null) continue;
                Vector3 pos = Ground(s.position);
                GameObject go = Instantiate(real[i] ? golemPrefab : decoyPrefab, pos, Quaternion.Euler(0f, s.eulerAngles.y, 0f), transform);
                go.name = (real[i] ? "Golem_" : "Decoy_") + (i + 1);
                if (real[i]) { realIndices.Add(i); EnemyMelee m = go.GetComponent<EnemyMelee>(); if (m != null) golems.Add(m); }
                else decoys.Add(go);
            }
            AliveGolems = CountAlive();
        }

        Vector3 Ground(Vector3 from)
        {
            PhysicsScene ps = gameObject.scene.GetPhysicsScene();
            return ps.Raycast(from + Vector3.up * 4f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : from;
        }

        void Update()
        {
            if (!begun || IsCleared) return;
            pollTimer -= Time.deltaTime;
            if (pollTimer > 0f) return;
            pollTimer = 0.25f;
            Poll();
        }

        /// <summary>Checks for the last real golem dying. Update runs it 4 times a second; tests call it.</summary>
        public void Poll()
        {
            if (IsCleared) return;
            AliveGolems = CountAlive();
            if (golems.Count > 0 && AliveGolems == 0) Clear();
        }

        int CountAlive()
        {
            int c = 0;
            foreach (EnemyMelee m in golems) if (m != null && !m.IsDead) c++;
            return c;
        }

        void Clear()
        {
            IsCleared = true;
            ClearedCount++;
            if (gates != null) foreach (GameObject g in gates) if (g != null) g.SetActive(false);
            Cleared?.Invoke();
        }

        void OnDrawGizmosSelected()
        {
            if (spots == null) return;
            Gizmos.color = new Color(0.7f, 0.7f, 0.2f);
            foreach (Transform s in spots) if (s != null) { Gizmos.DrawWireSphere(s.position + Vector3.up * 0.8f, 0.8f); Gizmos.DrawLine(s.position, s.position + s.forward * 1.5f); }
            if (gates != null) { Gizmos.color = Color.magenta; foreach (GameObject g in gates) if (g != null) Gizmos.DrawLine(transform.position, g.transform.position); }
        }
    }
}
