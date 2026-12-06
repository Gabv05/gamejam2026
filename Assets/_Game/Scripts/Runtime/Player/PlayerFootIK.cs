using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Ground-reactive foot IK using the Humanoid Animator IK (the controller's base layer must have IK Pass on).
    /// Visual only: it never moves the CharacterController or changes any controller state, so jumps, coyote time and the roll, climb and vault root motion are unaffected.
    ///
    /// Per foot, every IK callback: cast down from above the animated foot, find the ground height and normal, smooth them, and pull the foot to
    /// ground + sole offset (within a max raise / max lower) and rotate it to the ground normal (within a max angle, animated yaw kept).
    /// The weight comes from the animation: a foot is only pulled while it is planted, i.e. its animated sole is close to the plane the character stands on;
    /// it is released during swing. All weights fade to zero when the player is airborne, landing, or in any externally controlled state (hang, climb, roll, vault),
    /// and fade back in over fadeInTime after the player has been grounded for landSettleTime.
    /// The pelvis (Animator.bodyPosition) drops by the larger foot drop, within maxPelvisDrop, so the lower foot reaches without stretching.
    /// A missing Animator or Humanoid avatar logs once and disables the component. OnDisable resets every offset.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class PlayerFootIK : MonoBehaviour
    {
        [Header("Links (auto-found when empty)")]
        [SerializeField] PlayerController controller;

        [Header("Switch")]
        [Tooltip("Off: the component does nothing at all (compare with and without IK). Same as disabling the component.")]
        [SerializeField] bool applyIK = true;

        [Header("Ground probe")]
        [Tooltip("The ray starts this far above the animated ankle.")]
        [SerializeField, Min(0.05f)] float rayStartHeight = 0.5f;
        [Tooltip("Total ray length from the start point (m).")]
        [SerializeField, Min(0.1f)] float rayLength = 1.0f;
        [SerializeField] LayerMask groundLayers = ~0;
        [Tooltip("A missed ray keeps the last good ground for this long (s) before the foot is released.")]
        [SerializeField, Min(0f)] float missHoldTime = 0.15f;

        [Tooltip("Extra rays this far in front of / behind the ankle (m); the highest ground under the footprint is used.")]
        [SerializeField, Min(0f)] float toeReach = 0.12f;
        [SerializeField, Min(0f)] float heelReach = 0.06f;

        [Header("Foot placement")]
        [Tooltip("Animated ankle height above the sole (m) in the idle pose, used only to tell planted from swing. Measured: 0.105.")]
        [SerializeField, Min(0f)] float soleOffset = 0.105f;
        [Tooltip("Ground height differences below this (m) are ignored, so flat ground changes nothing and rays cannot cause jitter. Larger ones are reduced by this much.")]
        [SerializeField, Min(0f)] float deadzone = 0.012f;
        [Tooltip("Ground normals closer to up than this (degrees) are ignored.")]
        [SerializeField, Range(0f, 10f)] float normalDeadzone = 3f;
        [Tooltip("Largest distance a foot is raised above its animated position (m) (uphill, steps).")]
        [SerializeField, Min(0f)] float maxRaise = 0.3f;
        [Tooltip("Largest distance a foot is lowered below its animated position (m) (downhill, steps).")]
        [SerializeField, Min(0f)] float maxLower = 0.3f;
        [Tooltip("Largest tilt of the foot toward the ground normal (degrees).")]
        [SerializeField, Range(0f, 80f)] float maxFootAngle = 35f;

        [Header("Planted detection (from the animated foot height)")]
        [Tooltip("A foot becomes planted when its animated sole is below this height above the character's plane (m).")]
        [SerializeField, Min(0f)] float plantEnterHeight = 0.02f;
        [Tooltip("A planted foot is released only when its animated sole rises above this (m). Larger than the enter height: hysteresis, so the weight does not toggle every step.")]
        [SerializeField, Min(0.005f)] float plantExitHeight = 0.06f;
        [Tooltip("Time constant of the planted/swing weight (s). Frame-rate independent.")]
        [SerializeField, Min(0.005f)] float plantBlendTime = 0.07f;

        [Header("Pelvis")]
        [SerializeField, Min(0f)] float maxPelvisDrop = 0.3f;
        [SerializeField, Min(0.01f)] float pelvisSmoothTime = 0.15f;

        [Header("Smoothing and fades")]
        [SerializeField, Min(0.005f)] float footSmoothTime = 0.06f;
        [SerializeField, Min(0.005f)] float normalSmoothTime = 0.08f;
        [Tooltip("Seconds to fade the IK in after landing has settled.")]
        [SerializeField, Min(0.01f)] float fadeInTime = 0.25f;
        [Tooltip("Seconds to fade the IK out when airborne or externally controlled.")]
        [SerializeField, Min(0.01f)] float fadeOutTime = 0.08f;
        [Tooltip("The player must have been grounded this long before the IK fades in (s).")]
        [SerializeField, Min(0f)] float landSettleTime = 0.15f;

        // Read-only evidence for tests and tools.
        public float GroundedWeight { get; private set; }
        public float PelvisOffset { get; private set; }
        public float LeftWeight => feet[0].weight;
        public float RightWeight => feet[1].weight;
        public float LeftGroundY => feet[0].groundY;
        public float RightGroundY => feet[1].groundY;
        public float LeftPlant => feet[0].plant;
        public float RightPlant => feet[1].plant;
        public float SoleOffset => soleOffset;
        public bool ApplyIK { get => applyIK; set => applyIK = value; }

        sealed class Foot
        {
            public AvatarIKGoal goal;
            public float groundY, groundYVel;
            public Vector3 normal = Vector3.up;
            public bool hasGround;
            public float lastGoodTime = -10f;
            public bool planted;    // latched with hysteresis
            public float plant;     // 0..1 smoothed
            public float rayWeight; // 0..1: ground known
            public float offset;    // ground relative to the plane, after the deadzone
            public float weight;    // final (planted-gated; rotation)
            public float posWeightBase; // ground known x grounded, not plant gated
        }

        readonly Foot[] feet = { new Foot { goal = AvatarIKGoal.LeftFoot }, new Foot { goal = AvatarIKGoal.RightFoot } };
        Animator animator;
        CharacterController body;
        float pelvisVel;
        float groundedTime;
        bool failed;
        static readonly RaycastHit[] hits = new RaycastHit[8];

        void Awake() => animator = GetComponent<Animator>();

        void OnEnable()
        {
            failed = false;
            if (animator == null) animator = GetComponent<Animator>();
            if (controller == null) controller = GetComponentInParent<PlayerController>();
            if (animator == null || !animator.isHuman || animator.avatar == null || !animator.avatar.isValid)
            {
                Fail("needs an Animator with a valid Humanoid avatar");
                return;
            }
            if (controller != null)
            {
                body = controller.GetComponent<CharacterController>();
                controller.Jumped += OnJumped;
                subscribed = true;
            }
            ResetState();
        }

        bool subscribed;
        void OnJumped() => GroundedWeight = 0f; // take-off: release at once, do not wait for the fade

        void OnDisable() => Cleanup();
        void OnDestroy() => Cleanup();

        void Cleanup()
        {
            if (subscribed && controller != null) controller.Jumped -= OnJumped;
            subscribed = false;
            ResetState();
        }

        void Fail(string reason)
        {
            failed = true;
            Debug.LogWarning($"{nameof(PlayerFootIK)} on '{name}' disabled: {reason}.", this);
            enabled = false;
        }

        void ResetState()
        {
            GroundedWeight = 0f;
            PelvisOffset = 0f;
            pelvisVel = 0f;
            groundedTime = 0f;
            foreach (var f in feet)
            {
                f.weight = 0f; f.plant = 0f; f.planted = false; f.offset = 0f; f.rayWeight = 0f; f.hasGround = false; f.groundYVel = 0f; f.normal = Vector3.up; f.lastGoodTime = -10f;
            }
        }

        void Update()
        {
            if (failed || controller == null) return;
            float dt = Time.deltaTime;
            bool eligible = controller.IsGrounded && controller.Mode == PlayerControlMode.Normal && !controller.IsHanging && !controller.IsClimbing &&
                            !controller.IsRolling && !controller.IsVaulting && !controller.InCombatStance; // JAM-051: strafe clips keep their own planted feet
            groundedTime = controller.IsGrounded ? groundedTime + dt : 0f;
            bool settled = groundedTime >= landSettleTime;
            float target = eligible && settled ? 1f : 0f;
            float rate = target > GroundedWeight ? 1f / fadeInTime : 1f / fadeOutTime;
            GroundedWeight = Mathf.MoveTowards(GroundedWeight, target, rate * dt);
        }

        void OnAnimatorIK(int layerIndex)
        {
            if (failed || animator == null || controller == null || layerIndex != 0) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (!applyIK || (GroundedWeight <= 0.001f && PelvisOffset > -0.0005f))
            {
                // Released: leave the Animator untouched this frame.
                animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f); animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
                animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f); animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
                PelvisOffset = 0f; pelvisVel = 0f;
                foreach (var f in feet) { f.weight = 0f; f.hasGround = false; f.plant = 0f; f.planted = false; }
                return;
            }

            float skin = body != null ? body.skinWidth : 0.05f;
            float planeY = controller.transform.position.y - skin; // soles of a character standing on flat ground
            float k = 1f - Mathf.Exp(-dt / plantBlendTime);

            float pelvisTarget = 0f;
            for (int i = 0; i < 2; i++)
            {
                Foot f = feet[i];
                // The animated goal (pose before IK this frame). The ray starts from it, never from the IK'd foot.
                Vector3 animPos = animator.GetIKPosition(f.goal);
                float height = animPos.y - soleOffset - planeY;
                if (f.planted) { if (height > plantExitHeight) f.planted = false; }
                else if (height < plantEnterHeight) f.planted = true;
                f.plant += ((f.planted ? 1f : 0f) - f.plant) * k;

                bool hit = Probe(animPos, out RaycastHit h);
                if (hit)
                {
                    if (!f.hasGround) { f.groundY = h.point.y; f.groundYVel = 0f; f.normal = h.normal; }
                    f.hasGround = true;
                    f.lastGoodTime = Time.time;
                    f.groundY = Mathf.SmoothDamp(f.groundY, h.point.y, ref f.groundYVel, footSmoothTime, Mathf.Infinity, dt);
                    f.normal = Vector3.Slerp(f.normal, h.normal, 1f - Mathf.Exp(-dt / normalSmoothTime)).normalized;
                }
                else if (f.hasGround && Time.time - f.lastGoodTime > missHoldTime) f.hasGround = false;
                f.rayWeight += ((f.hasGround ? 1f : 0f) - f.rayWeight) * k;
                f.weight = GroundedWeight * f.plant * f.rayWeight;     // rotation weight: only planted feet follow the ground tilt
                f.posWeightBase = GroundedWeight * f.rayWeight;        // position weight: continuous, never toggled by the plant state

                // Ground height relative to the plane the character stands on, with a deadzone so flat ground changes nothing.
                float diff = f.groundY - planeY;
                float mag = Mathf.Max(0f, Mathf.Abs(diff) - deadzone);
                f.offset = Mathf.Sign(diff) * mag;
                // The pelvis follows the lower ground under either foot, planted or not, so a plant toggle cannot move it.
                pelvisTarget = Mathf.Min(pelvisTarget, Mathf.Min(0f, f.offset) * f.posWeightBase);
            }

            pelvisTarget = Mathf.Clamp(pelvisTarget, -maxPelvisDrop, 0f);
            PelvisOffset = Mathf.SmoothDamp(PelvisOffset, pelvisTarget, ref pelvisVel, pelvisSmoothTime, Mathf.Infinity, dt);
            if (PelvisOffset < -0.0005f)
                animator.bodyPosition = animator.bodyPosition + Vector3.up * PelvisOffset;

            for (int i = 0; i < 2; i++)
            {
                Foot f = feet[i];
                Vector3 animPos = animator.GetIKPosition(f.goal);
                Quaternion animRot = animator.GetIKRotation(f.goal);
                // Move the planted foot by the ground difference (the animation's own heel/toe height is kept), within the reach limits.
                float dy = Mathf.Clamp(f.offset, -maxLower, maxRaise);
                Vector3 pos = animPos + Vector3.up * dy;

                float angle = Vector3.Angle(Vector3.up, f.normal);
                Vector3 n = angle < normalDeadzone ? Vector3.up : Vector3.RotateTowards(Vector3.up, f.normal, Mathf.Min(angle, maxFootAngle) * Mathf.Deg2Rad, 0f);
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, n) * animRot;

                // Weights scale with the size of the correction: on flat ground nothing is written at all, so the IK can never move a foot
                // that the animation already has in the right place (no stale-pose or blend noise).
                // Every foot, planted or swinging, is moved by the ground offset under it: a swing foot then keeps its animated height above the ground,
                // so lowering the pelvis does not drag it into the ground (the goal is absolute, the solver clamps by leg length).
                float posWeight = f.posWeightBase * Mathf.Clamp01((Mathf.Abs(dy) - PelvisOffset) / 0.01f); // a lowered pelvis alone also needs the goal held, or the foot follows the pelvis down
                float rotWeight = f.weight * Mathf.Clamp01((angle - normalDeadzone) / 3f);
                animator.SetIKPositionWeight(f.goal, posWeight);
                animator.SetIKPosition(f.goal, pos);
                animator.SetIKRotationWeight(f.goal, rotWeight);
                animator.SetIKRotation(f.goal, rot);
            }
        }

        // Footprint probe: heel, ankle and toe rays; the highest ground wins, so a riser edge between treads cannot flicker the result.
        bool Probe(Vector3 animatedAnkle, out RaycastHit best)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            best = default;
            bool found = false;
            for (int s = 0; s < 3; s++)
            {
                float along = s == 0 ? 0f : (s == 1 ? toeReach : -heelReach);
                Vector3 origin = animatedAnkle + fwd * along + Vector3.up * rayStartHeight;
                int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, rayLength, groundLayers, QueryTriggerInteraction.Ignore);
                RaycastHit mine = default;
                float bestDist = float.MaxValue;
                bool any = false;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit h = hits[i];
                    if (h.collider == null) continue;
                    if (controller != null && h.collider.transform.IsChildOf(controller.transform)) continue;
                    if (h.distance <= 0f && h.point == Vector3.zero) continue;
                    if (h.normal.y < 0.3f) continue; // walls are not ground
                    if (h.distance < bestDist) { bestDist = h.distance; mine = h; any = true; }
                }
                if (!any) continue;
                if (!found || mine.point.y > best.point.y + 0.0001f || (s == 0 && Mathf.Abs(mine.point.y - best.point.y) < 0.0001f)) { best = mine; found = true; }
            }
            return found;
        }
    }
}
