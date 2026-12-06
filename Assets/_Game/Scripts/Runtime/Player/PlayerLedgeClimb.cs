using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameJam
{
    /// <summary>Result of a successful ledge probe. All positions are world space.</summary>
    public struct LedgeInfo
    {
        /// <summary>Point on the ledge edge at the top surface.</summary>
        public Vector3 top;
        /// <summary>Horizontal wall normal, pointing out of the wall toward the player.</summary>
        public Vector3 wallNormal;
        public float heightAboveFeet;
        public Vector3 hangRoot;
        public Vector3 landingRoot;
        public Collider wallCollider;
        public Collider topCollider;
    }

    /// <summary>
    /// Ledge grab, hang and pull-up for <see cref="PlayerController"/>.
    /// Detection runs only while airborne in Normal mode. A ledge is accepted when a near-vertical wall is in front, its top is flat (normal.y above 0.9),
    /// its top lies between minLedgeHeight and maxLedgeHeight above the feet (above normal jump reach), the wrists (feet + hangHeight) are within reach of the top,
    /// there is standing room and headroom on top, and the hang spot is free.
    /// Hanging: the player is snapped (smoothed) so the wrists are hangHeight above the soles with the root hangOffsetFromWall from the wall, facing it.
    /// Pull-up (Jump pressed, or input toward the wall pressed after being released) is driven by the ClimbUp clip's root motion when the driver reports a clip,
    /// otherwise by a procedural up-then-forward path. Back input or Crouch lets go. A safety timeout and Teleport always restore normal movement.
    /// Edge catch (JAM-029): walking or running off an edge (not a jump, rope release, wall jump or vault exit) over a drop of about 2 m or more turns the player round and
    /// grabs the ledge just left, within a short window and below a take-off speed; the result is the normal hang (see the "Edge catch" region).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10)] // after PlayerController.Update
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerLedgeClimb : MonoBehaviour
    {
        enum Phase { Idle, Grabbing, Hanging, Climbing, Turning, CatchTurning }

        [Header("Input (Crouch is optional)")]
        [SerializeField] InputActionReference crouchAction;

        [Header("Detection")]
        [Tooltip("Lowest ledge top above the feet that counts as a ledge. Above normal jump reach so low obstacles stay a plain jump.")]
        [SerializeField, Min(0f)] float minLedgeHeight = 1.8f;
        [Tooltip("Highest ledge top above the feet.")]
        [SerializeField, Min(0.1f)] float maxLedgeHeight = 3.2f;
        [Tooltip("Ledge top height above the soles when hanging. The hand IK reaches the hands onto the top surface from here (the Hang clip alone has the wrists about 1.89 m above the soles, so about 1.8 m is as high as the arms reach the top surface).")]
        [SerializeField, Min(0.5f)] float hangHeight = 1.8f;
        [Tooltip("Hang height the ClimbUp clip was authored for; the root-motion Y scale is multiplied by hangHeight / this so the climb still lands on top.")]
        [SerializeField, Min(0.5f)] float clipHangHeight = 2.15f;
        [Tooltip("The ledge top must be at most this far above the hang height (negative: allowed above it). -0.35 keeps the jump reach of the old 2.15 m hang.")]
        [SerializeField] float minWristAboveTop = -0.35f;
        [Tooltip("The hang height may be at most this far above the ledge top (falling past a ledge still grabs).")]
        [SerializeField, Min(0f)] float maxWristAboveTop = 0.55f;
        [SerializeField, Min(0.1f)] float wallProbeHeight = 1.0f;
        [Header("Generous grab while falling (missed jump, chest reaches the ledge)")]
        [Tooltip("While falling, ledges this far above the last standing height count (normally minLedgeHeight), so a jump between two ledges that falls just short still grabs.")]
        [SerializeField, Min(0f)] float fallingMinLedgeHeight = 0.6f;
        [Tooltip("While falling, the ledge top may be this far above the wrists (negative = below). Reaches ledges slightly too high.")]
        [SerializeField] float fallingMinWristAboveTop = -0.8f;
        [Tooltip("While falling, the wrists may be this far above the top, so a ledge at chest height still catches.")]
        [SerializeField, Min(0f)] float fallingMaxWristAboveTop = 0.9f;
        [Tooltip("Wall probe height above the feet while falling (lower than wallProbeHeight so a ledge at chest height still finds its wall).")]
        [SerializeField, Min(0.1f)] float fallingWallProbeHeight = 0.6f;
        [Tooltip("Vertical speed (m/s) below which the player counts as falling for the generous grab.")]
        [SerializeField] float fallingSpeed = -0.5f;
        [Tooltip("Distance from the capsule surface the wall probe reaches.")]
        [SerializeField, Min(0.05f)] float wallProbeDistance = 0.65f;
        [Tooltip("Maximum angle between facing and the wall's inward direction, degrees.")]
        [SerializeField, Range(1f, 89f)] float wallAngleTolerance = 35f;
        [SerializeField, Range(0f, 1f)] float ledgeTopMinNormalY = 0.9f;
        [Tooltip("Free height required above the landing spot.")]
        [SerializeField, Min(0.5f)] float headroom = 1.9f;
        [SerializeField, Min(0.05f)] float standingRoomRadius = 0.36f;
        [Tooltip("Layers the probes treat as geometry.")]
        [SerializeField] LayerMask probeLayers = ~0;

        [Header("Ledge assist (missed jump: hop up onto a short ledge)")]
        [SerializeField] bool assistEnabled = true;
        [Tooltip("Lowest and highest ledge top above the feet that the assist lifts the player onto.")]
        [SerializeField, Min(0.05f)] float assistMinRise = 0.25f;
        [SerializeField, Min(0.1f)] float assistMaxRise = 1.5f;
        [Tooltip("How far from the capsule the wall may be, metres.")]
        [SerializeField, Min(0.05f)] float assistReach = 0.45f;
        [Tooltip("Metres the apex clears the ledge top.")]
        [SerializeField, Min(0f)] float assistClearance = 0.2f;
        [Tooltip("Forward speed driven over the edge (m/s), held for assistHoldSeconds.")]
        [SerializeField, Min(0.5f)] float assistForwardSpeed = 3f;
        [SerializeField, Min(0.05f)] float assistHoldSeconds = 0.45f;
        [SerializeField, Min(0f)] float assistCooldown = 0.5f;

        [Header("Hang and climb")]
        [Tooltip("Root distance from the wall while hanging, metres (the Hang clip puts the wall face 0.17 m in front of the root).")]
        [SerializeField, Min(0.1f)] float hangOffsetFromWall = 0.17f;
        [Tooltip("How far inside the ledge edge the root ends after pull-up (Z of the climb clip (0.55) minus the hang offset).")]
        [SerializeField, Min(0f)] float landingInset = 0.38f;
        [Tooltip("Capsule radius while hanging and climbing, so the body can sit close to the wall. Restored afterwards.")]
        [SerializeField, Min(0.05f)] float hangCapsuleRadius = 0.15f;
        [SerializeField, Min(0.01f)] float grabSmoothTime = 0.2f;
        [Tooltip("Seconds before hang inputs are read.")]
        [SerializeField, Min(0f)] float minHangTime = 0.25f;
        [Tooltip("Stick strength toward or away from the wall that counts as pull-up or let-go.")]
        [SerializeField, Range(0.1f, 1f)] float inputThreshold = 0.6f;
        [Tooltip("Seconds without grabbing after letting go.")]
        [SerializeField, Min(0f)] float cooldownAfterLetGo = 0.6f;
        [SerializeField, Min(0f)] float cooldownAfterClimb = 0.3f;
        [Tooltip("Pull-up duration when no root-motion clip is available (placeholder).")]
        [SerializeField, Min(0.1f)] float fallbackClimbDuration = 1.0f;
        [Tooltip("Scale on the ClimbUp clip's root-motion delta so the measured displacement matches the authored Y +2.150 / Z +0.550 " +
                 "(Unity's centre-of-mass delta imported as Y 2.041 / Z 0.567). X is never scaled.")]
        [SerializeField] Vector3 climbRootMotionScale = new Vector3(1f, 1.053f, 0.97f);
        [Tooltip("Hand IK weight starts fading out at this fraction of the climb clip and is gone at the end fraction (the hands leave the ledge as the body rises).")]
        [SerializeField, Range(0f, 1f)] float handFadeStart = 0.1f;
        [SerializeField, Range(0f, 1f)] float handFadeEnd = 0.4f;
        [Tooltip("The climb ends this long after the clip length so the clip's last frames play.")]
        [SerializeField, Min(0f)] float climbEndGrace = 0.1f;
        [Tooltip("Safety: the climb is forced to finish this long after its planned end.")]
        [SerializeField, Min(0.1f)] float climbTimeoutMargin = 1.0f;
        [Tooltip("Speed handed to normal movement after letting go (away from the wall, m/s).")]
        [SerializeField, Min(0f)] float letGoPushSpeed = 1f;

        [Header("Shimmy (sideways travel while hanging)")]
        [SerializeField] bool shimmyEnabled = true;
        [Tooltip("Sideways speed along the ledge in m/s (the LedgeShimmy clips move each hand 0.32 m per 0.5 s cycle).")]
        [SerializeField, Min(0f)] float shimmySpeed = 0.64f;
        [Tooltip("Sideways stick strength that starts a shimmy.")]
        [SerializeField, Range(0.05f, 1f)] float shimmyInputThreshold = 0.3f;
        [Tooltip("The ledge must continue this far beyond the hang position in the travel direction (hand spread), or the shimmy stops.")]
        [SerializeField, Min(0f)] float shimmyEndMargin = 0.3f;
        [Tooltip("The ledge top may differ this much in height from the grabbed ledge before the shimmy stops (a step in the ledge).")]
        [SerializeField, Min(0f)] float shimmyHeightTolerance = 0.08f;
        [Tooltip("Largest wall-normal change in degrees allowed while shimmying; a corner (inside or outside) stops the shimmy.")]
        [SerializeField, Range(1f, 60f)] float shimmyMaxNormalAngle = 15f;

        [Header("Corners (shimmy around outside and inside corners)")]
        [SerializeField] bool cornersEnabled = true;
        [Tooltip("Seconds the turn around a corner takes.")]
        [SerializeField, Min(0.1f)] float cornerDuration = 0.55f;
        [Tooltip("The corner must be at most this far along the ledge from the hanging player, metres.")]
        [SerializeField, Min(0.1f)] float cornerMaxReach = 0.9f;
        [Tooltip("How far along the new wall the player ends, measured from the corner, metres (must leave room for the shimmy end margin).")]
        [SerializeField, Min(0.1f)] float cornerInset = 0.4f;

        [Header("Edge catch (JAM-029: walk or run off an edge, turn round and grab the ledge)")]
        [SerializeField] bool edgeCatchEnabled = true;
        [Tooltip("The drop below the edge (lip to the surface the player would land on) must be at least this, metres. Smaller drops just step down. Checked with a 5 cm tolerance.")]
        [SerializeField, Min(0f)] float edgeCatchMinDrop = 2f;
        [Tooltip("Horizontal take-off speed (m/s) above which the player left the edge on purpose (sprint leap) and is not caught. Walk is 4, sprint 7.")]
        [SerializeField, Min(0f)] float edgeCatchMaxSpeed = 6f;
        [Tooltip("Seconds after the controller reports not grounded during which a catch may still happen (the controller's own ground-loss grace of about 0.05 s comes first).")]
        [SerializeField, Min(0.05f)] float edgeCatchWindow = 0.25f;
        [Tooltip("Seconds airborne before the first probe, so a one-frame ground flicker never starts a catch.")]
        [SerializeField, Min(0f)] float edgeCatchMinAirTime = 0.02f;
        [Tooltip("Largest distance (m, flat) from the player to the edge lip at the moment of the catch. The controller reports not grounded about 0.1-0.3 s after the centre passes the lip (rim grace), i.e. 0.4-1.2 m at walking speed. Longer means a bigger swing back to the wall.")]
        [SerializeField, Min(0.1f)] float edgeCatchMaxDistance = 1.5f;
        [Tooltip("Largest angle (deg) between the walk-off direction and the wall normal. A walk-off nearly parallel to the edge is not caught.")]
        [SerializeField, Range(10f, 89f)] float edgeCatchMaxApproachAngle = 75f;
        [Tooltip("Seconds after any module (roll, vault, climb, rope, wall run) hands control back during which no edge catch is armed.")]
        [SerializeField, Min(0f)] float edgeCatchLockoutAfterControl = 0.3f;
        [Tooltip("Seconds of the turn when the LedgeCatchTurn clip is not in the controller (placeholder: the LedgeGrab clip plays, the body is turned by code).")]
        [SerializeField, Min(0.1f)] float edgeCatchFallbackDuration = 0.35f;
        [Tooltip("true: the LedgeCatchTurn clip holds the 180 degree turn (authored in wall space: root forward points at the wall the whole clip, body yaw 180 at frame 0 down to 0, turning left). The root is rotated to face the wall on the catch frame. " +
                 "false: the clip is a plain pose and this component turns the body over the clip length. Ignored (code turns) when the clip is missing.")]
        [SerializeField] bool edgeCatchClipTurnsBody = true;
        [Tooltip("Fraction of the clip at which the root has reached the hang position and the palms land (modeller: frame 11 of 14 = 0.786); the root then holds.")]
        [SerializeField, Range(0.3f, 1f)] float edgeCatchLandFraction = 0.786f;
        [Tooltip("Fraction of the walk-off velocity carried into the swing back (0 = ignore momentum, 1 = full). The fall speed is always carried so there is no pop.")]
        [SerializeField, Range(0f, 1f)] float edgeCatchCarryMomentum = 0.35f;
        [Tooltip("The hand IK starts reaching for the ledge at this fraction of the turn (hands lead the last part of the swing).")]
        [SerializeField, Range(0f, 1f)] float edgeCatchHandStart = 0.5f;

        // Read-only evidence for tests and tools.
        /// <summary>Raised when an edge catch starts and the LedgeCatchTurn clip plays (the animator driver fires its trigger). Without the clip GrabbedLedge is raised instead (LedgeGrab plays).</summary>
        public event System.Action EdgeCatchStarted;
        /// <summary>Length of the LedgeCatchTurn clip in seconds, reported by the animator driver (0 = no clip, placeholder path).</summary>
        public float CatchClipLength { get; set; }
        public int EdgeCatches { get; private set; }
        public bool IsEdgeCatching => phase == Phase.CatchTurning;
        public string LastEdgeCatchReason { get; private set; } = "";
        public float LastEdgeDrop { get; private set; }
        public float LastEdgeTakeoffSpeed { get; private set; }
        public float LastEdgeCatchTime { get; private set; }
        public int AssistHops { get; private set; }
        public int CornersTurned { get; private set; }
        public string LastCornerKind { get; private set; } = "";
        public bool IsTurning => phase == Phase.Turning;
        /// <summary>0..1 weight the hand IK should reach, by phase (grab, hang, shimmy and turn 1; climb fades out; otherwise 0).</summary>
        public float HandTargetWeight
        {
            get
            {
                switch (phase)
                {
                    case Phase.Grabbing: case Phase.Hanging: case Phase.Turning: return 1f;
                    case Phase.CatchTurning: return phaseTime >= catchDuration * edgeCatchHandStart ? 1f : 0f;
                    case Phase.Climbing:
                        float t = phaseTime / Mathf.Max(0.01f, climbDuration);
                        float k = Mathf.Clamp01((t - handFadeStart) / Mathf.Max(0.01f, handFadeEnd - handFadeStart));
                        return 1f - k * k * (3f - 2f * k);
                    default: return 0f;
                }
            }
        }
        /// <summary>The ledge edge point and wall normal the hands should follow (interpolated around a corner while turning).</summary>
        public void GetHandFrame(out Vector3 edge, out Vector3 normal, out bool turning)
        {
            turning = phase == Phase.Turning;
            edge = turning ? cornerPivot : ledge.top;
            normal = turning ? cornerFrameNormal : ledge.wallNormal;
        }
        public float ShimmyDistance { get; private set; }
        public string LastShimmyStop { get; private set; } = "";
        public bool IsShimmying { get; private set; }
        public Vector3 CurrentLandingRoot => ledge.landingRoot;
        public Vector3 CurrentLedgeTop => ledge.top;
        public bool IsBusy => phase != Phase.Idle;
        public float LastLedgeHeight { get; private set; }
        public Vector3 LastLedgeTop { get; private set; }
        public string LastRejectReason { get; private set; } = "";
        public float LastClimbError { get; private set; } = -1f;
        public Vector3 LastClimbRootMotion { get; private set; }
        public bool LastClimbUsedRootMotion { get; private set; }

        PlayerController controller;
        CharacterController body;
        Phase phase;
        LedgeInfo ledge;
        float savedRadius;
        bool radiusOverridden;
        bool collidersIgnored;
        float cooldown;
        float ledgeReferenceY;
        float phaseTime;
        Vector3 grabStart;
        Quaternion grabStartRot;
        bool prevToward, prevAway;
        // climb
        Vector3 climbStart;
        float climbDuration;
        bool climbRoot;
        bool proceduralFallback;
        float prevPathS;
        bool subscribed;
        float airTimer;
        // edge catch
        bool edgeArmed, edgeGroundedPrev, edgeJumpedSinceGround;
        float edgeAirTime, edgeLock, edgeGroundY, edgeTakeoffSpeed, catchDuration;
        Vector3 edgeDir, edgeTakeoffPos, edgeLastGroundPos, catchStart, catchVelocity;
        Quaternion catchStartRot;
        bool catchUsesClip, catchTurnInClip;

        static readonly RaycastHit[] hitBuffer = new RaycastHit[12];
        static readonly Collider[] overlapBuffer = new Collider[16];

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            body = GetComponent<CharacterController>();
        }

        void OnEnable()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            if (body == null) body = GetComponent<CharacterController>();
            if (controller == null || body == null)
            {
                Debug.LogWarning($"{nameof(PlayerLedgeClimb)} on '{name}' needs PlayerController and CharacterController; disabled.", this);
                enabled = false;
                return;
            }
            controller.Teleported += OnTeleported;
            controller.Jumped += OnEdgeDisarm;
            controller.AirBoosted += OnEdgeDisarm;
            subscribed = true;
            if (crouchAction != null && crouchAction.action != null) crouchAction.action.Enable();
            phase = Phase.Idle;
            cooldown = 0f;
            ResetEdgeCatch();
        }

        void OnDisable() => Cleanup();
        void OnDestroy() => Cleanup();

        void Cleanup()
        {
            if (subscribed && controller != null)
            {
                controller.Teleported -= OnTeleported;
                controller.Jumped -= OnEdgeDisarm;
                controller.AirBoosted -= OnEdgeDisarm;
            }
            subscribed = false;
            RestoreRadius();
            phase = Phase.Idle;
            ResetEdgeCatch();
            if (controller != null) controller.ShimmyInput = 0f;
            IsShimmying = false;
            if (crouchAction != null && crouchAction.action != null) crouchAction.action.Disable();
        }

        void OnTeleported(Vector3 delta)
        {
            RestoreRadius();
            phase = Phase.Idle;
            cooldown = cooldownAfterLetGo;
            ResetEdgeCatch();
        }

        void SetHangRadius()
        {
            if (radiusOverridden) return;
            savedRadius = body.radius;
            body.radius = hangCapsuleRadius;
            radiusOverridden = true;
        }

        // While climbing, the body moves along and over the ledge's own colliders (the clip's path touches the wall and the corner),
        // so the CharacterController ignores just those; the hang spot and the landing spot were validated free beforehand.
        void IgnoreLedgeColliders(bool ignore)
        {
            if (body == null) return;
            if (ignore == collidersIgnored) return;
            if (ledge.wallCollider != null) Physics.IgnoreCollision(body, ledge.wallCollider, ignore);
            if (ledge.topCollider != null && ledge.topCollider != ledge.wallCollider) Physics.IgnoreCollision(body, ledge.topCollider, ignore);
            collidersIgnored = ignore;
        }

        void RestoreRadius()
        {
            IgnoreLedgeColliders(false);
            if (!radiusOverridden || body == null) return;
            body.radius = savedRadius;
            radiusOverridden = false;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            if (phase != Phase.Idle && !controller.IsExternallyControlled)
            {
                // Something else (disable/enable, Teleport) ended external control under us.
                RestoreRadius();
                phase = Phase.Idle;
            }
            if (phase != Phase.Idle || controller.Mode != PlayerControlMode.Normal)
            {
                // A module owns movement (ours or another): no ground-to-air transition may be read across it, and its exit starts a short lockout.
                edgeArmed = false;
                edgeGroundedPrev = false;
                edgeLock = edgeCatchLockoutAfterControl;
            }

            switch (phase)
            {
                case Phase.Idle:
                    cooldown -= dt;
                    if (controller.Mode == PlayerControlMode.Normal)
                    {
                        edgeLock -= dt;
                        TrackEdgeLeaving(dt);
                        if (controller.IsGrounded) airTimer = 0f;
                        else
                        {
                            airTimer += dt;
                            if (cooldown <= 0f && !TryGrab() && !TryEdgeCatch())
                            {
                                TryAssistHop();
                            }
                        }
                    }
                    break;
                case Phase.Grabbing: TickGrab(dt); break;
                case Phase.Hanging: TickHang(dt); break;
                case Phase.Climbing: TickClimb(dt); break;
                case Phase.Turning: TickTurn(dt); break;
                case Phase.CatchTurning: TickEdgeCatch(dt); break;
            }
        }

        // ---- Detection ------------------------------------------------------------------------

        /// <summary>Probes for a grabbable ledge in front of a player standing (or airborne) with the soles at <paramref name="feet"/>.</summary>
        public bool TryFindLedge(Vector3 feet, Vector3 facing, out LedgeInfo info, out string reason) =>
            TryFindLedge(feet, facing, feet.y, out info, out reason);

        /// <param name="referenceY">Soles height the ledge band is measured from (where the player last stood), so the band does not shrink as a jump rises.</param>
        public bool TryFindLedge(Vector3 feet, Vector3 facing, float referenceY, out LedgeInfo info, out string reason)
        {
            info = default;
            float capsuleRadius = radiusOverridden ? savedRadius : (body != null ? body.radius : 0.4f);
            Vector3 fwd = Vector3.ProjectOnPlane(facing, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) { reason = "no facing"; return false; }
            fwd.Normalize();

            // 1. Wall at chest height.
            bool falling = controller != null && controller.Mode == PlayerControlMode.Normal && controller.VerticalVelocity < fallingSpeed;
            float probeH = falling ? fallingWallProbeHeight : wallProbeHeight;
            // While hanging or shimmying the ledge was already accepted (possibly a low near-miss grab), so the height floor is relaxed too.
            bool relaxedHeight = falling || phase != Phase.Idle;
            float minH = relaxedHeight ? Mathf.Min(fallingMinLedgeHeight, minLedgeHeight) : minLedgeHeight;
            float minWrist = falling ? fallingMinWristAboveTop : minWristAboveTop;
            float maxWrist = falling ? fallingMaxWristAboveTop : maxWristAboveTop;
            Vector3 origin = new Vector3(feet.x, Mathf.Min(feet.y + probeH, referenceY + probeH + 0.5f), feet.z); // chest, but never above the lowest wall that counts as a ledge
            if (!ProbeFirst(origin, fwd, capsuleRadius + wallProbeDistance, 0.12f, out RaycastHit wall))
            { reason = "no wall in front"; return false; }
            if (Mathf.Abs(wall.normal.y) > 0.3f) { reason = "wall not vertical"; return false; }
            Vector3 n = new Vector3(wall.normal.x, 0f, wall.normal.z).normalized;
            if (Vector3.Angle(fwd, -n) > wallAngleTolerance) { reason = "wall angle"; return false; }

            // 2. Ledge top: ray down from just above the max band, just inside the wall.
            float startY = referenceY + maxLedgeHeight + 0.1f;
            Vector3 probeXZ = wall.point - n * 0.15f;
            Vector3 start = new Vector3(probeXZ.x, startY, probeXZ.z);
            if (Physics.CheckSphere(start, 0.02f, probeLayers, QueryTriggerInteraction.Ignore))
            { reason = "ledge above max height or ceiling in the way"; return false; }
            if (!RaycastFirst(start, Vector3.down, (startY - (referenceY - 0.5f)), out RaycastHit top))
            { reason = "no ledge top in band"; return false; }
            float topY = top.point.y;
            float h = topY - referenceY;
            if (top.normal.y < ledgeTopMinNormalY) { reason = $"ledge top not flat (n.y={top.normal.y:F2})"; return false; }
            if (h < minH) { reason = $"too low (h={h:F2})"; return false; }
            if (h > maxLedgeHeight) { reason = $"too high (h={h:F2})"; return false; }

            // 3. Wall face just below the top gives the true edge point and normal.
            Vector3 faceOrigin = new Vector3(top.point.x, topY - 0.15f, top.point.z) + n * 0.5f;
            if (!RaycastFirst(faceOrigin, -n, 1.0f, out RaycastHit face) || Mathf.Abs(face.normal.y) > 0.3f)
            { reason = "no wall face under ledge"; return false; }
            n = new Vector3(face.normal.x, 0f, face.normal.z).normalized;
            Vector3 edge = new Vector3(face.point.x, topY, face.point.z);

            // 4. Reach: wrists (feet + hangHeight) near the top.
            float wristAbove = feet.y + hangHeight - topY;
            if (wristAbove < minWrist) { reason = $"out of reach (wrists {wristAbove:F2} m below top)"; return false; }
            if (wristAbove > maxWrist) { reason = $"wrists too far above top ({wristAbove:F2} m)"; return false; }

            // 5. Support and standing room on top.
            Vector3 landing = edge - n * landingInset;
            if (!RaycastFirst(landing + Vector3.up * 0.3f, Vector3.down, 0.6f, out RaycastHit support) || support.normal.y < ledgeTopMinNormalY)
            { reason = "no support at landing (ledge too narrow)"; return false; }
            landing.y = support.point.y;
            float r = standingRoomRadius;
            Vector3 capBottom = landing + Vector3.up * (r + 0.05f);
            Vector3 capTop = landing + Vector3.up * (headroom - r);
            if (OverlapsGeometry(capBottom, capTop, r)) { reason = "no standing room or headroom on top"; return false; }

            // 6. Hang spot.
            Vector3 hang = edge + n * hangOffsetFromWall;
            float floorY = float.NegativeInfinity;
            if (RaycastFirst(new Vector3(hang.x, feet.y + 0.3f, hang.z), Vector3.down, 1.5f, out RaycastHit floor) && floor.normal.y > 0.7f)
                floorY = floor.point.y;
            hang.y = Mathf.Max(topY - hangHeight, floorY);
            float hr = hangCapsuleRadius;
            if (OverlapsGeometry(hang + Vector3.up * (hr + 0.05f), hang + Vector3.up * (hangHeight - hr), hr * 0.9f))
            { reason = "hang spot blocked"; return false; }

            info = new LedgeInfo { top = edge, wallNormal = n, heightAboveFeet = h, hangRoot = hang, landingRoot = landing, wallCollider = face.collider, topCollider = top.collider };
            reason = "ok";
            return true;
        }

        bool IsOwn(Collider c) => c.transform == transform || c.transform.IsChildOf(transform);

        bool RaycastFirst(Vector3 origin, Vector3 dir, float distance, out RaycastHit best)
        {
            int count = Physics.RaycastNonAlloc(origin, dir, hitBuffer, distance, probeLayers, QueryTriggerInteraction.Ignore);
            return PickNearest(count, out best);
        }

        bool ProbeFirst(Vector3 origin, Vector3 dir, float distance, float radius, out RaycastHit best)
        {
            int count = Physics.SphereCastNonAlloc(origin, radius, dir, hitBuffer, distance, probeLayers, QueryTriggerInteraction.Ignore);
            return PickNearest(count, out best);
        }

        bool PickNearest(int count, out RaycastHit best)
        {
            best = default;
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var h = hitBuffer[i];
                if (h.collider == null || IsOwn(h.collider)) continue;
                if (h.distance <= 0f && h.point == Vector3.zero) continue; // started inside
                if (h.distance < bestDist) { bestDist = h.distance; best = h; found = true; }
            }
            return found;
        }

        bool OverlapsGeometry(Vector3 a, Vector3 b, float radius)
        {
            int count = Physics.OverlapCapsuleNonAlloc(a, b, radius, overlapBuffer, probeLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!IsOwn(overlapBuffer[i])) return true;
            return false;
        }

        // ---- Grab and hang --------------------------------------------------------------------

        // ---- Ledge assist (airborne, Normal mode) ------------------------------

        Vector3 FlatForward()
        {
            Vector3 f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            return f.sqrMagnitude < 1e-4f ? Vector3.forward : f.normalized;
        }

        /// <summary>Missed a jump and fell short of a low ledge: a hop lifts the player onto it. Only while falling.</summary>
        bool TryAssistHop()
        {
            if (!assistEnabled || controller.VerticalVelocity > -1f || airTimer < 0.12f) return false; // really falling, not just clipping an edge
            var mv = controller.MoveInput;
            if (mv == null || mv.ReadValue<Vector2>().magnitude < 0.3f) return false;   // only when pushing toward the ledge
            Vector3 feet = transform.position;
            Vector3 fwd = FlatForward();
            float r = body.radius;
            if (!ProbeFirst(feet + Vector3.up * (0.5f * controller.CharacterScale), fwd, r + assistReach, 0.12f, out RaycastHit wall)) return false;
            if (Mathf.Abs(wall.normal.y) > 0.3f) return false;
            Vector3 n = new Vector3(wall.normal.x, 0f, wall.normal.z).normalized;
            if (Vector3.Angle(fwd, -n) > wallAngleTolerance) return false;

            float startY = feet.y + assistMaxRise + 0.1f;
            Vector3 probeXZ = wall.point - n * 0.15f;
            Vector3 start = new Vector3(probeXZ.x, startY, probeXZ.z);
            if (Physics.CheckSphere(start, 0.02f, probeLayers, QueryTriggerInteraction.Ignore)) return false;
            if (!RaycastFirst(start, Vector3.down, startY - (feet.y - 0.1f), out RaycastHit top)) return false;
            if (top.normal.y < ledgeTopMinNormalY) return false;
            float rise = top.point.y - feet.y;
            if (rise < assistMinRise || rise > assistMaxRise) return false;

            Vector3 landing = new Vector3(top.point.x, top.point.y, top.point.z) - n * 0.45f;
            float sr = standingRoomRadius;
            if (OverlapsGeometry(landing + Vector3.up * (sr + 0.05f), landing + Vector3.up * (headroom - sr), sr)) return false;

            float g = controller.Config.gravity;
            float up = Mathf.Sqrt(2f * g * (rise + assistClearance));
            transform.rotation = Quaternion.LookRotation(-n, Vector3.up);
            controller.ApplyAirImpulse(up, -n * assistForwardSpeed, assistHoldSeconds);
            AssistHops++;
            cooldown = assistCooldown;
            return true;
        }

        bool TryGrab()
        {
            Vector3 feet = transform.position;
            if (!TryFindLedge(feet, transform.forward, controller.LastGroundedY, out LedgeInfo found, out string reason))
            {
                LastRejectReason = reason;
                return false;
            }
            if (!controller.BeginExternalControl(PlayerControlMode.Hanging)) return false;

            ledge = found;
            ledgeReferenceY = controller.LastGroundedY;
            ShimmyDistance = 0f;
            LastShimmyStop = "";
            LastRejectReason = "ok";
            LastLedgeHeight = found.heightAboveFeet; // above where the player last stood
            LastLedgeTop = found.top;
            SetHangRadius();
            phase = Phase.Grabbing;
            phaseTime = 0f;
            grabStart = transform.position;
            grabStartRot = transform.rotation;
            ReadHangInput(out bool toward, out bool away);
            prevToward = toward; // held when grabbing: must be released first
            prevAway = away;
            controller.RaiseGrabbedLedge(found.top);
            return true;
        }

        void TickGrab(float dt)
        {
            phaseTime += dt;
            float s = Mathf.Clamp01(phaseTime / grabSmoothTime);
            float e = s * s * (3f - 2f * s);
            Vector3 desired = Vector3.Lerp(grabStart, ledge.hangRoot, e);
            controller.ExternalMove(desired - transform.position);
            Quaternion face = Quaternion.LookRotation(-ledge.wallNormal, Vector3.up);
            transform.rotation = Quaternion.Slerp(grabStartRot, face, e);
            if (s >= 1f)
            {
                // Remove any residue left by collision so the hang pose is exact.
                if ((transform.position - ledge.hangRoot).sqrMagnitude > 0.0004f)
                    controller.SnapTo(ledge.hangRoot, face);
                phase = Phase.Hanging;
                phaseTime = 0f;
            }
        }

        float lateralInput; // right of the player's facing, -1..1, refreshed by ReadHangInput

        void ReadHangInput(out bool toward, out bool away)
        {
            toward = away = false;
            lateralInput = 0f;
            var move = controller.MoveInput;
            if (move == null) return;
            Vector2 v = move.ReadValue<Vector2>();
            if (v.sqrMagnitude < 1e-4f) return;
            // Character-relative, not camera-relative: the player faces the wall, so stick/keys right = along the ledge, forward = toward the wall.
            // Round a corner the body turns with the wall and the keys stay the same, whatever the camera does.
            lateralInput = Mathf.Clamp(v.x, -1f, 1f);
            float along = v.y;
            toward = along > inputThreshold;
            away = along < -inputThreshold;
        }

        void TickHang(float dt)
        {
            phaseTime += dt;
            ReadHangInput(out bool toward, out bool away);
            bool towardEdge = toward && !prevToward;
            bool awayEdge = away && !prevAway;
            prevToward = toward;
            prevAway = away;
            if (phaseTime < minHangTime) return;

            var jump = controller.JumpInput;
            bool jumpPressed = jump != null && jump.WasPressedThisFrame();
            bool crouchPressed = crouchAction != null && crouchAction.action != null && crouchAction.action.WasPressedThisFrame();

            if (jumpPressed || towardEdge) { StopShimmy(); BeginClimb(); }
            else if (awayEdge || crouchPressed) { StopShimmy(); LetGo(); }
            else TickShimmy(dt, toward, away);
        }

        void StopShimmy()
        {
            IsShimmying = false;
            controller.ShimmyInput = 0f;
        }

        void TickShimmy(float dt, bool toward, bool away)
        {
            float lat = lateralInput;
            if (!shimmyEnabled || toward || away || Mathf.Abs(lat) < shimmyInputThreshold) { StopShimmy(); return; }

            float sign = Mathf.Sign(lat);
            Vector3 right = Vector3.Cross(Vector3.up, -ledge.wallNormal);
            Vector3 candidate = transform.position + right * (sign * shimmySpeed * dt);
            candidate.y = ledge.hangRoot.y + 0.02f;
            Vector3 facing = -ledge.wallNormal;

            if (!ShimmyOk(candidate, facing, out LedgeInfo here, out string why) ||
                !ShimmyOk(candidate + right * (sign * shimmyEndMargin), facing, out _, out why))
            {
                LastShimmyStop = why;
                if (cornersEnabled && TryBeginCorner(sign)) return;
                StopShimmy();
                return;
            }

            Vector3 before = transform.position;
            controller.ExternalMove(here.hangRoot - before);
            Vector3 travelled = transform.position - before;
            ShimmyDistance += Vector3.Dot(travelled, right * sign);
            ledge = here; // hang spot, ledge top and landing are revalidated at the new position
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(-ledge.wallNormal, Vector3.up), 360f * dt);
            IsShimmying = true;
            controller.ShimmyInput = sign;
        }

        // The grab probe, run at a position along the ledge: same wall, same ledge height, free hang spot, support and standing room on top.
        bool ShimmyOk(Vector3 feet, Vector3 facing, out LedgeInfo info, out string why)
        {
            if (!TryFindLedge(feet, facing, ledgeReferenceY, out info, out why)) { why = "end of ledge: " + why; return false; }
            if (Mathf.Abs(info.top.y - ledge.top.y) > shimmyHeightTolerance) { why = "ledge height changes"; return false; }
            if (Vector3.Angle(info.wallNormal, ledge.wallNormal) > shimmyMaxNormalAngle) { why = "corner"; return false; }
            why = "ok";
            return true;
        }


        // ---- Corners --------------------------------------------------------------------------

        readonly List<Vector3> cornerPoints = new List<Vector3>();
        readonly List<float> cornerCum = new List<float>();
        LedgeInfo cornerInfo;
        Vector3 cornerPivot, cornerOldN, cornerNewN, cornerFrameNormal;
        Quaternion cornerStartRot, cornerEndRot;
        float cornerStartY, cornerEndY;

        // Plans a turn onto the adjoining wall: an inside corner has a perpendicular wall ahead on the ledge's side; an outside corner is
        // where this wall ends against the next wall's face. The far side is validated with the normal ledge probe (same height, hang spot, landing).
        bool TryBeginCorner(float sign)
        {
            Vector3 n = ledge.wallNormal;
            Vector3 t = Vector3.Cross(Vector3.up, -n) * sign;
            Vector3 edge = ledge.top;
            bool inside;
            Vector3 nB, pivot;
            Vector3 o = edge + n * 0.08f + Vector3.down * 0.2f;
            if (RaycastFirst(o, t, cornerMaxReach, out RaycastHit hit) && Mathf.Abs(hit.normal.y) < 0.3f &&
                Vector3.Dot(Flat(hit.normal), -t) > 0.9f)
            {
                inside = true;
                nB = Flat(hit.normal);
                pivot = edge + t * Vector3.Dot(hit.point - edge, t);
            }
            else
            {
                Vector3 far = edge - n * 0.3f + t * (cornerMaxReach + 0.3f) + Vector3.down * 0.2f;
                if (!RaycastFirst(far, -t, cornerMaxReach + 0.3f, out hit) || Mathf.Abs(hit.normal.y) > 0.3f ||
                    Vector3.Dot(Flat(hit.normal), t) < 0.9f || Vector3.Dot(hit.point - edge, t) > cornerMaxReach)
                    return false; // plain end of the ledge: keep the existing stop reason
                inside = false;
                nB = Flat(hit.normal);
                pivot = edge + t * Vector3.Dot(hit.point - edge, t);
            }
            pivot.y = edge.y;

            Vector3 e = pivot + nB * hangOffsetFromWall + (inside ? n : -n) * cornerInset;
            e.y = ledge.hangRoot.y + 0.02f;
            if (!TryFindLedge(e, -nB, ledgeReferenceY, out LedgeInfo info, out string why))
            { LastShimmyStop = "corner: " + why; return false; }
            if (Mathf.Abs(info.top.y - ledge.top.y) > shimmyHeightTolerance)
            { LastShimmyStop = "corner: ledge height changes"; return false; }

            cornerPoints.Clear();
            Vector3 s = transform.position;
            cornerPoints.Add(s);
            if (inside)
            {
                cornerPoints.Add(new Vector3(pivot.x, s.y, pivot.z) + nB * hangOffsetFromWall + n * hangOffsetFromWall);
            }
            else
            {
                const int arcSteps = 8;
                for (int i = 0; i <= arcSteps; i++)
                {
                    Vector3 dir = Vector3.Slerp(n, nB, i / (float)arcSteps);
                    cornerPoints.Add(new Vector3(pivot.x, s.y, pivot.z) + dir * hangOffsetFromWall);
                }
            }
            cornerPoints.Add(info.hangRoot);
            cornerCum.Clear();
            float total = 0f;
            cornerCum.Add(0f);
            for (int i = 1; i < cornerPoints.Count; i++)
            {
                Vector3 a = cornerPoints[i - 1], b = cornerPoints[i];
                total += new Vector2(b.x - a.x, b.z - a.z).magnitude;
                cornerCum.Add(total);
            }
            cornerInfo = info;
            cornerPivot = pivot;
            cornerOldN = n; cornerNewN = nB; cornerFrameNormal = n;
            cornerStartRot = transform.rotation;
            cornerEndRot = Quaternion.LookRotation(-info.wallNormal, Vector3.up);
            cornerStartY = s.y; cornerEndY = info.hangRoot.y;
            phase = Phase.Turning;
            phaseTime = 0f;
            IsShimmying = true;
            controller.ShimmyInput = sign;
            LastCornerKind = inside ? "inside" : "outside";
            LastShimmyStop = "turning " + LastCornerKind + " corner";
            return true;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }

        Vector3 SampleCorner(float dist)
        {
            for (int i = 1; i < cornerPoints.Count; i++)
            {
                if (dist <= cornerCum[i] || i == cornerPoints.Count - 1)
                {
                    float seg = Mathf.Max(1e-5f, cornerCum[i] - cornerCum[i - 1]);
                    return Vector3.Lerp(cornerPoints[i - 1], cornerPoints[i], Mathf.Clamp01((dist - cornerCum[i - 1]) / seg));
                }
            }
            return cornerPoints[cornerPoints.Count - 1];
        }

        void TickTurn(float dt)
        {
            phaseTime += dt;
            float f = Mathf.Clamp01(phaseTime / cornerDuration);
            float e = f * f * (3f - 2f * f);
            float rf = Mathf.Clamp01((f - 0.1f) / 0.8f);
            rf = rf * rf * (3f - 2f * rf);
            Vector3 pos = SampleCorner(e * cornerCum[cornerCum.Count - 1]);
            pos.y = Mathf.Lerp(cornerStartY, cornerEndY, e);
            cornerFrameNormal = Flat(Vector3.Slerp(cornerOldN, cornerNewN, rf));
            controller.SnapTo(pos, Quaternion.Slerp(cornerStartRot, cornerEndRot, rf));
            if (f < 1f) return;

            ledge = cornerInfo;
            controller.SnapTo(cornerInfo.hangRoot, cornerEndRot);
            CornersTurned++;
            LastShimmyStop = "turned " + LastCornerKind + " corner";
            StopShimmy();
            ReadHangInput(out bool toward, out bool away);
            prevToward = toward; // held inputs must be released before they pull up or let go
            prevAway = away;
            phase = Phase.Hanging;
            phaseTime = minHangTime * 0.5f;
        }

        void LetGo()
        {
            StopShimmy();
            RestoreRadius();
            Vector3 push = ledge.wallNormal * letGoPushSpeed;
            controller.EndExternalControl(false, push);
            phase = Phase.Idle;
            cooldown = cooldownAfterLetGo;
            controller.RaiseLetGo();
        }

        // ---- Edge catch (JAM-029) -------------------------------------------------------------
        // Walking or running off an edge (ground lost without a jump, air impulse or any module in between) over a drop of about 2 m or more, below a take-off speed,
        // turns the player round and grabs the ledge just left. Method: remember the ground-to-air transition; for edgeCatchWindow seconds probe back along the
        // walk-off direction for the lip (ground at the last standing height, found by downward rays and bisected), cast from outside at the wall face under the lip
        // for its normal, measure the drop, then let the normal ledge probe (TryFindLedge, as the shimmy does) validate the hang spot, wall, top, landing and headroom
        // from the hang position. The turn then runs like TryGrab's smoothing: position on a Hermite curve that starts with the fall velocity (no pop) and ends at
        // ledge.hangRoot at rest, yaw eased to face the wall, over the clip length (LedgeCatchTurn) or edgeCatchFallbackDuration.

        void OnEdgeDisarm()
        {
            edgeJumpedSinceGround = true; // jump, coyote jump, assist hop, rope release, wall jump (any air impulse) is never a walk-off
            edgeArmed = false;
            LastEdgeCatchReason = "jump";
        }

        void ResetEdgeCatch()
        {
            edgeArmed = false;
            edgeGroundedPrev = false;
            edgeJumpedSinceGround = false;
            edgeAirTime = 0f;
            edgeLock = edgeCatchLockoutAfterControl;
        }

        // Called every Normal-mode Idle tick, after PlayerController.Update (execution order 10), so IsGrounded and TakeoffSpeed are this frame's.
        void TrackEdgeLeaving(float dt)
        {
            if (controller.IsGrounded)
            {
                edgeJumpedSinceGround = false;
                edgeArmed = false;
                edgeGroundedPrev = true;
                edgeLastGroundPos = transform.position;
                return;
            }
            if (edgeGroundedPrev)
            {
                edgeGroundedPrev = false; // the ground was lost this frame
                edgeAirTime = 0f;
                edgeTakeoffSpeed = controller.TakeoffSpeed;
                edgeGroundY = controller.LastGroundedY;
                edgeTakeoffPos = transform.position;
                Vector3 v = controller.HorizontalVelocity; v.y = 0f;
                Vector3 moved = transform.position - edgeLastGroundPos; moved.y = 0f;
                edgeDir = v.magnitude > 0.5f ? v.normalized : (moved.magnitude > 0.02f ? moved.normalized : FlatForward());
                edgeArmed = edgeCatchEnabled && !edgeJumpedSinceGround && edgeLock <= 0f &&
                            edgeTakeoffSpeed <= edgeCatchMaxSpeed && controller.VerticalVelocity <= 0.5f;
                LastEdgeTakeoffSpeed = edgeTakeoffSpeed;
                if (edgeArmed) LastEdgeCatchReason = "armed";
                else LastEdgeCatchReason = edgeJumpedSinceGround ? "jump" : edgeLock > 0f ? "lockout" : edgeTakeoffSpeed > edgeCatchMaxSpeed ? "too fast" : "off";
            }
            else if (edgeArmed)
            {
                edgeAirTime += dt;
                if (edgeAirTime > edgeCatchWindow) { edgeArmed = false; LastEdgeCatchReason = "window over (" + LastEdgeCatchReason + ")"; }
            }
        }

        // A surface at about the last standing height under the given XZ (the platform the player left).
        bool SupportAt(Vector3 xz, out RaycastHit hit)
        {
            Vector3 o = new Vector3(xz.x, edgeGroundY + 0.35f, xz.z);
            if (!RaycastFirst(o, Vector3.down, 0.7f, out hit)) return false;
            return hit.normal.y >= 0.7f && Mathf.Abs(hit.point.y - edgeGroundY) <= 0.35f;
        }

        float DropBelow(Vector3 xz, float lipY)
        {
            Vector3 o = new Vector3(xz.x, lipY - 0.15f, xz.z);
            if (!RaycastFirst(o, Vector3.down, 40f, out RaycastHit hit)) return float.PositiveInfinity;
            return lipY - hit.point.y;
        }

        bool EdgeReject(string reason, bool final)
        {
            LastEdgeCatchReason = reason;
            if (final) edgeArmed = false; // the geometry cannot change during this fall; transient reasons retry next frame
            return false;
        }

        bool TryEdgeCatch()
        {
            if (!edgeArmed || edgeAirTime < edgeCatchMinAirTime) return false;
            Vector3 pos = transform.position;
            Vector3 d = edgeDir;

            // 1. The lip: first support behind the player along the walk-off direction, refined by bisection.
            if (SupportAt(pos, out _)) return EdgeReject("still over ground", false);
            // IsGrounded flips only after the controller's rim and ground-loss grace (up to about 0.3 s, so the lip can already be 0.7 m behind at the take-off frame):
            // search the whole accepted range, not just the distance travelled since the flip.
            float maxBack = edgeCatchMaxDistance + 0.3f;
            const float step = 0.1f;
            Vector3 airPt = pos, groundPt = pos;
            RaycastHit groundHit = default;
            bool found = false;
            for (float back = step; back <= maxBack + 0.001f; back += step)
            {
                Vector3 p = pos - d * back;
                if (SupportAt(p, out groundHit)) { groundPt = p; found = true; break; }
                airPt = p;
            }
            if (!found) return EdgeReject("no support behind", false);
            for (int i = 0; i < 6; i++)
            {
                Vector3 mid = (airPt + groundPt) * 0.5f;
                if (SupportAt(mid, out RaycastHit mh)) { groundPt = mid; groundHit = mh; } else airPt = mid;
            }
            Vector3 lip = new Vector3(groundPt.x, groundHit.point.y, groundPt.z);
            Vector3 toLip = lip - pos; toLip.y = 0f;
            if (toLip.magnitude > edgeCatchMaxDistance) return EdgeReject($"lip {toLip.magnitude:F2} m away", false);

            // 2. The wall face under the lip, from outside (the normal points out of the wall toward the player).
            Vector3 fo = lip + d * 0.6f; fo.y = lip.y - 0.35f;
            if (!RaycastFirst(fo, -d, 1.4f, out RaycastHit face)) return EdgeReject("no wall face under the lip", true);
            if (Mathf.Abs(face.normal.y) > 0.3f) return EdgeReject("face not vertical", true);
            Vector3 n = new Vector3(face.normal.x, 0f, face.normal.z).normalized;
            if (Vector3.Angle(n, d) > edgeCatchMaxApproachAngle) return EdgeReject("walk-off too oblique to the edge", true);

            // 3. The drop below the edge: beside the wall (where the hanging body would fall) and under the player.
            float drop = Mathf.Min(DropBelow(face.point + n * 0.3f, lip.y), DropBelow(pos, lip.y));
            LastEdgeDrop = drop;
            if (drop + 0.05f < edgeCatchMinDrop) return EdgeReject($"drop {drop:F2} m below the minimum", true);

            // 4. Validate with the ordinary ledge probe from the hang position (soles hangHeight under the top, facing the wall).
            Vector3 feet = face.point + n * (hangOffsetFromWall + 0.1f);
            feet.y = lip.y - hangHeight;
            float refY = lip.y - hangHeight - 0.2f; // stands in for "where the player last stood": 2 m under the top, inside the height band
            if (!TryFindLedge(feet, -n, refY, out LedgeInfo info, out string why)) return EdgeReject("ledge: " + why, true);

            return BeginEdgeCatch(info, refY);
        }

        bool BeginEdgeCatch(LedgeInfo found, float refY)
        {
            // Read before BeginExternalControl, which zeroes the controller's velocity.
            Vector3 hv = controller.HorizontalVelocity; hv.y = 0f;
            float vy = controller.VerticalVelocity;
            if (!controller.BeginExternalControl(PlayerControlMode.Hanging)) return false;

            ledge = found;
            ledgeReferenceY = refY; // shimmy and corner probes measure the ledge band from here (LastGroundedY is the platform top, which would read as "too low")
            ShimmyDistance = 0f;
            LastShimmyStop = "";
            LastRejectReason = "ok";
            LastLedgeHeight = found.heightAboveFeet;
            LastLedgeTop = found.top;
            SetHangRadius();
            ReadHangInput(out bool toward, out bool away);
            prevToward = toward; // held while walking off: must be released first
            prevAway = away;

            catchUsesClip = CatchClipLength > 0.05f;
            catchDuration = catchUsesClip ? CatchClipLength : edgeCatchFallbackDuration;
            // The clip is authored in wall space (root forward at the wall, body yaw 180 -> 0 inside the clip): the root faces the wall from the catch frame on,
            // no crossfade across the flip. Without the turn in the clip the root turns from where it is over the move time.
            catchTurnInClip = catchUsesClip && edgeCatchClipTurnsBody;
            catchStartRot = catchTurnInClip ? Quaternion.LookRotation(-ledge.wallNormal, Vector3.up) : transform.rotation;
            transform.rotation = catchStartRot;
            catchStart = transform.position;
            catchVelocity = hv * edgeCatchCarryMomentum + Vector3.up * vy; // m/s at the start of the swing
            phase = Phase.CatchTurning;
            phaseTime = 0f;
            EdgeCatches++;
            LastEdgeCatchTime = Time.time;
            LastEdgeCatchReason = "caught";
            edgeArmed = false;
            if (catchUsesClip) EdgeCatchStarted?.Invoke();
            else controller.RaiseGrabbedLedge(found.top); // placeholder: the driver plays LedgeGrab
            return true;
        }

        void TickEdgeCatch(float dt)
        {
            phaseTime += dt;
            // The root arrives at edgeCatchLandFraction of the clip (palms land) and holds; the phase ends with the clip.
            float T = Mathf.Max(0.1f, catchDuration * (catchUsesClip ? edgeCatchLandFraction : 1f));
            float s = Mathf.Clamp01(phaseTime / T);
            float s2 = s * s, s3 = s2 * s;
            // Cubic Hermite from catchStart (velocity catchVelocity) to hangRoot (at rest): continuous with the fall, no snap at either end.
            float h00 = 2f * s3 - 3f * s2 + 1f, h10 = s3 - 2f * s2 + s, h01 = -2f * s3 + 3f * s2;
            Vector3 desired = h00 * catchStart + h10 * (catchVelocity * T) + h01 * ledge.hangRoot;
            controller.ExternalMove(desired - transform.position);
            Quaternion face = Quaternion.LookRotation(-ledge.wallNormal, Vector3.up);
            float e = s * s * (3f - 2f * s);
            transform.rotation = catchTurnInClip ? face : Quaternion.Slerp(catchStartRot, face, e);
            if (phaseTime < catchDuration) return;

            if ((transform.position - ledge.hangRoot).sqrMagnitude > 0.0004f) controller.SnapTo(ledge.hangRoot, face); // remove collision residue so the hang pose is exact
            transform.rotation = face;
            ReadHangInput(out bool toward, out bool away);
            prevToward = toward; // inputs held at the end of the turn must be released before they pull up or let go
            prevAway = away;
            phase = Phase.Hanging;
            phaseTime = 0f;
        }

        // ---- Climb ----------------------------------------------------------------------------

        void BeginClimb()
        {
            StopShimmy();
            if (!controller.SwitchExternalMode(PlayerControlMode.Climbing)) { LetGo(); return; }
            phase = Phase.Climbing;
            phaseTime = 0f;
            climbStart = transform.position;
            IgnoreLedgeColliders(true);
            prevPathS = 0f;
            proceduralFallback = false;
            climbRoot = controller.ClimbClipLength > 0.05f;
            climbDuration = climbRoot ? controller.ClimbClipLength + climbEndGrace : fallbackClimbDuration;
            LastClimbUsedRootMotion = climbRoot;
            Vector3 scale = climbRootMotionScale;
            scale.y *= hangHeight / Mathf.Max(0.5f, clipHangHeight); // the climb starts from hangHeight, not the clip's authored 2.15 m
            controller.RootMotionScale = climbRoot ? scale : Vector3.one;
            controller.RaiseClimbStarted();
        }

        // Up first, then forward over the edge. Used by the placeholder path and as the root-motion safety net.
        Vector3 PathPosition(float s)
        {
            float up = Smooth(Mathf.Clamp01(s / 0.7f));
            float fwd = Smooth(Mathf.Clamp01((s - 0.45f) / 0.55f));
            Vector3 total = ledge.landingRoot - climbStart;
            Vector3 flat = new Vector3(total.x, 0f, total.z);
            return climbStart + Vector3.up * total.y * up + flat * fwd;
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);

        void TickClimb(float dt)
        {
            phaseTime += dt;

            if (climbRoot && !proceduralFallback && !controller.RootMotionReceived && phaseTime > 0.3f)
                proceduralFallback = true; // the Animator never delivered root motion (no driver, wrong state): do not hang forever

            if (!climbRoot || proceduralFallback)
            {
                float s = Mathf.Clamp01(phaseTime / (proceduralFallback ? Mathf.Max(fallbackClimbDuration, climbDuration) : climbDuration));
                Vector3 delta = PathPosition(s) - PathPosition(prevPathS);
                prevPathS = s;
                controller.ExternalMove(delta);
            }

            float plannedEnd = proceduralFallback ? Mathf.Max(fallbackClimbDuration, climbDuration) : climbDuration;
            bool done = phaseTime >= plannedEnd;
            bool timedOut = phaseTime >= plannedEnd + climbTimeoutMargin;
            if (done || timedOut) FinishClimb();
        }

        void FinishClimb()
        {
            LastClimbRootMotion = controller.RootMotionApplied;
            Vector3 target = ledge.landingRoot;
            Quaternion face = Quaternion.LookRotation(-ledge.wallNormal, Vector3.up);

            IgnoreLedgeColliders(false); // collisions back on before the final reconcile and before normal movement resumes

            // Reconcile: root motion and collision are approximate; the validated landing spot is the truth.
            Vector3 residual = target - transform.position;
            if (residual.sqrMagnitude > 1e-6f) controller.ExternalMove(residual);
            if ((target - transform.position).sqrMagnitude > 0.03f * 0.03f) controller.SnapTo(target, face);
            transform.rotation = face;

            LastClimbError = (transform.position - target).magnitude;
            RestoreRadius();
            controller.EndExternalControl(true, Vector3.zero);
            phase = Phase.Idle;
            cooldown = cooldownAfterClimb;
            controller.RaiseClimbedUp();
        }
    }
}
