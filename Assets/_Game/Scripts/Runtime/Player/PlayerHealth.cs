using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam
{
    /// <summary>
    /// JAM-051: the Canopy Scout's health, directional hit reactions, death and respawn. Lives on Player.prefab next to PlayerController.
    /// Other systems (enemies) call <see cref="TakeDamage"/> through <see cref="IDamageable"/>.
    ///
    /// Reaction chosen per hit (<see cref="HitReaction"/>), by what the player is doing:
    ///  - Normal mode, standing (speed under standingSpeedMax) and grounded: LightBase, whole-body hit on the base layer, legs held for lightStunSeconds.
    ///  - Normal mode, moving or airborne: LightUpper, the hit plays on the UpperBody mask layer, the legs keep running and falling.
    ///  - Heavy (damage at or above heavyThreshold, or knockback requested), Normal mode and grounded: faces the attacker, then the HitHeavy clip's root motion throws
    ///    her back; movement is locked for heavyLockSeconds (control mode Staggered).
    ///  - Hanging, climbing, rope swing, wall run: a light hit costs health and plays the grunt only (no reaction, the module keeps running). A heavy hit lets go
    ///    (a Teleport-in-place clears every module exactly like a restart does) and plays the upper-body reaction while she falls.
    ///  - Rolling, vaulting, staggered: damage and grunt only.
    /// A melee swing is cancelled by any reaction (lightHitCancelsMelee) and a turn-in-place by the hit stun. The reaction never lets a hit reset a module halfway except for the
    /// heavy hit above and death.
    ///
    /// Death: input and every module are cancelled, the capsule shrinks to the floor, DeathBackward (attacker in the front half) or DeathForward plays with its root motion,
    /// then after respawnDelay the player is teleported to the respawn point with full health. Respawn point: SetCheckpoint, else the respawnPoint field,
    /// else a scene object named "PlayerSpawn", else where the player started. An outside Teleport (RopeRespawnVolume, a kill volume) while dead also completes the respawn there.
    /// Per-run state lives here; tunables are serialized fields. No statics. Events: Damaged, Died, Respawned, HealthChanged.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerHealth : MonoBehaviour, IDamageable
    {
        [Header("Health")]
        [SerializeField, Min(1f)] float maxHealth = 100f;
        [Tooltip("Seconds after an accepted hit during which further hits are ignored.")]
        [SerializeField, Min(0f)] float invulnerableAfterHit = 0.4f;
        [Tooltip("A hit of at least this much damage (or any hit with knockback) plays the heavy reaction.")]
        [SerializeField, Min(0f)] float heavyThreshold = 30f;

        [Header("Passive regeneration (JAM-089)")]
        [Tooltip("Master switch. Off = health only comes back from Heal, a respawn or a checkpoint restart.")]
        [SerializeField] bool regenEnabled = true;
        [Tooltip("Seconds without an accepted hit before health starts to come back.")]
        [SerializeField, Min(0f)] float regenDelay = 5f;
        [Tooltip("Health per second while regenerating (8 = 100 in about 12.5 s). Applied in steps of 0.1 s so the HUD updates 10 times a second.")]
        [SerializeField, Min(0f)] float regenPerSecond = 8f;

        [Header("Reactions")]
        [Tooltip("Light hit: seconds jump, turn and melee are held (the clips are interruptible from frame 8, 0.27 s).")]
        [SerializeField, Min(0f)] float lightStunSeconds = 0.27f;
        [Tooltip("Heavy hit: seconds movement is locked (HitHeavy root motion; movement is interruptible after 0.90 s).")]
        [SerializeField, Min(0.1f)] float heavyLockSeconds = 0.9f;
        [Tooltip("Below this horizontal speed (m/s) a grounded hit counts as standing (base layer, legs held). At or above it the hit plays on the upper body only.")]
        [SerializeField, Min(0f)] float standingSpeedMax = 0.5f;
        [SerializeField] bool lightHitCancelsMelee = true;
        [Tooltip("A heavy hit first turns her to face the attacker, so the knockback goes away from it.")]
        [SerializeField] bool faceAttackerOnHeavy = true;

        [Header("Death and respawn")]
        [Tooltip("Seconds from the fatal hit to the respawn (the death clips settle at 1.5 to 1.7 s).")]
        [SerializeField, Min(0.5f)] float respawnDelay = 2.5f;
        [Tooltip("Seconds of invulnerability after a respawn.")]
        [SerializeField, Min(0f)] float respawnInvulnerable = 1.5f;
        [Tooltip("Optional. Used when no checkpoint was set. Empty: the scene object named PlayerSpawn, else the start position.")]
        [SerializeField] Transform respawnPoint;

        [Header("Voice")]
        [Tooltip("Chance of a fight bark about barkDelay seconds after a surviving light hit (PlayerAudio has its own 4 s cooldown).")]
        [SerializeField, Range(0f, 1f)] float barkChance = 0.2f;
        [SerializeField, Min(0f)] float barkDelay = 0.9f;

        [Header("Kill plane (off by default)")]
        [SerializeField] bool killBelowYEnabled;
        [Tooltip("Falling below this world height respawns the player at once (no death clip). Prefer a trigger volume that calls Teleport.")]
        [SerializeField] float killBelowY = -60f;

        [Header("Debug")]
        [Tooltip("Editor only. Alt + 1 front, 2 back, 3 left, 4 right, 5 heavy, 6 kill, 7 respawn, 8 full heal. Off by default.")]
        [SerializeField] bool debugKeys;
        [SerializeField, Min(1f)] float debugDamage = 20f;
        [Tooltip("Log one line per reaction, with the distance the root motion actually moved (to calibrate the 1.2 m knockback and the death travel).")]
        [SerializeField] bool logReactions = true;

        // ---- Read-only state ------------------------------------------------------------------
        public float Current { get; private set; }
        public float Max => maxHealth;
        public float Normalized => maxHealth > 0f ? Mathf.Clamp01(Current / maxHealth) : 0f;
        public bool IsDead { get; private set; }
        public bool IsInvulnerable => invulnerableTimer > 0f;
        /// <summary>True while the player lies dead: the death clip is the body's only animation.</summary>
        public bool DeathBackward { get; private set; }
        public HitDirection LastDirection { get; private set; }
        public HitReaction LastReaction { get; private set; }
        public float HeavyThreshold => heavyThreshold;

        /// <summary>An accepted, non-fatal hit. Raised after the reaction state is set up (the animator driver listens).</summary>
        public event Action<DamageInfo> Damaged;
        /// <summary>The fatal hit (Reaction == Death).</summary>
        public event Action<DamageInfo> Died;
        /// <summary>The player stands again at the respawn point with full health.</summary>
        public event Action Respawned;
        public event Action<float, float> HealthChanged;

        PlayerController controller;
        PlayerAudio audioOut;
        PlayerMelee melee;

        const float RegenStep = 0.1f;
        float sinceDamage;
        float regenAccum;

        float invulnerableTimer;
        float staggerTimer;
        float respawnTimer;
        float barkTimer = -1f;
        float fallSpeed;
        bool internalTeleport;
        bool hasCheckpoint;
        Vector3 checkpointPosition;
        float checkpointYaw;
        Vector3 startPosition;
        float startYaw;
        bool startCaptured;
        Transform spawnObject;
        Vector3 motionStart;
        string motionLabel;

        void OnEnable()
        {
            controller = GetComponent<PlayerController>();
            audioOut = GetComponent<PlayerAudio>();
            melee = GetComponent<PlayerMelee>();
            controller.Teleported += OnTeleported;
            ResetState();
        }

        void Start()
        {
            if (startCaptured) return;
            startPosition = transform.position;
            startYaw = transform.eulerAngles.y;
            startCaptured = true;
        }

        void OnDisable()
        {
            if (controller != null)
            {
                controller.Teleported -= OnTeleported;
                controller.SetCapsuleCollapsed(false);
            }
            ResetState();
        }

        void OnDestroy()
        {
            Damaged = null; Died = null; Respawned = null; HealthChanged = null;
        }

        void ResetState()
        {
            Current = maxHealth;
            IsDead = false;
            DeathBackward = false;
            invulnerableTimer = staggerTimer = respawnTimer = 0f;
            sinceDamage = regenAccum = 0f;
            barkTimer = -1f;
            fallSpeed = 0f;
            LastReaction = HitReaction.None;
        }

        // ---- Public API -------------------------------------------------------------------------

        /// <inheritdoc/>
        public bool TakeDamage(float amount, Vector3 sourcePosition, bool knockback = false)
        {
            if (!isActiveAndEnabled || controller == null || !controller.isActiveAndEnabled) return false;
            if (IsDead || !(amount > 0f) || invulnerableTimer > 0f) return false;

            HitDirection dir = DirectionTo(sourcePosition, out float angle, out Vector3 flat);
            bool heavy = knockback || amount >= heavyThreshold;
            Current = Mathf.Max(0f, Current - amount);
            MarkDamaged();
            invulnerableTimer = invulnerableAfterHit;
            HealthChanged?.Invoke(Current, maxHealth);

            if (Current <= 0f)
            {
                Die(amount, sourcePosition, knockback, heavy, dir, angle);
                return true;
            }

            HitReaction reaction = ChooseReaction(heavy);
            StartReaction(reaction, flat);
            LastDirection = dir;
            LastReaction = reaction;

            if (audioOut != null)
            {
                float severity = Mathf.Clamp01(amount / (2f * Mathf.Max(1f, heavyThreshold)));
                if (heavy) severity = Mathf.Max(severity, 0.5f);
                audioOut.PlayHurt(severity);
            }
            if (!heavy && barkChance > 0f && UnityEngine.Random.value < barkChance) barkTimer = barkDelay;

            if (logReactions) Debug.Log($"[PlayerHealth] hit {amount:F0} from {dir} ({angle:F0} deg) -> {reaction}, health {Current:F0}/{maxHealth:F0}", this);
            Damaged?.Invoke(new DamageInfo(amount, sourcePosition, knockback, heavy, dir, angle, reaction, Current));
            return true;
        }

        public void Heal(float amount)
        {
            if (IsDead || !(amount > 0f)) return;
            float before = Current;
            Current = Mathf.Min(maxHealth, Current + amount);
            if (Current != before) HealthChanged?.Invoke(Current, maxHealth);
        }

        /// <summary>Kills the player now; the attacker is taken to be in front of her (she falls backward).</summary>
        public void Kill() => Kill(transform.position + transform.forward * 2f);

        public void Kill(Vector3 sourcePosition)
        {
            if (!isActiveAndEnabled || controller == null || IsDead) return;
            HitDirection dir = DirectionTo(sourcePosition, out float angle, out _);
            Current = 0f;
            HealthChanged?.Invoke(Current, maxHealth);
            Die(maxHealth, sourcePosition, false, true, dir, angle);
        }

        /// <summary>
        /// Puts the player back at the respawn point with full health, now (also usable while alive: kill plane, debug). The death clip returns to Idle.
        /// </summary>
        public void Respawn()
        {
            if (!isActiveAndEnabled || controller == null) return;
            ResolveRespawnPose(out Vector3 position, out float yaw);
            internalTeleport = true;
            controller.Teleport(position, yaw);
            internalTeleport = false;
            FinishRespawn();
        }

        /// <summary>
        /// JAM-059: sends the player to the active respawn point (last checkpoint, else the scene's PlayerSpawn) without the death sequence: water, gap falls.
        /// Every module is cleared by the Teleport. A dead player completes the normal respawn instead. Health is restored only when <paramref name="restoreHealth"/>.
        /// </summary>
        public void RespawnAtCheckpoint(bool restoreHealth = false)
        {
            if (!isActiveAndEnabled || controller == null) return;
            if (IsDead) { Respawn(); return; }
            ResolveRespawnPose(out Vector3 position, out float yaw);
            internalTeleport = true;
            controller.Teleport(position, yaw);
            internalTeleport = false;
            staggerTimer = 0f;
            fallSpeed = 0f;
            invulnerableTimer = Mathf.Max(invulnerableTimer, 0.5f);
            if (restoreHealth && Current < maxHealth) { Current = maxHealth; HealthChanged?.Invoke(Current, maxHealth); }
        }

        /// <summary>True when a checkpoint has been set since the last <see cref="ClearCheckpoint"/>.</summary>
        public bool HasCheckpoint => hasCheckpoint;
        public Vector3 CheckpointPosition => checkpointPosition;

        /// <summary>Remembers where the next respawn happens (a checkpoint trigger calls this).</summary>
        public void SetCheckpoint(Vector3 position, float yawDegrees)
        {
            hasCheckpoint = true;
            checkpointPosition = position;
            checkpointYaw = yawDegrees;
        }

        public void ClearCheckpoint() => hasCheckpoint = false;

        // ---- Reaction ---------------------------------------------------------------------------

        HitReaction ChooseReaction(bool heavy)
        {
            switch (controller.Mode)
            {
                case PlayerControlMode.Normal:
                    if (heavy && controller.IsGrounded) return HitReaction.Heavy;
                    if (controller.IsGrounded && controller.Speed < standingSpeedMax && !controller.InCombatStance) return HitReaction.LightBase; // in stance the strafe stays: upper body only
                    return HitReaction.LightUpper;
                case PlayerControlMode.Hanging:
                case PlayerControlMode.Climbing:
                case PlayerControlMode.RopeSwinging:
                case PlayerControlMode.WallRunning:
                    return heavy ? HitReaction.LightUpper : HitReaction.None; // a heavy hit lets go first (StartReaction)
                default:
                    return HitReaction.None; // rolling, vaulting, staggered
            }
        }

        void StartReaction(HitReaction reaction, Vector3 flatToAttacker)
        {
            if (reaction == HitReaction.None) return;

            // A heavy hit during a module (hang, climb, rope, wall run): let go. The Teleport-in-place is the same clean cancel a restart uses.
            if (controller.Mode != PlayerControlMode.Normal) TeleportInPlace();

            if (lightHitCancelsMelee || reaction == HitReaction.Heavy) { if (melee != null) melee.ResetCombo(); }

            switch (reaction)
            {
                case HitReaction.LightBase:
                    controller.BeginHitStun(lightStunSeconds, true);
                    break;
                case HitReaction.LightUpper:
                    controller.BeginHitStun(lightStunSeconds, false);
                    break;
                case HitReaction.Heavy:
                    if (faceAttackerOnHeavy) controller.FaceDirection(flatToAttacker);
                    if (controller.BeginExternalControl(PlayerControlMode.Staggered))
                    {
                        controller.RootMotionScale = Vector3.one;
                        staggerTimer = heavyLockSeconds;
                        fallSpeed = 0f;
                        motionStart = transform.position;
                        motionLabel = "HitHeavy";
                    }
                    break;
            }
        }

        void Die(float amount, Vector3 sourcePosition, bool knockback, bool heavy, HitDirection dir, float angle)
        {
            if (controller.Mode != PlayerControlMode.Normal) TeleportInPlace(); // cancels the rope, ledge, wall run, roll, vault or stagger cleanly
            if (melee != null) melee.ResetCombo();
            controller.ClearHitStun();

            IsDead = true;
            DeathBackward = Mathf.Abs(angle) < 90f; // attacked from the front half: she falls backward
            LastDirection = dir;
            LastReaction = HitReaction.Death;
            respawnTimer = respawnDelay;
            staggerTimer = 0f;
            barkTimer = -1f;
            fallSpeed = 0f;
            invulnerableTimer = respawnDelay + respawnInvulnerable;

            controller.BeginExternalControl(PlayerControlMode.Dead);
            controller.RootMotionScale = Vector3.one;
            controller.SetCapsuleCollapsed(true);
            motionStart = transform.position;
            motionLabel = DeathBackward ? "DeathBackward" : "DeathForward";

            if (audioOut != null) audioOut.PlayDeath();
            if (logReactions) Debug.Log($"[PlayerHealth] died ({dir}, {angle:F0} deg) -> {motionLabel}, respawn in {respawnDelay:F1} s", this);
            Died?.Invoke(new DamageInfo(amount, sourcePosition, knockback, heavy, dir, angle, HitReaction.Death, 0f));
        }

        void TeleportInPlace()
        {
            internalTeleport = true;
            controller.Teleport(transform.position, transform.eulerAngles.y);
            internalTeleport = false;
        }

        void FinishRespawn()
        {
            controller.SetCapsuleCollapsed(false);
            IsDead = false;
            DeathBackward = false;
            Current = maxHealth;
            staggerTimer = respawnTimer = 0f;
            barkTimer = -1f;
            fallSpeed = 0f;
            invulnerableTimer = respawnInvulnerable;
            LastReaction = HitReaction.None;
            HealthChanged?.Invoke(Current, maxHealth);
            Respawned?.Invoke();
            if (audioOut != null) audioOut.PlayRespawn();
            if (logReactions) Debug.Log("[PlayerHealth] respawned", this);
        }

        // An outside Teleport (RopeRespawnVolume, a kill volume, a scene restart): any reaction in progress ends; a dead player stands again where she was sent.
        void OnTeleported(Vector3 delta)
        {
            if (internalTeleport) return;
            staggerTimer = 0f;
            if (IsDead) FinishRespawn();
        }

        void ResolveRespawnPose(out Vector3 position, out float yaw)
        {
            if (hasCheckpoint) { position = checkpointPosition; yaw = checkpointYaw; return; }
            if (respawnPoint != null) { position = respawnPoint.position; yaw = respawnPoint.eulerAngles.y; return; }
            if (spawnObject == null)
            {
                GameObject found = GameObject.Find("PlayerSpawn");
                if (found != null) spawnObject = found.transform;
            }
            if (spawnObject != null) { position = spawnObject.position; yaw = spawnObject.eulerAngles.y; return; }
            position = startCaptured ? startPosition : transform.position;
            yaw = startCaptured ? startYaw : transform.eulerAngles.y;
        }

        HitDirection DirectionTo(Vector3 sourcePosition, out float angle, out Vector3 flatToAttacker)
        {
            flatToAttacker = sourcePosition - transform.position;
            flatToAttacker.y = 0f;
            angle = 0f;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (flatToAttacker.sqrMagnitude < 1e-4f || fwd.sqrMagnitude < 1e-4f) return HitDirection.Front;
            angle = Vector3.SignedAngle(fwd, flatToAttacker, Vector3.up);
            float a = Mathf.Abs(angle);
            if (a <= 45f) return HitDirection.Front;
            if (a >= 135f) return HitDirection.Back;
            return angle > 0f ? HitDirection.Right : HitDirection.Left;
        }

        // ---- Passive regeneration (JAM-089) -------------------------------------------------------

        /// <summary>An accepted hit (or a kill): the regeneration delay starts again.</summary>
        void MarkDamaged() { sinceDamage = 0f; regenAccum = 0f; }

        /// <summary>
        /// Advances passive regeneration by <paramref name="dt"/> seconds (Update calls it). Nothing happens while dead, at full health or with
        /// <c>regenEnabled</c> off. After <c>regenDelay</c> seconds without a hit, health rises by <c>regenPerSecond</c>, applied every 0.1 s, never above max,
        /// and <see cref="HealthChanged"/> is raised once per step (no per-frame event). Allocation free.
        /// </summary>
        public void TickRegen(float dt)
        {
            if (!regenEnabled || IsDead || Current >= maxHealth) { regenAccum = 0f; return; }
            sinceDamage += dt;
            if (sinceDamage < regenDelay) return;
            regenAccum += dt;
            if (regenAccum < RegenStep) return;
            Current = Mathf.Min(maxHealth, Current + regenPerSecond * regenAccum);
            regenAccum = 0f;
            HealthChanged?.Invoke(Current, maxHealth);
        }

        // ---- Per frame --------------------------------------------------------------------------

        void Update()
        {
            float dt = Time.deltaTime;
            if (invulnerableTimer > 0f) invulnerableTimer -= dt;
            TickRegen(dt);

            if (barkTimer >= 0f)
            {
                barkTimer -= dt;
                if (barkTimer < 0f)
                {
                    barkTimer = -1f;
                    if (!IsDead && audioOut != null) audioOut.PlayBark();
                }
            }

            if (controller != null && controller.isActiveAndEnabled)
            {
                if (IsDead)
                {
                    GlueToGround(dt);
                    respawnTimer -= dt;
                    if (respawnTimer <= 0f)
                    {
                        if (logReactions) LogMotion();
                        Respawn();
                    }
                }
                else if (controller.IsStaggered)
                {
                    GlueToGround(dt);
                    staggerTimer -= dt;
                    if (staggerTimer <= 0f)
                    {
                        if (logReactions) LogMotion();
                        controller.EndExternalControl(true, Vector3.zero);
                    }
                }
                else if (killBelowYEnabled && transform.position.y < killBelowY) Respawn();
            }

#if UNITY_EDITOR
            if (debugKeys) PollDebugKeys();
#endif
        }

        // The root motion carries the body sideways; gravity and ground contact are ours (PlayerController.Update does not run in these modes).
        void GlueToGround(float dt)
        {
            CollisionFlags flags = controller.ExternalMove(Vector3.down * Mathf.Max(0.02f, fallSpeed * dt));
            if ((flags & CollisionFlags.Below) != 0) fallSpeed = 0f;
            else fallSpeed = Mathf.Min(fallSpeed + 25f * dt, 30f);
        }

        void LogMotion()
        {
            float moved = Vector3.ProjectOnPlane(transform.position - motionStart, Vector3.up).magnitude;
            Debug.Log($"[PlayerHealth] {motionLabel} root motion moved {moved:F2} m (authored: HitHeavy 1.2 m back, DeathForward 0.48 m, DeathBackward 0.73 m; the model is {controller.CharacterScale:F1}x)", this);
        }

#if UNITY_EDITOR
        void PollDebugKeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || !kb.leftAltKey.isPressed) return;
            if (kb.digit1Key.wasPressedThisFrame) DebugHit(HitDirection.Front, false);
            else if (kb.digit2Key.wasPressedThisFrame) DebugHit(HitDirection.Back, false);
            else if (kb.digit3Key.wasPressedThisFrame) DebugHit(HitDirection.Left, false);
            else if (kb.digit4Key.wasPressedThisFrame) DebugHit(HitDirection.Right, false);
            else if (kb.digit5Key.wasPressedThisFrame) DebugHit(HitDirection.Front, true);
            else if (kb.digit6Key.wasPressedThisFrame) DebugKill();
            else if (kb.digit7Key.wasPressedThisFrame) Respawn();
            else if (kb.digit8Key.wasPressedThisFrame) Heal(maxHealth);
        }
