using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Water or gap-fall hazard volume (JAM-059). When the player enters the trigger: a splash (a prefab when assigned, else tinted dust and flecks from the
    /// existing SurfaceFx pool), a short annoyed voice line (PlayerAudio.PlayAnnoyed), and after <see cref="respawnDelay"/> (about 0.8 s) she is sent to the last
    /// Checkpoint (PlayerHealth.RespawnAtCheckpoint: every module, rope and momentum cleared). No damage unless <see cref="damage"/> is above zero.
    /// Kind Water splashes; kind Gap skips the splash (a fall into a pit). Defaults work as soon as the component is added: Reset makes the collider a trigger.
    /// Per-run state lives on this instance; no statics. Disabling cancels a pending respawn.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaterHazard : MonoBehaviour
    {
        public enum Kind { Water, Gap }

        [SerializeField] Kind kind = Kind.Water;
        [Tooltip("Seconds from entering to the respawn.")]
        [SerializeField, Min(0f)] float respawnDelay = 0.8f;
        [Tooltip("Optional damage on entering (0 = none). It is applied before the respawn and never kills: health is clamped to at least 1.")]
        [SerializeField, Min(0f)] float damage = 0f;
        [Tooltip("Force the annoyed line on for this hazard. Off (default): it plays only while she is inside an AnnoyedVoiceZone.")]
        [SerializeField] bool forceAnnoyedLine = false;

        [Header("Splash (Water only)")]
        [Tooltip("Optional splash prefab (the VFX artist's). Spawned at the water surface under the player and destroyed after splashLifetime. Empty: tinted dust and flecks from the SurfaceFx pool.")]
        [SerializeField] GameObject splashPrefab;
        [SerializeField, Min(0.5f)] float splashLifetime = 4f;
        [SerializeField] Color splashColor = new Color(0.62f, 0.82f, 0.92f, 0.85f);
        [SerializeField, Range(0f, 3f)] float splashScale = 1f;
        [Tooltip("Use the top of this volume as the water surface (else the player's height on entry).")]
        [SerializeField] bool surfaceAtTopOfVolume = true;

        public Kind HazardKind => kind;
        /// <summary>A respawn is pending (entered, waiting for the delay).</summary>
        public bool Pending => pending != null;
        /// <summary>Times the player fell in this session (debug and tests).</summary>
        public int Falls { get; private set; }

        PlayerHealth pending;
        float timer;

        void Reset()
        {
            Collider c = GetComponent<Collider>();
            if (c != null) c.isTrigger = true;
        }

        void OnDisable() { pending = null; timer = 0f; }

        void OnTriggerEnter(Collider other)
        {
            if (pending != null) return;
            PlayerHealth health = other.GetComponentInParent<PlayerHealth>();
            if (health == null || health.IsDead) return;
            Enter(health, other);
        }

        void Enter(PlayerHealth health, Collider playerCollider)
        {
            pending = health;
            timer = respawnDelay;
            Falls++;
            if (kind == Kind.Water) Splash(health, playerCollider);
            {
                PlayerAudio audio = health.GetComponentInChildren<PlayerAudio>();
                if (audio == null) audio = health.GetComponentInParent<PlayerAudio>();
                if (audio != null) audio.PlayAnnoyed(forceAnnoyedLine); // gated by AnnoyedVoiceZone unless forced
            }
            if (damage > 0f && health.Current > 1f)
                health.TakeDamage(Mathf.Min(damage, health.Current - 1f), transform.position, false);
        }

        void Update()
        {
            if (pending == null) return;
            timer -= Time.deltaTime;
            if (timer > 0f) return;
            PlayerHealth health = pending;
            pending = null;
            if (health != null && health.isActiveAndEnabled) health.RespawnAtCheckpoint(false);
        }

        void Splash(PlayerHealth health, Collider playerCollider)
        {
            Vector3 pos = health.transform.position;
            if (surfaceAtTopOfVolume && TryGetComponent(out Collider volume)) pos.y = volume.bounds.max.y;
            if (splashPrefab != null)
            {
                GameObject go = Instantiate(splashPrefab, pos, Quaternion.identity);
                go.transform.localScale *= Mathf.Max(0.01f, splashScale);
                Destroy(go, splashLifetime);
                return;
            }
            PlayerSurfaceFx fx = health.GetComponentInChildren<PlayerSurfaceFx>();
            if (fx == null) fx = health.GetComponentInParent<PlayerSurfaceFx>();
            SurfaceFxPool pool = fx != null ? fx.Pool : null;
            if (pool == null) return;
            Color32 c = splashColor;
            Color32 foam = new Color32(235, 245, 250, 220);
            for (int i = 0; i < 14; i++)
            {
                float a = i / 14f * Mathf.PI * 2f + Random.Range(-0.15f, 0.15f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                pool.Dust(pos + dir * 0.25f, (dir * Random.Range(1.2f, 2.4f) + Vector3.up * Random.Range(0.6f, 1.6f)) * splashScale, Random.Range(0.45f, 0.8f) * splashScale, c,
                    Random.Range(0.7f, 1.1f), Random.Range(0f, 360f), Random.Range(-40f, 40f));
            }
            for (int i = 0; i < 18; i++)
            {
                Vector3 dir = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized;
                pool.Fleck(pos + dir * 0.15f, (dir * Random.Range(0.8f, 2.2f) + Vector3.up * Random.Range(2.5f, 5f)) * splashScale, Random.Range(0.06f, 0.14f) * splashScale, foam, Random.Range(0.5f, 0.9f));
            }
        }

        void OnDrawGizmosSelected()
        {
            Collider c = GetComponent<Collider>();
            if (c == null) return;
            Gizmos.color = kind == Kind.Water ? new Color(0.2f, 0.6f, 1f, 0.35f) : new Color(1f, 0.4f, 0.2f, 0.35f);
            Gizmos.DrawCube(c.bounds.center, c.bounds.size);
        }
    }
}
