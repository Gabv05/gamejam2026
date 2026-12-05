using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Tunables for the rope swing (JAM-021). Shared by every rope and the player's <see cref="PlayerRopeSwing"/>; per-run state lives on the instances.
    /// Spec: Docs/Mechanics/RopeSwing.md. Units are metres, seconds and radians unless a field says degrees.
    /// </summary>
    [CreateAssetMenu(fileName = "RopeSwingConfig", menuName = "GameJam/Rope Swing Config")]
    public sealed class RopeSwingConfig : ScriptableObject
    {
        [Header("Pendulum")]
        [Tooltip("Swing gravity as a fraction of PlayerMovementConfig.gravity (22). Lower = slower, floatier swings.")]
        [Range(0.2f, 1.5f)] public float gravityScale = 0.7f;
        [Tooltip("Tangential acceleration (m/s^2) while pumping with the swing.")]
        [Min(0f)] public float pumpAccel = 5f;
        [Tooltip("Exponential drag on the angular velocity, 1/s. Small: the swing keeps going without pumping.")]
        [Min(0f)] public float airDamping = 0.04f;
        [Tooltip("Largest swing angle from straight down, degrees. Pumping stops approaching it; anything beyond is clamped.")]
        [Range(10f, 89f)] public float maxSwingAngle = 75f;
        [Tooltip("Hard cap on angular speed, rad/s.")]
        [Min(0.1f)] public float maxAngularSpeed = 3f;
        [Tooltip("Below this tangent speed (m/s) a movement key starts a swing in its own direction instead of needing to match the motion.")]
        [Min(0f)] public float pumpMinSpeed = 0.4f;
        [Range(0f, 0.5f)] public float inputDeadzone = 0.1f;
        [Tooltip("JAM-036: sideways swing motion (and bob offset from the swing plane) decays at this rate, 1/s, so the swing goes forward and back instead of in circles. 0 = free spherical pendulum.")]
        [Min(0f)] public float planeDamping = 10f;
        [Tooltip("JAM-036 (optional): degrees per second that A/D turns the swing plane to steer toward the next rope. 0 = off.")]
        [Min(0f)] public float planeSteerDegPerSec = 0f;

        [Header("Catch")]
        [Tooltip("The hands must be within this distance of the rope line to catch it (metres). A RopeAnchor can override it.")]
        [Min(0.1f)] public float catchRadius = 1.2f;
        [Tooltip("Height of the grip above the player root (soles). The body hangs this far below the pendulum bob.")]
        [Min(0.5f)] public float gripHeight = 1.75f;
        [Tooltip("Grip point on the rope in player space (root at the soles, Visual and model offsets included; modeller contract (0.040, 1.927, 0.071) + 0.01 model offset). The body is placed so this point sits on the rope at the bob. Zero Y falls back to gripHeight straight above the root.")]
        public Vector3 gripLocal = new Vector3(0.040f, 1.937f, 0.071f);
        [Tooltip("The held rope is drawn only this far below the grip point (m), so it ends at the hands instead of running through the hat brim and the swinging legs. Negative = shorter than the grip.")]
        public float ropeTailBelowGrip = 0.12f;
        [Tooltip("A Jump press this recent still counts as holding Jump when a rope comes into reach.")]
        [Min(0f)] public float catchBuffer = 0.2f;
        [Tooltip("Seconds to ease the rope visual from rest to the swing, and during which pumping and release are ignored.")]
        [Min(0.01f)] public float grabBlendTime = 0.15f;
        [Tooltip("Incoming speed is capped to this (m/s) when the rope is caught.")]
        [Min(1f)] public float attachMaxSpeed = 14f;
        [Tooltip("Incoming downward speed is capped to this (m/s): the rope arrests a fast fall.")]
        [Min(1f)] public float attachMaxDownSpeed = 12f;
        [Tooltip("Seconds before the rope just released can be caught again.")]
        [Min(0f)] public float releaseCooldown = 0.4f;
        [Tooltip("A catch within this many seconds of a release counts as a chain (RopeCaught) rather than a first grab (RopeGrabbed).")]
        [Min(0f)] public float chainWindow = 1.5f;
        [Tooltip("Layers that block the line from the hands to the rope.")]
        public LayerMask obstructionLayers = ~0;

        [Header("Release")]
        [Tooltip("Launch speed = tangent speed x this.")]
        [Min(0f)] public float releaseBoost = 1.1f;
        [Tooltip("Extra upward speed added at release (m/s).")]
        [Min(0f)] public float releaseUpKick = 1.5f;
        [Tooltip("Seconds the release velocity is held against wall contact and air braking (PlayerController.ApplyAirImpulse).")]
        [Min(0f)] public float releaseHoldSeconds = 0.15f;
        [Tooltip("Seconds after the catch before Jump releases (stops the catching press releasing at once).")]
        [Min(0f)] public float minSwingTime = 0.2f;

        [Header("Collisions")]
        [Tooltip("Angular velocity is multiplied by this each frame the body is blocked by a wall or ceiling.")]
        [Range(0f, 1f)] public float wallDamping = 0.35f;

        [Header("Body and animation")]
        [Tooltip("Degrees per second the body turns to face along the swing.")]
        [Min(1f)] public float facingTurnSpeed = 360f;
        [Tooltip("Seconds of smoothing for the SwingLean and SwingSpeed outputs.")]
        [Min(0.01f)] public float leanSmoothing = 0.12f;
    }
}
