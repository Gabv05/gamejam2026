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

        /// <summary>First catch of a chain (from a jump or fall).</summary>
        public event Action<RopeAnchor> RopeGrabbed;
        /// <summary>Let go; arguments are the rope and the launch velocity.</summary>
        public event Action<RopeAnchor, Vector3> RopeReleased;
        /// <summary>Caught another rope shortly after a release or by transfer: momentum carried.</summary>
        public event Action<RopeAnchor> RopeCaught;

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
            subscribed = true;
            ClearState();
            RefreshRopes();
        }

        void OnDisable() => Cleanup();
        void OnDestroy() => Cleanup(); // idempotent; older editors only disable direct children on Destroy

        void Cleanup()
        {
            if (subscribed && controller != null) controller.Teleported -= OnTeleported;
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

        /// <summary>Drops every swing state: the rope visual, the momentum store, timers and outputs. Safe to call at any time.</summary>
        public void ClearState()
        {
            if (CurrentRope != null) CurrentRope.ResetToRest();   // restart: every rope hangs at rest at once
            if (lastReleased != null) lastReleased.ResetToRest();
            IsSwinging = false;
            CurrentRope = null;
            lastReleased = null;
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
                else TickSwing(dt, jump);
                return;
            }
            if (controller.Mode == PlayerControlMode.Normal && !controller.IsGrounded) TryCatch(jump);
        }

        // ---- Catch ----------------------------------------------------------------------------

        void TryCatch(InputAction jump)
        {
            bool wantsGrip = (jump != null && jump.IsPressed()) || jumpBufferTimer > 0f;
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
        public bool TryAttach(RopeAnchor rope) => configured && !IsSwinging && rope != null && Attach(rope, true);

        bool Attach(RopeAnchor rope, bool forced)
        {
            Vector3 v = controller.HorizontalVelocity + Vector3.up * controller.VerticalVelocity;
            if (v.y < -config.attachMaxDownSpeed) v.y = -config.attachMaxDownSpeed;
            if (v.magnitude > config.attachMaxSpeed) v = v.normalized * config.attachMaxSpeed;
            Vector3 hands = Hands();
            if (!controller.BeginExternalControl(PlayerControlMode.RopeSwinging)) return false;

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
            rope.SetHeld(momentum.BobDirection, 0f, Vector3.zero, momentum.Length + config.ropeTailBelowGrip);
            if (chain) RopeCaught?.Invoke(rope); else RopeGrabbed?.Invoke(rope);
            return true;
        }

        static Vector3 FlatOrForward(Vector3 f)
        {
            f.y = 0f;
            return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
        }

        // ---- Swing ----------------------------------------------------------------------------

        void TickSwing(float dt, InputAction jump)
        {
            if (CurrentRope == null || !CurrentRope.isActiveAndEnabled)
            {
                Release(false); // the rope vanished under us: let go with the plain velocity
                return;
            }
            SwingTime += dt;

            // Pump: movement keys relative to the facing along the swing, never the camera.
            float pump = 0f;
            Vector3 pumpDir = Vector3.zero;
            InputAction move = controller.MoveInput;
            if (blendTimer <= 0f && move != null)
            {
                Vector2 input = move.ReadValue<Vector2>();
                float mag = input.magnitude;
                if (mag > config.inputDeadzone)
                {
                    float strength = Mathf.Clamp01((mag - config.inputDeadzone) / (1f - config.inputDeadzone));
                    Vector3 right = Vector3.Cross(Vector3.up, facing);
                    Vector3 wish = (facing * input.y + right * input.x).normalized;
                    Vector3 inTan = Vector3.ProjectOnPlane(wish, momentum.BobDirection);
                    Vector3 vTan = momentum.TangentVelocity;
                    float speed = vTan.magnitude;
                    if (speed > config.pumpMinSpeed)
                    {
                        // Only pushes in time with the swing count: the input must line up with the motion.
                        pumpDir = vTan / speed;
                        pump = Mathf.Clamp01(Vector3.Dot(inTan, pumpDir)) * strength;
                    }
                    else if (inTan.sqrMagnitude > 0.01f)
                    {
                        pumpDir = inTan.normalized; // from rest a key starts the swing its own way
                        pump = strength * Mathf.Clamp01(inTan.magnitude);
                    }
                }
            }
            if (config.planeSteerDegPerSec > 0f && blendTimer <= 0f && move != null)
            {
                float steer = move.ReadValue<Vector2>().x;
                if (Mathf.Abs(steer) > config.inputDeadzone)
                    momentum.SteerPlane(steer * config.planeSteerDegPerSec * dt * (Vector3.Dot(facing, momentum.PlaneForward) >= 0f ? 1f : -1f));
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
            Vector3 anchor = CurrentRope.AnchorPosition;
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
            CurrentRope.SetHeld(momentum.BobDirection, speed01, momentum.TangentVelocity, momentum.Length + config.ropeTailBelowGrip);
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
            next.SetHeld(momentum.BobDirection, 0f, Vector3.zero, momentum.Length + config.ropeTailBelowGrip);
            RopeCaught?.Invoke(next);
            return true;
        }

        /// <summary>Lets go of the rope now (Jump does this). With <paramref name="launch"/> the tangent velocity is boosted and kicked up; otherwise it is passed on unchanged.</summary>
        public void Release(bool launch)
        {
            if (!IsSwinging || controller.Mode != PlayerControlMode.RopeSwinging) { ClearState(); return; }
            Vector3 v = momentum.ReleaseVelocity();
            if (launch) v *= config.releaseBoost;
            float up = v.y + (launch ? config.releaseUpKick : 0f);
            Vector3 horizontal = new Vector3(v.x, 0f, v.z);
            RopeAnchor rope = CurrentRope;

            if (rope != null) rope.SetReleased();
            lastReleased = rope;
            cooldownTimer = config.releaseCooldown;
            chainTimer = config.chainWindow;
            IsSwinging = false;
            CurrentRope = null;
            momentum.Reset();
            SwingLean = 0f; SwingSpeed = 0f;

            controller.EndExternalControl(false, horizontal);
            controller.ApplyAirImpulse(up, horizontal, config.releaseHoldSeconds, true);
            LastReleaseVelocity = new Vector3(horizontal.x, up, horizontal.z);
            RopeReleased?.Invoke(rope, LastReleaseVelocity);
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
            SwingLean = 0f; SwingSpeed = 0f;
            controller.EndExternalControl(true, horizontal);
            RopeReleased?.Invoke(rope, horizontal);
        }
    }
}
