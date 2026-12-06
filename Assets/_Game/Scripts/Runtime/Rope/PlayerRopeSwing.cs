using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam
{
    /// <summary>
    /// Rope swing module for <see cref="PlayerController"/> (JAM-021, spec Docs/Mechanics/RopeSwing.md).
    /// Catch: airborne in Normal mode, Jump held (or pressed within catchBuffer), the hands within the rope's catch radius and grab range,
    /// line of sight clear, not the rope just released. The pendulum starts exactly at the hands (no positional snap, no pop); the rope visual eases in over grabBlendTime.
    /// Swing: <see cref="RopeMomentum"/> owns the state; the body is moved with PlayerController.ExternalMove (collision safe). Pumping uses the movement keys
    /// relative to the character's facing along the swing (never the camera). A wall or ceiling contact damps the swing; floor contact under the arc ends it safely on the ground.
    /// Release: Jump (a fresh press) launches along the tangent x releaseBoost plus a small up kick through ApplyAirImpulse. If another rope is within reach at that moment the
    /// momentum transfers straight to it. After a release, holding Jump near the next rope catches it; the momentum carries in the controller's velocity.
    /// JAM-059: aimed swing (the swing plane turns toward the camera's flattened forward at config.aimTurnRate; W pumps in time toward the aim, S brakes; release launches toward the aim),
    /// rope climbing (W/S slide the grip along the rope while the swing is calm; angular momentum is conserved when the length changes; at the top a top out onto a ledge,
    /// at the bottom she steps off or lets go) and an optional predicted landing arc (<see cref="RopeAimIndicator"/>).
    /// Restart (Teleport), disable and destroy clear the swing, the momentum store and the rope. Ropes are found with FindObjectsByType on enable (no statics); call RefreshRopes after spawning ropes.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(5)] // after PlayerController.Update (0), before PlayerLedgeClimb and PlayerVault (10): a rope beats a ledge in the same frame
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerRopeSwing : MonoBehaviour
    {
        [Header("Config (required)")]
        [SerializeField] RopeSwingConfig config;

        [Header("Ropes")]
        [Tooltip("Optional explicit list. When empty (or autoFind is on) every active RopeAnchor in the loaded scenes is used.")]
        [SerializeField] RopeAnchor[] ropes;
        [SerializeField] bool autoFind = true;

        // ---- Read-only state contract (animation, UI, tests) -----------------------------------
        public bool IsSwinging { get; private set; }
        /// <summary>-1 (leaning back, against the facing) to +1 (leaning forward, along the facing). Smoothed.</summary>
        public float SwingLean { get; private set; }
        /// <summary>0 (hanging still) to 1 (fastest swing the caps allow). Smoothed.</summary>
        public float SwingSpeed { get; private set; }
        public RopeAnchor CurrentRope { get; private set; }
        /// <summary>Angular velocity about the anchor (rad/s); zero when not swinging. The single store: it is cleared on release, restart, disable.</summary>
        public Vector3 StoredMomentum => momentum.AngularVelocity;
        public RopeMomentum Momentum => momentum;
        /// <summary>Launch velocity of the last release (after boost and kick), for tests and debug.</summary>
        public Vector3 LastReleaseVelocity { get; private set; }
        /// <summary>Linear velocity at the last catch (after caps).</summary>
        public Vector3 LastAttachVelocity { get; private set; }
        public float SwingTime { get; private set; }
        public Vector3 Facing => facing;
        public RopeSwingConfig Config => config;

        // ---- JAM-059 state contract ---------------------------------------------------------------
        /// <summary>W/S are sliding the grip along the rope (the swing is calm enough and the rope is climbable).</summary>
        public bool IsClimbing { get; private set; }
        /// <summary>-1 (climbing down) to +1 (climbing up), smoothed; 0 hanging. Drives the RopeClimbSpeed animator parameter.</summary>
        public float ClimbSpeed01 { get; private set; }
        /// <summary>Distance from the anchor to the grip (m).</summary>
        public float GripDistance => momentum.Length;
        /// <summary>The top out onto a ledge is playing (the body follows a scripted path; hands are off the rope).</summary>
        public bool IsToppingOut { get; private set; }
        /// <summary>Length of the RopeTopOut clip in seconds, reported by the animator driver (0 = use config.topOutDuration).</summary>
        public float TopOutClipLength { get; set; }
        /// <summary>Camera aim (flattened forward) used this frame.</summary>
        public Vector3 Aim => aim;
        /// <summary>Runtime toggle for the predicted landing arc (starts from config.showAimIndicator).</summary>
        public bool AimIndicatorEnabled { get; set; }
        /// <summary>Why the last top out was refused ("" when none).</summary>
        public string LastTopOutReason { get; private set; } = "";
        public Vector3 LastTopOutTarget { get; private set; }

        /// <summary>First catch of a chain (from a jump or fall).</summary>
        public event Action<RopeAnchor> RopeGrabbed;
        /// <summary>Let go; arguments are the rope and the launch velocity.</summary>
        public event Action<RopeAnchor, Vector3> RopeReleased;
        /// <summary>Caught another rope shortly after a release or by transfer: momentum carried.</summary>
        public event Action<RopeAnchor> RopeCaught;
        /// <summary>One hand-over-hand cycle of climbing (config.climbCycleMetres): the creak and grab cues.</summary>
        public event Action<RopeAnchor> ClimbCycle;
        /// <summary>The top out started (animator: RopeTopOut).</summary>
        public event Action<RopeAnchor> TopOutStarted;
        /// <summary>The top out finished and she stands on the ledge.</summary>
        public event Action<RopeAnchor> ToppedOut;

        PlayerController controller;
        readonly RopeMomentum momentum = new RopeMomentum();
        Vector3 facing = Vector3.forward;
        float blendTimer;
        float jumpBufferTimer;
        float cooldownTimer;
        float chainTimer;
        RopeAnchor lastReleased;
        float leanVelocity, speedVelocity;
        bool subscribed;
        bool configured;
        RopeAnchor[] found = Array.Empty<RopeAnchor>();

        // JAM-059
        Vector3 aim = Vector3.forward;
        float climbVelocity;
        float climbMetres;
        bool climbArmed;
        float topHold, bottomHold;
        bool topOutRefused, topOutLetGoDone;
        float topOutTime, topOutDuration;
        Vector3 topOutStart, topOutRoot;
        Quaternion topOutStartRot, topOutFace;
        RopeAimIndicator indicator;

        // JAM-065 air grab assist
        RopeAnchor assistRope;
        float assistTime, assistFloorY, assistStartSpeed, assistMaxSpeed;
        /// <summary>The rope the air assist is homing on (null when idle).</summary>
        public RopeAnchor AssistRope => assistRope;
        /// <summary>Height the plan expects the hands to arrive at, for tests and tuning.</summary>
        public float AssistArriveY { get; private set; }
        readonly RaycastHit[] rayHits = new RaycastHit[8];
        readonly Collider[] overlapHits = new Collider[8];

        void Awake() => controller = GetComponent<PlayerController>();

        void OnEnable()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            configured = config != null && controller != null;
            if (!configured)
            {
                Debug.LogError($"{nameof(PlayerRopeSwing)} on '{name}' needs a {nameof(RopeSwingConfig)} and a {nameof(PlayerController)}; disabled.", this);
                enabled = false;
                return;
            }
            controller.Teleported += OnTeleported;
            controller.Jumped += OnJumped;
            controller.AirBoosted += OnAirBoosted;
            subscribed = true;
            AimIndicatorEnabled = config.showAimIndicator;
            ClearState();
            RefreshRopes();
            // JAM-063: the aim arc is off (Lewis 2026-12-06). It is only created when config.showAimIndicator is turned on again.
            if (config.showAimIndicator && indicator == null && !TryGetComponent(out indicator)) indicator = gameObject.AddComponent<RopeAimIndicator>();
        }

        void OnDisable() => Cleanup();
        void OnDestroy() => Cleanup(); // idempotent; older editors only disable direct children on Destroy

        void Cleanup()
        {
            if (subscribed && controller != null)
            {
                controller.Teleported -= OnTeleported;
                controller.Jumped -= OnJumped;
                controller.AirBoosted -= OnAirBoosted;
            }
            subscribed = false;
            if (IsSwinging && controller != null && controller.Mode == PlayerControlMode.RopeSwinging)
            {
                // Disabled mid-swing: hand control back with the plain tangent velocity (no boost), falling.
                Vector3 v = momentum.ReleaseVelocity();
                controller.EndExternalControl(false, new Vector3(v.x, 0f, v.z));
            }
            ClearState();
        }

        void OnTeleported(Vector3 delta) => ClearState();
        void OnAirBoosted() => assistRope = null; // a ledge hop or release impulse owns the air now

        /// <summary>Drops every swing state: the rope visual, the momentum store, timers and outputs. Safe to call at any time.</summary>
        public void ClearState()
        {
            if (CurrentRope != null) CurrentRope.ResetToRest();   // restart: every rope hangs at rest at once
            if (lastReleased != null) lastReleased.ResetToRest();
            IsSwinging = false;
            CurrentRope = null;
            lastReleased = null;
            assistRope = null;
            momentum.Reset();
            SwingLean = 0f;
            SwingSpeed = 0f;
            SwingTime = 0f;
            blendTimer = 0f;
            jumpBufferTimer = 0f;
            cooldownTimer = 0f;
            chainTimer = 0f;
            leanVelocity = 0f;
            speedVelocity = 0f;
            IsClimbing = false;
            ClimbSpeed01 = 0f;
            IsToppingOut = false;
            climbVelocity = 0f; climbMetres = 0f; climbArmed = false;
            topHold = 0f; bottomHold = 0f; topOutRefused = false; topOutTime = 0f;
        }

        /// <summary>Re-scans the loaded scenes for ropes (call after spawning ropes at run time).</summary>
        public void RefreshRopes()
        {
            if (!autoFind && ropes != null && ropes.Length > 0) { found = ropes; return; }
            found = FindObjectsByType<RopeAnchor>(FindObjectsInactive.Exclude);
        }

        Vector3 GripOffset(Quaternion rotation) => config.gripLocal.y > 0.1f ? rotation * config.gripLocal : Vector3.up * config.gripHeight;
        Vector3 Hands() => transform.position + GripOffset(transform.rotation);

        RopeSwingParams BuildParams()
        {
            float g = controller.Config != null ? controller.Config.gravity : 22f;
            return new RopeSwingParams
            {
                gravity = g * config.gravityScale,
                pumpAccel = config.pumpAccel,
                airDamping = config.airDamping,
                maxSwingAngleDeg = config.maxSwingAngle,
                maxAngularSpeed = config.maxAngularSpeed,
                planeDamping = config.planeDamping
            };
        }

        void Update()
        {
            if (!configured || !controller.isActiveAndEnabled) return;
            float dt = Mathf.Min(Time.deltaTime, controller.Config != null ? controller.Config.maxDeltaTime : 0.05f);
            if (dt <= 0f) return;

            if (cooldownTimer > 0f) cooldownTimer -= dt;
            if (chainTimer > 0f) chainTimer -= dt;
            if (blendTimer > 0f) blendTimer -= dt;
            InputAction jump = controller.JumpInput;
            if (jump != null && jump.WasPressedThisFrame()) jumpBufferTimer = config.catchBuffer;
            else if (jumpBufferTimer > 0f) jumpBufferTimer -= dt;

            if (IsSwinging)
            {
                if (controller.Mode != PlayerControlMode.RopeSwinging) ClearState(); // something else ended it (Teleport already did)
                else if (IsToppingOut) TickTopOut(dt);
                else TickSwing(dt, jump);
                return;
            }
            bool ropeUnlocked = AbilityState.Has(Ability.Rope);   // JAM-080: a locked rope is never caught, assisted toward or climbed
            if (assistRope != null)
            {
                if (ropeUnlocked) TickAssist(dt);
                else EndAssist(false);
            }
            if (ropeUnlocked && controller.Mode == PlayerControlMode.Normal && !controller.IsGrounded) TryCatch(jump);
        }

        // ---- Air grab assist (JAM-065) --------------------------------------------------------

        void OnJumped()
        {
            assistRope = null;
            if (!configured || !config.airAssist || controller.Mode != PlayerControlMode.Normal || !AbilityState.Has(Ability.Rope)) return;
            Vector3 v = controller.HorizontalVelocity;
            float speed = v.magnitude;
            bool fast = speed >= config.assistMinSpeed;
            Vector3 hands = Hands();
            Vector3 reference = speed > 1f ? v / speed : FlatOrForward(transform.forward);
            float range = fast ? config.assistRange : config.assistStandingRange;
            float maxSpeed = Mathf.Max(speed + config.assistMaxBoost, config.assistTopSpeed);
            float vy = controller.VerticalVelocity;
            float gUp = controller.Config.gravity, gDown = gUp * controller.Config.fallGravityMultiplier;
            float bestDist = float.MaxValue;
            RopeAnchor bestRope = null;
            float bestY = 0f;
            for (int i = 0; i < found.Length; i++)
            {
                RopeAnchor rope = found[i];
                if (rope == null || !rope.isActiveAndEnabled || !rope.Swingable || rope.IsHeld) continue;
                if (rope == lastReleased && cooldownTimer > 0f) continue;
                Vector3 toLine = rope.AnchorPosition - hands; toLine.y = 0f;
                float d = toLine.magnitude;
                if (d > range || d >= bestDist) continue;
                if (d > 0.5f && Vector3.Angle(reference, toLine) > config.assistConeAngle) continue;
                if (!PlanFor(rope, hands, vy, gUp, gDown, toLine, speed, maxSpeed, hands.y - config.assistMaxDrop, out _, out float arriveY)) continue;
                Vector3 target = new Vector3(rope.AnchorPosition.x, arriveY, rope.AnchorPosition.z);
                if (Physics.Linecast(hands, target, out RaycastHit hit, config.obstructionLayers, QueryTriggerInteraction.Ignore)
                    && !hit.collider.transform.IsChildOf(transform)) continue; // behind a wall
                bestRope = rope; bestDist = d; bestY = arriveY;
            }
            if (bestRope == null) return;
            assistRope = bestRope;
            assistTime = 0f;
            assistFloorY = hands.y - config.assistMaxDrop;
            assistStartSpeed = speed;
            assistMaxSpeed = maxSpeed;
            AssistArriveY = bestY;
            if (config.assistHoldsJumpArc) controller.HoldJumpArc();
        }

        bool PlanFor(RopeAnchor rope, Vector3 hands, float vy, float gUp, float gDown, Vector3 toLine, float speed, float maxSpeed, float floorY,
            out float desiredSpeed, out float arriveY)
        {
            float top = rope.AnchorPosition.y - Mathf.Max(rope.GrabMinDistance, 1f) - 0.1f;
            float bottom = Mathf.Max(floorY, rope.AnchorPosition.y - rope.Length + 0.4f);
            return RopeAirAssist.Plan(hands, vy, gUp, gDown, toLine, speed, config.assistMaxBoost, maxSpeed, top, bottom, out desiredSpeed, out arriveY, out _);
        }

        void EndAssist(bool releaseSteer)
        {
            if (assistRope == null) return;
            assistRope = null;
            if (releaseSteer && controller.Mode == PlayerControlMode.Normal) controller.EndAirSteer();
        }

        void TickAssist(float dt)
        {
            if (controller.Mode != PlayerControlMode.Normal || controller.IsGrounded) { EndAssist(false); return; }
            assistTime += dt;
            RopeAnchor rope = assistRope;
            if (rope == null || !rope.isActiveAndEnabled || rope.IsHeld || assistTime > config.assistMaxTime) { EndAssist(true); return; }
            Vector3 hands = Hands();
            Vector3 toLine = rope.AnchorPosition - hands; toLine.y = 0f;
            Vector3 v = controller.HorizontalVelocity;
            if (toLine.sqrMagnitude < 1e-4f || Vector3.Dot(v, toLine) < 0f) { EndAssist(true); return; } // reached or passed the rope line

            // A deliberate steer away from the rope ends the assist (she can always jump past).
            Vector2 move = controller.MoveInput != null ? controller.MoveInput.ReadValue<Vector2>() : Vector2.zero;
            if (move.sqrMagnitude > 0.25f)
            {
                Vector3 fwd = controller.CameraForwardFlat();
                Vector3 dir = fwd * move.y + Vector3.Cross(Vector3.up, fwd) * move.x;
                if (dir.sqrMagnitude > 0.01f && Vector3.Angle(dir, toLine) > config.assistBreakAngle) { EndAssist(true); return; }
            }

            float gUp = controller.Config.gravity, gDown = gUp * controller.Config.fallGravityMultiplier;
            float speed = v.magnitude;
            if (!PlanFor(rope, hands, controller.VerticalVelocity, gUp, gDown, toLine, speed, assistMaxSpeed, assistFloorY, out float desiredSpeed, out float arriveY))
            { EndAssist(true); return; }
            AssistArriveY = arriveY;
            Vector3 desired = toLine.normalized * desiredSpeed;
            Vector3 next = Vector3.MoveTowards(v, desired, config.assistAccel * dt);
            controller.SteerAir(next);
        }

        // ---- Catch ----------------------------------------------------------------------------

        void TryCatch(InputAction jump)
        {
            bool wantsGrip = config.autoGrabInAir || (jump != null && jump.IsPressed()) || jumpBufferTimer > 0f; // JAM-065: contact is enough
            if (!wantsGrip) return;
            if (TryFindRope(Hands(), null, out RopeAnchor rope)) Attach(rope, false);
        }

        bool TryFindRope(Vector3 hands, RopeAnchor exclude, out RopeAnchor best)
        {
            best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < found.Length; i++)
            {
                RopeAnchor rope = found[i];
                if (rope == null || !rope.isActiveAndEnabled || rope == exclude) continue;
                if (rope == lastReleased && cooldownTimer > 0f) continue;
                if (rope.IsHeld) continue;
                if (!rope.CanCatchAt(hands, rope.CatchRadius(config.catchRadius), out float lateral)) continue;
                if (lateral >= bestDist) continue;
                if (Physics.Linecast(hands, RopePointNear(rope, hands), out RaycastHit hit, config.obstructionLayers, QueryTriggerInteraction.Ignore)
                    && !hit.collider.transform.IsChildOf(transform)) continue;
                best = rope;
                bestDist = lateral;
            }
            return best != null;
        }

        static Vector3 RopePointNear(RopeAnchor rope, Vector3 hands)
        {
            float depth = Mathf.Clamp(rope.AnchorPosition.y - hands.y, rope.GrabMinDistance, rope.Length);
            return rope.AnchorPosition + Vector3.down * depth;
        }

        /// <summary>Catches <paramref name="rope"/> from wherever the player is (tests, cutscenes). Returns false when control cannot be taken.</summary>
        public bool TryAttach(RopeAnchor rope) => configured && AbilityState.Has(Ability.Rope) && !IsSwinging && rope != null && Attach(rope, true);

        bool Attach(RopeAnchor rope, bool forced)
        {
            Vector3 v = controller.HorizontalVelocity + Vector3.up * controller.VerticalVelocity;
            if (v.y < -config.attachMaxDownSpeed) v.y = -config.attachMaxDownSpeed;
            if (v.magnitude > config.attachMaxSpeed) v = v.normalized * config.attachMaxSpeed;
            Vector3 hands = Hands();
            if (!controller.BeginExternalControl(PlayerControlMode.RopeSwinging)) return false;
            assistRope = null;

            momentum.Params = BuildParams();
            momentum.Attach(v, hands - rope.AnchorPosition, FlatOrForward(transform.forward));
            LastAttachVelocity = v;
            Vector3 flat = new Vector3(v.x, 0f, v.z);
            facing = flat.sqrMagnitude > 1f ? flat.normalized : FlatOrForward(transform.forward);
            bool chain = chainTimer > 0f;
            CurrentRope = rope;
            IsSwinging = true;
            SwingTime = 0f;
            blendTimer = config.grabBlendTime;
            SwingLean = 0f; SwingSpeed = 0f; leanVelocity = 0f; speedVelocity = 0f;
            ResetClimbState();
            rope.SetHeld(momentum.BobDirection, 0f, Vector3.zero, DrawLength(rope));
            if (chain) RopeCaught?.Invoke(rope); else RopeGrabbed?.Invoke(rope);
            return true;
        }

        static Vector3 FlatOrForward(Vector3 f)
        {
            f.y = 0f;
            return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
        }

        // ---- Swing ----------------------------------------------------------------------------

        void ResetClimbState()
        {
            IsClimbing = false; ClimbSpeed01 = 0f; climbVelocity = 0f; climbMetres = 0f; climbArmed = false;
            topHold = 0f; bottomHold = 0f; topOutRefused = false; LastTopOutReason = "";
            aim = controller.CameraForwardFlat();
        }

        /// <summary>A climbable rope is drawn full length (it continues below the hands); a swing-only rope ends at the hands.</summary>
        float DrawLength(RopeAnchor rope) => rope.Climbable ? rope.Length : momentum.Length + config.ropeTailBelowGrip;

        void TickSwing(float dt, InputAction jump)
        {
            if (CurrentRope == null || !CurrentRope.isActiveAndEnabled)
            {
                Release(false); // the rope vanished under us: let go with the plain velocity
                return;
            }
            SwingTime += dt;
            RopeAnchor rope = CurrentRope;
            bool settled = blendTimer <= 0f;
            aim = controller.CameraForwardFlat();

            // Input. W/S: climb while the rope is calm (and climbable), otherwise pump (W forward swing, S back swing, timed with the motion). Shift+W/S always pumps. A/D are unused while swinging.
            Vector2 input = Vector2.zero;
            InputAction move = controller.MoveInput;
            if (settled && move != null) input = move.ReadValue<Vector2>();
            float dz = config.inputDeadzone;
            float fwd = input.y;
            bool shift = controller.SprintInput != null && controller.SprintInput.IsPressed();
            float gripSpeed = momentum.TangentVelocity.magnitude;
            bool wasClimbing = IsClimbing;
            bool calm = gripSpeed < (wasClimbing ? config.climbKeepSpeed : config.climbEngageSpeed);
            if (Mathf.Abs(fwd) <= dz && calm) climbArmed = true;     // a key held through the catch or the braking does not start a climb until it is released once
            else if (!calm && !wasClimbing) climbArmed = false;
            bool wantClimb = rope.Climbable && !shift && calm && (climbArmed || wasClimbing) && Mathf.Abs(fwd) > dz;
            IsClimbing = wantClimb;

            // Aimed swing: the plane turns toward the camera's flattened forward.
            if (settled && config.aimSwing && rope.Swingable) momentum.TurnPlaneToward(aim, config.aimTurnRate * dt);
            if (config.planeSteerDegPerSec > 0f && settled && move != null && rope.Swingable)
            {
                float steer = input.x;
                if (Mathf.Abs(steer) > dz)
                    momentum.SteerPlane(steer * config.planeSteerDegPerSec * dt * (Vector3.Dot(facing, momentum.PlaneForward) >= 0f ? 1f : -1f));
            }

            // Climb: slide the grip along the rope. Angular momentum about the anchor is conserved by SetLength; the swing is damped while climbing.
            float climbTarget = wantClimb ? Mathf.Sign(fwd) * Mathf.Clamp01((Mathf.Abs(fwd) - dz) / (1f - dz)) : 0f;
            ClimbSpeed01 = Mathf.SmoothDamp(ClimbSpeed01, climbTarget, ref climbVelocity, config.climbSmoothing, float.PositiveInfinity, dt);
            if (Mathf.Abs(ClimbSpeed01) < 0.001f) ClimbSpeed01 = 0f;
            float len = momentum.Length;
            float minLen = rope.TopStopDistance;
            float maxLen = Mathf.Max(minLen, rope.Length - config.bottomMargin);
            if (ClimbSpeed01 != 0f)
            {
                float want = len + ClimbSpeed01 * (ClimbSpeed01 > 0f ? config.climbSpeed : config.climbDownSpeed) * dt;
                float newLen = Mathf.Clamp(want, Mathf.Min(minLen, len), Mathf.Max(maxLen, len)); // never snaps a grab made past the usual range
                if (Mathf.Abs(newLen - len) > 1e-6f)
                {
                    momentum.SetLength(newLen);
                    climbMetres += Mathf.Abs(newLen - len);
                    while (climbMetres >= config.climbCycleMetres) { climbMetres -= config.climbCycleMetres; ClimbCycle?.Invoke(rope); }
                }
                len = momentum.Length;
            }
            if (wantClimb) momentum.Brake(dt, config.climbSwingDamping);
            bool atTop = len <= minLen + 0.03f;
            bool atBottom = len >= maxLen - 0.03f;
            if (!atTop) { topHold = 0f; topOutRefused = false; }
            if (!atBottom) bottomHold = 0f;
            if (wantClimb && fwd > 0f && atTop && !topOutRefused)
            {
                topHold += dt;
                if (topHold >= config.topOutHold)
                {
                    if (TryBeginTopOut(rope)) return;
                    topOutRefused = true; // probed once; climb down and up again to retry
                }
            }
            else if (wantClimb && fwd < 0f && atBottom)
            {
                bottomHold += dt;
                if (bottomHold >= config.bottomLetGoHold) { LeaveAtBottom(); return; }
            }

            // Swing: pump (W, in time with the motion, toward the aim) and brake (S). A rope that cannot swing just settles.
            float pump = 0f;
            Vector3 pumpDir = Vector3.zero;
            if (!rope.Swingable)
            {
                momentum.Brake(dt, 8f);
            }
            else if (!wantClimb && settled)
            {
                if (Mathf.Abs(fwd) > dz)
                {
                    // Classic pendulum pump (JAM-063): W pushes toward the aim, S pushes away from it, and a push only counts while the swing is moving the same way.
                    // Hold W through the forward swing and S through the back swing (or alternate) to build amplitude both ways.
                    float strength = Mathf.Clamp01((Mathf.Abs(fwd) - dz) / (1f - dz));
                    Vector3 wish = aim * Mathf.Sign(fwd);
                    Vector3 inTan = Vector3.ProjectOnPlane(wish, momentum.BobDirection);
                    Vector3 vTan = momentum.TangentVelocity;
                    float speed = vTan.magnitude;
                    if (speed > config.pumpMinSpeed)
                    {
                        pumpDir = vTan / speed;
                        pump = Mathf.Clamp01(Vector3.Dot(inTan, pumpDir)) * strength;
                    }
                    else if (inTan.sqrMagnitude > 0.01f)
                    {
                        pumpDir = inTan.normalized; // from rest W starts the swing toward the aim, S away from it
                        pump = strength * Mathf.Clamp01(inTan.magnitude);
                    }
                }
                else momentum.Brake(dt, config.idleDamping); // no input: the swing dies away slowly
            }
            momentum.Step(dt, pump, pumpDir);

            // Release (a fresh press) once the grab has settled; a rope in reach takes the momentum instead.
            if (jump != null && jump.WasPressedThisFrame() && SwingTime >= config.minSwingTime && blendTimer <= 0f)
            {
                if (TryTransfer()) return;
                Release(true);
                return;
            }

            // Turn first, then seat the body so the grip point (rotated by the new facing) sits on the rope at the bob.
            UpdateFacingAndOutputs(dt);
            Vector3 anchor = rope.AnchorPosition;
            Vector3 grip = GripOffset(transform.rotation);
            Vector3 targetRoot = anchor + momentum.BobOffset - grip;
            Vector3 before = transform.position;
            CollisionFlags flags = controller.ExternalMove(targetRoot - before);
            Vector3 actualRoot = transform.position;
            if ((actualRoot - targetRoot).sqrMagnitude > 1e-5f)
            {
                Vector3 vNow = momentum.TangentVelocity;
                if ((flags & CollisionFlags.Below) != 0 && vNow.y <= 0.5f)
                {
                    EndOnFloor(vNow);
                    return;
                }
                // Wall or ceiling: re-seat the bob where the body actually is and damp the swing.
                Vector3 rel = actualRoot + grip - anchor;
                if (rel.sqrMagnitude > 1e-4f) momentum.SetBobDirection(rel);
                momentum.ScaleAngular(config.wallDamping);
            }

            float speed01 = momentum.MaxTangentSpeed > 0.01f ? Mathf.Clamp01(momentum.TangentVelocity.magnitude / momentum.MaxTangentSpeed) : 0f;
            rope.SetHeld(momentum.BobDirection, speed01, momentum.TangentVelocity, DrawLength(rope));
        }

        void UpdateFacingAndOutputs(float dt)
        {
            Vector3 v = momentum.TangentVelocity;
            Vector3 flat = new Vector3(v.x, 0f, v.z);
            float flatSpeed = flat.magnitude;
            if (flatSpeed > 0.5f)
            {
                // The swing axis decides the facing; the sign never flips, so a back swing leans back instead of spinning the body round.
                Vector3 axis = flat / flatSpeed;
                if (Vector3.Dot(axis, facing) < 0f) axis = -axis;
                facing = Vector3.RotateTowards(facing, axis, config.facingTurnSpeed * Mathf.Deg2Rad * dt, 0f);
                facing.y = 0f;
                facing = facing.sqrMagnitude > 1e-6f ? facing.normalized : axis;
            }
            else if (config.aimSwing)
            {
                // Hanging or climbing: she faces where the camera looks (the rope face, usually), so turning the camera turns her round the rope.
                facing = Vector3.RotateTowards(facing, aim, config.facingTurnSpeed * 0.5f * Mathf.Deg2Rad * dt, 0f);
                facing.y = 0f;
                facing = facing.sqrMagnitude > 1e-6f ? facing.normalized : aim;
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(facing, Vector3.up), config.facingTurnSpeed * dt);

            float reference = Mathf.Max(0.5f, momentum.MaxTangentSpeed * 0.8f);
            float leanTarget = Mathf.Clamp(Vector3.Dot(flat, facing) / reference, -1f, 1f);
            float speedTarget = momentum.MaxTangentSpeed > 0.01f ? Mathf.Clamp01(v.magnitude / momentum.MaxTangentSpeed) : 0f;
            SwingLean = Mathf.SmoothDamp(SwingLean, leanTarget, ref leanVelocity, config.leanSmoothing, float.PositiveInfinity, dt);
            SwingSpeed = Mathf.SmoothDamp(SwingSpeed, speedTarget, ref speedVelocity, config.leanSmoothing, float.PositiveInfinity, dt);
        }

        // ---- Release, transfer, floor ----------------------------------------------------------

        bool TryTransfer()
        {
            if (!TryFindRope(Hands(), CurrentRope, out RopeAnchor next)) return false;
            // Direct transfer: the grip's velocity carries to the next rope, no boost, no kick, no trip through Normal mode.
            Vector3 v = momentum.ReleaseVelocity();
            if (v.magnitude > config.attachMaxSpeed) v = v.normalized * config.attachMaxSpeed;
            RopeAnchor old = CurrentRope;
            old.SetReleased();
            momentum.Params = BuildParams();
            momentum.Attach(v, Hands() - next.AnchorPosition, facing);
            LastAttachVelocity = v;
            CurrentRope = next;
            lastReleased = old;
            cooldownTimer = config.releaseCooldown;
            SwingTime = 0f;
            blendTimer = config.grabBlendTime;
            ResetClimbState();
            next.SetHeld(momentum.BobDirection, 0f, Vector3.zero, DrawLength(next));
            RopeCaught?.Invoke(next);
            return true;
        }

        /// <summary>
        /// Launch velocity a release would give right now (JAM-059; also what the aim arc draws). Launch: tangent x releaseBoost plus the up kick, with the horizontal part
        /// turned toward the camera aim when the swing moves within about 100 degrees of it; a nearly still hang does a backflip dismount away from the way she faces. JAM-063: the horizontal speed is the real tangent speed at the release moment (releaseBoost 1), no normalisation.
        /// Not a launch: the plain tangent velocity.
        /// </summary>
        public Vector3 PredictRelease(bool launch)
        {
            Vector3 v = momentum.ReleaseVelocity();
            if (!launch) return v;
            Vector3 h = new Vector3(v.x, 0f, v.z);
            float hs = h.magnitude;
            float vy = v.y * config.releaseBoost;
            if (hs < config.dismountBelowSpeed)
            {
                h = -FlatOrForward(transform.forward) * config.dismountSpeed;
            }
            else
            {
                h *= config.releaseBoost;
                hs *= config.releaseBoost;
                Vector3 dir = h / hs;
                Vector3 a = aim.sqrMagnitude > 0.5f ? aim : dir;
                if (Vector3.Dot(dir, a) > -0.17f && config.releaseAimBlend > 0f) // within ~100 degrees of the aim: fly where she is looking
                    dir = Vector3.Slerp(dir, a, config.releaseAimBlend).normalized;
                h = dir * hs;
            }
            return new Vector3(h.x, vy + config.releaseUpKick, h.z);
        }

        /// <summary>Lets go of the rope now (Jump does this). With <paramref name="launch"/> the tangent velocity is boosted, aimed and kicked up; otherwise it is passed on unchanged.</summary>
        public void Release(bool launch)
        {
            if (!IsSwinging || controller.Mode != PlayerControlMode.RopeSwinging) { ClearState(); return; }
            Vector3 v = PredictRelease(launch);
            float up = launch ? v.y : momentum.ReleaseVelocity().y;
            Vector3 horizontal = new Vector3(v.x, 0f, v.z);
            RopeAnchor rope = CurrentRope;

            if (rope != null) rope.SetReleased();
            lastReleased = rope;
            cooldownTimer = config.releaseCooldown;
            chainTimer = config.chainWindow;
            IsSwinging = false;
            CurrentRope = null;
            momentum.Reset();
            SwingLean = 0f; SwingSpeed = 0f; IsClimbing = false; ClimbSpeed01 = 0f;

            controller.EndExternalControl(false, horizontal);
            controller.ApplyAirImpulse(up, horizontal, config.releaseHoldSeconds, true);
            LastReleaseVelocity = new Vector3(horizontal.x, up, horizontal.z);
            RopeReleased?.Invoke(rope, LastReleaseVelocity);
        }

        // ---- Bottom of the rope ------------------------------------------------------------------

        void LeaveAtBottom()
        {
            bottomHold = 0f;
            // Ground close under the soles: step off and stand. Otherwise let go and drop (the player's own colliders do not count).
            Vector3 origin = transform.position + Vector3.up * 0.1f;
            int n = Physics.RaycastNonAlloc(origin, Vector3.down, rayHits, config.stepOffHeight + 0.1f, config.obstructionLayers, QueryTriggerInteraction.Ignore);
            bool ground = false;
            for (int i = 0; i < n && !ground; i++) ground = !rayHits[i].collider.transform.IsChildOf(transform);
            if (ground) EndOnFloor(Vector3.zero);
            else Release(false);
        }

        // ---- Top out -----------------------------------------------------------------------------

        bool TryBeginTopOut(RopeAnchor rope)
        {
            if (!TryResolveTopOut(rope, out Vector3 root, out Quaternion face)) return false;
            IsToppingOut = true;
            IsClimbing = false;
            ClimbSpeed01 = 0f; climbVelocity = 0f;
            topOutTime = 0f;
            topOutDuration = TopOutClipLength > 0.2f ? TopOutClipLength : config.topOutDuration;
            topOutStart = transform.position;
            topOutStartRot = transform.rotation;
            topOutRoot = root;
            topOutFace = face;
            LastTopOutTarget = root;
            topOutLetGoDone = false;      // she keeps the rope until config.topOutLetGo (the clip lets go at frame 26), then it is released and hidden
            TopOutStarted?.Invoke(rope);
            return true;
        }

        void TickTopOut(float dt)
        {
            topOutTime += dt;
            float s = Mathf.Clamp01(topOutTime / Mathf.Max(0.2f, topOutDuration));
            // Up first (until the soles are level with the ledge), then forward over the lip.
            float up = Smooth(Mathf.Clamp01(s / 0.65f));
            float forward = Smooth(Mathf.Clamp01((s - 0.6f) / 0.4f));
            Vector3 total = topOutRoot - topOutStart;
            Vector3 flat = new Vector3(total.x, 0f, total.z);
            Vector3 want = topOutStart + Vector3.up * (total.y * up) + flat * forward;
            controller.ExternalMove(want - transform.position);
            transform.rotation = Quaternion.Slerp(topOutStartRot, topOutFace, Smooth(Mathf.Clamp01(s / 0.5f)));
            if (!topOutLetGoDone && s >= config.topOutLetGo && CurrentRope != null)
            {
                topOutLetGoDone = true;
                CurrentRope.SetReleased();
                CurrentRope.SetVisualHidden(true);
                lastReleased = CurrentRope;
                cooldownTimer = config.releaseCooldown;
            }
            if (s < 1f) return;

            // Reconcile: collision is approximate, the probed standing spot is the truth.
            Vector3 residual = topOutRoot - transform.position;
            if (residual.sqrMagnitude > 1e-6f) controller.ExternalMove(residual);
            if ((topOutRoot - transform.position).sqrMagnitude > 0.03f * 0.03f) controller.SnapTo(topOutRoot, topOutFace);
            transform.rotation = topOutFace;
            RopeAnchor rope = CurrentRope;
            if (rope != null) rope.ResetToRest(); // shows it again, hanging at rest
            IsToppingOut = false;
            IsSwinging = false;
            CurrentRope = null;
            momentum.Reset();
            SwingLean = 0f; SwingSpeed = 0f; IsClimbing = false; ClimbSpeed01 = 0f;
            chainTimer = 0f;
            controller.EndExternalControl(true, Vector3.zero);
            ToppedOut?.Invoke(rope);
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);

        /// <summary>
        /// Standing spot (player root) and facing for a top out from <paramref name="rope"/>. Target mode takes the designer's transform; Auto probes around the anchor:
        /// ground within [anchor - topOutMaxBelowAnchor, anchor + topOutAboveAnchor], flat enough, with standing room, nearest first, preferring the cliff side
        /// (RopeAnchor.TopOutDirection, else the direction of the nearest wall beside the rope at hand height). Sets <see cref="LastTopOutReason"/>.
        /// </summary>
        public bool TryResolveTopOut(RopeAnchor rope, out Vector3 root, out Quaternion face)
        {
            root = default; face = Quaternion.identity;
            LastTopOutReason = "";
            if (rope == null || rope.TopOutMode == RopeTopOutMode.None) { LastTopOutReason = "top out off"; return false; }
            Vector3 anchor = rope.AnchorPosition;
            if (rope.TopOutMode == RopeTopOutMode.Target)
            {
                if (rope.TopOutTarget == null) { LastTopOutReason = "mode Target without a target"; return false; }
                root = rope.TopOutTarget.position;
                face = Quaternion.LookRotation(FlatOrForward(rope.TopOutTarget.forward), Vector3.up);
                return true;
            }

            Vector3 hint = new Vector3(rope.TopOutDirection.x, 0f, rope.TopOutDirection.z);
            if (hint.sqrMagnitude < 1e-4f)
            {
                // Cliff side: the nearest wall beside the rope at hand height.
                Vector3 hand = new Vector3(anchor.x, anchor.y - rope.TopStopDistance, anchor.z);
                float bestWall = 1.4f;
                for (int i = 0; i < 16; i++)
                {
                    Vector3 d = Quaternion.AngleAxis(i * 22.5f, Vector3.up) * Vector3.forward;
                    if (RaycastIgnoringPlayer(hand, d, bestWall, out float dist) && dist < bestWall) { bestWall = dist; hint = d; }
                }
            }
            hint = hint.sqrMagnitude > 1e-4f ? hint.normalized : Vector3.zero;

            // Direction order: the hint first and its neighbours, else the ring starting at north.
            Vector3 baseDir = hint.sqrMagnitude > 0f ? hint : Vector3.forward;
            float minY = anchor.y - config.topOutMaxBelowAnchor;
            float maxY = anchor.y + config.topOutAboveAnchor;
            float startY = maxY + 0.6f;
            float rootY = transform.position.y;
            float r = config.topOutRadius;
            float[] ring = { 0f, 22.5f, -22.5f, 45f, -45f, 67.5f, -67.5f, 90f, -90f, 112.5f, -112.5f, 135f, -135f, 157.5f, -157.5f, 180f };
            float[] distances = { 0.5f, 0.9f, 1.3f, 1.8f, 2.3f, 3f };
            string worst = "no ground within reach";
            for (int di = 0; di < distances.Length; di++)
            {
                float dist = distances[di];
                if (dist > config.topOutReach) break;
                for (int ri = 0; ri < ring.Length; ri++)
                {
                    if (hint.sqrMagnitude <= 0f && ri > 15) break;
                    Vector3 dir = Quaternion.AngleAxis(ring[ri], Vector3.up) * baseDir;
                    Vector3 p = anchor + dir * dist;
                    Vector3 from = new Vector3(p.x, startY, p.z);
                    if (!RaycastGround(from, startY - minY + 0.2f, out RaycastHit hit)) continue;
                    if (hit.normal.y < 0.7f) { worst = "ground too steep"; continue; }
                    if (hit.point.y < minY || hit.point.y > maxY) { worst = "ground out of range"; continue; }
                    if (hit.point.y < rootY + 0.3f) { worst = "ground not above her feet"; continue; }
                    Vector3 stand = hit.point;
                    if (OverlapsWorld(stand + Vector3.up * (r + 0.1f), stand + Vector3.up * (config.topOutHeadroom - r), r)) { worst = "no standing room"; continue; }
                    root = stand;
                    // Face away from the rope (over the ledge); with a hint, along it.
                    Vector3 away = new Vector3(stand.x - anchor.x, 0f, stand.z - anchor.z);
                    if (hint.sqrMagnitude > 0f && away.magnitude < 0.3f) away = hint;
                    face = Quaternion.LookRotation(FlatOrForward(away.sqrMagnitude > 1e-4f ? away : dir), Vector3.up);
                    return true;
                }
            }
            LastTopOutReason = worst;
            return false;
        }

        bool RaycastGround(Vector3 from, float length, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(from, Vector3.down, rayHits, length, config.obstructionLayers, QueryTriggerInteraction.Ignore);
            float bestD = float.MaxValue;
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                if (rayHits[i].collider.transform.IsChildOf(transform) || rayHits[i].distance >= bestD) continue;
                best = rayHits[i]; bestD = rayHits[i].distance; any = true;
            }
            return any;
        }

        bool RaycastIgnoringPlayer(Vector3 from, Vector3 dir, float length, out float distance)
        {
            distance = float.MaxValue;
            int n = Physics.RaycastNonAlloc(from, dir, rayHits, length, config.obstructionLayers, QueryTriggerInteraction.Ignore);
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                if (rayHits[i].collider.transform.IsChildOf(transform) || rayHits[i].distance >= distance) continue;
                distance = rayHits[i].distance; any = true;
            }
            return any;
        }

        bool OverlapsWorld(Vector3 bottom, Vector3 top, float radius)
        {
            int n = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, overlapHits, config.obstructionLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!overlapHits[i].transform.IsChildOf(transform)) return true;
            return false;
        }

        void EndOnFloor(Vector3 tangent)
        {
            // The arc touched the floor: stop swinging safely, standing, with the horizontal speed capped to a run.
            Vector3 horizontal = new Vector3(tangent.x, 0f, tangent.z);
            float cap = controller.Config != null ? controller.Config.sprintSpeed : 7f;
            if (horizontal.magnitude > cap) horizontal = horizontal.normalized * cap;
            RopeAnchor rope = CurrentRope;
            if (rope != null) rope.SetReleased();
            lastReleased = rope;
            cooldownTimer = config.releaseCooldown;
            chainTimer = 0f;
            IsSwinging = false;
            CurrentRope = null;
            momentum.Reset();
            SwingLean = 0f; SwingSpeed = 0f; IsClimbing = false; ClimbSpeed01 = 0f;
            controller.EndExternalControl(true, horizontal);
            RopeReleased?.Invoke(rope, horizontal);
        }
    }
}
