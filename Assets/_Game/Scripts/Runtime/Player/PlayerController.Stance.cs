using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam
{
    /// <summary>
    /// JAM-051 part 2: combat stance. While an aim / guard input is held (right mouse button, gamepad left trigger: Player/Aim) or for
    /// <see cref="combatStanceLinger"/> seconds after any knife swing, the body keeps facing the camera's flattened forward and movement is
    /// camera-relative, so a diagonal key moves her diagonally relative to her facing. The animator plays the 8-way strafe blend tree (Stance, StrafeX, StrafeY,
    /// fed by PlayerAnimatorDriver). Speed is capped to the strafe run speed (strafeSpeedRun x CharacterScale), or the strafe walk speed with the Walk modifier.
    /// Sprint is IGNORED in stance (she stays in stance at strafe run speed; leaving the stance on a sprint press would spin her to face the move direction mid-fight).
    /// Turn-in-place does not run in stance. Outside stance everything is exactly as before. Needs the controller's Stance / StrafeX / StrafeY parameters
    /// (PlayerAnimatorDriver sets <see cref="StanceClipsAvailable"/>); without them the stance stays off.
    /// </summary>
    public sealed partial class PlayerController
    {
        [Header("Combat stance (JAM-051 part 2)")]
        [Tooltip("Master switch. Off = no stance, normal movement only.")]
        [SerializeField] bool combatStanceEnabled = true;
        [Tooltip("Optional Player/Aim action (right mouse button, gamepad left trigger). Held = combat stance.")]
        [SerializeField] InputActionReference aimAction;
        [Tooltip("Seconds the stance stays on after the last knife swing (JAM-068: 0.35; was 3 s, which read as a long cooldown after one swing). A Sprint press while moving ends it at once.")]
        [SerializeField, Min(0f)] float combatStanceLinger = 0.35f;
        [Tooltip("Degrees per second the body turns to face the camera in stance.")]
        [SerializeField, Min(1f)] float stanceTurnSpeed = 540f;
        [Tooltip("Strafe walk speed (m/s at character scale 1; the clips travel at 1.5). Used with the Walk modifier. Multiplied by CharacterScale.")]
        [SerializeField, Min(0.1f)] float strafeSpeedWalk = 1.5f;
        [Tooltip("Strafe run speed (m/s at character scale 1; the clips travel at 4.0). The stance speed cap. Multiplied by CharacterScale.")]
        [SerializeField, Min(0.1f)] float strafeSpeedRun = 4f;

        float stanceTimer;

        /// <summary>The combat stance is on right now (Normal mode only).</summary>
        public bool InCombatStance { get; private set; }
        /// <summary>Set by PlayerAnimatorDriver: the controller has the Stance / StrafeX / StrafeY parameters and the Strafe state.</summary>
        public bool StanceClipsAvailable { get; set; }
        /// <summary>Set by PlayerAnimatorDriver each frame: 0..1 phase of the strafe cycle (left foot plants at 0.0, right at 0.5), or -1 when the strafe state is not playing.</summary>
        public float StrafePhase { get; set; } = -1f;
        public float StrafeSpeedWalk => strafeSpeedWalk;
        public float StrafeSpeedRun => strafeSpeedRun;
        /// <summary>Seconds of stance left after the last swing (0 while aim is held or no swing happened).</summary>
        public float StanceLingerRemaining => Mathf.Max(0f, stanceTimer);

        float StanceTopSpeed => (WalkModifierHeld ? strafeSpeedWalk : strafeSpeedRun) * CharacterScale;

        void EnableAim() { if (aimAction != null && aimAction.action != null) aimAction.action.Enable(); }
        void DisableAim() { if (aimAction != null && aimAction.action != null) aimAction.action.Disable(); }

        void TickStance(float dt)
        {
            if (!meleeResolved) { meleeRef = GetComponent<PlayerMelee>(); meleeResolved = true; }
            if (meleeRef != null && meleeRef.IsSwinging && AbilityState.Has(Ability.Knife)) stanceTimer = combatStanceLinger; // JAM-080: the knife-driven linger needs the knife
            else if (stanceTimer > 0f) stanceTimer -= dt;
            bool aimHeld = aimAction != null && aimAction.action != null && aimAction.action.IsPressed();
            // JAM-068: sprinting off cancels the lingering stance (not an aim hold, not mid-swing).
            if (!aimHeld && stanceTimer > 0f && !(meleeRef != null && meleeRef.IsSwinging) && sprintAction != null && sprintAction.action.IsPressed()
                && moveAction != null && moveAction.action.ReadValue<Vector2>().sqrMagnitude > 0.25f) stanceTimer = 0f;
            InCombatStance = combatStanceEnabled && StanceClipsAvailable && Mode == PlayerControlMode.Normal && (aimHeld || stanceTimer > 0f);
        }

        void ResetStance()
        {
            stanceTimer = 0f;
            InCombatStance = false;
        }

        /// <summary>Stance facing: turn toward the camera's flattened forward.</summary>
        void RotateToCamera(float dt)
        {
            pendingTimer = 0f;
            Vector3 f = CameraForwardFlat();
            Quaternion goal = Quaternion.LookRotation(f, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, goal, stanceTurnSpeed * dt);
        }
    }
}