#endif

        // ---- Debug context menu (right-click the component header in Play mode) ---------------------

        Vector3 DebugSource(HitDirection dir)
        {
            Vector3 f = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 r = Vector3.Cross(Vector3.up, f);
            Vector3 offset = dir == HitDirection.Front ? f : dir == HitDirection.Back ? -f : dir == HitDirection.Left ? -r : r;
            return transform.position + offset * 2f;
        }

        void DebugHit(HitDirection dir, bool heavy)
        {
            if (!Application.isPlaying) { Debug.LogWarning("[PlayerHealth] debug hits need Play mode.", this); return; }
            invulnerableTimer = 0f;
            TakeDamage(heavy ? Mathf.Max(debugDamage, heavyThreshold) : debugDamage, DebugSource(dir), heavy);
        }

        void DebugKill()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[PlayerHealth] debug kill needs Play mode.", this); return; }
            Kill(DebugSource(HitDirection.Front));
        }

        [ContextMenu("Debug: Take 20 from front")] void DebugFront() => DebugHit(HitDirection.Front, false);
        [ContextMenu("Debug: Take 20 from back")] void DebugBack() => DebugHit(HitDirection.Back, false);
        [ContextMenu("Debug: Take 20 from left")] void DebugLeft() => DebugHit(HitDirection.Left, false);
        [ContextMenu("Debug: Take 20 from right")] void DebugRight() => DebugHit(HitDirection.Right, false);
        [ContextMenu("Debug: Heavy hit from front")] void DebugHeavyFront() => DebugHit(HitDirection.Front, true);
        [ContextMenu("Debug: Heavy hit from back")] void DebugHeavyBack() => DebugHit(HitDirection.Back, true);
        [ContextMenu("Debug: Kill (attacker in front, falls backward)")] void DebugKillFront() => DebugKill();
        [ContextMenu("Debug: Kill (attacker behind, falls forward)")]
        void DebugKillBack()
        {
            if (Application.isPlaying) Kill(DebugSource(HitDirection.Back));
        }
        [ContextMenu("Debug: Respawn now")] void DebugRespawn() { if (Application.isPlaying) Respawn(); }
        [ContextMenu("Debug: Heal full")] void DebugHeal() { if (Application.isPlaying) Heal(maxHealth); }
    }
}
