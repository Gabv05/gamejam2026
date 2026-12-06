using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam
{
    /// <summary>
    /// Camera-relative third-person movement on a <see cref="CharacterController"/>.
    /// Tunables come from <see cref="PlayerMovementConfig"/>; per-run state lives here.
    /// Everything runs in Update, so the Cinemachine Brain must update in LateUpdate (or Smart Update).
    /// The Visual child stays empty: a skinned model parented there follows the root with no code change.
    /// </summary>
    /// <summary>Who drives the CharacterController this frame.</summary>
    public enum PlayerControlMode { Normal, Hanging, Climbing, Rolling, Vaulting, RopeSwinging, WallRunning, Staggered, Dead }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed partial class PlayerController : MonoBehaviour
    {
        [Header("Config (required)")]
        [SerializeField] PlayerMovementConfig config;

        [Header("Input (actions from InputSystem_Actions, Player map)")]
        [SerializeField] InputActionReference moveAction;
        [SerializeField] InputActionReference jumpAction;
        [SerializeField] InputActionReference sprintAction;
        [Tooltip("Optional. Hold to walk slowly: speed is capped at config.walkModifierSpeed (default about 1.33 m/s).")]
        [SerializeField] InputActionReference walkAction;

        [Header("Scene links")]
        [Tooltip("Optional. Falls back to Camera.main when empty.")]
        [SerializeField] Transform cameraOverride;
        [Tooltip("Empty child where the skinned model and Animator are parented later.")]
        [SerializeField] Transform visual;
        [Tooltip("Empty child the camera follows (about 1.6 m up).")]
        [SerializeField] Transform cameraTarget;

        // ---- Read-only state contract (for animation / UI) ----------------------------------
        /// <summary>Horizontal speed in m/s (actual, after wall contact correction).</summary>
        /// <summary>Speed reported to the animator and UI. Normally the real horizontal speed; PlayerVault overrides it while root motion drives the body.</summary>
        public float Speed => SpeedOverride >= 0f ? SpeedOverride : horizontalVelocity.magnitude;
        /// <summary>Negative means no override.</summary>
        public float SpeedOverride { get; set; } = -1f;
        /// <summary>Speed divided by sprint speed, 0..1.</summary>
        public float NormalizedSpeed => config != null ? Mathf.Clamp01(Speed / config.sprintSpeed) : 0f;
        public bool IsGrounded { get; private set; }
        public bool IsSprinting { get; private set; }
        /// <summary>Up is positive. Zero while grounded.</summary>
        public float VerticalVelocity => IsGrounded ? 0f : verticalVelocity;
        public Vector3 HorizontalVelocity => horizontalVelocity;
        public Transform Visual => visual;
        /// <summary>
        /// JAM-043: uniform size of the character relative to the 1.0 it was authored at (the Visual child's world scale, 1.3 now).
        /// Metre tunables on the prefab are stored already multiplied by this; the few values computed in code (animator speed,
        /// wall-run probe heights, assist probe origin) read it here so there is one source of truth.
        /// </summary>
        public float CharacterScale => visual != null ? Mathf.Max(0.01f, visual.lossyScale.y) : 1f;

        /// <summary>Normal = this component moves the player; otherwise a module (ledge climb, roll) owns movement.</summary>
        public PlayerControlMode Mode { get; private set; }
        public bool IsHanging => Mode == PlayerControlMode.Hanging;
        public bool IsClimbing => Mode == PlayerControlMode.Climbing;
        public bool IsRolling => Mode == PlayerControlMode.Rolling;
        public bool IsVaulting => Mode == PlayerControlMode.Vaulting;
        public bool IsRopeSwinging => Mode == PlayerControlMode.RopeSwinging;
        public bool IsWallRunning => Mode == PlayerControlMode.WallRunning;
        /// <summary>True while a rope release keeps its horizontal speed in the air (no braking toward zero); steering can bend it but not raise it. Cleared on touchdown and by any external mode.</summary>
        public bool AirMomentumKept => airMomentumKept;
        /// <summary>Length of the Vault clip in seconds, reported by the animator driver (0 when unknown).</summary>
        public float VaultClipLength { get; set; }
        /// <summary>Speed the animation (and root motion) of the vault runs at, set by PlayerVault. Read by the driver.</summary>
        public float VaultAnimSpeed { get; set; } = 1f;
        /// <summary>-1 (left) to +1 (right) shimmy input while hanging, set by PlayerLedgeClimb. Read by the driver.</summary>
        public float ShimmyInput { get; set; }
        public bool WalkModifierHeld => walkAction != null && walkAction.action != null && walkAction.action.IsPressed();
        /// <summary>True while a module drives the controller (hang, climb or roll).</summary>
        public bool IsExternallyControlled => Mode != PlayerControlMode.Normal;
        /// <summary>Horizontal speed at the moment the feet last left the ground (jump or walk-off).</summary>
        public float TakeoffSpeed { get; private set; }
        /// <summary>True when the last take-off was fast enough for the leap clips (config.leapMinSpeed).</summary>
        public bool IsLeapTakeoff => config != null && TakeoffSpeed >= config.leapMinSpeed;
        /// <summary>Soles height the last time the player stood on something. Ledge bands are measured above this, not above the rising feet.</summary>
        public float LastGroundedY { get; private set; }
        /// <summary>Impact speed of the last landing (m/s, positive).</summary>
        public float LastImpactSpeed { get; private set; }
        public PlayerMovementConfig Config => config;
        public InputAction MoveInput => moveAction != null ? moveAction.action : null;
        public InputAction SprintInput => sprintAction != null ? sprintAction.action : null;
        public InputAction JumpInput => jumpAction != null ? jumpAction.action : null;

        // Set by PlayerAnimatorDriver: whether the controller has a root-motion clip for the module.
        public float ClimbClipLength { get; set; }
        public float RollClipLength { get; set; }
        /// <summary>Playback speed of the Roll state (1 = authored). Set by PlayerRoll, read by the animator driver.</summary>
        public float RollAnimSpeed { get; set; } = 1f;
        /// <summary>World direction the roll travels (flat, unit). Zero when no roll is active. Root motion is redirected along it.</summary>
        public Vector3 RollDirection { get; set; }
        /// <summary>Horizontal metres the last root-motion step asked for and actually moved (wall detection for roll).</summary>
        public float LastRootMotionRequested { get; private set; }
        public float LastRootMotionMoved { get; private set; }
        /// <summary>Top-speed multiplier (1 = none). Set every frame by PlayerMelee while a ground swing is active (JAM-033); reset to 1 on teleport/enable/disable.</summary>
        public float MoveSpeedMultiplier { get; set; } = 1f;
        /// <summary>Seconds left before a jump is allowed again after the last touchdown.</summary>
        public float JumpCooldownRemaining => Mathf.Max(0f, jumpCooldownTimer);
        /// <summary>Root motion actually applied this session (world metres), for modules to read progress.</summary>
        public Vector3 RootMotionApplied { get; private set; }
        public bool RootMotionReceived { get; private set; }
        /// <summary>Per-axis scale a module applies to Animator.deltaPosition (corrects the clip's centre-of-mass delta to the authored displacement).</summary>
        public Vector3 RootMotionScale { get; set; } = Vector3.one;
        public Transform CameraTarget => cameraTarget;

        /// <summary>Raised on the frame a jump starts.</summary>
        public event Action Jumped;
        /// <summary>Raised on touchdown after a real airborne period; argument is impact speed in m/s (positive).</summary>
        public event Action<float> Landed;
        /// <summary>Raised by <see cref="Teleport"/> with the world-space position delta.</summary>
        public event Action<Vector3> Teleported;
        /// <summary>Ledge grabbed; argument is the ledge top position.</summary>
        public event Action<Vector3> GrabbedLedge;
        /// <summary>Pull-up animation/motion started.</summary>
        public event Action ClimbStarted;
        /// <summary>Pull-up finished and the player stands on the ledge top.</summary>
        public event Action ClimbedUp;
        /// <summary>Player released the ledge and drops.</summary>
        public event Action LetGo;
        /// <summary>Roll started; argument is the impact speed that triggered it.</summary>
        public event Action<float> RollStarted;
        public event Action RollEnded;
        public event Action VaultStarted;
        public event Action VaultEnded;
        /// <summary>Raised when a module launches the player in mid-air (ledge assist hop). Animator plays the jump pose.</summary>
        public event Action AirBoosted;
        internal void RaiseGrabbedLedge(Vector3 top) => GrabbedLedge?.Invoke(top);
        internal void RaiseClimbStarted() => ClimbStarted?.Invoke();
        internal void RaiseClimbedUp() => ClimbedUp?.Invoke();
        internal void RaiseLetGo() => LetGo?.Invoke();
        internal void RaiseRollStarted(float impact) => RollStarted?.Invoke(impact);
        internal void RaiseRollEnded() => RollEnded?.Invoke();
        internal void RaiseVaultStarted() => VaultStarted?.Invoke();
        internal void RaiseVaultEnded() => VaultEnded?.Invoke();

        CharacterController controller;
        Transform cachedCamera;
        readonly RaycastHit[] probeHits = new RaycastHit[6];

        Vector3 horizontalVelocity;
        float verticalVelocity;
        Vector3 groundNormal = Vector3.up;
        bool onSteepSlope;
        bool wasGrounded;
        float airTime;
        float coyoteTimer;
        float steepTimer;
        float assistHoldTimer;
        Vector3 assistVelocity;
        float groundLossTimer;
        float rimTimer;          // seconds the capsule has only touched a ledge rim (no ground under its centre)
        bool graceActive;        // grounded flag is being held by hysteresis with no real contact: gravity still applies
        bool centreSupported;    // real ground under the capsule centre (narrow probe), not just a rim
        float wedgeTimer;        // seconds the capsule has been falling but not moving (wedged on a corner)
        Vector3 lastContactNormal; int lastContactFrame; // latest supporting contact reported by the CharacterController
        Vector3 rimDirection;    // flat direction from the touched rim toward the capsule: the way off the edge
        float baseStepOffset;
        float jumpBufferTimer;
        float jumpCooldownTimer;
        float coastDeceleration; // > 0 right after a roll: the exit speed bleeds off at this rate while there is no input
        bool jumpCutApplied;
        bool airMomentumKept;     // rope release: keep the horizontal speed in the air
        float airMomentumSpeed;   // the speed steering may not exceed while airMomentumKept
        bool ready;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
        }

        void OnEnable()
        {
            if (controller == null) controller = GetComponent<CharacterController>();
            ready = Validate();
            if (!ready)
            {
                enabled = false;
                return;
            }

            controller.slopeLimit = config.slopeLimit;
            controller.stepOffset = Mathf.Min(config.stepOffset, controller.height - 2f * controller.radius + 0.001f);
            baseStepOffset = controller.stepOffset;

            ApplyVisualOffset(true);
            moveAction.action.Enable();
            jumpAction.action.Enable();
            EnableAim();
            if (sprintAction != null) sprintAction.action.Enable();
            if (walkAction != null && walkAction.action != null) walkAction.action.Enable();
            ResetRuntimeState();
        }

        // The controller floats skinWidth above the ground; lower the model by that much (runtime only, the prefab is untouched).
        bool visualOffsetApplied;
        Vector3 visualBaseLocal;
        void ApplyVisualOffset(bool apply)
        {
            if (visual == null || controller == null) return;
            if (apply && !visualOffsetApplied)
            {
                visualBaseLocal = visual.localPosition;
                visual.localPosition = visualBaseLocal + Vector3.down * (controller.skinWidth * config.visualSkinCompensation);
                visualOffsetApplied = true;
            }
            else if (!apply && visualOffsetApplied)
            {
                visual.localPosition = visualBaseLocal;
                visualOffsetApplied = false;
            }
        }

        void OnDisable()
        {
            ApplyVisualOffset(false);
            EndTurn(true);
            DisableAim();
            if (moveAction != null && moveAction.action != null) moveAction.action.Disable();
            if (jumpAction != null && jumpAction.action != null) jumpAction.action.Disable();
            if (sprintAction != null && sprintAction.action != null) sprintAction.action.Disable();
            if (walkAction != null && walkAction.action != null) walkAction.action.Disable();
            ResetRuntimeState();
        }

        void OnDestroy()
        {
            // Idempotent: OnDisable may already have run. Events are owned by subscribers; drop ours.
            Jumped = null;
            Landed = null;
            Teleported = null;
            GrabbedLedge = null;
            ClimbStarted = null;
            ClimbedUp = null;
            LetGo = null;
            RollStarted = null;
            RollEnded = null;
            AirBoosted = null;
        }

        bool Validate()
        {
            if (config == null)
            {
                Debug.LogError($"{nameof(PlayerController)} on '{name}' has no {nameof(PlayerMovementConfig)} assigned.", this);
                return false;
            }
            if (moveAction == null || jumpAction == null)
            {
                Debug.LogError($"{nameof(PlayerController)} on '{name}' needs Move and Jump input action references.", this);
                return false;
            }
            return true;
        }

        void ResetRuntimeState()
        {
            hitStunTimer = 0f; hitStunHoldsMovement = false;
            ResetStance();
            turnPhase = 0; turnClip = 0; pendingTimer = 0f; turnApplied = 0f;
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            groundNormal = Vector3.up;
            onSteepSlope = false;
            groundLossTimer = 0f;
            rimTimer = 0f;
            wedgeTimer = 0f;
            graceActive = false;
            centreSupported = false;
            assistHoldTimer = 0f;
            IsGrounded = false;
            IsSprinting = false;
            wasGrounded = false;
            airTime = 0f;
            coyoteTimer = 0f;
            jumpBufferTimer = 0f;
            jumpCooldownTimer = 0f;
            coastDeceleration = 0f;
            jumpCutApplied = false;
            airMomentumKept = false;
            Mode = PlayerControlMode.Normal;
            RootMotionScale = Vector3.one;
            RollAnimSpeed = 1f;
            RollDirection = Vector3.zero;
            LastRootMotionRequested = 0f;
            LastRootMotionMoved = 0f;
            SpeedOverride = -1f;
            MoveSpeedMultiplier = 1f;
            TakeoffSpeed = 0f;
            RootMotionApplied = Vector3.zero;
            RootMotionReceived = false;
            LastGroundedY = transform.position.y;
        }

        // ---- External control (ledge climb, roll) ---------------------------------------------

        /// <summary>A module takes over movement. Returns false when another mode is already active or the player is disabled.</summary>
        public bool BeginExternalControl(PlayerControlMode mode)
        {
            if (!ready || mode == PlayerControlMode.Normal || Mode != PlayerControlMode.Normal) return false;
            Mode = mode;
            airMomentumKept = false;
            assistHoldTimer = 0f;
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            IsSprinting = false;
            IsGrounded = mode == PlayerControlMode.Rolling || mode == PlayerControlMode.Vaulting || mode == PlayerControlMode.Staggered || mode == PlayerControlMode.Dead;
            wasGrounded = IsGrounded;
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            RootMotionApplied = Vector3.zero;
            RootMotionReceived = false;
            LastRootMotionRequested = 0f;
            LastRootMotionMoved = 0f;
            return true;
        }

        /// <summary>
        /// Mid-air launch for the ledge assist hop. Sets the vertical speed exactly (no jump cut) and, for holdSeconds,
        /// keeps the given horizontal velocity so wall contact cannot cancel it. Only valid in Normal mode.
        /// keepMomentum (rope release): afterwards the horizontal speed is not braked toward zero in the air; steering input bends it but cannot raise it.
        /// </summary>
        public void ApplyAirImpulse(float upSpeed, Vector3 horizontal, float holdSeconds, bool keepMomentum = false)
        {
            if (!ready || Mode != PlayerControlMode.Normal) return;
            airMomentumKept = keepMomentum;
            airMomentumSpeed = horizontal.magnitude;
            verticalVelocity = upSpeed;
            horizontalVelocity = horizontal;
            assistVelocity = horizontal;
            assistHoldTimer = holdSeconds;
            jumpCutApplied = true;
            IsGrounded = false;
            wasGrounded = false;
            airTime = 0f;
            coyoteTimer = 0f;
            jumpBufferTimer = 0f;
            TakeoffSpeed = horizontal.magnitude;
            AirBoosted?.Invoke();
        }

        /// <summary>
        /// Rope air-grab assist (JAM-065): sets the horizontal air velocity while airborne in Normal mode and holds it against air braking and wall cancel
        /// (call each frame). No jump trigger is raised. Pair with <see cref="EndAirSteer"/>.
        /// </summary>
        public void SteerAir(Vector3 horizontal)
        {
            if (!ready || Mode != PlayerControlMode.Normal || IsGrounded) return;
            airMomentumKept = true;
            airMomentumSpeed = horizontal.magnitude;
            horizontalVelocity = horizontal;
            assistVelocity = horizontal;
            assistHoldTimer = 0.1f;
        }

        /// <summary>Marks the jump cut as already applied: releasing Jump no longer shortens this jump (rope assist).</summary>
        public void HoldJumpArc() => jumpCutApplied = true;

        /// <summary>Ends <see cref="SteerAir"/>: normal air control resumes with the current velocity.</summary>
        public void EndAirSteer()
        {
            if (assistHoldTimer > 0f) assistHoldTimer = 0f;
            airMomentumKept = false;
        }

        /// <summary>Hang to climb handover: change the active external mode without passing through Normal.</summary>
        public bool SwitchExternalMode(PlayerControlMode mode)
        {
            if (Mode == PlayerControlMode.Normal || mode == PlayerControlMode.Normal) return false;
            Mode = mode;
            RootMotionApplied = Vector3.zero;
            RootMotionReceived = false;
            return true;
        }

        /// <summary>Normal movement resumes. Grounded hands back a glued-to-floor state; otherwise the player falls.</summary>
        public void EndExternalControl(bool grounded, Vector3 horizontalExit, float coastDecel = 0f)
        {
            coastDeceleration = grounded ? coastDecel : 0f;
            groundLossTimer = 0f;
            airMomentumKept = false;
            Mode = PlayerControlMode.Normal;
            RootMotionScale = Vector3.one;
            RollAnimSpeed = 1f;
            RollDirection = Vector3.zero;
            SpeedOverride = -1f;
            horizontalVelocity = horizontalExit;
            verticalVelocity = grounded ? -config.groundStickSpeed : 0f;
            IsGrounded = grounded;
            wasGrounded = grounded;
            airTime = grounded ? 0f : config.minAirTimeForLanding; // a later touchdown still raises Landed
            coyoteTimer = 0f;
            jumpBufferTimer = 0f;
            jumpCutApplied = false;
            TakeoffSpeed = grounded ? 0f : horizontalExit.magnitude;
        }

        /// <summary>Collision-safe move for modules. One call per frame per module.</summary>
        public CollisionFlags ExternalMove(Vector3 delta)
        {
            if (controller == null || !controller.enabled) return CollisionFlags.None;
            controller.stepOffset = baseStepOffset; // modules (roll, vault, climb) get the normal step height back
            return controller.Move(delta);
        }

        /// <summary>Instant reposition for modules (hang snap, final reconcile). Does not raise Teleported.</summary>
        public void SnapTo(Vector3 position, Quaternion rotation)
        {
            bool wasEnabled = controller.enabled;
            controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            controller.enabled = wasEnabled;
        }

        /// <summary>Called from PlayerAnimatorDriver.OnAnimatorMove with Animator.deltaPosition. One Move per frame, no deltaTime scaling.</summary>
        public void ApplyRootMotion(Vector3 deltaPosition)
        {
            if (Mode != PlayerControlMode.Climbing && Mode != PlayerControlMode.Rolling && Mode != PlayerControlMode.Vaulting
                && Mode != PlayerControlMode.Staggered && Mode != PlayerControlMode.Dead) return;
            RootMotionReceived = true;
            Vector3 before = transform.position;
            Vector3 delta = Vector3.Scale(deltaPosition, RootMotionScale);
            if (Mode == PlayerControlMode.Rolling)
            {
                if (RollDirection.sqrMagnitude > 0.5f)
                {
                    // The body may still be turning toward the roll direction; travel straight along it with the clip's forward distance.
                    Vector3 planar = new Vector3(delta.x, 0f, delta.z);
                    float sign = Vector3.Dot(planar, transform.forward) >= 0f ? 1f : -1f;
                    Vector3 along = RollDirection * (planar.magnitude * sign);
                    delta.x = along.x; delta.z = along.z;
                }
                if (config != null) delta.y -= config.groundStickSpeed * Time.deltaTime; // stay glued to the floor
            }
            ExternalMove(delta);
            Vector3 moved = transform.position - before;
            RootMotionApplied += moved;
            LastRootMotionRequested = new Vector2(delta.x, delta.z).magnitude;
            LastRootMotionMoved = new Vector2(moved.x, moved.z).magnitude;
        }

        /// <summary>Moves the player instantly (spawn, restart, checkpoint) and clears motion.</summary>
        public void Teleport(Vector3 position, float yawDegrees)
        {
            if (controller == null) controller = GetComponent<CharacterController>();
            Vector3 delta = position - transform.position;
            bool wasEnabled = controller.enabled;
            controller.enabled = false; // otherwise the controller overwrites the new position
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
            controller.enabled = wasEnabled;
            ResetRuntimeState();
            Teleported?.Invoke(delta);
        }

        void Update()
        {
            if (!ready || !controller.enabled) return;
            TickHitStun();
            TickStance(Mathf.Min(Time.deltaTime, config.maxDeltaTime));
            if (jumpCooldownTimer > 0f) jumpCooldownTimer -= Mathf.Min(Time.deltaTime, config.maxDeltaTime); // ticks during roll and hang too
            if (Mode != PlayerControlMode.Normal) { if (turnPhase != 0) EndTurn(true); return; } // hang, climb and roll are driven by their modules
            float dt = Mathf.Min(Time.deltaTime, config.maxDeltaTime);
            if (dt <= 0f) return;

            EvaluateGround(dt);
            if (Mode != PlayerControlMode.Normal) return;
            HandleJump(dt);

            Vector2 input = moveAction.action.ReadValue<Vector2>();
            Vector3 desiredDir = ComputeDesiredDirection(input, out float strength);
            bool hasInput = strength > 0f;
            if (MovementHeld) { desiredDir = Vector3.zero; strength = 0f; hasInput = false; } // JAM-051: a standing hit holds the legs

            // JAM-048: while a turn clip runs the body is held and only the clip's root yaw rotates it (PlayerAnimatorDriver.OnAnimatorMove).
            bool turnHold = UpdateTurnInPlace(dt, desiredDir, hasInput);
            UpdateHorizontal(dt, turnHold ? Vector3.zero : desiredDir, turnHold ? 0f : strength, hasInput && !turnHold);
            if (!turnHold) { if (InCombatStance && !MovementHeld) RotateToCamera(dt); else Rotate(dt, desiredDir, hasInput); } // JAM-051: stance faces the camera
            ApplyVerticalAndMove(dt);
        }

        // ---- Ground ---------------------------------------------------------------------------

        void EvaluateGround(float dt)
        {
            bool probeHit = ProbeGround(out Vector3 normal, out centreSupported);
            bool rawSteep = probeHit && Vector3.Angle(normal, Vector3.up) > config.slopeLimit;
            steepTimer = rawSteep ? steepTimer + dt : 0f;
            onSteepSlope = rawSteep && steepTimer >= config.steepContactDebounce;
            bool contact = (controller.isGrounded || probeHit) && verticalVelocity <= 0.01f;

            // Rim contact: the capsule rests on a ledge edge with nothing under its centre (feet mostly off the ground).
            // Briefly tolerated (stair lips, step edges); after rimGroundGrace it no longer counts as ground, so the player falls off.
            // The rim state latches: once the player is sliding off an edge, a one-frame re-contact with the same corner stays rim,
            // so it cannot flip Grounded on and off while rolling off. Real support under the centre, or a clear fall, ends it.
            if (contact && centreSupported) rimTimer = 0f;
            else if (contact) rimTimer += dt;
            else if (airTime > 0.3f) rimTimer = 0f;
            if (rimTimer > config.rimGroundGrace) contact = false;

            bool grounded = contact && !onSteepSlope;

            // Hysteresis: a brief loss of contact while standing or walking (not rising) does not count as leaving the ground.
            graceActive = false;
            if (grounded) groundLossTimer = 0f;
            else if (wasGrounded && verticalVelocity <= 0.01f && !onSteepSlope && rimTimer <= config.rimGroundGrace && groundLossTimer < config.groundLossGrace)
            {
                groundLossTimer += dt;
                grounded = true;
                graceActive = true; // still counts as grounded, but the fall has started: gravity applies so impact speed is physical
            }
            else groundLossTimer = config.groundLossGrace;

            if (grounded)
            {
                if (contact) LastGroundedY = transform.position.y;
                if (!wasGrounded && airTime >= config.minAirTimeForLanding)
                {
                    LastImpactSpeed = Mathf.Abs(Mathf.Min(verticalVelocity, 0f));
                    // Light landing (normal jump): no cooldown, so jumps chain. Medium: short cooldown. Roll-height: the roll takes over, no cooldown.
                    bool medium = LastImpactSpeed >= config.landImpactSpeedThreshold && LastImpactSpeed < config.rollImpactSpeedThreshold;
                    jumpCooldownTimer = medium ? config.jumpCooldownAfterLand : 0f;
                    jumpBufferTimer = medium ? 0f : jumpBufferTimer; // a press during a medium landing is dropped; otherwise a buffered press chains
                    Landed?.Invoke(LastImpactSpeed);
                }
                airTime = 0f;
                if (contact) airMomentumKept = false;
                // Only real ground under the capsule centre refreshes the jump window: not the grace period, not a rim, not a lip.
                if (contact && centreSupported) coyoteTimer = config.coyoteTime;
                else coyoteTimer -= dt;
                groundNormal = probeHit ? normal : Vector3.up;
                jumpCutApplied = false;
            }
            else
            {
                airTime += dt;
                coyoteTimer -= dt;
                groundNormal = probeHit ? normal : Vector3.up;
            }
            if (!grounded && wasGrounded && Mode == PlayerControlMode.Normal)
                TakeoffSpeed = horizontalVelocity.magnitude; // walked off an edge (a jump overwrites this in HandleJump)
            if (Mode != PlayerControlMode.Normal) return;     // a Landed handler (roll) took over
            IsGrounded = grounded;
            wasGrounded = grounded;
        }

        bool ProbeGround(out Vector3 normal, out bool supported)
        {
            normal = Vector3.up;
            supported = false;
            float radius = controller.radius;
            Vector3 centre = transform.TransformPoint(controller.center);
            Vector3 sphereOrigin = centre + Vector3.down * (controller.height * 0.5f - radius);
            float distance = config.groundProbeDistance + controller.skinWidth;

            int count = Physics.SphereCastNonAlloc(sphereOrigin + Vector3.up * 0.05f, radius * 0.95f, Vector3.down,
                probeHits, distance + 0.05f, config.groundLayers, QueryTriggerInteraction.Ignore);
            bool found = false;
            float nearest = float.MaxValue;
            rimDirection = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = probeHits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
                if (h.distance <= 0f && h.point == Vector3.zero) continue; // started inside geometry
                found = true;
                if (h.distance < nearest)
                {
                    nearest = h.distance;
                    Vector3 away = sphereOrigin - h.point;
                    away.y = 0f;
                    rimDirection = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.zero;
                }
            }
            if (!found)
            {
                // Only the CharacterController itself reports contact (a corner under the capsule rim): push away along that contact.
                if (controller.isGrounded && Time.frameCount - lastContactFrame <= 2)
                {
                    Vector3 flat = new Vector3(lastContactNormal.x, 0f, lastContactNormal.z);
                    rimDirection = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.zero;
                }
                return false;
            }

            // Real support: a narrow sphere under the capsule centre reaching the same depth as the wide probe. A ledge rim
            // (centre beyond the edge, only the capsule's rounded bottom touching) hits the wide probe but not this one.
            float s = Mathf.Clamp(config.groundSupportRadius, 0.05f, radius);
            float castLength = 0.05f + radius + distance - s;
            int n = Physics.SphereCastNonAlloc(sphereOrigin + Vector3.up * 0.05f, s, Vector3.down,
                probeHits, castLength, config.groundLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = probeHits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
                if (h.distance <= 0f && h.point == Vector3.zero) continue;
                supported = true;
                break;
            }

            // The surface normal comes from a ray down the axis. Without one (rim contact) the ground counts as flat: a sphere
            // grazing a block corner reports a steeply tilted normal that would tip the velocity upward or flag a false slope.
            if (Physics.Raycast(sphereOrigin + Vector3.up * 0.05f, Vector3.down, out RaycastHit ray,
                    radius + distance + 0.05f, config.groundLayers, QueryTriggerInteraction.Ignore)
                && !ray.collider.transform.IsChildOf(transform))
                normal = ray.normal;
            return true;
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y <= 0.01f || hit.moveDirection.y >= -0.0001f) return; // only contacts that hold the capsule up
            lastContactNormal = hit.normal;
            lastContactFrame = Time.frameCount;
        }

        /// <summary>
        /// The CharacterController step-up lifts the capsule over a block corner (up to stepOffset, in one frame) when its rounded bottom
        /// grazes a taller obstacle. A step is only allowed when nothing above step height blocks the way.
        /// </summary>
        bool StepAllowed(Vector3 planar, float dt)
        {
            float speed = planar.magnitude;
            if (speed < 0.05f || baseStepOffset <= 0.001f) return true;
            float r = controller.radius + controller.skinWidth; // the CharacterController reacts to contacts within its skin
            Vector3 feet = transform.position + controller.center - Vector3.up * (controller.height * 0.5f);
            Vector3 p1 = feet + Vector3.up * (baseStepOffset + controller.radius);          // bottom sphere centre, raised to step height
            Vector3 p2 = feet + Vector3.up * (controller.height - controller.radius);       // top sphere centre
            float reach = speed * dt + controller.skinWidth + 0.1f;
            int n = Physics.CapsuleCastNonAlloc(p1, p2, r, planar / speed, probeHits, reach, config.groundLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = probeHits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
                return false; // something taller than the step height is ahead (initial overlap counts too)
            }
            return true;
        }

        // ---- Jump -----------------------------------------------------------------------------

        void HandleJump(float dt)
        {
            if (hitStunTimer > 0f) { jumpBufferTimer = 0f; return; } // JAM-051: no jump while a hit reaction plays
            // Only a fresh press (the frame the button goes down) counts. A held button never re-fires, and a press during
            // the post-landing cooldown is dropped, not buffered.
            if (jumpAction.action.WasPressedThisFrame())
                jumpBufferTimer = jumpCooldownTimer > 0f ? 0f : config.jumpBufferTime;
            else jumpBufferTimer -= dt;

            if (jumpBufferTimer > 0f && coyoteTimer > 0f && jumpCooldownTimer <= 0f)
            {
                verticalVelocity = config.JumpVelocity;
                jumpBufferTimer = 0f;
                coyoteTimer = 0f;
                jumpCutApplied = false;
                IsGrounded = false;
                wasGrounded = false;
                airTime = 0f;
                TakeoffSpeed = horizontalVelocity.magnitude;
                Jumped?.Invoke();
            }
        }

        // ---- Horizontal -----------------------------------------------------------------------

        Vector3 ComputeDesiredDirection(Vector2 input, out float strength)
        {
            float magnitude = input.magnitude;
            if (magnitude <= config.inputDeadzone)
            {
                strength = 0f;
                return Vector3.zero;
            }
            strength = Mathf.Clamp01((magnitude - config.inputDeadzone) / (1f - config.inputDeadzone));
            input /= magnitude;

            Transform cam = ResolveCamera();
            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            if (cam != null)
            {
                fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(cam.up, Vector3.up); // looking straight down
                fwd.Normalize();
                right = Vector3.Cross(Vector3.up, fwd);
            }
            return (right * input.x + fwd * input.y).normalized;
        }

        /// <summary>Main camera forward flattened onto the ground (unit). Falls back to the facing direction when there is no camera.</summary>
        public Vector3 CameraForwardFlat()
        {
            Transform cam = ResolveCamera();
            Vector3 f = cam != null ? Vector3.ProjectOnPlane(cam.forward, Vector3.up) : Vector3.zero;
            if (cam != null && f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(cam.up, Vector3.up);
            if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            return f.normalized;
        }

        Transform ResolveCamera()
        {
            if (cameraOverride != null) return cameraOverride;
            if (cachedCamera == null)
            {
                Camera main = Camera.main;
                cachedCamera = main != null ? main.transform : null;
            }
            return cachedCamera;
        }

        void UpdateHorizontal(float dt, Vector3 desiredDir, float strength, bool hasInput)
        {
            if (assistHoldTimer > 0f)
            {
                assistHoldTimer -= dt;
                horizontalVelocity = assistVelocity; // ledge assist: keep driving over the edge, a wall contact must not cancel it
                return;
            }
            if (airMomentumKept && !IsGrounded)
            {
                // Rope release: the launch speed carries through the flight. Input steers the direction (air control strength) but never speeds it up.
                if (hasInput) horizontalVelocity += desiredDir * (config.groundAcceleration * config.airControl * strength * dt);
                float cap = Mathf.Max(airMomentumSpeed, config.walkSpeed);
                if (horizontalVelocity.sqrMagnitude > cap * cap) horizontalVelocity = horizontalVelocity.normalized * cap;
                return;
            }
            if (IsGrounded)
            {
                bool sprintHeld = sprintAction != null && sprintAction.action.IsPressed();
                IsSprinting = sprintHeld && hasInput && !InCombatStance; // stance ignores sprint (JAM-051)
            }
            // Airborne: IsSprinting stays latched from take-off so air speed cannot be changed mid-jump.

            float topSpeed = (InCombatStance ? StanceTopSpeed : (IsSprinting ? config.sprintSpeed : config.walkSpeed)) * (IsGrounded ? MoveSpeedMultiplier : 1f);
            float wanted = topSpeed * strength;
            if (WalkModifierHeld && !IsSprinting && !InCombatStance) wanted = Mathf.Min(wanted, config.walkModifierSpeed); // hold-to-walk: cap, never raise
            Vector3 target = hasInput ? desiredDir * wanted : Vector3.zero;

            if (hasInput || !IsGrounded || horizontalVelocity.sqrMagnitude < 0.0004f) coastDeceleration = 0f;
            float rate = hasInput ? config.groundAcceleration : (coastDeceleration > 0f ? coastDeceleration : config.groundDeceleration);
            if (!IsGrounded) rate *= config.airControl;

            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, target, rate * dt);
            if (!hasInput && IsGrounded && horizontalVelocity.sqrMagnitude < 0.0004f) horizontalVelocity = Vector3.zero;
            if (!hasInput && IsGrounded) IsSprinting = false;
        }

        void Rotate(float dt, Vector3 desiredDir, bool hasInput)
        {
            if (!hasInput) { SyncPendingFacing(dt); return; }
            pendingTimer = 0f;
            float rate = config.turnSpeed * (IsGrounded ? 1f : config.airTurnMultiplier);
            Quaternion goal = Quaternion.LookRotation(desiredDir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, goal, rate * dt);
        }

        // ---- Vertical + move ------------------------------------------------------------------

        void ApplyVerticalAndMove(float dt)
        {
            bool slide = onSteepSlope && config.slideOnSteepSlopes && verticalVelocity <= 0.01f;
            float moveY;

            if ((IsGrounded && !graceActive) || slide)
            {
                verticalVelocity = -config.groundStickSpeed;
                moveY = verticalVelocity * dt;
            }
            else
            {
                if (verticalVelocity > 0f && !jumpCutApplied && !jumpAction.action.IsPressed())
                {
                    verticalVelocity *= config.jumpCutMultiplier;
                    jumpCutApplied = true;
                }
                float g = config.gravity * (verticalVelocity < 0f ? config.fallGravityMultiplier : 1f);
                float before = verticalVelocity;
                verticalVelocity = Mathf.Max(verticalVelocity - g * dt, -config.maxFallSpeed);
                moveY = 0.5f * (before + verticalVelocity) * dt; // exact integration, frame-rate independent jump height
            }

            Vector3 planar = horizontalVelocity;
            if (IsGrounded && !graceActive && planar.sqrMagnitude > 1e-6f)
            {
                Vector3 along = Vector3.ProjectOnPlane(planar, groundNormal);
                if (along.sqrMagnitude > 1e-6f) planar = along.normalized * planar.magnitude;
            }
            if (slide)
            {
                Vector3 down = Vector3.ProjectOnPlane(Vector3.down, groundNormal);
                if (down.sqrMagnitude > 1e-6f) planar += down.normalized * config.steepSlideSpeed;
            }
            // Resting on a ledge rim with the centre past the edge: roll off it instead of hanging there.
            if (rimTimer > config.rimGroundGrace && rimDirection.sqrMagnitude > 0.5f) planar += rimDirection * config.steepSlideSpeed;
            // Wedged on a corner mid-air (falling fast but not moving): nudge away along the last contact so it can drop.
            if (wedgeTimer > 0.1f && Time.frameCount - lastContactFrame <= 3)
            {
                Vector3 flat = new Vector3(lastContactNormal.x, 0f, lastContactNormal.z);
                if (flat.sqrMagnitude > 1e-4f) planar += flat.normalized * config.steepSlideSpeed;
            }

            Vector3 delta = planar * dt + Vector3.up * moveY;
            controller.stepOffset = StepAllowed(planar, dt) ? baseStepOffset : 0f;
            Vector3 posBefore = transform.position;
            CollisionFlags flags = controller.Move(delta);
            bool wedged = !IsGrounded && verticalVelocity < -2f && (transform.position - posBefore).sqrMagnitude < 1e-6f;
            wedgeTimer = wedged ? wedgeTimer + dt : 0f;

            if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f) verticalVelocity = 0f;

            if ((flags & CollisionFlags.Sides) != 0)
            {
                // Running into a wall: report the speed we actually achieved (slides along it).
                Vector3 actual = controller.velocity;
                actual.y = 0f;
                if (actual.sqrMagnitude < horizontalVelocity.sqrMagnitude) horizontalVelocity = actual;
            }
        }
    }
}
