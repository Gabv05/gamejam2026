using System;
using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// JAM-048: turn-in-place. When the player stands (grounded, Normal mode, speed near 0) and the wanted facing is far from the body yaw, the nearest
    /// TurnL/R 45/90/180 clip plays and the clip's root yaw (Animator.deltaRotation, forwarded by PlayerAnimatorDriver.OnAnimatorMove) rotates the body:
    /// the script does NOT also rotate while the clip runs. Movement is held during the turn. Held movement input hands over to normal locomotion once the
    /// remaining angle drops under <see cref="turnInterruptAngle"/> (no input lag), a released input finishes the turn, melee / jump / any module cancels it.
    /// Smaller angles keep the short scripted turn (<see cref="PlayerController.Rotate"/>).
    /// Needs the animator controller's Turning / TurnClip parameters and Turn-tagged states; without them (Adventurer controller) the feature stays off.
    /// </summary>
    public sealed partial class PlayerController
    {
        // 1 = L45, 2 = R45, 3 = L90, 4 = R90, 5 = L180, 6 = R180 (0 = none). Left is negative yaw.
        public static readonly float[] TurnNominalYaw = { 0f, -45f, 45f, -90f, 90f, -180f, 180f };
        /// <summary>Normalised time at which the clip hands back to Idle (after the last foot plant).</summary>
        public static readonly float[] TurnExitTimes = { 0f, 0.86f, 0.86f, 0.89f, 0.89f, 0.94f, 0.94f };
        public static readonly string[] TurnClipNames = { "", "TurnL45", "TurnR45", "TurnL90", "TurnR90", "TurnL180", "TurnR180" };

        [Header("Turn in place (JAM-048)")]
        [Tooltip("Master switch. Off = the old scripted turn only.")]
        [SerializeField] bool turnInPlaceEnabled = true;
        [Tooltip("When ON and there is no move input, rotating the camera more than cameraTurnAngle away from the body steps her round to face the camera forward. Default OFF (keys are movement-key relative, not camera relative).")]
        [SerializeField] bool turnToCameraWhenIdle = false;
        [Tooltip("Absolute floor: angles below this never use a clip (short scripted turn instead).")]
        [SerializeField, Range(5f, 60f)] float turnMinAngle = 20f;
        [Tooltip("With a movement key held from standing, the turn clip is used only when the wanted direction is at least this far from the facing (smaller turns rotate fast and run at once).")]
        [SerializeField, Range(20f, 170f)] float inputTurnMinAngle = 60f;
        [Tooltip("Camera-driven turn (turnToCameraWhenIdle): body-to-camera angle that triggers a step round.")]
        [SerializeField, Range(20f, 170f)] float cameraTurnAngle = 60f;
        [Tooltip("Angles below this use the 45 clip, then the 90 clip below turn90Max, else the 180 clip.")]
        [SerializeField, Range(30f, 100f)] float turn45Max = 67.5f;
        [SerializeField, Range(90f, 170f)] float turn90Max = 135f;
        [Tooltip("A held movement key ends the turn (into locomotion) once the body is within this angle of the wanted direction. Higher = starts running sooner, less of the step shows.")]
        [SerializeField, Range(10f, 120f)] float turnInterruptAngle = 45f;
        [Tooltip("A turn only starts below this horizontal speed (m/s).")]
        [SerializeField, Min(0f)] float turnMaxStartSpeed = 0.6f;
        [Tooltip("The clip yaw is scaled by wantedAngle / nominalAngle inside this range so the body lands on the target; outside it the scripted sync finishes the rest.")]
        [SerializeField] Vector2 turnYawScaleLimits = new Vector2(0.7f, 1.4f);

        /// <summary>A turn clip is playing or about to (movement and scripted rotation are held).</summary>
        public bool IsTurningInPlace => turnPhase != 0;
        /// <summary>1..6 while turning (see <see cref="TurnClipNames"/>), else 0.</summary>
        public int TurnClipIndex => turnClip;
        /// <summary>Set by PlayerAnimatorDriver: the controller has Turning/TurnClip parameters and Turn states.</summary>
        public bool TurnClipsAvailable { get; set; }
        /// <summary>Set by PlayerAnimatorDriver each frame: the animator is in Idle/Locomotion, so a turn may start.</summary>
        public bool TurnAnimReady { get; set; }
        /// <summary>Set by PlayerAnimatorDriver each frame: a Turn state is current or being blended in.</summary>
        public bool TurnAnimPlaying { get; set; }
        /// <summary>Set by PlayerAnimatorDriver each frame: normalised time of that Turn state.</summary>
        public float TurnAnimTime { get; set; }
        /// <summary>Yaw (degrees, signed, after scaling) applied from the clip so far in the current / last turn.</summary>
        public float TurnYawApplied => turnApplied;
        public bool TurnToCameraWhenIdle { get => turnToCameraWhenIdle; set => turnToCameraWhenIdle = value; }
        /// <summary>Raised when a turn clip starts: clip index, signed angle to the target (degrees).</summary>
        public event Action<int, float> TurnStarted;
        /// <summary>Raised when a turn ends: true when it was cancelled (jump, melee, module) rather than finished or handed to locomotion.</summary>
        public event Action<bool> TurnEnded;

        int turnPhase;            // 0 none, 1 clip requested (waiting for the animator), 2 clip playing
        int turnClip;
        float turnTimer;
        float turnScale = 1f;
        float turnApplied;
        Vector3 turnTarget;       // flat unit direction the turn is heading for (follows a held movement key)
        Vector3 pendingFacing;    // flat unit direction the scripted sync finishes after a clip, no input held
        float pendingTimer;
        PlayerMelee meleeRef;
        bool meleeResolved;

        float YawTo(Vector3 dir)
        {
            Vector3 f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (f.sqrMagnitude < 1e-6f) return 0f;
            return Vector3.SignedAngle(f, dir, Vector3.up);
        }

        /// <summary>Called every Normal-mode frame before movement. Returns true while the body is held for a turn clip.</summary>
        bool UpdateTurnInPlace(float dt, Vector3 desiredDir, bool hasInput)
        {
            if (!turnInPlaceEnabled || !TurnClipsAvailable)
            {
                if (turnPhase != 0) EndTurn(true);
                return false;
            }
            if (!meleeResolved) { meleeRef = GetComponent<PlayerMelee>(); meleeResolved = true; }
            bool abort = !IsGrounded || graceActive || onSteepSlope || hitStunTimer > 0f || InCombatStance || (meleeRef != null && meleeRef.IsSwinging);

            if (turnPhase != 0)
            {
                if (abort) { EndTurn(true); return false; }
                if (hasInput) turnTarget = desiredDir;
                turnTimer += dt;
                if (turnPhase == 1)
                {
                    if (TurnAnimPlaying) turnPhase = 2;
                    else if (turnTimer > 0.35f) { EndTurn(true); return false; } // the animator never entered the clip: give up cleanly
                }
                if (turnPhase == 2)
                {
                    if (!TurnAnimPlaying || TurnAnimTime >= TurnExitTimes[turnClip]) { EndTurn(false); return false; }
                    if (hasInput && Mathf.Abs(YawTo(turnTarget)) <= turnInterruptAngle) { EndTurn(false); return false; } // start running now
                }
                return true;
            }

            if (abort || !TurnAnimReady || horizontalVelocity.magnitude > turnMaxStartSpeed) return false;
            Vector3 target; float minAngle;
            if (hasInput) { target = desiredDir; minAngle = Mathf.Max(turnMinAngle, inputTurnMinAngle); }
            else if (turnToCameraWhenIdle) { target = CameraForwardFlat(); minAngle = Mathf.Max(turnMinAngle, cameraTurnAngle); }
            else return false;

            float angle = YawTo(target);
            float abs = Mathf.Abs(angle);
            if (abs < minAngle) return false;

            int size = abs < turn45Max ? 0 : (abs < turn90Max ? 1 : 2);
            turnClip = 1 + size * 2 + (angle > 0f ? 1 : 0);
            turnScale = Mathf.Clamp(abs / Mathf.Abs(TurnNominalYaw[turnClip]), turnYawScaleLimits.x, turnYawScaleLimits.y);
            turnTarget = target;
            turnPhase = 1;
            turnTimer = 0f;
            turnApplied = 0f;
            pendingTimer = 0f;
            TurnStarted?.Invoke(turnClip, angle);
            return true;
        }

        void EndTurn(bool cancelled)
        {
            if (turnPhase == 0) return;
            turnPhase = 0;
            turnClip = 0;
            // A finished or handed-over turn closes any remaining angle with the short scripted rotation (also when the key was released).
            if (!cancelled && turnTarget.sqrMagnitude > 0.5f) { pendingFacing = turnTarget; pendingTimer = 0.6f; }
            else pendingTimer = 0f;
            TurnEnded?.Invoke(cancelled);
        }

        /// <summary>Called from PlayerAnimatorDriver.OnAnimatorMove with Animator.deltaRotation while a turn runs. The only thing that rotates the body then.</summary>
        public void ApplyTurnRotation(Quaternion delta)
        {
            if (turnPhase == 0) return;
            float yaw = Mathf.DeltaAngle(0f, delta.eulerAngles.y) * turnScale;
            transform.Rotate(0f, yaw, 0f, Space.World);
            turnApplied += yaw;
        }

        /// <summary>No input held: finish what is left of a turn (short scripted rotation toward the stored facing).</summary>
        void SyncPendingFacing(float dt)
        {
            if (pendingTimer <= 0f) return;
            pendingTimer -= dt;
            Quaternion goal = Quaternion.LookRotation(pendingFacing, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, goal, config.turnSpeed * dt);
            if (Quaternion.Angle(transform.rotation, goal) < 0.5f) pendingTimer = 0f;
        }
    }
}
