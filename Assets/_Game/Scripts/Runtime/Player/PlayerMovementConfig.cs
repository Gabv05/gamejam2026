using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// All tunable movement values for <see cref="PlayerController"/>. Definition data only:
    /// per-run state lives on the controller instance, never here.
    /// </summary>
    [CreateAssetMenu(menuName = "GameJam/Player Movement Config", fileName = "PlayerMovementConfig")]
    public sealed class PlayerMovementConfig : ScriptableObject
    {
        [Header("Ground speed (m/s)")]
        [Min(0.1f)] public float walkSpeed = 4f;
        [Min(0.1f)] public float sprintSpeed = 7f;

        [Header("Acceleration (m/s^2)")]
        [Min(0.1f)] public float groundAcceleration = 25f;
        [Min(0.1f)] public float groundDeceleration = 32f;
        [Tooltip("Fraction of ground acceleration/deceleration available in the air.")]
        [Range(0f, 1f)] public float airControl = 0.3f;

        [Header("Turning")]
        [Tooltip("Degrees per second toward the move direction while grounded.")]
        [Min(1f)] public float turnSpeed = 600f;
        [Tooltip("Multiplier on turnSpeed while airborne.")]
        [Range(0f, 1f)] public float airTurnMultiplier = 0.4f;
        [Tooltip("Stick/key magnitude below which the character does not turn or move.")]
        [Range(0f, 0.5f)] public float inputDeadzone = 0.1f;

        [Header("Jump")]
        [Min(0.1f)] public float jumpHeight = 1.5f;
        [Tooltip("Seconds after leaving ground (walking off a ledge) during which a jump still works.")]
        [Min(0f)] public float coyoteTime = 0.08f;
        [Tooltip("Seconds a jump press is remembered before landing.")]
        [Min(0f)] public float jumpBufferTime = 0.15f;
        [Tooltip("Upward velocity is multiplied by this once when jump is released while rising.")]
        [Range(0f, 1f)] public float jumpCutMultiplier = 0.45f;

        [Tooltip("Impact speed (m/s) at or above which a landing is a hard 'impact' landing: it plays Land and starts the cooldown below. Below it (a normal jump landing, about 10 m/s for a 1.5 m jump) there is no Land pose and no cooldown, so run-jump-run-jump chains. Roll threshold is higher.")]
        [Min(0f)] public float landImpactSpeedThreshold = 11.5f;
        [Tooltip("Seconds jumping is blocked after a medium-distance fall (impact between landImpactSpeedThreshold and the roll threshold). Presses in this window are ignored, not buffered. Light landings and rolls set no cooldown. Ledge pull-up and vault are unaffected.")]
        [Min(0f)] public float jumpCooldownAfterLand = 0.6f;

        [Header("Gravity")]
        [Min(0.1f)] public float gravity = 22f;
        [Tooltip("Extra gravity multiplier while falling (snappier descent).")]
        [Min(1f)] public float fallGravityMultiplier = 1.6f;
        [Min(1f)] public float maxFallSpeed = 35f;
        [Tooltip("Small downward speed held while grounded so the controller stays glued to slopes and steps.")]
        [Min(0f)] public float groundStickSpeed = 3f;
        [Tooltip("Airborne time before a ground contact raises the Landed event (filters edge flicker).")]
        [Min(0f)] public float minAirTimeForLanding = 0.08f;
        [Tooltip("After ground contact is lost while not rising, the player still counts as grounded for this long. Hides one-frame contact drops (step edges, slope seams) that flicker Grounded. Walking off a ledge becomes a fall after this delay.")]
        [Min(0f)] public float groundLossGrace = 0.05f;

        [Header("Slopes and steps")]
        [Range(1f, 89f)] public float slopeLimit = 50f;
        [Min(0f)] public float stepOffset = 0.4f;
        [Tooltip("Slide down surfaces steeper than slopeLimit.")]
        public bool slideOnSteepSlopes = true;
        [Min(0f)] public float steepSlideSpeed = 6f;
        [Tooltip("How far below the capsule bottom a ground probe reaches.")]
        [Min(0.01f)] public float groundProbeDistance = 0.1f;
        [Tooltip("Speed cap in m/s while the Walk modifier (Left Ctrl) is held. 1.333 is the true speed of the WalkSlow clip.")]
        [Min(0.1f)] public float walkModifierSpeed = 1.333f;
        [Tooltip("The CharacterController rests skinWidth above the floor. The Visual child is lowered by skinWidth times this factor so the soles touch the floor. 0 disables; 1 closes the gap exactly.")]
        [Min(0f)] public float visualSkinCompensation = 1f;
        [Tooltip("A contact steeper than slopeLimit (a block corner under the capsule rim, or a grazing probe) only counts as unwalkable after it has lasted this long, so the edge of a platform does not flicker between grounded and falling.")]
        [Min(0f)] public float steepContactDebounce = 0.1f;
        [Tooltip("Radius of the narrow probe under the capsule centre that decides whether there is real ground to stand on or jump from. Smaller than the capsule radius, so a rim contact (centre past the ledge edge, only the rounded bottom touching) does not count. Lowering it makes the player fall off edges sooner.")]
        [Range(0.05f, 0.4f)] public float groundSupportRadius = 0.25f;
        [Tooltip("Seconds a rim-only contact (no ground under the capsule centre) still counts as grounded. Covers stair lips and step edges. After it the player is airborne and slides off the edge.")]
        [Min(0f)] public float rimGroundGrace = 0.15f;
        public LayerMask groundLayers = ~0;

        [Header("Leap (running or walking jump)")]
        [Tooltip("Horizontal speed (m/s) at take-off at or above which a jump, or a walk-off, is a leap (JumpLeap/FallLeap clips) instead of the stationary Jump/Fall.")]
        [Min(0f)] public float leapMinSpeed = 2.5f;

        [Header("Roll after a long fall")]
        [Tooltip("Impact speed (m/s, from Landed) at or above which a roll replaces Land. Free fall here is v = sqrt(2 * gravity * fallGravityMultiplier * drop): " +
                 "14 m/s is about a 2.8 m drop (a 3 m drop measures 14.4 because contact is detected a frame late); a normal 1.5 m jump lands near 10 m/s.")]
        [Min(0f)] public float rollImpactSpeedThreshold = 14f;
        [Tooltip("Impacts above this fall too hard to roll out of and play plain Land. Default equals maxFallSpeed, so it never triggers unless lowered. No damage is applied.")]
        [Min(0f)] public float rollMaxImpact = 35f;
        [Tooltip("Roll length in metres when no ClimbUp/Roll root-motion clip is available (placeholder path).")]
        [Min(0.1f)] public float rollFallbackDistance = 2f;
        [Tooltip("Roll duration in seconds when no clip is available.")]
        [Min(0.1f)] public float rollFallbackDuration = 0.7f;
        [Tooltip("Safety: a roll is ended after clip length (or fallback duration) plus this many seconds.")]
        [Min(0.1f)] public float rollTimeoutMargin = 0.75f;
        [Tooltip("Minimum horizontal speed handed back to normal movement when a roll ends (m/s). The exit speed is max(this, landing speed * rollExitSpeedFactor), capped at sprintSpeed.")]
        [Min(0f)] public float rollExitSpeed = 2.5f;
        [Tooltip("With no input, the exit speed bleeds off at this rate (m/s^2) instead of the normal ground deceleration, so the roll runs out into Locomotion. Input cancels it.")]
        [Min(0.1f)] public float rollExitDeceleration = 12f;
        [Tooltip("Fraction of the landing horizontal speed kept when the roll ends.")]
        [Range(0f, 1.5f)] public float rollExitSpeedFactor = 1f;
        [Tooltip("Degrees per second the body turns toward the camera-forward roll direction (1080 = 180 degrees in about 0.17 s).")]
        [Min(1f)] public float rollTurnSpeed = 1080f;
        [Tooltip("Playback speed of the Roll clip (1 = authored 0.8 s).")]
        [Min(0.1f)] public float rollPlaybackSpeed = 1.2f;
        [Tooltip("Horizontal metres the unscaled Roll clip travels (measured root motion).")]
        [Min(0.1f)] public float rollClipDistance = 2f;
        [Tooltip("The roll always covers at least this many metres, and at least landing speed * roll duration.")]
        [Min(0f)] public float rollMinDistance = 2f;
        [Tooltip("Multiplier on landing speed * roll duration when sizing the roll distance. The first blend frames of the Roll state travel less than the clip average, so 1.1 keeps the average forward speed at or above the landing speed.")]
        [Range(1f, 1.5f)] public float rollMomentumMargin = 1.1f;
        [Tooltip("Upper limit on how much the clip's root motion is stretched to carry landing momentum.")]
        [Min(1f)] public float rollMaxDistanceScale = 3f;

        [Header("Safety")]
        [Tooltip("Frame time is clamped to this so a hitch cannot launch the character.")]
        [Min(0.01f)] public float maxDeltaTime = 0.05f;

        /// <summary>Initial upward speed that reaches <see cref="jumpHeight"/> under <see cref="gravity"/>.</summary>
        public float JumpVelocity => Mathf.Sqrt(2f * gravity * jumpHeight);
    }
}
