using System;
using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-081: health of one enemy. Sits on the enemy root so <c>collider.GetComponentInParent&lt;IDamageable&gt;()</c> (the knife overlap) finds it.
    /// Per-run state only (current health, invulnerability); tunables come from <see cref="EnemyConfig"/>.
    /// Events: <see cref="Damaged"/> (accepted non-fatal or fatal hit), <see cref="Died"/>. No statics.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyHealth : MonoBehaviour, IDamageable
    {
        [SerializeField] EnemyConfig config;

        public float Current { get { Init(); return current; } private set => current = value; }
        float current;
        public float Max => config != null ? config.maxHealth : 100f;
        public bool IsDead { get; private set; }
        /// <summary>When true every hit is ignored (a disguised golem that is still a rock or still forming). Set by EnemyMelee.</summary>
        public bool Immune { get; set; }
        public EnemyConfig Config { get => config; set => config = value; }

        /// <summary>Amount, attacker position, knockback flag, health after the hit.</summary>
        public event Action<float, Vector3, bool, float> Damaged;
        public event Action Died;

        float invulnerableTimer;
        bool initialised;

        void Awake() => Init();

        void Init()
        {
            if (initialised) return;
            initialised = true;
            Current = Max;
        }

        void Update()
        {
            if (invulnerableTimer > 0f) invulnerableTimer -= Time.deltaTime;
        }

        /// <summary>Test and tool hook: advances the invulnerability timer when Update is not running (edit mode).</summary>
        public void Tick(float dt) { if (invulnerableTimer > 0f) invulnerableTimer -= dt; }

        /// <inheritdoc/>
        public bool TakeDamage(float amount, Vector3 sourcePosition, bool knockback = false)
        {
            Init();
            if (IsDead || Immune || !(amount > 0f) || invulnerableTimer > 0f) return false;
            Current = Mathf.Max(0f, Current - amount);
            invulnerableTimer = config != null ? config.hitInvulnerableSeconds : 0f;
            if (Current <= 0f) IsDead = true;
            Damaged?.Invoke(amount, sourcePosition, knockback, Current);
            if (IsDead) Died?.Invoke();
            return true;
        }

        /// <summary>Full health again (leash heal, encounter reset). Does nothing to a dead enemy: dead stays dead.</summary>
        public void RestoreFull()
        {
            Init();
            if (IsDead) return;
            Current = Max;
        }

        void OnDestroy() { Damaged = null; Died = null; }
    }
}
