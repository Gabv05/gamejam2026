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

        [Header("Aimed swing (JAM-059)")]
        [Tooltip("The swing plane turns toward the camera's flattened forward while swinging. Off = the plane set at the grab stays (old behaviour).")]
        public bool aimSwing = true;
        [Tooltip("Degrees per second the swing plane turns toward the camera aim.")]
        [Min(0f)] public float aimTurnRate = 110f;
        [Tooltip("JAM-063: with no W/S input the swing dies away at this extra exponential rate, 1/s (0 = only airDamping). Keep it small: it must not eat a big swing between pumps.")]
        [Min(0f)] public float idleDamping = 0.12f;
        [Tooltip("Release: the horizontal launch is turned toward the aim when the swing moves within about 100 degrees of it (0 = keep the tangent, 1 = fully the aim).")]
        [Range(0f, 1f)] public float releaseAimBlend = 1f;
        [Tooltip("Below this horizontal release speed (m/s) the release is a backflip dismount away from the rope instead of an aimed launch.")]
        [Min(0f)] public float dismountBelowSpeed = 1f;
        [Tooltip("Horizontal speed of the backflip dismount (m/s), away from the way she faces.")]
        [Min(0f)] public float dismountSpeed = 2.5f;
        [Tooltip("Show a predicted landing arc while swinging. OFF (JAM-063, Lewis 2026-12-06): when off, RopeAimIndicator is never added to the player.")]
        public bool showAimIndicator = false;
        [Tooltip("Seconds of flight the aim arc shows.")]
        [Min(0.2f)] public float aimArcSeconds = 1.6f;
        [Tooltip("Optional unlit material for the arc. Empty: a URP Unlit (or Sprites/Default) material is made at run time. Assign one so the shader is kept in builds.")]
        public Material aimArcMaterial;

        [Header("Climbing (JAM-059)")]
        [Tooltip("Metres per second climbing UP at full W. Matched to CanopyScout_RopeClimbUp: 0.80 m/s (0.8 m per 1.0 s cycle, unscaled rig) x 1.3 CharacterScale = 1.04.")]
        [Min(0.1f)] public float climbSpeed = 1.04f;
        [Tooltip("Metres per second climbing DOWN at full S. Matched to CanopyScout_RopeClimbDown: 0.60 m/s (0.72 m per 1.2 s cycle) x 1.3 = 0.78.")]
        [Min(0.1f)] public float climbDownSpeed = 0.78f;
        [Tooltip("Metres climbed per hand grip (about half a clip cycle: up 0.8 x 1.3 / 2 = 0.52, down 0.72 x 1.3 / 2 = 0.47; assumed two hand moves per cycle, check against the clip): raises PlayerRopeSwing.ClimbCycle (creak and grab cues).")]
        [Min(0.1f)] public float climbCycleMetres = 0.5f;
        [Tooltip("Seconds to ease the climb in and out (also drives the RopeClimbSpeed animator parameter).")]
        [Min(0.01f)] public float climbSmoothing = 0.15f;
        [Tooltip("W/S climb only while the grip moves slower than this (m/s). Faster than this, W pumps and S brakes (and Shift+W always pumps).")]
        [Min(0f)] public float climbEngageSpeed = 1.5f;
        [Tooltip("Once climbing, W/S keep climbing until the grip exceeds this speed (m/s).")]
        [Min(0f)] public float climbKeepSpeed = 3f;
        [Tooltip("While W/S climb, the swing is damped at this rate (1/s) so the rope settles instead of swaying.")]
        [Min(0f)] public float climbSwingDamping = 3f;
        [Tooltip("The rope end is not reachable: the grip stops this far above the free end (m).")]
        [Min(0f)] public float bottomMargin = 0.35f;
        [Tooltip("Seconds W must be held at the top before the top out starts.")]
        [Min(0f)] public float topOutHold = 0.15f;
        [Tooltip("Seconds S must be held at the bottom before she lets go or steps off.")]
        [Min(0f)] public float bottomLetGoHold = 0.25f;
        [Tooltip("At the bottom, ground within this distance below the soles means she steps off and stands; otherwise she lets go and drops (m).")]
        [Min(0f)] public float stepOffHeight = 0.8f;
        [Tooltip("Top out duration (s) when the animator driver reports no RopeClimbTopOut clip length (the clip is 2.0 s; the driver normally supplies it).")]
        [Min(0.2f)] public float topOutDuration = 2.0f;
        [Tooltip("Normalised top out time at which she lets go of the rope (clip frame 26 of 60 = 0.43): the rope is released and hidden from then on so it does not pass through her body.")]
        [Range(0f, 1f)] public float topOutLetGo = 0.43f;
        [Tooltip("Auto top out probe: farthest horizontal reach from the anchor (m).")]
        [Min(0.3f)] public float topOutReach = 2.6f;
        [Tooltip("Auto top out probe: the standing spot may be at most this far below the anchor (m), and at most topOutAboveAnchor above it.")]
        [Min(0f)] public float topOutMaxBelowAnchor = 2.4f;
        [Min(0f)] public float topOutAboveAnchor = 0.4f;
        [Tooltip("Auto top out probe: free height needed above the standing spot (m).")]
        [Min(0.5f)] public float topOutHeadroom = 1.8f;
        [Tooltip("Auto top out probe: standing capsule radius (m).")]
        [Min(0.1f)] public float topOutRadius = 0.35f;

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

        [Header("Air grab assist (JAM-065)")]
        [Tooltip("Catch a rope on contact while airborne with no button held. The Jump-hold grab still works.")]
        public bool autoGrabInAir = true;
        [Tooltip("Master switch for the homing assist: after a jump toward a swingable rope, her air velocity is bent toward the rope so the catch lands.")]
        public bool airAssist = true;
        [Tooltip("Max horizontal distance (m) to a rope when the jump leaves at assistMinSpeed or faster.")]
        [Min(1f)] public float assistRange = 13f;
        [Tooltip("Max horizontal distance (m) for a standing or walking jump (take-off slower than assistMinSpeed).")]
        [Min(1f)] public float assistStandingRange = 6f;
        [Tooltip("Rope must lie within this angle (degrees) of her velocity (or facing when slow).")]
        [Range(5f, 90f)] public float assistConeAngle = 35f;
        [Tooltip("Horizontal take-off speed (m/s) that counts as a running jump. Slower jumps use assistStandingRange.")]
        [Min(0f)] public float assistMinSpeed = 4f;
        [Tooltip("Extra horizontal speed (m/s) the assist may add on top of the take-off speed.")]
        [Min(0f)] public float assistMaxBoost = 4f;
        [Tooltip("Ceiling (m/s) for the assist's horizontal speed when the take-off plus assistMaxBoost is lower. Lets standing, walking and 6 m/s jumps reach a far rope.")]
        [Min(1f)] public float assistTopSpeed = 11f;
        [Tooltip("While the assist is homing on a rope the jump arc ignores the early Jump release (a tap jumps as high as a hold), so a tap cannot cut the jump short of the rope.")]
        public bool assistHoldsJumpArc = true;
        [Tooltip("The hands may arrive at most this far (m) below their take-off height.")]
        [Min(0f)] public float assistMaxDrop = 4.5f;
        [Tooltip("How quickly her velocity bends toward the plan (m/s squared). Higher is snappier, lower is smoother.")]
        [Min(1f)] public float assistAccel = 30f;
        [Tooltip("Steering input more than this many degrees away from the rope cancels the assist (a deliberate jump past).")]
        [Range(20f, 180f)] public float assistBreakAngle = 70f;
        [Tooltip("Safety stop for the assist (seconds).")]
        [Min(0.5f)] public float assistMaxTime = 2.5f;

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
