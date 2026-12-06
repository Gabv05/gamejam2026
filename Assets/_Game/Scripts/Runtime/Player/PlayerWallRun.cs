using System;
using GameJam.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam
{
    /// <summary>Why a wall run ended (read by tests and the animator driver).</summary>
    public enum WallRunEnd { None, Timeout, WallJump, WallEnded, SteerAway, Obstacle, Blocked, Ground, Disabled }

    /// <summary>
    /// Wall run module for <see cref="PlayerController"/> (JAM-027, spec Docs/Mechanics/WallRun.md).
    /// Entry (airborne, Normal mode): horizontal speed >= entryMinSpeed, a near-vertical wall (|n.y| &lt; 0.3) within entryWallDistance of the capsule surface on the left or right,
    /// travel direction within entryMaxAngle of the wall plane (running along it, not into it), move input held forward (relative to the direction of travel), real height above the floor,
    /// not locked out. Rope catch (order 5) and ledge grab (order 10) run earlier in the same frame, so they keep priority: if either took control, Mode is no longer Normal and nothing happens here.
    /// Run: the body is held rootOffset from the wall plane (the Scout clips were authored for 0.49 m), moves along the wall at runSpeed, enters with a small up kick and then falls under
    /// gravityScale x gravity. Ends on: timeout, wall end (probe ahead and under the body), steering away, an obstacle or blocked move, the floor, or a Jump press (wall jump).
    /// Wall jump (a fresh Jump press, not before minRunBeforeJump): wall normal x wallJumpOutSpeed + along-wall speed + up wallJumpUpSpeed, through ApplyAirImpulse so the launch keeps its momentum
    /// and the existing rope/ledge catches work from it. Lockout: the wall of the last run (same plane) cannot be re-entered until the player is grounded; any new run waits reentryCooldown;
    /// a run on a different wall replaces the lock, so facing walls can alternate (chimney) while every run is capped by maxDuration: no infinite climb.
    /// Restart (Teleport), disable and destroy clear the run, the lock and the timers. Tunables are serialized fields (like PlayerLedgeClimb); per-run state is private.
    /// The CharacterController is moved with CharacterController.Move directly (not ExternalMove) with stepOffset 0, so the capsule's rounded bottom cannot step up a block corner mid-air (JAM-015).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(12)] // after PlayerController (0), PlayerRopeSwing (5), PlayerLedgeClimb and PlayerVault (10): a rope or ledge grab in the same frame wins
    [RequireComponent(typeof(PlayerController))]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerWallRun : MonoBehaviour
    {
        [Header("Entry")]
        [Tooltip("Horizontal speed (m/s) needed to start a wall run.")]
        [SerializeField, Min(0f)] float entryMinSpeed = 4.5f;
        [Tooltip("The wall surface may be this far from the capsule surface (m).")]
        [SerializeField, Min(0.05f)] float entryWallDistance = 0.7f;
        [Tooltip("A wall counts when |normal.y| is below this (near vertical).")]
        [SerializeField, Range(0.05f, 0.9f)] float entryMaxNormalY = 0.3f;
        [Tooltip("Largest angle (degrees) between the travel direction and the wall plane. Running into a wall face is refused.")]
        [SerializeField, Range(1f, 89f)] float entryMaxAngle = 35f;
        [Tooltip("For chainWindow seconds after a wall jump the entry angle limit is this wide, because the launch (out 5, along 6.5) leaves the wall at about 38 degrees: it lets facing walls chain.")]
        [SerializeField, Range(1f, 89f)] float chainEntryMaxAngle = 45f;
        [SerializeField, Min(0f)] float chainWindow = 1f;
        [Tooltip("Character-relative: the Move input's forward component (W / stick up) must be at least this. Camera angle is not used (JAM-017).")]
        [SerializeField, Range(0f, 1f)] float entryForwardInput = 0.5f;
        [Tooltip("Seconds airborne before a run may start (not from the ground, hides edge flicker).")]
        [SerializeField, Min(0f)] float entryMinAirTime = 0.1f;
        [Tooltip("The floor must be at least this far below the feet (m).")]
        [SerializeField, Min(0f)] float entryMinGroundClearance = 0.5f;
        [Tooltip("Vertical speed at entry is clamped into [entryUpKick, entryUpKickMax]: a fall gets the kick (spec 1.5), a rising jump keeps up to the max. 3.0 gives about 1.1 s from a jump on flat ground (coordinator decision, JAM-027).")]
        [SerializeField, Min(0f)] float entryUpKick = 1.5f;
        [SerializeField, Min(0f)] float entryUpKickMax = 3f;

        [Header("Run")]
        [SerializeField, Min(0.5f)] float runSpeed = 6.5f;
        [Tooltip("m/s^2 the along-wall speed eases to runSpeed.")]
        [SerializeField, Min(0.1f)] float runAcceleration = 12f;
        [Tooltip("Fraction of PlayerMovementConfig.gravity while running (no fall multiplier).")]
        [SerializeField, Range(0f, 1f)] float gravityScale = 0.3f;
        [SerializeField, Min(0.1f)] float maxDuration = 1.2f;
        [Tooltip("Root distance from the wall plane (m). The Scout WallRun clips were authored (and measured by the modeller) for 0.49.")]
        [SerializeField, Min(0.3f)] float rootOffset = 0.49f;
        [Tooltip("Largest sideways speed (m/s) used to pull the body to rootOffset after entry.")]
        [SerializeField, Min(0.1f)] float snapSpeed = 5f;
        [Tooltip("Degrees per second the body turns to face along the wall.")]
        [SerializeField, Min(1f)] float faceTurnSpeed = 900f;
        [Tooltip("The wall must continue this far ahead (m) or the run ends.")]
        [SerializeField, Min(0.1f)] float wallEndLookAhead = 0.5f;
        [Tooltip("Steering, character-relative: the sideways Move input (A / D / stick) pointing away from the wall must be at least this, held for steerAwayTime, to end the run. Camera angle is not used.")]
        [SerializeField, Range(0.3f, 1f)] float steerAwayInput = 0.7f;
        [SerializeField, Min(0f)] float steerAwayTime = 0.12f;
        [Tooltip("Sideways push (m/s) away from the wall when the run ends by steering.")]
        [SerializeField, Min(0f)] float steerAwayPush = 1.5f;

        [Header("Wall jump")]
        [SerializeField, Min(0f)] float wallJumpOutSpeed = 5f;
        [SerializeField, Min(0f)] float wallJumpUpSpeed = 6.5f;
        [Tooltip("Fraction of the along-wall speed kept in the launch.")]
        [SerializeField, Range(0f, 1.5f)] float wallJumpForwardKeep = 1f;
        [Tooltip("Seconds the launch velocity is held against wall contact (ApplyAirImpulse hold).")]
        [SerializeField, Min(0f)] float wallJumpHold = 0.2f;
        [Tooltip("A Jump press earlier than this after entry is ignored (the animator needs a moment to reach the run pose).")]
        [SerializeField, Min(0f)] float minRunBeforeJump = 0.12f;
        [Tooltip("After a wall jump the body turns toward the launch direction for this long (s) so it does not crab sideways.")]
        [SerializeField, Min(0f)] float postJumpTurnTime = 0.25f;

        [Header("Lockout")]
        [Tooltip("No new run for this long after any run ends (s).")]
        [SerializeField, Min(0f)] float reentryCooldown = 0.6f;
        [Tooltip("Two wall hits are the same wall when normals agree (dot > 0.94) and plane offsets differ by less than this (m).")]
        [SerializeField, Min(0.05f)] float samePlaneTolerance = 0.35f;

        [Header("Probes")]
        [Tooltip("Layers treated as wall and floor geometry by the probes.")]
        [SerializeField] LayerMask wallLayers = ~0;

        [Header("Organic walls (JAM-053: cliffs, rock faces, temple stone)")]
        [Tooltip("The wall is measured over a fan of 5 x 3 rays spread this far along the wall (total, m) and the normals are averaged, so bumps do not decide it.")]
        [SerializeField, Min(0.2f)] float fanSpan = 1.2f;
        [Tooltip("The fan rays reach this much (m) further than the distance being tested, so a pocket in the rock does not make a ray miss; the entry and run distances are still measured on the wall.")]
        [SerializeField, Min(0f)] float fanReachExtra = 0.6f;
        [Tooltip("Fraction of the fan rays that must hit the wall.")]
        [SerializeField, Range(0.3f, 1f)] float fanMinHitFraction = 0.55f;
        [Tooltip("While already running, the averaged wall may lean back up to this |normal.y| (entry still needs entryMaxNormalY): once on a cliff, a gentler slope keeps the run.")]
        [SerializeField, Range(0.05f, 0.9f)] float runMaxNormalY = 0.5f;
        [Tooltip("Mean agreement of the per-ray normals with the averaged wall normal (1 = flat plane). Lower accepts bumpier rock.")]
        [SerializeField, Range(0f, 1f)] float minCoherence = 0.75f;
        [Tooltip("While running, the averaged normal may turn at most this far per frame-to-frame comparison (dot product); a sharper turn is a corner. 0.8 is about 37 degrees.")]
        [SerializeField, Range(0.5f, 0.99f)] float turnMinDot = 0.8f;
        [Tooltip("Seconds the wall normal and distance take to follow the measured wall (smooths a bumpy face).")]
        [SerializeField, Min(0.01f)] float smoothTime = 0.12f;
        [Tooltip("A run survives the wall probes failing for this long (s), so a gap or a deep pocket in a cliff does not end it.")]
        [SerializeField, Min(0f)] float lossGrace = 0.12f;
        [Tooltip("The body stays this much further from the average wall plane than rootOffset, at most (m), when bumps protrude, so the capsule is not pushed into rock.")]
        [SerializeField, Range(0f, 0.6f)] float maxProtrusionOffset = 0.3f;
        [Tooltip("An object ahead ends the run only when its normal faces the run head-on: dot(normal, runDir) below this (-1 is exactly head-on). Bumps on rock are glanced off.")]
        [SerializeField, Range(-1f, -0.1f)] float obstacleFacingDot = -0.75f;

        // ---- Read-only state contract (animation, tests) --------------------------------------
        public bool IsRunning { get; private set; }
        /// <summary>-1 wall on the left, +1 wall on the right (relative to the run direction); 0 when not running.</summary>
        public float Side { get; private set; }
        public float RunTime { get; private set; }
        public Vector3 RunDirection => runDir;
        public Vector3 WallNormal => wallNormal;
        /// <summary>Axis-to-wall-plane distance measured this frame while running (target: rootOffset).</summary>
        public float MeasuredWallDistance { get; private set; }
        public float RootOffset => rootOffset;
        public float MaxDuration => maxDuration;
        public WallRunEnd LastEnd { get; private set; }
        public float LastRunDuration { get; private set; }
        public Vector3 LastWallJumpVelocity { get; private set; }
        public int RunCount { get; private set; }
        public int WallJumpCount { get; private set; }
        /// <summary>Why the last entry attempt was refused (tests and tuning).</summary>
        public string LastReject { get; private set; } = "";
        public bool IsLockedOut => cooldownTimer > 0f || lockActive;

        /// <summary>A run started; argument is the side (-1 left, +1 right).</summary>
        public event Action<int> WallRunStarted;
        /// <summary>A run ended for any reason (a wall jump raises WallJumped first).</summary>
        public event Action<WallRunEnd> WallRunEnded;
        /// <summary>Wall jump: side the wall was on, and the launch velocity (x, z horizontal, y up).</summary>
        public event Action<int, Vector3> WallJumped;

        PlayerController controller;
        CharacterController body;
        bool configured;
        bool subscribed;

        // per-run state
        Vector3 wallNormal;
        Vector3 runDir;
        float planeDistance;
        float protrusion;
        float lossTimer;
        float speedNow;
        float vy;
        float steerTimer;
        int blockedFrames;
        bool stepSaved;
        float savedStep;
        // between runs
        float airTime;
        float cooldownTimer;
        float chainTimer;
        bool lockActive;
        Vector3 lockNormal;
        float lockPlane;
        float wallPlane;
        float postTurnTimer;
        Vector3 postTurnDir;

        // JAM-043: heights at CharacterScale 1.0; multiplied by controller.CharacterScale where used.
        static readonly float[] ProbeHeights = { 0.35f, 0.9f, 1.45f };
        const int MidIndex = 1;
        readonly RaycastHit[] hits = new RaycastHit[8];

        struct WallHit
        {
            public Vector3 normal;
            public float planeDistance; // axis to wall plane, along -normal
            public float planeOffset;   // dot(normal, point on the plane)
            public float protrusion;    // mean distance minus nearest distance: how far bumps stand out of the average plane
        }

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            body = GetComponent<CharacterController>();
        }

        void OnEnable()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            if (body == null) body = GetComponent<CharacterController>();
            configured = controller != null && body != null && controller.Config != null;
            if (!configured)
            {
                Debug.LogError($"{nameof(PlayerWallRun)} on '{name}' needs a PlayerController with a PlayerMovementConfig and a CharacterController; disabled.", this);
                enabled = false;
                return;
            }
            controller.Teleported += OnTeleported;
            subscribed = true;
            ClearState();
        }

        void OnDisable() => Cleanup();
        void OnDestroy() => Cleanup(); // idempotent; older editors only disable direct children on Destroy

        void Cleanup()
        {
            if (subscribed && controller != null) controller.Teleported -= OnTeleported;
            subscribed = false;
            if (IsRunning && controller != null && controller.Mode == PlayerControlMode.WallRunning)
            {
                // Disabled mid-run: hand control back with the run velocity, falling.
                RestoreStep();
                controller.EndExternalControl(false, runDir * speedNow);
            }
            if (IsRunning) LastEnd = WallRunEnd.Disabled;
            ClearState();
        }

        void OnTeleported(Vector3 delta) => ClearState();

        /// <summary>Drops the run, the lockout and every timer. Safe to call at any time (restart, disable, tests).</summary>
        public void ClearState()
        {
            RestoreStep();
            IsRunning = false;
            Side = 0f;
            RunTime = 0f;
            speedNow = 0f;
            vy = 0f;
            steerTimer = 0f;
            blockedFrames = 0;
            airTime = 0f;
            cooldownTimer = 0f;
            chainTimer = 0f;
            lockActive = false;
            postTurnTimer = 0f;
            MeasuredWallDistance = 0f;
        }

        void RestoreStep()
        {
            if (stepSaved && body != null) body.stepOffset = savedStep;
            stepSaved = false;
        }

        void Update()
        {
            if (!configured || !controller.isActiveAndEnabled || !body.enabled) return;
            float dt = Mathf.Min(Time.deltaTime, controller.Config.maxDeltaTime);
            if (dt <= 0f) return;

            if (cooldownTimer > 0f) cooldownTimer -= dt;
            if (chainTimer > 0f) chainTimer -= dt;

            if (IsRunning)
            {
                if (controller.Mode != PlayerControlMode.WallRunning)
                {
                    // Something else ended external control under us (Teleport already cleared the state; this covers the rest).
                    LastEnd = WallRunEnd.Disabled;
                    ClearState();
                }
                else
                {
                    TickRun(dt);
                    return;
                }
            }

            if (postTurnTimer > 0f)
            {
                postTurnTimer -= dt;
                if (controller.Mode == PlayerControlMode.Normal && postTurnDir.sqrMagnitude > 1e-4f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(postTurnDir, Vector3.up), faceTurnSpeed * dt);
            }

            if (controller.Mode == PlayerControlMode.Normal)
            {
                if (controller.IsGrounded) { airTime = 0f; lockActive = false; }
                else
                {
                    airTime += dt;
                    if (cooldownTimer <= 0f && airTime >= entryMinAirTime) TryEnter();
                }
            }
            else airTime = 0f; // hang, rope, roll, vault: the air timer restarts afterwards
        }

        // ---- Entry ----------------------------------------------------------------------------

        void TryEnter()
        {
            if (!AbilityState.Has(Ability.WallRun)) { LastReject = "locked"; return; } // JAM-080: ability not unlocked yet
            Vector3 hv = controller.HorizontalVelocity;
            float speed = hv.magnitude;
            if (speed < entryMinSpeed) { LastReject = "speed"; return; }
            if (controller.VerticalVelocity > controller.Config.JumpVelocity) { LastReject = "rising"; return; } // rising faster than a jump
            Vector3 dir = hv / speed;
            if (!ForwardInputHeld()) { LastReject = "input"; return; }
            if (!HasGroundClearance()) { LastReject = "ground clearance"; return; }

            if (FindEntryWall(transform.position, dir, chainTimer > 0f, out WallHit best)) Begin(best, dir, hv);
        }

        /// <summary>The wall (left or right of the travel direction) a run from <paramref name="position"/> would start on, or false with LastReject set.</summary>
        bool FindEntryWall(Vector3 position, Vector3 dir, bool chain, out WallHit best)
        {
            float maxSin = Mathf.Sin(Mathf.Deg2Rad * (chain ? chainEntryMaxAngle : entryMaxAngle));
            float reach = (body.radius + entryWallDistance) * 1.4f; // oblique approach: the ray is longer than the plane distance
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            best = default;
            float bestDistance = float.MaxValue;
            bool found = false;
            for (int s = -1; s <= 1; s += 2)
            {
                if (!ProbeWall(position, right * s, reach, out WallHit w)) { LastReject = "no wall"; continue; }
                if (w.planeDistance - body.radius > entryWallDistance) { LastReject = "wall too far"; continue; }
                if (Mathf.Abs(Vector3.Dot(dir, w.normal)) > maxSin) { LastReject = "angle"; continue; }
                if (IsLocked(w)) { LastReject = "locked"; continue; }
                if (w.planeDistance < bestDistance) { best = w; bestDistance = w.planeDistance; found = true; }
            }
            return found;
        }

        /// <summary>
        /// Evidence hook for edit-mode probes and tests: runs the entry rule from <paramref name="position"/> (airborne, travelling along <paramref name="direction"/>) and then the same wall tracking
        /// as a real run (TrackWall, the along-wall obstacle ray, the steer to rootOffset) for up to maxDuration, with a capsule sweep standing in for CharacterController.Move.
        /// Returns true when the run would last the full duration; <paramref name="reason"/> says why not otherwise. Leaves no state behind.
        /// </summary>
        public bool SimulateRun(Vector3 position, Vector3 direction, out string reason, out float seconds)
        {
            seconds = 0f;
            direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            if (controller == null) controller = GetComponent<PlayerController>();
            if (body == null) body = GetComponent<CharacterController>();
            if (!FindEntryWall(position, direction, false, out WallHit w)) { reason = LastReject; return false; }
            Vector3 sNormal = wallNormal, sRun = runDir; float sPlane = planeDistance, sProt = protrusion, sLoss = lossTimer, sPlaneOffset = wallPlane, sSpeed = speedNow, sVy = vy, sMeasured = MeasuredWallDistance;
            try
            {
                wallNormal = w.normal; planeDistance = w.planeDistance; protrusion = Mathf.Min(w.protrusion, maxProtrusionOffset); lossTimer = 0f; wallPlane = w.planeOffset;
                runDir = AlongWall(wallNormal, direction); speedNow = runSpeed; vy = Mathf.Clamp(0f, entryUpKick, Mathf.Max(entryUpKick, entryUpKickMax));
                Vector3 pos = position;
                const float dt = 0.02f;
                int blocked = 0;
                float t = 0f;
                float scale = controller.CharacterScale;
                while (true)
                {
                    t += dt; seconds = t;
                    if (!TrackWall(pos, dt)) { reason = "wall lost (bumps, pocket or corner)"; return false; }
                    runDir = AlongWall(wallNormal, runDir);
                    Vector3 chest = pos + Vector3.up * (ProbeHeights[MidIndex] * scale);
                    if (RaycastNearest(chest, runDir, body.radius + 0.3f + speedNow * dt, wallLayers, out RaycastHit block) && Vector3.Dot(block.normal, runDir) < obstacleFacingDot) { reason = "obstacle ahead"; return false; }
                    if (t >= maxDuration) { reason = "ok"; return true; }
                    float g = controller.Config.gravity * gravityScale;
                    float before = vy;
                    vy = Mathf.Max(vy - g * dt, -controller.Config.maxFallSpeed);
                    float lateral = Mathf.Clamp(planeDistance - (rootOffset + protrusion), -snapSpeed * dt, snapSpeed * dt);
                    Vector3 delta = runDir * (speedNow * dt) - wallNormal * lateral + Vector3.up * (0.5f * (before + vy) * dt);
                    float along = speedNow * dt;
                    Vector3 p0 = pos + Vector3.up * (body.radius + 0.1f), p1 = pos + Vector3.up * (body.height - body.radius);
                    // The along-wall progress decides "blocked", as in the real run (the capsule slides sideways and up on its own).
                    if (Physics.CapsuleCast(p0, p1, body.radius * 0.98f, runDir, out RaycastHit ch, along + 0.02f, wallLayers, QueryTriggerInteraction.Ignore) && ch.distance < along * 0.25f && !ch.collider.transform.IsChildOf(transform))
                    { if (++blocked >= 3) { reason = "blocked by geometry"; return false; } }
                    else { blocked = 0; pos += delta; planeDistance -= lateral; }
                    if (Physics.Raycast(pos + Vector3.up * 0.1f, Vector3.down, 0.05f, wallLayers, QueryTriggerInteraction.Ignore)) { reason = "ground"; return false; }
                }
            }
            finally
            {
                wallNormal = sNormal; runDir = sRun; planeDistance = sPlane; protrusion = sProt; lossTimer = sLoss; wallPlane = sPlaneOffset; speedNow = sSpeed; vy = sVy; MeasuredWallDistance = sMeasured;
            }
        }

        bool ForwardInputHeld()
        {
            InputAction move = controller.MoveInput;
            if (move == null) return false;
            Vector2 input = move.ReadValue<Vector2>();
            float mag = input.magnitude;
            if (mag <= controller.Config.inputDeadzone) return false;
            return input.y >= entryForwardInput;
        }

        bool HasGroundClearance()
        {
            return !RaycastNearest(transform.position + Vector3.up * 0.1f, Vector3.down, entryMinGroundClearance + 0.1f, controller.Config.groundLayers, out _);
        }

        bool IsLocked(WallHit w) =>
            lockActive && Vector3.Dot(lockNormal, w.normal) > 0.94f && Mathf.Abs(lockPlane - w.planeOffset) < samePlaneTolerance;

        void Begin(WallHit w, Vector3 dir, Vector3 horizontalVelocity)
        {
            float vy0 = controller.VerticalVelocity;          // read before BeginExternalControl zeroes it
            if (!controller.BeginExternalControl(PlayerControlMode.WallRunning)) return;

            wallNormal = w.normal;
            planeDistance = w.planeDistance;
            protrusion = Mathf.Min(w.protrusion, maxProtrusionOffset);
            lossTimer = 0f;
            wallPlane = w.planeOffset;
            runDir = AlongWall(wallNormal, dir);
            Vector3 right = Vector3.Cross(Vector3.up, runDir);
            float side = Vector3.Dot(-wallNormal, right) > 0f ? 1f : -1f;
            speedNow = Mathf.Max(0f, Vector3.Dot(horizontalVelocity, runDir));
            vy = Mathf.Clamp(vy0, entryUpKick, Mathf.Max(entryUpKick, entryUpKickMax));
            RunTime = 0f;
            steerTimer = 0f;
            blockedFrames = 0;
            MeasuredWallDistance = planeDistance;
            savedStep = body.stepOffset;
            stepSaved = true;
            body.stepOffset = 0f;
            IsRunning = true;
            Side = side;
            RunCount++;
            controller.SpeedOverride = speedNow;
            WallRunStarted?.Invoke((int)side);
        }

        /// <summary>The unit direction along the wall plane closest to <paramref name="prefer"/>.</summary>
        static Vector3 AlongWall(Vector3 normal, Vector3 prefer)
        {
            Vector3 t = Vector3.Cross(Vector3.up, normal);
            if (t.sqrMagnitude < 1e-6f) return prefer;
            t.Normalize();
            return Vector3.Dot(t, prefer) >= 0f ? t : -t;
        }

        // ---- Run ------------------------------------------------------------------------------

        void TickRun(float dt)
        {
            var cfg = controller.Config;
            RunTime += dt;

            // The wall under the body, probed along the stored normal over a fan of rays. The measured normal and distance are smoothed, so a bumpy cliff does not flicker the run off,
            // and a short loss of the wall (a pocket, a gap) is survived for lossGrace. A real corner or wall end persists and ends the run.
            if (!TrackWall(transform.position, dt)) { End(WallRunEnd.WallEnded); return; }
            Vector3 toWall = -wallNormal;
            runDir = AlongWall(wallNormal, runDir);

            // Something solid in the way along the run.
            Vector3 chest = transform.position + Vector3.up * (ProbeHeights[MidIndex] * controller.CharacterScale);
            if (RaycastNearest(chest, runDir, body.radius + 0.3f + speedNow * dt, wallLayers, out RaycastHit block) && Vector3.Dot(block.normal, runDir) < obstacleFacingDot)
            { End(WallRunEnd.Obstacle); return; }

            // A fresh Jump press launches off the wall.
            InputAction jump = controller.JumpInput;
            if (jump != null && jump.WasPressedThisFrame() && RunTime >= minRunBeforeJump) { WallJump(); return; }

            if (SteeringAway(dt)) { End(WallRunEnd.SteerAway); return; }
            if (RunTime >= maxDuration) { End(WallRunEnd.Timeout); return; }

            // Move: along the wall, to the fixed offset, and the shallow arc.
            speedNow = Mathf.MoveTowards(speedNow, runSpeed, runAcceleration * dt);
            float g = cfg.gravity * gravityScale;
            float before = vy;
            vy = Mathf.Max(vy - g * dt, -cfg.maxFallSpeed);
            float moveY = 0.5f * (before + vy) * dt;           // exact integration, frame-rate independent
            float error = planeDistance - (rootOffset + protrusion); // positive: too far from the wall (protruding bumps push the body out a little)
            float lateral = Mathf.Clamp(error, -snapSpeed * dt, snapSpeed * dt);
            Vector3 delta = runDir * (speedNow * dt) + toWall * lateral + Vector3.up * moveY;

            Vector3 posBefore = transform.position;
            CollisionFlags flags = body.Move(delta);
            planeDistance -= lateral;                          // dead-reckon the smoothed distance with our own sideways move; the next probe only blends in what the wall changed
            if ((flags & CollisionFlags.Above) != 0 && vy > 0f) vy = 0f;
            float along = Vector3.Dot(transform.position - posBefore, runDir);
            float wanted = speedNow * dt;
            blockedFrames = wanted > 0.005f && along < wanted * 0.25f ? blockedFrames + 1 : 0;

            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(runDir, Vector3.up), faceTurnSpeed * dt);
            controller.SpeedOverride = speedNow;

            if ((flags & CollisionFlags.Below) != 0 && vy <= 0f) { End(WallRunEnd.Ground); return; }
            if (blockedFrames >= 3) End(WallRunEnd.Blocked);
        }

        bool SteeringAway(float dt)
        {
            InputAction move = controller.MoveInput;
            if (move == null) return false;
            Vector2 input = move.ReadValue<Vector2>();
            float mag = input.magnitude;
            if (mag <= controller.Config.inputDeadzone) { steerTimer = 0f; return false; }
            float away = -Side * input.x; // wall on the right (+1): left input is away; wall on the left (-1): right input is away
            if (away >= steerAwayInput) steerTimer += dt;
            else steerTimer = 0f;
            return steerTimer >= steerAwayTime;
        }

        void WallJump()
        {
            Vector3 horizontal = wallNormal * wallJumpOutSpeed + runDir * (speedNow * wallJumpForwardKeep);
            LastWallJumpVelocity = new Vector3(horizontal.x, wallJumpUpSpeed, horizontal.z);
            WallJumpCount++;
            chainTimer = chainWindow;
            postTurnDir = new Vector3(horizontal.x, 0f, horizontal.z);
            postTurnTimer = postJumpTurnTime;
            Finish(WallRunEnd.WallJump, horizontal, wallJumpUpSpeed, wallJumpHold);
        }

        void End(WallRunEnd reason)
        {
            Vector3 horizontal = runDir * speedNow;
            if (reason == WallRunEnd.SteerAway) horizontal += wallNormal * steerAwayPush;
            Finish(reason, horizontal, vy, 0f);
        }

        void Finish(WallRunEnd reason, Vector3 horizontal, float up, float hold)
        {
            if (!IsRunning) return;
            int side = (int)Side;
            // Lock this wall until the player touches the floor; a run on another wall replaces the lock.
            lockActive = true;
            lockNormal = wallNormal;
            lockPlane = wallPlane;
            cooldownTimer = reentryCooldown;
            LastEnd = reason;
            LastRunDuration = RunTime;
            RestoreStep();
            IsRunning = false;
            Side = 0f;
            if (controller.Mode == PlayerControlMode.WallRunning)
            {
                // Back to Normal falling, keeping the momentum: ApplyAirImpulse sets the vertical speed exactly and stops the walk-speed braking in the air.
                controller.EndExternalControl(false, horizontal);
                controller.ApplyAirImpulse(up, horizontal, hold, true);
            }
            if (reason == WallRunEnd.WallJump) WallJumped?.Invoke(side, LastWallJumpVelocity);
            WallRunEnded?.Invoke(reason);
        }

        // ---- Probes ---------------------------------------------------------------------------

        /// <summary>
        /// Measures the wall along <paramref name="toWall"/> from <paramref name="root"/> over a 5 x 3 fan of rays (the three body heights, spread along the wall) and averages them:
        /// the averaged normal must be near vertical (|n.y| &lt; entryMaxNormalY), face the player, and agree with the per-ray normals (minCoherence); enough rays must hit.
        /// </summary>
        bool ProbeWall(Vector3 root, Vector3 toWall, float maxDistance, out WallHit wall) => ProbeWall(root, toWall, maxDistance, entryMaxNormalY, out wall);

        string probeFail = "";
        /// <summary>Why the wall was lost during the last tracked run or simulation (tuning).</summary>
        public string LastLossReason { get; private set; } = "";

        bool ProbeWall(Vector3 root, Vector3 toWall, float maxDistance, float maxNormalY, out WallHit wall)
        {
            wall = default;
            float scale = controller.CharacterScale;
            Vector3 origin = root + Vector3.up * (ProbeHeights[MidIndex] * scale);
            float rowHalf = (ProbeHeights[2] - ProbeHeights[0]) * 0.5f * scale;
            probeFail = "no hit";
            if (!TraversalProbe.SampleWall(origin, toWall, maxDistance + fanReachExtra, 5, fanSpan * 0.5f, 3, rowHalf, wallLayers, transform, TraversalMoves.WallRun, 0.7f, out WallFan fan)) return false;
            if (fan.hits < Mathf.CeilToInt(fan.rays * fanMinHitFraction)) { probeFail = "too few rays hit"; return false; }
            if (Mathf.Abs(fan.normalY) >= maxNormalY) { probeFail = "not vertical"; return false; }
            if (Vector3.Dot(fan.normal, toWall.normalized) > -0.2f) { probeFail = "faces away"; return false; }  // faces away from us
            if (fan.coherence < minCoherence) { probeFail = "too bumpy"; return false; }                          // a corner or a prop, not one wall
            wall.normal = fan.normal;
            wall.planeDistance = fan.distance;
            wall.planeOffset = Vector3.Dot(fan.normal, fan.point);                            // n is horizontal, so height drops out
            wall.protrusion = Mathf.Max(0f, fan.distance - fan.nearestDistance);
            return wall.planeDistance > 0f;
        }

        /// <summary>
        /// One frame of wall tracking during a run: probe under the body and ahead, smooth the normal, distance and bump protrusion toward the measurement, and tolerate a short loss.
        /// Returns false when the wall has been gone (or turned too sharply) for longer than lossGrace.
        /// </summary>
        bool TrackWall(Vector3 position, float dt)
        {
            Vector3 toWall = -wallNormal;
            bool ok = ProbeWall(position, toWall, Mathf.Max(rootOffset + 0.4f, planeDistance + 0.3f), runMaxNormalY, out WallHit w);
            if (!ok) LastLossReason = "under body: " + probeFail;
            else if (Vector3.Dot(w.normal, wallNormal) < turnMinDot) { ok = false; LastLossReason = "turned (corner)"; }
            if (ok)
            {
                // Wall-end probe ahead: the wall must still be there a little further along.
                Vector3 ahead = position + AlongWall(w.normal, runDir) * Mathf.Max(wallEndLookAhead, speedNow * dt * 2f);
                ok = ProbeWall(ahead, -w.normal, Mathf.Max(rootOffset + 0.5f, w.planeDistance + 0.3f), runMaxNormalY, out _);
                if (!ok) LastLossReason = "ahead: " + probeFail;
            }
            if (!ok)
            {
                lossTimer += dt;
                return lossTimer < lossGrace;
            }
            lossTimer = 0f;
            float k = 1f - Mathf.Exp(-dt / smoothTime);
            Vector3 blended = Vector3.Lerp(wallNormal, w.normal, k);
            wallNormal = blended.sqrMagnitude > 1e-6f ? blended.normalized : w.normal;
            planeDistance = Mathf.Lerp(planeDistance, w.planeDistance, k);
            protrusion = Mathf.Lerp(protrusion, Mathf.Min(w.protrusion, maxProtrusionOffset), k);
            wallPlane = w.planeOffset;
            MeasuredWallDistance = planeDistance - protrusion; // what the body is steered to rootOffset on
            return true;
        }

        bool RaycastNearest(Vector3 origin, Vector3 dir, float distance, LayerMask mask, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(origin, dir, hits, distance, mask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = hits[i];
                if (h.collider == null || h.collider.transform == transform || h.collider.transform.IsChildOf(transform)) continue;
                if (h.distance <= 0f && h.point == Vector3.zero) continue; // started inside geometry
                if (h.distance < nearest) { nearest = h.distance; best = h; found = true; }
            }
            return found;
        }
    }
}
