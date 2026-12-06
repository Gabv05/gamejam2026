using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Pins both hands to the rope while <see cref="PlayerRopeSwing"/> holds it (JAM-026). Humanoid Animator IK on the model root (needs IK Pass on the base layer, like PlayerHandIK;
    /// this component must come after PlayerHandIK on the object so its goals are written last).
    /// Modeller grip contract (root at the soles, Unity axes, rest pose): rope point between the hands (0.040, 1.927, 0.071), wrists L (0.0102, 1.8343, 0.0006) and R (0.0698, 1.9443, 0.0006):
    /// right hand on top, 0.110 m apart on the rope, 0.0298 m to each side of it and 0.0704 m behind it (towards the body). The offsets are applied in a rope frame
    /// (up = towards the anchor, forward = the body's facing), so they stay on the rope however the swing tilts the body. Position only: the authored finger grip and wrist angle stay.
    /// Visual only: never moves the CharacterController.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class PlayerRopeHandIK : MonoBehaviour
    {
        [SerializeField] PlayerRopeSwing rope;
        [SerializeField] bool applyIK = true;
        [Header("Grip contract, relative to the rope point (rope frame: right, up the rope, forward)")]
        [SerializeField] Vector3 leftWrist = new Vector3(-0.0298f, -0.0927f, -0.0704f);
        [SerializeField] Vector3 rightWrist = new Vector3(0.0298f, 0.0173f, -0.0704f);
        [Tooltip("Fraction of the measured arm length the shoulder may reach (the humanoid arm-stretch allowance and bone bend make it slightly different from 1).")]
        [SerializeField, Range(0.8f, 1.1f)] float armReachScale = 1f;
        [Tooltip("JAM-059: IK weight while she climbs (W/S). 1 pins both hands to the grip as it slides (right for the one-pose placeholder clips). Lower it (about 0.3 to 0.5) once the hand-over-hand clips arrive so their alternating hands show.")]
        [SerializeField, Range(0f, 1f)] float climbWeight = 0.4f;
        [Header("Blend")]
        [SerializeField, Min(0.01f)] float blendInTime = 0.08f;
        [SerializeField, Min(0.01f)] float blendOutTime = 0.08f;

        public float Weight { get; private set; }
        public Vector3 LeftTarget { get; private set; }
        public Vector3 RightTarget { get; private set; }
        public bool ApplyIK { get => applyIK; set => applyIK = value; }
        /// <summary>Distance of each hand bone from its target after the last IK pass (m); the test evidence.</summary>
        public float LeftError { get; private set; }
        public float RightError { get; private set; }
        public float LastShift { get; private set; }

        Animator animator;
        PlayerController controller;

        void Awake() => animator = GetComponent<Animator>();

        void OnEnable()
        {
            if (animator == null) animator = GetComponent<Animator>();
            if (rope == null) rope = GetComponentInParent<PlayerRopeSwing>();
            controller = GetComponentInParent<PlayerController>();
            Weight = 0f;
        }

        void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || animator == null || rope == null) return;
            float dt = Time.deltaTime;
            bool hold = applyIK && rope.IsSwinging && rope.CurrentRope != null && !rope.IsToppingOut; // the grip point (Momentum.BobOffset) moves with the climb, so the targets slide with it
            if (hold)
            {
                Vector3 anchor = rope.CurrentRope.AnchorPosition;
                Vector3 pr = anchor + rope.Momentum.BobOffset;
                Vector3 up = (anchor - pr).normalized;
                Vector3 fwd = Vector3.ProjectOnPlane(controller != null ? controller.transform.forward : transform.forward, up);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(rope.Facing, up);
                fwd.Normalize();
                Vector3 right = Vector3.Cross(up, fwd);
                LeftTarget = pr + right * leftWrist.x + up * leftWrist.y + fwd * leftWrist.z;
                RightTarget = pr + right * rightWrist.x + up * rightWrist.y + fwd * rightWrist.z;
            }
            float target = hold ? (rope.IsClimbing || Mathf.Abs(rope.ClimbSpeed01) > 0.05f ? climbWeight : 1f) : 0f;
            Weight = Mathf.MoveTowards(Weight, target, dt / (target > Weight ? blendInTime : blendOutTime));
            if (Weight <= 0f) return;
            // The swing blends lean the body a few cm out of reach of the top hand (an arm cannot stretch to the target). Shift the whole body by the shortfall.
            Vector3 shift = Vector3.zero;
            for (int side = 0; side < 2; side++)
            {
                Transform up = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                Transform lo = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                Transform hd = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (up == null || lo == null || hd == null) continue;
                float reach = ((lo.position - up.position).magnitude + (hd.position - lo.position).magnitude) * armReachScale;
                Vector3 toTarget = (side == 0 ? LeftTarget : RightTarget) - up.position;
                float shortfall = toTarget.magnitude - reach;
                if (shortfall > shift.magnitude) shift = toTarget.normalized * shortfall;
            }
            LastShift = shift.magnitude;
            if (shift.sqrMagnitude > 0f) animator.bodyPosition += shift * Weight;
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, Weight); animator.SetIKPosition(AvatarIKGoal.LeftHand, LeftTarget);
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, Weight); animator.SetIKPosition(AvatarIKGoal.RightHand, RightTarget);
        }

        void LateUpdate()
        {
            if (animator == null || !animator.isHuman) return;
            Transform l = animator.GetBoneTransform(HumanBodyBones.LeftHand), r = animator.GetBoneTransform(HumanBodyBones.RightHand);
            LeftError = l != null && Weight > 0f ? Vector3.Distance(l.position, LeftTarget) : 0f;
            RightError = r != null && Weight > 0f ? Vector3.Distance(r.position, RightTarget) : 0f;
        }
    }
}
