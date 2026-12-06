using UnityEngine;
using UnityEngine.Events;

namespace GameJam
{
    /// <summary>
    /// JAM-081: a fight the level designer drops into the map. Child monkeys stand dormant at their posts until the player comes within
    /// <see cref="activationRadius"/> of this object, then all of them wake together. When every monkey is dead it raises <see cref="Cleared"/> and switches off the
    /// <see cref="gates"/> (a blocker the designer placed across the path). Polls the player a few times a second, so there is no trigger collider, no event subscription to leak,
    /// and a teleport or respawn is handled the same as walking.
    ///
    /// RESET RULE (chosen to be simple and soft-lock proof): while the fight is on, if the player dies or gets farther than <see cref="resetRadius"/> from this object
    /// (checkpoint respawn, water respawn, a long sprint away), the encounter stands down: every LIVING monkey walks back to its post, is healed there and goes dormant again; the
    /// encounter waits for her to come back. DEAD monkeys stay dead (kills are never undone). Once all are dead the encounter is cleared for the rest of the run: the gates stay
    /// open, the event never fires again and nothing re-spawns. A monkey that cannot get home snaps to its post after config.returnTimeoutSeconds.
    /// Per-run state lives here; the tunables are fields. Place posts as the child transforms listed in <see cref="posts"/>: monkey i is moved to post i at start.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("GameJam/Combat/Enemy Encounter")]
    public sealed class EnemyEncounter : MonoBehaviour
    {
        public enum EncounterState { Waiting, Active, Cleared }

        [SerializeField] EnemyMelee[] monkeys;
        [Tooltip("Post markers, same order as the monkeys. A monkey with no post keeps the place it was put in the scene.")]
        [SerializeField] Transform[] posts;
        [Tooltip("The fight starts when the player is this close (horizontal metres, measured from this object).")]
        [SerializeField, Min(1f)] float activationRadius = 16f;
        [Tooltip("While the fight is on, the player farther than this from this object ends it (monkeys go home, heal, go dormant). Keep above activationRadius.")]
        [SerializeField, Min(2f)] float resetRadius = 45f;
        [Tooltip("Disabled (SetActive false) when the last monkey dies, e.g. a log or fence blocking the path onward.")]
        [SerializeField] GameObject[] gates;
        [Tooltip("Raised once, when the last monkey dies.")]
        public UnityEvent Cleared;

        public EncounterState State { get; private set; } = EncounterState.Waiting;
        public int AliveCount { get; private set; }
        public float ActivationRadius => activationRadius;
        public int Activations { get; private set; }
        public int Resets { get; private set; }

        PlayerHealth player;
        float pollTimer;
        bool started;

        void Reset() => monkeys = GetComponentsInChildren<EnemyMelee>(true);

        void Start() => Begin();

        /// <summary>Puts the monkeys on their posts and dormant. Start calls it; edit-mode tests call it directly.</summary>
        public void Begin()
        {
            if (started) return;
            if (monkeys == null || monkeys.Length == 0) monkeys = GetComponentsInChildren<EnemyMelee>(true);
            for (int i = 0; i < monkeys.Length; i++)
            {
                EnemyMelee m = monkeys[i];
                if (m == null) continue;
                if (posts != null && i < posts.Length && posts[i] != null) m.SetPost(posts[i].position, posts[i].eulerAngles.y);
                m.SetDormant(true);
            }
            started = true;
            Poll();
        }

        /// <summary>Tests and tools: use this player instead of searching the scene.</summary>
        public void SetPlayer(PlayerHealth p) => player = p;

        void Update()
        {
            if (!started || State == EncounterState.Cleared) return;
            pollTimer -= Time.deltaTime;
            if (pollTimer > 0f) return;
            pollTimer = 0.2f;
            Poll();
        }

        /// <summary>One check of the whole encounter. Update runs it every 0.2 s; tests call it directly.</summary>
        public void Poll()
        {
            if (State == EncounterState.Cleared) return;
            AliveCount = CountAlive();
            if (AliveCount == 0 && HasMonkeys()) { Clear(); return; }

            if (player == null) player = FindAnyObjectByType<PlayerHealth>();
            if (player == null) return;
            Vector3 d = player.transform.position - transform.position; d.y = 0f;
            float dist = d.magnitude;

            if (State == EncounterState.Waiting)
            {
                if (!player.IsDead && dist <= activationRadius) Activate();
            }
            else if (player.IsDead || dist > resetRadius) StandDown();
        }

        bool HasMonkeys()
        {
            if (monkeys == null) return false;
            foreach (EnemyMelee m in monkeys) if (m != null) return true;
            return false;
        }

        int CountAlive()
        {
            int n = 0;
            if (monkeys == null) return 0;
            foreach (EnemyMelee m in monkeys) if (m != null && !m.IsDead) n++;
            return n;
        }

        void Activate()
        {
            State = EncounterState.Active;
            Activations++;
            foreach (EnemyMelee m in monkeys) if (m != null && !m.IsDead) m.Wake(player);
        }

        void StandDown()
        {
            State = EncounterState.Waiting;
            Resets++;
            foreach (EnemyMelee m in monkeys) if (m != null && !m.IsDead && m.State != EnemyState.Dormant && m.State != EnemyState.Curling) m.StandDown();
        }

        void Clear()
        {
            State = EncounterState.Cleared;
            if (gates != null) foreach (GameObject g in gates) if (g != null) g.SetActive(false);
            Cleared?.Invoke();
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f); Gizmos.DrawWireSphere(transform.position, activationRadius);
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.5f); Gizmos.DrawWireSphere(transform.position, resetRadius);
            if (posts != null) { Gizmos.color = Color.cyan; foreach (Transform p in posts) if (p != null) Gizmos.DrawWireSphere(p.position, 0.4f); }
            if (gates != null) { Gizmos.color = Color.magenta; foreach (GameObject g in gates) if (g != null) Gizmos.DrawLine(transform.position, g.transform.position); }
        }
    }
}
